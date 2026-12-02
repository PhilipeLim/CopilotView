using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>The Klipper printer monitor: what it puts in the push store, from a fake Moonraker. No network, no real files.</summary>
public sealed class PrinterMonitorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "phonebox-printer-" + Guid.NewGuid().ToString("N"));
    private readonly List<PushStore> _stores = [];

    public PrinterMonitorTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        foreach (var s in _stores) s.Dispose();
        try { Directory.Delete(_dir, true); } catch { }
    }

    /// <summary>Answers like Moonraker: the printer objects, the file's metadata and its picture.</summary>
    private sealed class FakeMoonraker : HttpMessageHandler
    {
        public string State = "standby";
        public double Progress, Duration;
        public bool Offline;
        public int MetadataCalls;
        public string File = "Box_Lid.gcode";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Offline) throw new HttpRequestException("refused");
            var path = request.RequestUri!.AbsolutePath;
            string body;
            // numbers are written the JSON way whatever the culture of the machine running the tests
            var progress = Progress.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var duration = Duration.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (path.EndsWith("/printer/objects/query", StringComparison.Ordinal))
                body = $$"""
                    { "result": { "status": {
                      "print_stats": { "state": "{{State}}", "filename": "{{File}}", "print_duration": {{duration}}, "info": { "total_layer": null, "current_layer": null } },
                      "display_status": { "progress": {{progress}} }, "virtual_sdcard": { "progress": {{progress}} },
                      "extruder": { "temperature": 214.26, "target": 215.0 }, "heater_bed": { "temperature": 60.04, "target": 60.0 },
                      "fan": { "speed": 0.5 }, "gcode_move": { "speed_factor": 1.0 } } } }
                    """;
            else if (path.EndsWith("/server/files/metadata", StringComparison.Ordinal))
            {
                MetadataCalls++;
                body = """
                    { "result": { "estimated_time": 2000, "layer_count": 40, "thumbnails": [
                      { "width": 32, "height": 32, "relative_path": ".thumbs/Box_Lid-32x32.png" },
                      { "width": 300, "height": 300, "relative_path": ".thumbs/Box_Lid-300x300.png" } ] } }
                    """;
            }
            else if (path.Contains("/server/files/gcodes/.thumbs/Box_Lid-300x300.png", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3, 4]) });
            else return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private (PrinterMonitor Monitor, PushStore Push, FakeMoonraker Printer) Make(string url = "http://printer.test:7125")
    {
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, "{\"printer\":{\"url\":\"" + url + "\"}}");
        var push = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_dir, "data.json"));
        _stores.Add(push);
        var printer = new FakeMoonraker();
        return (new PrinterMonitor(new ConfigStore(path), push, NullLogger<PrinterMonitor>.Instance) { HttpHandler = printer }, push, printer);
    }

    private static JsonElement Value(PushStore push, string key) => push.Get(key)!.Data;

    [Fact]
    public async Task APrintingJobShowsProgressTimeLeftTemperaturesAndOnePicture()
    {
        var (monitor, push, printer) = Make();
        printer.State = "printing"; printer.Progress = 0.25; printer.Duration = 500;
        await monitor.RefreshAsync(default);
        await monitor.RefreshAsync(default); // a second look: the file's metadata is not asked for again
        var v = Value(push, "printer");
        Assert.Equal("printing", v.GetProperty("value").GetString());
        Assert.Equal("Box_Lid", v.GetProperty("file").GetString());
        Assert.Equal(25, v.GetProperty("progress").GetDouble());
        Assert.Equal(1500, v.GetProperty("remaining").GetInt32()); // 500 s took 25 %: 1500 s are left
        Assert.Equal(2000, v.GetProperty("estimated").GetInt32());
        Assert.Equal(40, v.GetProperty("layers").GetInt32());
        Assert.Equal(214.3, v.GetProperty("nozzle").GetProperty("t").GetDouble());
        Assert.Equal(215, v.GetProperty("nozzle").GetProperty("target").GetDouble());
        Assert.Equal(50, v.GetProperty("fan").GetInt32());
        Assert.Equal(1, printer.MetadataCalls);
        Assert.StartsWith("data:image/png;base64,", Value(push, "printer-thumb").GetProperty("value").GetString());
    }

    [Fact]
    public async Task AFinishedPrintRaisesOneShortLivedEventButAnAlreadyFinishedOneDoesNot()
    {
        var (monitor, push, printer) = Make();
        printer.State = "complete"; printer.Progress = 1; printer.Duration = 1900;
        await monitor.RefreshAsync(default); // met already finished (an agent restart): no event
        Assert.Null(push.Get("printer-event"));
        Assert.Equal("complete", Value(push, "printer").GetProperty("value").GetString());

        printer.State = "printing"; printer.Progress = 0.5; printer.Duration = 300;
        await monitor.RefreshAsync(default);
        printer.State = "complete"; printer.Progress = 1; printer.Duration = 600;
        await monitor.RefreshAsync(default);
        var ev = push.Get("printer-event");
        Assert.NotNull(ev);
        Assert.Equal("complete", ev!.Data.GetProperty("value").GetString());
        Assert.NotNull(ev.ExpiresAt); // it goes away by itself, so a restart later does not fire a rule again
    }

    [Fact]
    public async Task AnErrorEndsThePrintWithAnErrorEvent()
    {
        var (monitor, push, printer) = Make();
        printer.State = "printing"; printer.Progress = 0.1; printer.Duration = 60;
        await monitor.RefreshAsync(default);
        printer.State = "error";
        await monitor.RefreshAsync(default);
        Assert.Equal("error", Value(push, "printer-event").GetProperty("value").GetString());
    }

    [Fact]
    public async Task AnUnreachablePrinterReadsOfflineAndAnEmptyAddressDoesNothing()
    {
        var (monitor, push, printer) = Make();
        printer.Offline = true;
        await monitor.RefreshAsync(default);
        Assert.Equal("offline", Value(push, "printer").GetProperty("value").GetString());

        var (off, offPush, _) = Make(url: "");
        await off.RefreshAsync(default);
        Assert.Null(offPush.Get("printer"));
    }
}
