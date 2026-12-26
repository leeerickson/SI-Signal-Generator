using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SignalGen;

/// <summary>Files of the interface, embedded in the program.</summary>
public static class WebAssets
{
    static readonly Dictionary<string, string> Names = typeof(WebAssets).Assembly.GetManifestResourceNames().ToDictionary(n => n.Replace('\\', '/'), n => n, StringComparer.OrdinalIgnoreCase);
    /// <summary>Optional folder that overrides the embedded files (for UI work without rebuilding).</summary>
    public static string? OverrideDir { get; set; } = Environment.GetEnvironmentVariable("SIGNALGEN_WEB");
    public static byte[]? Read(string path)
    {
        path = path.TrimStart('/'); if (path.Contains("..")) return null;
        if (OverrideDir != null) { var f = Path.Combine(OverrideDir, path); if (File.Exists(f)) return File.ReadAllBytes(f); }
        if (!Names.TryGetValue(path.StartsWith("fonts/") ? path : "web/" + path, out var n)) return null;
        using var s = typeof(WebAssets).Assembly.GetManifestResourceStream(n)!; var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray();
    }
}

/// <summary>
/// Small HTTP server on 127.0.0.1 with the interface and its JSON API. The Windows app shows it in WebView2, the Mac app
/// in WebKit, and "sisignal --ui" in a browser. Every call needs the random token, so other web pages can't use it.
/// </summary>
public sealed class UiServer : IDisposable
{
    public static readonly string Version = typeof(UiServer).Assembly.GetName().Version!.ToString(3);
    readonly TcpListener _l; readonly CancellationTokenSource _cts = new(); readonly object _lock = new();
    public int Port { get; } public string Token { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant(); public string Url => $"http://127.0.0.1:{Port}/?t={Token}";
    public string HostName { get; set; } = "cli";
    /// <summary>Native dialog of the host app: kind is "open" or "save", with a suggested file name.</summary>
    public Func<string, string, Task<string?>>? PickFile { get; set; }
    public Action<string>? Reveal { get; set; }
    public static string DataDir { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "SI Signal Generator");
    public static string ReportsDir { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SI Signal Generator", "Reports");

    Settings _settings; SendSession? _send; SendStatus? _last; Checker? _check; CancellationTokenSource? _checkCts; CheckResult? _result; AutoRun? _run; readonly List<CheckResult> _history = new(); string[]? _encoders;

    public UiServer(int port = 0)
    {
        _settings = LoadSettings(); _l = new TcpListener(IPAddress.Loopback, port); _l.Start(); Port = ((IPEndPoint)_l.LocalEndpoint).Port;
        _ = Task.Run(async () => { while (!_cts.IsCancellationRequested) { TcpClient c; try { c = await _l.AcceptTcpClientAsync(_cts.Token); } catch { break; } _ = Task.Run(() => Handle(c)); } });
        _ = Task.Run(() => _encoders = Encode.Available());
        try { foreach (var d in Directory.Exists(SendSession.Scratch) ? Directory.GetDirectories(SendSession.Scratch) : Array.Empty<string>()) if (Directory.GetLastWriteTimeUtc(d) < DateTime.UtcNow.AddDays(-2)) Directory.Delete(d, true); } catch { }
    }
    public void Dispose() { _cts.Cancel(); try { _l.Stop(); } catch { } _checkCts?.Cancel(); _run?.Dispose(); _send?.Dispose(); }

    static Settings LoadSettings() { try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(DataDir, "settings.json")), Json.Opt) ?? new(); } catch { return new(); } }
    void Save()
    {
        try { Directory.CreateDirectory(DataDir); var s = _settings.Clone(); s.Passphrase = ""; File.WriteAllText(Path.Combine(DataDir, "settings.json"), JsonSerializer.Serialize(s, Json.Opt)); } catch { } // the passphrase is never written to disk
    }

    sealed record Req(string Method, string Path, Dictionary<string, string> Query, Dictionary<string, string> Headers, byte[] Body);

    async Task Handle(TcpClient c)
    {
        using var _ = c;
        try { var ns = c.GetStream(); var r = await Read(ns); if (r == null) return; try { await Route(r, ns); } catch (Exception e) { await SendJson(ns, 400, new { error = e.Message }); } } catch { }
    }
    static async Task<Req?> Read(NetworkStream ns)
    {
        var buf = new MemoryStream(); var one = new byte[8192]; int end = -1;
        while (end < 0) { int n = await ns.ReadAsync(one); if (n <= 0) return null; buf.Write(one, 0, n); end = buf.GetBuffer().AsSpan(0, (int)buf.Length).IndexOf("\r\n\r\n"u8); if (buf.Length > 65536) return null; }
        end += 4; var all = buf.ToArray(); var lines = Encoding.ASCII.GetString(all, 0, end).Split("\r\n"); var first = lines[0].Split(' '); if (first.Length < 2) return null;
        var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var l in lines.Skip(1)) { int k = l.IndexOf(':'); if (k > 0) h[l[..k].Trim()] = l[(k + 1)..].Trim(); }
        int len = h.TryGetValue("Content-Length", out var cl) && int.TryParse(cl, out var v) ? Math.Min(v, 1 << 20) : 0; var body = new MemoryStream(); body.Write(all, end, all.Length - end); while (body.Length < len) { int n = await ns.ReadAsync(one); if (n <= 0) break; body.Write(one, 0, n); }
        var q = new Dictionary<string, string>(); int qi = first[1].IndexOf('?'); if (qi >= 0) foreach (var kv in first[1][(qi + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries)) { var p = kv.Split('=', 2); q[Uri.UnescapeDataString(p[0])] = p.Length > 1 ? Uri.UnescapeDataString(p[1]) : ""; }
        return new Req(first[0], Uri.UnescapeDataString(qi >= 0 ? first[1][..qi] : first[1]), q, h, body.ToArray());
    }
    bool Ok(Req r) => r.Headers.TryGetValue("X-Token", out var h) && h == Token || r.Query.TryGetValue("t", out var t) && t == Token;

    async Task Route(Req r, NetworkStream ns)
    {
        if (r.Path is "/" or "/index.html")
        {
            if (!Ok(r)) { await Send(ns, 403, "text/plain", Encoding.UTF8.GetBytes("Open SI Signal Generator from the app.")); return; }
            await Send(ns, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(WebAssets.Read("index.html")!).Replace("__TOKEN__", Token))); return;
        }
        if (r.Path.StartsWith("/api/")) { if (!Ok(r)) { await SendJson(ns, 403, new { error = "forbidden" }); return; } await Api(r, ns); return; }
        var b = WebAssets.Read(r.Path); if (b == null) await Send(ns, 404, "text/plain", Array.Empty<byte>()); else await Send(ns, 200, Mime(r.Path), b, r.Path.StartsWith("/thumbs/") || r.Path.StartsWith("/fonts/"));
    }

    static T Body<T>(Req r) where T : new() => r.Body.Length == 0 ? new T() : JsonSerializer.Deserialize<T>(r.Body, Json.Opt) ?? new T();

    async Task Api(Req r, NetworkStream ns)
    {
        JsonNode? j = null; if (r.Body.Length > 0) j = JsonNode.Parse(r.Body); string S(string k) => j?[k]?.ToString() ?? "";
        switch (r.Path)
        {
            case "/api/info":
                await SendJson(ns, 200, new { version = Version, host = HostName, picker = PickFile != null, ffmpeg = Ffmpeg.Version(), settings = _settings, cats = Catalog.Cats.Select(c => new { c.id, c.name, c.blurb }), tests = Catalog.All, runs = Catalog.Runs.Select(x => new { x.id, x.name, x.blurb, x.sec, tests = x.tests.Select(t => Catalog.Get(t)!.Num) }), ips = Ips(), videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) }); return;
            case "/api/settings": _settings = Body<Settings>(r); Save(); await SendJson(ns, 200, new { ok = true }); return;
            case "/api/start":
            {
                var t = Catalog.Get(int.Parse(S("test"))) ?? throw new InvalidOperationException("Unknown test.");
                lock (_lock)
                {
                    if (_run?.Running == true) throw new InvalidOperationException("An automatic run is using the sender. Stop it first.");
                    if (_send is { Running: true } && _send.Settings.Proto != "file") _send.Switch(t);
                    else { _send?.Dispose(); var s = new SendSession(_settings.Clone()); try { s.Start(t); } catch { s.Dispose(); throw; } _send = s; }
                }
                await SendJson(ns, 200, new { ok = true }); return;
            }
            case "/api/stop": lock (_lock) { if (_send != null) { _last = _send.Status(); _last.Running = false; _send.Dispose(); _send = null; } _run?.Stop(); } await SendJson(ns, 200, new { ok = true }); return;
            case "/api/status":
            {
                SendStatus? st; var ses = _send ?? _run?.Session; lock (_lock) st = ses?.Status(); if (st?.Running == false && _send != null) _last = st; var run = _run;
                await SendJson(ns, 200, new { send = st ?? _last, encoders = _encoders, check = _check == null ? null : new { stage = _check.Stage, progress = _check.Progress, srt = _check.LiveSrt }, result = _result, run = run == null ? null : new { running = run.Running, index = run.Index, stage = run.Stage, error = run.Error, tests = run.Req.Tests, name = run.Req.Name, check = run.Req.Check, sec = run.Req.Seconds, results = run.Results.Select(x => x == null ? null : new { x.Test, x.TestName, x.Level, x.Verdict, x.SyncMs, x.DelayMs, x.Lost }) } }); return;
            }
            case "/api/preview": { var ses = _send ?? _run?.Session; var p = ses?.PreviewPath; if (p is { Length: > 0 } && File.Exists(p)) try { await Send(ns, 200, "image/jpeg", await File.ReadAllBytesAsync(p)); return; } catch (IOException) { } await Send(ns, 404, "text/plain", Array.Empty<byte>()); return; }
            case "/api/check":
            {
                var q = Body<CheckRequest>(r); q.LineUp = _settings.LineUp; if (_check != null) throw new InvalidOperationException("A check is already running."); if (q.Url.Trim() == "") throw new InvalidOperationException("Enter the address of the stream, or choose a file.");
                _checkCts = new(); var c = _check = new Checker(); _result = null; var tk = _checkCts.Token;
                _ = Task.Run(async () => { var x = await c.RunAsync(q, tk); _result = x; if (x.Error != "Stopped.") lock (_history) _history.Insert(0, x); _check = null; }); await SendJson(ns, 200, new { ok = true }); return;
            }
            case "/api/looptest":
            {
                var t = Catalog.Get(int.Parse(S("test"))) ?? throw new InvalidOperationException("Unknown test."); if (_check != null) throw new InvalidOperationException("A check is already running."); if (_send is { Running: true } || _run?.Running == true) throw new InvalidOperationException("Stop sending first.");
                _checkCts = new(); var tk = _checkCts.Token; var cfg = _settings.Clone(); cfg.Port = FreePort(); _check = new Checker(); _result = null;
                _ = Task.Run(async () => { CheckResult x; try { x = await AutoRun.Loop(cfg, t, 8, tk); } catch (Exception e) { x = new() { Error = e is OperationCanceledException ? "Stopped." : e.Message, Level = "error", Verdict = e.Message }; } x.Source = "This computer, through SRT"; _result = x; lock (_history) _history.Insert(0, x); _check = null; }); await SendJson(ns, 200, new { ok = true }); return;
            }
            case "/api/check/stop": _checkCts?.Cancel(); await SendJson(ns, 200, new { ok = true }); return;
            case "/api/history": { List<CheckResult> h; lock (_history) h = _history.Take(40).ToList(); await SendJson(ns, 200, h); return; }
            case "/api/run":
                if (_run?.Running == true) throw new InvalidOperationException("A run is already going."); if (_send is { Running: true }) throw new InvalidOperationException("Stop sending first."); { var rq = Body<RunRequest>(r); var cfg = _settings.Clone(); if (rq.Check == "loop") cfg.Port = FreePort(); _run = new AutoRun(rq, cfg); } await SendJson(ns, 200, new { ok = true }); return;
            case "/api/run/stop": _run?.Stop(); await SendJson(ns, 200, new { ok = true }); return;
            case "/api/report":
            {
                var list = S("what") == "run" ? _run?.Results.Where(x => x != null).Select(x => x!).ToList() : _result == null ? null : new List<CheckResult> { _result }; if (list == null || list.Count == 0) throw new InvalidOperationException("There is nothing to save yet.");
                Directory.CreateDirectory(ReportsDir); var name = $"{(S("what") == "run" ? "run" : "check")}-{DateTime.Now:yyyy-MM-dd-HHmmss}"; var f = Path.Combine(ReportsDir, name + ".html"); await File.WriteAllTextAsync(f, Report.Html(list, S("what") == "run" ? _run!.Req.Name : "", _settings.Station)); await File.WriteAllTextAsync(Path.Combine(ReportsDir, name + ".json"), JsonSerializer.Serialize(list, Json.Opt)); (Reveal ?? Open)(f); await SendJson(ns, 200, new { path = f }); return;
            }
            case "/api/pick": await SendJson(ns, 200, new { path = PickFile == null ? null : await PickFile(S("kind"), S("name")) }); return;
        }
        await SendJson(ns, 404, new { error = "unknown call" });
    }

    static int FreePort() { using var u = new UdpClient(0); return ((IPEndPoint)u.Client.LocalEndPoint!).Port; }
    static string[] Ips()
    {
        try { return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).OrderByDescending(n => n.GetIPProperties().GatewayAddresses.Count).SelectMany(n => n.GetIPProperties().UnicastAddresses).Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).Select(a => a.Address.ToString()).Where(a => !a.StartsWith("169.254")).Distinct().Take(4).ToArray(); } catch { return Array.Empty<string>(); }
    }
    static void Open(string f) { try { if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo(f) { UseShellExecute = true }); else Process.Start(OperatingSystem.IsMacOS() ? "open" : "xdg-open", new[] { f }); } catch { } }
    static string Mime(string p) => Path.GetExtension(p).ToLowerInvariant() switch { ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8", ".css" => "text/css; charset=utf-8", ".svg" => "image/svg+xml", ".png" => "image/png", ".jpg" => "image/jpeg", ".ttf" => "font/ttf", _ => "application/octet-stream" };
    static Task SendJson(NetworkStream ns, int code, object o) => Send(ns, code, "application/json; charset=utf-8", JsonSerializer.SerializeToUtf8Bytes(o, Json.Opt));
    static async Task Send(NetworkStream ns, int code, string type, byte[] body, bool cache = false)
    {
        await ns.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {code} {(code == 200 ? "OK" : "Error")}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nCache-Control: {(cache ? "max-age=86400" : "no-store")}\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n")); await ns.WriteAsync(body);
    }
}

/// <summary>A printable page with one or more check results.</summary>
public static class Report
{
    static string E(string s) => WebUtility.HtmlEncode(s);
    public static string Html(List<CheckResult> l, string run, string station)
    {
        var sb = new StringBuilder("<!doctype html><html lang=en><meta charset=utf-8><title>SI Signal Generator report</title><style>body{font:14px/1.5 Segoe UI,system-ui,sans-serif;color:#1c1a33;max-width:980px;margin:32px auto;padding:0 20px}h1{font-size:24px;margin:0}h2{font-size:17px;margin:28px 0 4px}table{border-collapse:collapse;width:100%}td,th{text-align:left;padding:5px 10px 5px 0;border-bottom:1px solid #ddd;vertical-align:top}th{font-size:12px;color:#666}.ok{color:#16803c}.warn{color:#a86400}.error{color:#c2203a}.info{color:#777}small{color:#666}section{break-inside:avoid-page}</style>");
        sb.Append($"<h1>{E(run == "" ? "Signal check" : run)}</h1><p><small>SI Signal Generator {UiServer.Version} · {l[0].When:d MMMM yyyy, HH:mm}{(station == "" ? "" : " · " + E(station))}</small></p>");
        if (l.Count > 1) { sb.Append($"<p><b>{l.Count(x => x.Level != "error")} of {l.Count} tests passed.</b></p><table><tr><th>Test<th>Result<th>Lip sync<th>Lost frames<th>Delay</tr>"); foreach (var r in l) sb.Append($"<tr><td>{r.Test} {E(r.TestName)}<td class={r.Level}>{E(r.Verdict)}<td>{(r.SyncMs is { } s ? $"{s:0} ms" : "")}<td>{r.Lost}<td>{(r.DelayMs is { } d ? $"{d:0} ms" : "")}</tr>"); sb.Append("</table>"); }
        foreach (var r in l) { sb.Append($"<section><h2>{(r.Test > 0 ? $"{r.Test} {E(r.TestName)}" : E(r.Source))}</h2><p class={r.Level}><b>{E(r.Verdict)}</b></p><table>"); foreach (var i in r.Items) sb.Append($"<tr><td style='width:90px'><small>{E(i.Group)}</small><td style='width:190px'>{E(i.Name)}<td class={i.Level} style='width:230px'>{E(i.Value)}<td><small>{E(i.Note)}</small></tr>"); sb.Append("</table></section>"); }
        return sb.Append("</html>").ToString();
    }
}
