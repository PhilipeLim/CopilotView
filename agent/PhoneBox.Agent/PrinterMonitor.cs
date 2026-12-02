using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhoneBox.Agent;

/// <summary>
/// A Klipper 3D printer, read through its Moonraker API (read-only: it never sends a command to the printer). Nothing
/// runs while Settings › Printer has no address.
/// </summary>
public sealed class PrinterConfig
{
    /// <summary>The Moonraker address, e.g. <c>http://192.168.0.51:7125</c> (empty = off).</summary>
    [JsonConverter(typeof(LenientStringJsonConverter))]
    public string Url { get; set; } = "";
}

/// <summary>
/// Polls the printer every few seconds and puts what a screen needs into the push store, where a Custom HTML page reads
/// it through <c>phonebox.on('push', fn)</c> and rules can look at it:
///  - <c>printer</c>: <c>{ value: "printing" | "paused" | "complete" | "error" | "cancelled" | "standby" | "offline",
///    file, progress (0-100), elapsed, remaining, estimated (seconds), nozzle / bed { t, target }, fan, speed, layer, layers }</c>
///  - <c>printer-thumb</c>: the model's picture (a data: address), only when the file changes
///  - <c>printer-event</c>: <c>{ value: "complete" | "error" | "cancelled", file }</c> for 3 minutes after a print ends, so a
///    rule can bring a screen up without firing again on every restart.
/// </summary>
public sealed class PrinterMonitor(ConfigStore config, PushStore push, ILogger<PrinterMonitor> log) : BackgroundService
{
    public const string StateKey = "printer", ThumbKey = "printer-thumb", EventKey = "printer-event";
    internal const int EventTtlSec = 180;
    internal const int MaxThumbBytes = 48 * 1024;
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    /// <summary>For tests: a fake handler instead of the network.</summary>
    internal HttpMessageHandler? HttpHandler { get; init; }

    private HttpClient? _http;
    private string? _previousState;
    private string? _lastJson;
    private string? _metaFor;
    private double? _estimated;
    private int? _layers;
    private string? _lastUrl;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await RefreshAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogWarning("printer: {Msg}", ex.Message); }
            try { await Task.Delay(Every, ct); } catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>One look at the printer; internal so the tests drive it.</summary>
    internal async Task RefreshAsync(CancellationToken ct)
    {
        var url = config.Get().Printer?.Url ?? "";
        if (url.Length == 0)
        {
            if (_lastUrl is not null) Forget();
            _lastUrl = null;
            return;
        }
        if (url != _lastUrl) { Forget(); _lastUrl = url; }
        _http ??= HttpHandler is null ? new HttpClient { Timeout = TimeSpan.FromSeconds(6) } : new HttpClient(HttpHandler, false) { Timeout = TimeSpan.FromSeconds(6) };
        var baseUri = new Uri(url);

        JsonElement status;
        try
        {
            var query = "printer/objects/query?print_stats&display_status&virtual_sdcard&extruder&heater_bed&fan&gcode_move";
            using var doc = JsonDocument.Parse(await _http.GetStringAsync(new Uri(baseUri, query), ct));
            status = doc.RootElement.GetProperty("result").GetProperty("status").Clone();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
            Publish(new Dictionary<string, object?> { ["value"] = "offline" });
            _previousState = null;
            return;
        }

        var stats = status.GetProperty("print_stats");
        var state = Str(stats, "state") ?? "standby";
        var file = Str(stats, "filename") ?? "";
        var elapsed = Num(stats, "print_duration") ?? 0;
        var progress = Num(status.GetProperty("virtual_sdcard"), "progress") ?? Num(status.GetProperty("display_status"), "progress") ?? 0;
        if (file.Length > 0 && file != _metaFor) await LoadMetadataAsync(baseUri, file, ct);
        var estimated = file.Length > 0 && file == _metaFor ? _estimated : null;
        var layers = (file.Length > 0 && file == _metaFor ? _layers : null) ?? (int?)Num(stats.TryGetProperty("info", out var info) ? info : default, "total_layer");
        var layer = stats.TryGetProperty("info", out var inf) && inf.ValueKind == JsonValueKind.Object ? (int?)Num(inf, "current_layer") : null;

        double? remaining = null;
        if (state is "printing" or "paused")
            remaining = progress >= 0.02 ? elapsed * (1 - progress) / progress : estimated is { } e ? Math.Max(0, e - elapsed) : null;
        var printing = state == "printing";
        // while nothing is printing the readings barely matter: whole degrees keep the value from changing every poll
        double T(double? v) => v is null ? 0 : Math.Round(v.Value, printing ? 1 : 0);

        var extruder = status.GetProperty("extruder");
        var bed = status.GetProperty("heater_bed");
        Publish(new Dictionary<string, object?>
        {
            ["value"] = state,
            ["file"] = Path.GetFileNameWithoutExtension(file),
            ["progress"] = Math.Round(progress * 100, 1),
            ["elapsed"] = (int)elapsed,
            ["remaining"] = remaining is null ? null : (int)remaining,
            ["estimated"] = estimated is null ? null : (int)estimated,
            ["nozzle"] = new { t = T(Num(extruder, "temperature")), target = Math.Round(Num(extruder, "target") ?? 0) },
            ["bed"] = new { t = T(Num(bed, "temperature")), target = Math.Round(Num(bed, "target") ?? 0) },
            ["fan"] = (int)Math.Round((Num(status.GetProperty("fan"), "speed") ?? 0) * 100),
            ["speed"] = (int)Math.Round((Num(status.GetProperty("gcode_move"), "speed_factor") ?? 1) * 100),
            ["layer"] = layer is > 0 ? layer : null,
            ["layers"] = layers is > 0 ? layers : null,
        });

        // a print that just ended: one event, kept for a few minutes (not on the first look, nor for a state we met already ended)
        if (_previousState == "printing" && state is "complete" or "error" or "cancelled")
        {
            var ev = JsonSerializer.SerializeToElement(new { value = state, file = Path.GetFileNameWithoutExtension(file) });
            if (push.Set(EventKey, ev, EventTtlSec) is { } err) log.LogWarning("printer: {Err}", err);
        }
        _previousState = state;
    }

    private void Forget()
    {
        push.Remove(StateKey); push.Remove(ThumbKey); push.Remove(EventKey);
        _previousState = null; _lastJson = null; _metaFor = null; _estimated = null; _layers = null;
    }

    private void Publish(Dictionary<string, object?> value)
    {
        var json = JsonSerializer.Serialize(value);
        if (json == _lastJson) return; // nothing moved: no change event for the phone
        if (push.Set(StateKey, JsonSerializer.SerializeToElement(value), null) is { } err) { log.LogWarning("printer: {Err}", err); return; }
        _lastJson = json;
    }

    /// <summary>
    /// What the file says about itself, once per file: the slicer's time estimate, the layer count and the biggest picture
    /// it embedded (sent as a data: address, small ones only). A failed look is tried again at the next poll.
    /// </summary>
    private async Task LoadMetadataAsync(Uri baseUri, string file, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await _http!.GetStringAsync(new Uri(baseUri, "server/files/metadata?filename=" + Uri.EscapeDataString(file)), ct));
            var r = doc.RootElement.GetProperty("result");
            _estimated = Num(r, "estimated_time");
            _layers = (int?)Num(r, "layer_count");
            if (r.TryGetProperty("thumbnails", out var thumbs) && thumbs.ValueKind == JsonValueKind.Array)
            {
                var best = thumbs.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.Object).OrderByDescending(t => Num(t, "width") ?? 0).FirstOrDefault();
                if (best.ValueKind == JsonValueKind.Object && Str(best, "relative_path") is { Length: > 0 } rel)
                {
                    // the picture sits next to the file: relative to the file's own folder
                    var dir = Path.GetDirectoryName(file)?.Replace('\\', '/');
                    var path = (string.IsNullOrEmpty(dir) ? "" : dir + "/") + rel;
                    var bytes = await _http.GetByteArrayAsync(new Uri(baseUri, "server/files/gcodes/" + string.Join('/', path.Split('/').Select(Uri.EscapeDataString))), ct);
                    if (bytes.Length is > 0 and <= MaxThumbBytes
                        && push.Set(ThumbKey, JsonSerializer.SerializeToElement(new { value = "data:image/png;base64," + Convert.ToBase64String(bytes), file = Path.GetFileNameWithoutExtension(file) }), null) is { } err)
                        log.LogWarning("printer: {Err}", err);
                }
            }
            _metaFor = file;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
        }
    }

    private static string? Str(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
    private static double? Num(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : null;
}
