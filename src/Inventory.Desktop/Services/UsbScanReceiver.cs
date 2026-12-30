using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;

namespace Inventory.Desktop.Services;

/// <summary>State of the USB-cable link to the phone, shown to the user so they know what to do next.</summary>
public enum CableState
{
    /// <summary>Not started (nobody signed in).</summary>
    Off,

    /// <summary>Android's "adb" tool was not found on this computer, so a cable cannot be used yet.</summary>
    NoAdb,

    /// <summary>No phone with USB debugging allowed is plugged in.</summary>
    NoPhone,

    /// <summary>A phone is connected: its Chrome can open <c>http://localhost:5081</c>.</summary>
    Ready,
}

/// <summary>
/// The USB-cable twin of <see cref="PhoneScanReceiver"/>. The computer listens for callers on this same computer only (127.0.0.1; any other machine is refused) and, when a
/// phone with USB debugging is plugged in, tunnels that port to the phone with <c>adb reverse</c>. The phone then opens <c>http://localhost:5081</c>
/// (the same scanner page, served from here, so it also works with no internet) and sends the scanned Asset ID through the cable. What is accepted
/// is exactly what the Bluetooth link accepts: it goes to the same <see cref="Handler"/>. Browsers on this computer cannot use the port: requests must
/// carry a custom header (which forces a CORS pre-flight that is never granted) and, when they carry an Origin, it must be this page's own.
/// </summary>
public sealed class UsbScanReceiver : IDisposable
{
    public const int Port = 5081;
    public const string RequestHeader = "X-INDA-Scan";
    private const int MaxLength = 128;
    private const int MaxBodyBytes = MaxLength * 4;
    private static readonly TimeSpan LongPoll = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan AdbTimeout = TimeSpan.FromSeconds(6);

    // Only these files are ever served (a fixed list: no path from the request touches the disk).
    private static readonly Dictionary<string, (string File, string Type)> Pages = new(StringComparer.Ordinal)
    {
        ["/"] = ("index.html", "text/html; charset=utf-8"),
        ["/index.html"] = ("index.html", "text/html; charset=utf-8"),
        ["/app.js"] = ("app.js", "text/javascript; charset=utf-8"),
        ["/style.css"] = ("style.css", "text/css; charset=utf-8"),
        ["/manifest.webmanifest"] = ("manifest.webmanifest", "application/manifest+json"),
        ["/vendor/JsBarcode.code128.min.js"] = ("vendor/JsBarcode.code128.min.js", "text/javascript; charset=utf-8"),
    };

    private readonly Lock _gate = new();
    private readonly string _webRoot;
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private int _seq;
    private string? _code;
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public UsbScanReceiver()
        : this(Path.Combine(AppContext.BaseDirectory, "ScannerWeb"))
    {
    }

    public UsbScanReceiver(string webRoot) => _webRoot = webRoot;

    /// <summary>Called on a background thread with what the phone sent; true means accepted. The same handler the Bluetooth link uses.</summary>
    public Func<string, bool>? Handler { get; set; }

    public CableState Cable { get; private set; }

    /// <summary>Raised (on a background thread) when <see cref="Cable"/> changes.</summary>
    public event EventHandler<CableState>? CableChanged;

    public bool IsRunning => _listener is not null;

    /// <summary>Starts listening and watching for a cable; false when the port is taken or cannot be opened.</summary>
    public bool Start()
    {
        if (_listener is not null)
        {
            return true;
        }

        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
        listener.Prefixes.Add($"http://localhost:{Port}/");
        try
        {
            listener.Start();
        }
        catch (Exception ex) when (ex is HttpListenerException or InvalidOperationException)
        {
            listener.Close();
            return false;
        }

        var cts = new CancellationTokenSource();
        _listener = listener;
        _cts = cts;
        SetCable(CableState.NoAdb);
        _ = Task.Run(() => AcceptLoopAsync(listener, cts.Token));
        _ = Task.Run(() => WatchCableAsync(cts.Token));
        return true;
    }

    public void Stop()
    {
        var cts = _cts;
        var listener = _listener;
        _cts = null;
        _listener = null;
        lock (_gate)
        {
            _code = null;
            _seq++;
            var old = _changed;
            _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            old.TrySetResult();
        }

        cts?.Cancel();
        try
        {
            listener?.Close();
        }
        catch (ObjectDisposedException)
        {
            // Already closed.
        }

        cts?.Dispose();
        SetCable(CableState.Off);
    }

    public void Dispose() => Stop();

    /// <summary>Tells every phone waiting on the cable that a scan session started, so its camera opens by itself.</summary>
    public void Push(string code)
    {
        lock (_gate)
        {
            _seq++;
            _code = code;
            var old = _changed;
            _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            old.TrySetResult();
        }
    }

    /// <summary>The text a phone sent, or null when it is empty, too long or contains control characters.</summary>
    internal static string? Clean(string? text)
    {
        var trimmed = text?.Trim();
        return trimmed is { Length: > 0 and <= MaxLength } && !trimmed.Any(char.IsControl) ? trimmed : null;
    }

    /// <summary>A request is only served when it comes from this page itself (no Origin, or the page's own origin) and carries the custom header.</summary>
    internal static bool IsFromOwnPage(string? origin, bool hasHeader) =>
        hasHeader && (string.IsNullOrEmpty(origin) || origin == $"http://localhost:{Port}" || origin == $"http://127.0.0.1:{Port}");

    private void SetCable(CableState state)
    {
        if (Cable == state)
        {
            return;
        }

        Cable = state;
        CableChanged?.Invoke(this, state);
    }

    private async Task AcceptLoopAsync(HttpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            _ = Task.Run(() => HandleAsync(context, ct), ct);
        }
    }

    private async Task HandleAsync(HttpListenerContext context, CancellationToken ct)
    {
        var response = context.Response;
        try
        {
            response.Headers["X-Content-Type-Options"] = "nosniff";
            response.Headers["Cache-Control"] = "no-store";
            var path = context.Request.Url?.AbsolutePath ?? "/";
            var method = context.Request.HttpMethod;
            if (context.Request.RemoteEndPoint is not { } remote || !IPAddress.IsLoopback(remote.Address))
            {
                // Windows opens the port on every adapter and only filters by the Host header, which a remote machine can fake: so the caller itself is checked.
                response.StatusCode = 403;
                return;
            }

            if (method == "GET" && Pages.TryGetValue(path, out var page))
            {
                await ServePageAsync(response, page, ct);
            }
            else if (path is "/ping" or "/scan" or "/session" && IsFromOwnPage(context.Request.Headers["Origin"], context.Request.Headers[RequestHeader] == "1"))
            {
                await HandleApiAsync(context, method, path, ct);
            }
            else
            {
                response.StatusCode = path is "/ping" or "/scan" or "/session" ? 403 : 404;
            }
        }
        catch (Exception ex) when (ex is HttpListenerException or IOException or OperationCanceledException or ObjectDisposedException)
        {
            // The phone went away or the app is closing: nothing to answer.
        }
        finally
        {
            try
            {
                response.Close();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                // Connection already gone.
            }
        }
    }

    private async Task ServePageAsync(HttpListenerResponse response, (string File, string Type) page, CancellationToken ct)
    {
        var file = Path.Combine(_webRoot, page.File);
        if (!File.Exists(file))
        {
            response.StatusCode = 404;
            return;
        }

        var bytes = await File.ReadAllBytesAsync(file, ct);
        response.ContentType = page.Type;
        if (page.File == "index.html")
        {
            response.Headers["Content-Security-Policy"] = "default-src 'self'; img-src 'self' data: blob:; media-src 'self' blob:; style-src 'self' 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'";
        }

        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes, ct);
    }

    private async Task HandleApiAsync(HttpListenerContext context, string method, string path, CancellationToken ct)
    {
        var response = context.Response;
        var handler = Handler;
        if (path == "/ping" && method == "GET")
        {
            // "ready" when somebody is signed in, "locked" when the computer is waiting for a sign-in; the number is the latest session marker.
            int seq;
            lock (_gate)
            {
                seq = _seq;
            }

            await WriteTextAsync(response, $"{(handler is null ? "locked" : "ready")}\n{seq}", ct);
        }
        else if (path == "/session" && method == "GET")
        {
            _ = int.TryParse(context.Request.QueryString["after"], out var after);
            var (seq, code) = await WaitForSessionAsync(after, ct);
            if (code is null)
            {
                response.StatusCode = 204;
                return;
            }

            await WriteTextAsync(response, $"{seq}\n{code}", ct);
        }
        else if (path == "/scan" && method == "POST")
        {
            if (handler is null)
            {
                response.StatusCode = 503;
                return;
            }

            if (context.Request.ContentLength64 is < 0 or > MaxBodyBytes)
            {
                response.StatusCode = 413;
                return;
            }

            using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8, false, 1024);
            var buffer = new char[MaxBodyBytes + 1];
            var read = await reader.ReadBlockAsync(buffer.AsMemory(), ct);
            var payload = read > MaxBodyBytes ? null : Clean(new string(buffer.AsSpan(0, read)));
            response.StatusCode = payload is not null && handler(payload) ? 204 : 422;
        }
        else
        {
            response.StatusCode = 405;
        }
    }

    private static async Task WriteTextAsync(HttpListenerResponse response, string text, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        response.ContentType = "text/plain; charset=utf-8";
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes, ct);
    }

    private async Task<(int Seq, string? Code)> WaitForSessionAsync(int after, CancellationToken ct)
    {
        Task wait;
        lock (_gate)
        {
            if (_seq != after)
            {
                return (_seq, _code);
            }

            wait = _changed.Task;
        }

        try
        {
            await wait.WaitAsync(LongPoll, ct);
        }
        catch (TimeoutException)
        {
            return (after, null);
        }

        lock (_gate)
        {
            return (_seq, _code);
        }
    }

    /// <summary>Every few seconds: is adb there, is a phone plugged in? When a phone appears, its port is tunnelled to this computer's.</summary>
    private async Task WatchCableAsync(CancellationToken ct)
    {
        var tunnelled = false;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(4));
        do
        {
            try
            {
                var adb = FindAdb();
                if (adb is null)
                {
                    tunnelled = false;
                    SetCable(CableState.NoAdb);
                    continue;
                }

                var devices = await RunAdbAsync(adb, ["devices"], ct);
                var plugged = devices is not null && devices.Split('\n').Any(l => l.TrimEnd().EndsWith("\tdevice", StringComparison.Ordinal));
                if (!plugged)
                {
                    tunnelled = false;
                    SetCable(CableState.NoPhone);
                    continue;
                }

                if (!tunnelled)
                {
                    tunnelled = await RunAdbAsync(adb, ["reverse", $"tcp:{Port}", $"tcp:{Port}"], ct) is not null;
                }

                SetCable(tunnelled ? CableState.Ready : CableState.NoPhone);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
        while (await WaitNextAsync(timer, ct));
    }

    private static async Task<bool> WaitNextAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            return await timer.WaitForNextTickAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>adb ships with Google's free "platform-tools". It is looked for next to this app, in the Android SDK and on the PATH; it is not bundled.</summary>
    internal static string? FindAdb()
    {
        var folders = new List<string> { Path.Combine(AppContext.BaseDirectory, "platform-tools") };
        foreach (var variable in new[] { "ANDROID_HOME", "ANDROID_SDK_ROOT" })
        {
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } sdk)
            {
                folders.Add(Path.Combine(sdk, "platform-tools"));
            }
        }

        folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk", "platform-tools"));
        folders.AddRange((Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        return folders.Select(f => Path.Combine(f.Trim('"'), "adb.exe")).FirstOrDefault(File.Exists);
    }

    /// <summary>Runs adb with fixed arguments (no shell). Returns its output, or null when it failed or took too long.</summary>
    private static async Task<string?> RunAdbAsync(string adb, string[] arguments, CancellationToken ct)
    {
        var info = new ProcessStartInfo(adb)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(info);
            if (process is null)
            {
                return null;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(AdbTimeout);
            try
            {
                var output = await process.StandardOutput.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                return process.ExitCode == 0 ? output : null;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                process.Kill(true);
                return null;
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }
}
