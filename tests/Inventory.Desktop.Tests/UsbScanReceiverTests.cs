using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using Inventory.Desktop.Services;

namespace Inventory.Desktop.Tests;

/// <summary>What a phone sends over the USB cable is as untrusted as what it writes over Bluetooth; and no web page on this computer may use the port.</summary>
public sealed class UsbScanReceiverTests : IDisposable
{
    private readonly UsbScanReceiver _receiver = new(Path.Combine(AppContext.BaseDirectory, "ScannerWeb"));
    private readonly HttpClient _http = new() { BaseAddress = new Uri($"http://127.0.0.1:{UsbScanReceiver.Port}") };
    private readonly bool _started;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public UsbScanReceiverTests() => _started = _receiver.Start();

    public void Dispose()
    {
        _http.Dispose();
        _receiver.Dispose();
    }

    private HttpRequestMessage Request(HttpMethod method, string path, string? body = null, string? origin = null, bool header = true)
    {
        var request = new HttpRequestMessage(method, path);
        if (header)
        {
            request.Headers.Add(UsbScanReceiver.RequestHeader, "1");
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body);
        }

        return request;
    }

    [Theory]
    [InlineData("OPT/OPB/000005", "OPT/OPB/000005")]
    [InlineData("  ARM/RIF/000123 \n", "ARM/RIF/000123")]
    public void A_printable_asset_id_is_accepted_and_trimmed(string sent, string expected) =>
        Assert.Equal(expected, UsbScanReceiver.Clean(sent));

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("OPT/OPB/\u0007000005")]
    public void An_empty_or_control_character_code_is_refused(string? sent) => Assert.Null(UsbScanReceiver.Clean(sent));

    [Fact]
    public void A_code_longer_than_a_token_and_an_asset_id_is_refused() => Assert.Null(UsbScanReceiver.Clean(new string('A', 129)));

    [Theory]
    [InlineData(null, true, true)]
    [InlineData("http://localhost:5081", true, true)]
    [InlineData("http://127.0.0.1:5081", true, true)]
    [InlineData("https://evil.example", true, false)]
    [InlineData("http://localhost:9999", true, false)]
    [InlineData(null, false, false)]
    public void Only_the_scanner_page_itself_may_call_the_port(string? origin, bool header, bool allowed) =>
        Assert.Equal(allowed, UsbScanReceiver.IsFromOwnPage(origin, header));

    [Fact]
    public async Task A_scan_from_the_phone_reaches_the_same_handler_as_bluetooth()
    {
        Assert.True(_started, "port 5081 must be free for this test");
        string? received = null;
        _receiver.Handler = code => { received = code; return true; };
        var response = await _http.SendAsync(Request(HttpMethod.Post, "/scan", " ARM/RIF/000123 "), Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("ARM/RIF/000123", received);
    }

    [Fact]
    public async Task A_code_the_app_refuses_is_reported_back_to_the_phone()
    {
        Assert.True(_started);
        _receiver.Handler = _ => false;
        var response = await _http.SendAsync(Request(HttpMethod.Post, "/scan", "ARM/RIF/000123"), Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Nothing_is_accepted_while_nobody_is_signed_in()
    {
        Assert.True(_started);
        _receiver.Handler = null;
        var response = await _http.SendAsync(Request(HttpMethod.Post, "/scan", "ARM/RIF/000123"), Ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task A_web_page_from_another_site_cannot_send_a_scan()
    {
        Assert.True(_started);
        var received = false;
        _receiver.Handler = _ => received = true;
        var foreign = await _http.SendAsync(Request(HttpMethod.Post, "/scan", "ARM/RIF/000123", origin: "https://evil.example"), Ct);
        var noHeader = await _http.SendAsync(Request(HttpMethod.Post, "/scan", "ARM/RIF/000123", header: false), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, noHeader.StatusCode);
        Assert.False(received);
    }

    [Fact]
    public async Task A_session_started_on_the_computer_reaches_a_waiting_phone()
    {
        Assert.True(_started);
        _receiver.Handler = _ => true;
        var waiting = _http.SendAsync(Request(HttpMethod.Get, "/session?after=0"), Ct);
        await Task.Delay(200, Ct);
        _receiver.Push("INDA:abc:I");
        var response = await waiting.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.EndsWith("\nINDA:abc:I", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Only_the_scanner_pages_are_served_and_no_other_path_reaches_the_disk()
    {
        Assert.True(_started);
        Assert.Equal(HttpStatusCode.OK, (await _http.GetAsync("/", Ct)).StatusCode);
        Assert.False((await _http.GetAsync("/..%2Fappsettings.json", Ct)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/Inventory.Desktop.dll", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_machine_on_the_network_is_refused_even_when_it_fakes_the_host_name()
    {
        Assert.True(_started);
        var lan = Dns.GetHostAddresses(Dns.GetHostName()).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));
        if (lan is null)
        {
            return; // no network adapter to probe: nothing could be exposed
        }

        var received = false;
        _receiver.Handler = _ => received = true;
        using var remote = new HttpClient { BaseAddress = new Uri($"http://{lan}:{UsbScanReceiver.Port}") };
        var request = Request(HttpMethod.Post, "/scan", "ARM/RIF/000123");
        request.Headers.Host = $"127.0.0.1:{UsbScanReceiver.Port}";
        var response = await remote.SendAsync(request, Ct);
        Assert.False(response.IsSuccessStatusCode);
        Assert.False(received);
    }
}
