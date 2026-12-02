using System.Globalization;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// Follows where this computer is and keeps the weather's city and coordinates (Settings › Weather) in step, for someone who
/// works in one city and lives in another. Off until <see cref="WeatherConfig.Auto"/> is on. Where it looks, in order:
///  1. Windows Location (Wi-Fi / GPS through the OS, about 100 m; Windows only): nothing leaves the computer for this step;
///  2. only with <see cref="WeatherConfig.AutoIp"/>: the public IP address, through ipwho.is (that address goes to the service).
/// The name of the place comes from a reverse lookup at BigDataCloud, which is sent the position rounded to two decimals
/// (about 1 km), never the exact one. The city is changed only after a move of 5 km or more, so a position that wobbles does
/// not make the weather flap.
/// </summary>
public sealed class LocationMonitor(ConfigStore config, ILogger<LocationMonitor> log) : BackgroundService
{
    internal const double MoveKm = 5;
    internal static readonly TimeSpan Every = TimeSpan.FromMinutes(10);

    /// <summary>For tests: a fake handler instead of the network.</summary>
    internal HttpMessageHandler? HttpHandler { get; init; }
    /// <summary>For tests: a fake position (Windows Location) instead of the OS.</summary>
    internal Func<CancellationToken, Task<(double Lat, double Lon)?>>? PositionProbe { get; init; }

    private HttpClient? _http;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), ct); } catch (OperationCanceledException) { return; }
        // looked at every 10 minutes, and at once when the option has just been turned on (checked every 30 s)
        var lastLook = long.MinValue / 2;
        var wasAuto = false;
        while (!ct.IsCancellationRequested)
        {
            var auto = config.Get().Weather?.Auto == true;
            if (auto && (!wasAuto || Environment.TickCount64 - lastLook >= Every.TotalMilliseconds))
            {
                lastLook = Environment.TickCount64;
                try { await RefreshAsync(ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                catch (Exception ex) { log.LogWarning("location: {Msg}", ex.Message); }
            }
            wasAuto = auto;
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>One look; true when the weather's place was changed. Internal so the tests drive it.</summary>
    internal async Task<bool> RefreshAsync(CancellationToken ct)
    {
        var weather = config.Get().Weather;
        if (weather is null || !weather.Auto) return false;
        _http ??= HttpHandler is null ? NewClient(null) : NewClient(HttpHandler);

        double lat, lon;
        string? name = null;
        var where = PositionProbe is not null ? await PositionProbe(ct) : await DevicePositionAsync();
        if (where is { } p) (lat, lon) = p;
        else if (weather.AutoIp && await ByIpAsync(ct) is var (ipLat, ipLon, ipCity)) { lat = ipLat; lon = ipLon; name = ipCity; }
        else return false;

        // two decimals is about 1 km: enough for a forecast, and it is all that is ever sent on
        lat = Math.Round(lat, 2); lon = Math.Round(lon, 2);
        if (!double.IsFinite(lat) || !double.IsFinite(lon) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180) return false;
        if (!string.IsNullOrWhiteSpace(weather.City) && DistanceKm(weather.Lat, weather.Lon, lat, lon) < MoveKm) return false; // not moved

        name = string.IsNullOrWhiteSpace(name) ? await ReverseAsync(lat, lon, ct) : name;
        name = string.IsNullOrWhiteSpace(name) ? string.Create(CultureInfo.InvariantCulture, $"{lat:0.00}, {lon:0.00}") : name!.Trim();
        if (name.Length > 60) name = name[..60];

        // work on a copy: Get() is the shared, cached config, and a save may still be refused
        var version = config.Version;
        var json = JsonSerializer.Serialize(config.Get(), ConfigStore.WriteOpts);
        var copy = JsonSerializer.Deserialize<AgentConfig>(json, ConfigStore.WriteOpts);
        if (copy?.Weather is null) return false;
        copy.Weather.City = name; copy.Weather.Lat = lat; copy.Weather.Lon = lon;
        var err = config.Save(JsonSerializer.Serialize(copy, ConfigStore.WriteOpts), version, out _);
        if (err is not null) { log.LogWarning("location: could not save the new place ({Err})", err == ConfigStore.Conflict ? "settings changed meanwhile" : err); return false; }
        log.LogInformation("location: the weather now follows {City}", name);
        return true;
    }

    private static HttpClient NewClient(HttpMessageHandler? handler)
    {
        var http = handler is null ? new HttpClient() : new HttpClient(handler, false);
        http.Timeout = TimeSpan.FromSeconds(10);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PhoneBoxAgent");
        return http;
    }

    private async Task<string?> ReverseAsync(double lat, double lon, CancellationToken ct)
    {
        try
        {
            var url = string.Create(CultureInfo.InvariantCulture,
                $"https://api.bigdatacloud.net/data/reverse-geocode-client?latitude={lat:0.00}&longitude={lon:0.00}&localityLanguage=pt");
            using var doc = JsonDocument.Parse(await _http!.GetStringAsync(url, ct));
            // the municipality (administrative level 8 in Brazil and most places), then the locality; BigDataCloud's own "city" can
            // be a whole metropolitan region ("Região Metropolitana de Fortaleza"), so it comes last
            if (doc.RootElement.TryGetProperty("localityInfo", out var info) && info.ValueKind == JsonValueKind.Object
                && info.TryGetProperty("administrative", out var admin) && admin.ValueKind == JsonValueKind.Array)
                foreach (var a in admin.EnumerateArray())
                    if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty("adminLevel", out var lvl) && lvl.ValueKind == JsonValueKind.Number && lvl.GetInt32() == 8 && Text(a, "name") is { } municipality)
                        return municipality;
            return Text(doc.RootElement, "locality") ?? Text(doc.RootElement, "city");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { return null; }
    }

    private async Task<(double Lat, double Lon, string? City)?> ByIpAsync(CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await _http!.GetStringAsync("https://ipwho.is/?fields=success,city,latitude,longitude", ct));
            var r = doc.RootElement;
            if (r.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.False) return null;
            return r.TryGetProperty("latitude", out var la) && la.TryGetDouble(out var lat) && r.TryGetProperty("longitude", out var lo) && lo.TryGetDouble(out var lon)
                ? (lat, lon, Text(r, "city")) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { return null; }
    }

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String && p.GetString() is { Length: > 0 } s ? s : null;

    /// <summary>Great-circle distance in kilometres.</summary>
    internal static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(lat2 - lat1); var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 6371 * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

#if WINDOWS
    /// <summary>Windows Location (Wi-Fi / GPS through the OS). Null when location is off for desktop apps or nothing answers.</summary>
    private static async Task<(double Lat, double Lon)?> DevicePositionAsync()
    {
        try
        {
            if (await Windows.Devices.Geolocation.Geolocator.RequestAccessAsync() != Windows.Devices.Geolocation.GeolocationAccessStatus.Allowed) return null;
            var locator = new Windows.Devices.Geolocation.Geolocator { DesiredAccuracyInMeters = 500 };
            var pos = await locator.GetGeopositionAsync(TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(15));
            var p = pos.Coordinate.Point.Position;
            return (p.Latitude, p.Longitude);
        }
        catch (Exception) { return null; }
    }
#else
    private static Task<(double Lat, double Lon)?> DevicePositionAsync() => Task.FromResult<(double Lat, double Lon)?>(null); // only Windows reads its location here
#endif
}
