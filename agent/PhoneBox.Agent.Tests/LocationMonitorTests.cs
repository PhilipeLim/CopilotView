using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>The location monitor: what it does to the weather's place, from a fake position and a fake network.</summary>
public sealed class LocationMonitorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "phonebox-location-" + Guid.NewGuid().ToString("N"));

    public LocationMonitorTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    /// <summary>Answers like BigDataCloud (reverse lookup) and ipwho.is; remembers what it was asked.</summary>
    private sealed class FakeNet : HttpMessageHandler
    {
        public string? Reverse = "Eusébio";
        public bool WithAdmin = true; // the municipality (level 8) is in the answer
        public double IpLat = -3.73, IpLon = -38.52;
        public string IpCity = "Fortaleza";
        public readonly List<string> Asked = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            Asked.Add(url);
            string body;
            if (url.Contains("bigdatacloud", StringComparison.Ordinal))
            {
                if (Reverse is null) throw new HttpRequestException("down");
                body = WithAdmin
                    ? $$"""{ "city": "Região Metropolitana de Fortaleza", "locality": "Bairro", "localityInfo": { "administrative": [ { "adminLevel": 4, "name": "Ceará" }, { "adminLevel": 8, "name": "{{Reverse}}" }, { "adminLevel": 9, "name": "Distrito" } ] } }"""
                    : $$"""{ "city": "Região Metropolitana de Fortaleza", "locality": "{{Reverse}}" }""";
            }
            else if (url.Contains("ipwho.is", StringComparison.Ordinal))
                body = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $$"""{ "success": true, "city": "{{IpCity}}", "latitude": {{IpLat}}, "longitude": {{IpLon}} }""");
            else return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private (LocationMonitor Monitor, ConfigStore Config, FakeNet Net) Make(bool auto, bool autoIp, (double Lat, double Lon)? position, string city = "Tallinn", double lat = 59.437, double lon = 24.745)
    {
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $$"""{ "weather": { "city": "{{city}}", "lat": {{lat}}, "lon": {{lon}}, "auto": {{(auto ? "true" : "false")}}, "autoIp": {{(autoIp ? "true" : "false")}} } }"""));
        var cfg = new ConfigStore(path);
        var net = new FakeNet();
        var monitor = new LocationMonitor(cfg, NullLogger<LocationMonitor>.Instance)
        {
            HttpHandler = net,
            PositionProbe = _ => Task.FromResult(position),
        };
        return (monitor, cfg, net);
    }

    [Fact]
    public async Task OffByDefaultItNeverTouchesTheWeatherOrTheNetwork()
    {
        var (monitor, cfg, net) = Make(auto: false, autoIp: false, position: (-3.96, -38.51));
        Assert.False(await monitor.RefreshAsync(default));
        Assert.Equal("Tallinn", cfg.Get().Weather.City);
        Assert.Empty(net.Asked);
    }

    [Fact]
    public async Task AMoveOfManyKilometresSetsTheNewCityAndRoundedCoordinates()
    {
        var (monitor, cfg, net) = Make(auto: true, autoIp: false, position: (-3.957512, -38.513108));
        Assert.True(await monitor.RefreshAsync(default));
        var w = cfg.Get().Weather;
        Assert.Equal("Eusébio", w.City);
        Assert.Equal(-3.96, w.Lat);
        Assert.Equal(-38.51, w.Lon);
        // only the rounded position goes to the reverse lookup, never the exact one
        var asked = Assert.Single(net.Asked);
        Assert.Contains("latitude=-3.96", asked);
        Assert.Contains("longitude=-38.51", asked);
        Assert.DoesNotContain("3.9575", asked);
    }

    [Fact]
    public async Task TheMunicipalityBeatsTheLocalityAndTheMetropolitanRegion()
    {
        var (withAdmin, withAdminCfg, _) = Make(auto: true, autoIp: false, position: (-3.96, -38.51));
        await withAdmin.RefreshAsync(default);
        Assert.Equal("Eusébio", withAdminCfg.Get().Weather.City); // level 8, not "Região Metropolitana…" nor "Bairro"

        var (noAdmin, noAdminCfg, noAdminNet) = Make(auto: true, autoIp: false, position: (-3.96, -38.51));
        noAdminNet.WithAdmin = false;
        await noAdmin.RefreshAsync(default);
        Assert.Equal("Eusébio", noAdminCfg.Get().Weather.City); // no level 8: the locality, not the region
    }

    [Fact]
    public async Task ASmallWobbleDoesNotChangeTheCityAndNothingIsAsked()
    {
        // 2 km from the saved point: the same place
        var (monitor, cfg, net) = Make(auto: true, autoIp: false, position: (-3.96, -38.53), city: "Eusébio", lat: -3.95, lon: -38.51);
        Assert.False(await monitor.RefreshAsync(default));
        Assert.Equal("Eusébio", cfg.Get().Weather.City);
        Assert.Empty(net.Asked);
    }

    [Fact]
    public async Task WithoutAPositionTheIpIsUsedOnlyWhenAllowed()
    {
        var (denied, deniedCfg, deniedNet) = Make(auto: true, autoIp: false, position: null);
        Assert.False(await denied.RefreshAsync(default));
        Assert.Equal("Tallinn", deniedCfg.Get().Weather.City);
        Assert.Empty(deniedNet.Asked); // the address is never sent unless the box is ticked

        var (allowed, allowedCfg, allowedNet) = Make(auto: true, autoIp: true, position: null);
        Assert.True(await allowed.RefreshAsync(default));
        Assert.Equal("Fortaleza", allowedCfg.Get().Weather.City);
        Assert.Equal(-3.73, allowedCfg.Get().Weather.Lat);
        Assert.Single(allowedNet.Asked, u => u.Contains("ipwho.is"));
    }

    [Fact]
    public async Task IfTheNameLookupFailsThePlaceIsStillSetFromTheCoordinates()
    {
        var (monitor, cfg, net) = Make(auto: true, autoIp: false, position: (-3.96, -38.51));
        net.Reverse = null;
        Assert.True(await monitor.RefreshAsync(default));
        Assert.Equal("-3.96, -38.51", cfg.Get().Weather.City);
        Assert.Equal(-3.96, cfg.Get().Weather.Lat);
    }

    [Fact]
    public void DistanceIsInKilometres()
    {
        Assert.InRange(LocationMonitor.DistanceKm(-3.73, -38.52, -3.96, -38.51), 24, 27); // Fortaleza to Eusébio, about 25 km
        Assert.Equal(0, LocationMonitor.DistanceKm(10, 10, 10, 10), 6);
    }
}
