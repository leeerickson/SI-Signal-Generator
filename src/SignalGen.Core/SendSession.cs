using System.Diagnostics;
using System.Globalization;

namespace SignalGen;

public sealed class SendStatus
{
    public bool Running { get; set; }
    public int Test { get; set; }
    public string TestName { get; set; } = "";
    public double Seconds { get; set; }
    public double TestSeconds { get; set; }
    public double Speed { get; set; }
    public double EncodedFps { get; set; }
    public double Mbps { get; set; }
    public double TargetMbps { get; set; }
    public long Packets { get; set; }
    public long Nulls { get; set; }
    public long Faults { get; set; }
    public string? Error { get; set; }
    public string? Note { get; set; }
    public string Format { get; set; } = "";
    public string Encoder { get; set; } = "";
    public string Net { get; set; } = "";
    public List<OutStatus> Outputs { get; set; } = new();
    public double FileProgress { get; set; } = -1;
}
public sealed class OutStatus { public string Target { get; set; } = ""; public string State { get; set; } = ""; public string? Error { get; set; } public SrtStats? Srt { get; set; } }

/// <summary>One running signal: encoder → stream pipe → one or more senders. Tests can be changed while the link stays up.</summary>
public sealed class SendSession : IDisposable
{
    readonly Settings _s; readonly TsPipe _pipe; List<IOutput> _outs = new(); readonly string _root; readonly Stopwatch _sw = Stopwatch.StartNew(); Stopwatch _tsw = Stopwatch.StartNew();
    Process? _enc; TestDef? _t; volatile bool _stop; int _gen; double _speed, _fps; string? _err; string _format = "", _encName = ""; long _bytes, _rateBytes; double _rateT, _mbps; double _tsBase = 1; double _lastReconnect; readonly object _lock = new(); int _crashes; double _fileProg = -1; NetSim? _net;
    public string PreviewPath { get; private set; } = "";
    public TestDef? Test => _t; public bool Running => !_stop; public Settings Settings => _s; public TsPipe Pipe => _pipe;
    public static string Scratch => Path.Combine(Path.GetTempPath(), "si-signal-generator");

    public SendSession(Settings s)
    {
        _s = s; _root = Path.Combine(Scratch, "send-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(_root);
        _pipe = new TsPipe((b, n) => { _bytes += n; foreach (var o in _outs) o.Write(b, n); });
        FineTimer.Need();
    }

    static void Validate(Settings s)
    {
        if (s.Proto == "file") { if (s.File.Trim() == "") throw new InvalidOperationException("Choose where to save the file."); return; }
        if (s.Proto == "rtmp") { if (!s.Url.StartsWith("rtmp", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Enter the rtmp:// address."); return; }
        if (s.Port is < 1 or > 65535) throw new InvalidOperationException("The port must be between 1 and 65535.");
        if (s.Host.Trim() == "" && !(s.Proto == "srt" && s.Mode == "listener")) throw new InvalidOperationException("Enter the address to send to.");
        if (s.Passphrase != "" && s.Passphrase.Length is < 10 or > 79) throw new InvalidOperationException("The passphrase must be 10 to 79 characters.");
        if (s.PktSize < 188 || s.PktSize > 1456) throw new InvalidOperationException("The packet size must be between 188 and 1456 bytes.");
    }

    public void Start(TestDef t)
    {
        Validate(_s);
        if (_s.Proto == "file") { StartFile(t); return; }
        var e = Encode.Effective(_s, t); BuildOutputs(e);
        new Thread(() => { while (!_stop) { _pipe.Tick(); Housekeeping(); Thread.Sleep(2); } }) { IsBackground = true, Name = "pacer", Priority = ThreadPriority.AboveNormal }.Start();
        Switch(t);
    }

    void BuildOutputs(Settings e)
    {
        var l = new List<IOutput>();
        try { for (int i = 0; i < e.Copies; i++) l.Add(e.Proto is "udp" or "rtp" ? new UdpOutput(e, i) : new FfmpegOutput(e, i)); }
        catch { foreach (var o in l) o.Dispose(); throw; }
        _outs = l;
    }

    /// <summary>Changes the test. The senders stay connected unless the test needs another packet size or number of streams.</summary>
    public void Switch(TestDef t)
    {
        lock (_lock)
        {
            var old = _t == null ? null : Encode.Effective(_s, _t); var e = Encode.Effective(_s, t);
            if (old != null && (old.Copies != e.Copies || old.PktSize != e.PktSize)) { var o = _outs; _outs = new(); foreach (var x in o) x.Dispose(); Thread.Sleep(700); BuildOutputs(e); }
            _t = t; _gen++; _crashes = 0; _err = null; _tsw = Stopwatch.StartNew(); _lastReconnect = _sw.Elapsed.TotalSeconds;
            _net = t.Net ?? _s.Net; foreach (var o in _outs) o.SetNet(_net);
            _pipe.Configure(t.Fault, t.Load);
            Launch(t, _gen);
        }
    }

    void Launch(TestDef t, int gen)
    {
        Ffmpeg.Kill(_enc);
        var dir = Path.Combine(_root, "g" + gen + "-" + _crashes); Directory.CreateDirectory(dir);
        // timestamps carry on from the previous test, so a receiver sees one continuous stream
        double offs = t.Over?.TsOffset ?? _tsBase + _sw.Elapsed.TotalSeconds;
        var (args, g) = Encode.Args(_s, t, dir, offs, true, null, 0, true);
        _format = Describe(g); _encName = g.NoVideo ? "" : Encode.EncoderName(g.S, t); PreviewPath = Path.Combine(dir, "preview.jpg"); _speed = 0; _fps = 0;
        var p = Ffmpeg.Start(args, dir); _enc = p; p.StandardInput.Close();
        var tail = new Queue<string>();
        Task.Run(() =>
        {
            string? l;
            while ((l = p.StandardError.ReadLine()) != null)
            {
                if (gen != _gen) continue;
                if (l.StartsWith("speed=")) double.TryParse(l[6..].Trim().TrimEnd('x'), NumberStyles.Float, CultureInfo.InvariantCulture, out _speed);
                else if (l.StartsWith("fps=")) double.TryParse(l[4..], NumberStyles.Float, CultureInfo.InvariantCulture, out _fps);
                else if (!System.Text.RegularExpressions.Regex.IsMatch(l, @"^[a-z_0-9]+=")) lock (tail) { tail.Enqueue(l); while (tail.Count > 8) tail.Dequeue(); }
            }
        });
        new Thread(() =>
        {
            var buf = new byte[188 * 64]; int have = 0; var s = p.StandardOutput.BaseStream;
            try
            {
                while (true)
                {
                    int n = s.Read(buf, have, buf.Length - have); if (n <= 0) break; have += n; int k = 0;
                    if (gen != _gen) return;
                    for (; k + 188 <= have; k += 188) _pipe.Feed(buf.AsSpan(k, 188));
                    Buffer.BlockCopy(buf, k, buf, 0, have - k); have -= k;
                }
            }
            catch { }
            if (_stop || gen != _gen) return;
            p.WaitForExit(500); string msg; lock (tail) msg = string.Join(" / ", tail.TakeLast(3));
            _err = "The encoder stopped: " + (msg == "" ? "no message" : msg);
            if (++_crashes <= 3 && _tsw.Elapsed.TotalSeconds > 5) lock (_lock) { if (gen == _gen && !_stop) try { Launch(t, gen); } catch (Exception e) { _err = e.Message; } }
        }) { IsBackground = true, Name = "encoder-out" }.Start();
    }

    void StartFile(TestDef t)
    {
        _t = t; var dir = Path.Combine(_root, "file"); Directory.CreateDirectory(dir);
        double sec = _s.Seconds > 0 ? _s.Seconds : 30; var path = Path.GetFullPath(_s.File);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        bool ts = path.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) && (t.Fault != null);
        var (args, g) = Encode.Args(_s, t, dir, t.Over?.TsOffset ?? 1, ts, ts ? null : path, sec, false); // stream faults run on wall-clock time
        _format = Describe(g); _encName = Encode.EncoderName(g.S, t);
        FileOutput? fo = ts ? new FileOutput(path) : null; if (fo != null) { _outs = new() { fo }; _pipe.Configure(t.Fault, t.Load); }
        var p = Ffmpeg.Start(args, dir); _enc = p; p.StandardInput.Close(); _fileProg = 0; var tail = new Queue<string>();
        var rd = Task.Run(() => { var b = new byte[188 * 64]; int have = 0; int n; while ((n = p.StandardOutput.BaseStream.Read(b, have, b.Length - have)) > 0) { have += n; int k = 0; for (; k + 188 <= have; k += 188) _pipe.Feed(b.AsSpan(k, 188)); Buffer.BlockCopy(b, k, b, 0, have - k); have -= k; _pipe.Tick(); } });
        Task.Run(() =>
        {
            string? l;
            while ((l = p.StandardError.ReadLine()) != null)
                if (l.StartsWith("out_time_us=") && long.TryParse(l[12..], out var us)) _fileProg = Math.Min(1, us / 1e6 / sec);
                else if (l.StartsWith("speed=")) double.TryParse(l[6..].Trim().TrimEnd('x'), NumberStyles.Float, CultureInfo.InvariantCulture, out _speed);
                else if (!System.Text.RegularExpressions.Regex.IsMatch(l, @"^[a-z_0-9]+=")) { tail.Enqueue(l); while (tail.Count > 4) tail.Dequeue(); }
            p.WaitForExit(); rd.Wait(); _pipe.Tick(); fo?.Dispose();
            if (p.ExitCode != 0 && !_stop) _err = "The file could not be written: " + string.Join(" / ", tail); else if (!_stop) _fileProg = 1;
            _stop = true; Clean();
        });
    }

    static string Describe(Graph g)
    {
        var s = g.S; var v = g.NoVideo ? "no picture" : $"{s.Codec switch { "hevc" => "HEVC", "mpeg2" => "MPEG-2", _ => "H.264" }} {s.W}×{s.H}{(g.Interlaced ? "i" : "p")} {g.Fps:0.##} · {s.Depth}-bit 4:{s.Chroma[1]}:{s.Chroma[2]} · {s.Kbps / 1000.0:0.##} Mb/s";
        return v + (g.AudioTracks == 0 ? " · no audio" : $" · {(g.AudioTracks > 1 ? g.AudioTracks + "× " : "")}{s.AudioCodec.ToUpperInvariant()} {g.AudioLayouts[0]}");
    }

    void Housekeeping()
    {
        double t = _sw.Elapsed.TotalSeconds;
        if (t - _rateT >= 1) { _mbps = (_bytes - _rateBytes) * 8 / (t - _rateT) / 1e6; _rateBytes = _bytes; _rateT = t; }
        if (_t?.ReconnectEvery > 0 && t - _lastReconnect > _t.ReconnectEvery) { _lastReconnect = t; foreach (var o in _outs) o.Reconnect(); }
    }

    public SendStatus Status()
    {
        var st = new SendStatus
        {
            Running = !_stop, Test = _t?.Num ?? 0, TestName = _t?.Name ?? "", Seconds = _sw.Elapsed.TotalSeconds, TestSeconds = _tsw.Elapsed.TotalSeconds, Speed = _speed, EncodedFps = _fps, Mbps = _mbps, TargetMbps = _pipe.TargetMbps,
            Packets = _pipe.Packets, Nulls = _pipe.Nulls, Faults = _pipe.Faults, Error = _err, Format = _format, Encoder = _encName, Net = _net?.Describe() ?? "", FileProgress = _fileProg,
            Outputs = _outs.Select(o => new OutStatus { Target = o.Target, State = o.State, Error = o.Error, Srt = o.Relay?.Snapshot() }).ToList(),
        };
        if (_s.Proto != "file" && _speed is > 0 and < .96 && _tsw.Elapsed.TotalSeconds > 6) st.Note = "This computer can't encode this test in real time. Pick a graphics-card encoder, a smaller picture or a lower frame rate.";
        else if (_net != null && !_outs.Any(o => o.Relay != null)) st.Note = "Network tests need SRT in caller or listener mode, with the statistics relay on.";
        return st;
    }

    void Clean() { Task.Run(async () => { await Task.Delay(1200); try { Directory.Delete(_root, true); } catch { } }); }
    public void Dispose() { if (_stop && _outs.Count == 0) return; _stop = true; _gen++; Ffmpeg.Kill(_enc); foreach (var o in _outs) o.Dispose(); Clean(); }
}
