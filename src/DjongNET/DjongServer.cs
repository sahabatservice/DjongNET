using System.Net;

namespace DjongNET;

/// <summary>A running Kestrel-free HTTP server backed by <see cref="HttpListener"/>.</summary>
public sealed class DjongServer : IDisposable
{
    private readonly HttpListener _listener;
    private readonly DjongApp _app;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;

    /// <summary>The port actually bound (may differ from the requested one after fallback).</summary>
    public int Port { get; }

    /// <summary>Base URL such as <c>http://localhost:3000</c>.</summary>
    public string Url { get; }

    /// <summary>Initializes a running server bound to <paramref name="listener"/> and starts its accept loop.</summary>
    internal DjongServer(DjongApp app, HttpListener listener, string host, int port)
    {
        _app = app;
        _listener = listener;
        Port = port;
        Url = $"http://{host}:{port}";
        _loop = Task.Run(AcceptLoop);
    }

    /// <summary>Continuously accepts incoming HTTP connections until the server is stopped.</summary>
    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested && _listener.IsListening)
        {
            HttpListenerContext raw;
            try { raw = await _listener.GetContextAsync(); }
            catch { break; } // listener stopped or disposed
            _ = Task.Run(() => Serve(raw)); // each request handled concurrently
        }
    }

    /// <summary>Adapts a raw <see cref="HttpListenerContext"/> into a <see cref="DjongApp"/> request and writes the response.</summary>
    private async Task Serve(HttpListenerContext raw)
    {
        try
        {
            var req = raw.Request;
            var maxBytes = _app.MaxBodyBytes;
            byte[] bodyBytes;
            if (req.ContentLength64 > maxBytes)
            {
                // Avoid reading oversized bodies into memory; pass a minimal sentinel slice so HandleAsync returns 413.
                bodyBytes = new byte[maxBytes + 1];
            }
            else
            {
                using var ms = new MemoryStream();
                var buffer = new byte[8192];
                long total = 0;
                int read;
                while ((read = await req.InputStream.ReadAsync(buffer)) > 0)
                {
                    total += read;
                    if (total > maxBytes)
                    {
                        ms.SetLength(0);
                        bodyBytes = new byte[maxBytes + 1];
                        goto Dispatch;
                    }
                    ms.Write(buffer, 0, read);
                }
                bodyBytes = ms.ToArray();
            }

        Dispatch:
            var headers = new Dictionary<string, string>();
            foreach (var key in req.Headers.AllKeys)
                if (key is not null) headers[key] = req.Headers[key] ?? "";

            var ctx = await _app.HandleAsync(req.HttpMethod, req.RawUrl ?? "/", headers, bodyBytes, req.RemoteEndPoint?.Address.ToString() ?? "127.0.0.1");

            var res = raw.Response;
            res.StatusCode = ctx.Status;
            foreach (var (k, v) in ctx.ResHeaders)
            {
                if (HasCrlfOrNull(k) || HasCrlfOrNull(v)) continue;
                if (k.Equals("content-type", StringComparison.OrdinalIgnoreCase)) res.ContentType = v;
                else if (!k.Equals("content-length", StringComparison.OrdinalIgnoreCase)) res.Headers.Set(k, v);
            }
            res.ContentLength64 = ctx.ResBody.Length;
            if (req.HttpMethod != "HEAD" && ctx.Status != 204) await res.OutputStream.WriteAsync(ctx.ResBody);
            res.Close();
        }
        catch
        {
            try { raw.Response.Abort(); } catch { /* connection already gone */ }
        }
    }

    /// <summary>Returns <see langword="true"/> when a header name or value contains CR, LF, or NUL bytes.</summary>
    private static bool HasCrlfOrNull(string? s) =>
        s is not null && s.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0;

    /// <summary>Blocks until the server stops.</summary>
    public Task WaitAsync() => _loop;

    /// <summary>Stops accepting connections and releases the port.</summary>
    public void Stop()
    {
        _cts.Cancel();
        try { _listener.Stop(); _listener.Close(); } catch { /* already closed */ }
    }

    /// <inheritdoc />
    public void Dispose() => Stop();
}

/// <summary>HTTP server startup helpers on <see cref="DjongApp"/>.</summary>
public sealed partial class DjongApp
{
    /// <summary>
    /// Starts the built-in HttpListener server. If the port is busy the next ports are tried (auto-port fallback)
    /// up to <paramref name="maxPortTries"/> times. Pass port 0 to let the OS pick a free port.
    /// </summary>
    public DjongServer Listen(int port = 3000, string host = "localhost", int maxPortTries = 10)
    {
        if (port == 0)
        {
            // Ask the OS for a free port, then bind the listener to it.
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
        }
        Exception? last = null;
        for (var i = 0; i < Math.Max(1, maxPortTries); i++)
        {
            var candidate = port + i;
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://{host}:{candidate}/");
            try
            {
                listener.Start();
                return new DjongServer(this, listener, host, candidate);
            }
            catch (HttpListenerException ex)
            {
                last = ex; // port in use or not permitted: try the next one
                listener.Close();
            }
        }
        throw new InvalidOperationException($"No free port found starting at {port}", last);
    }
}
