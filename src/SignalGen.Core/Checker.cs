using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SignalGen;

public sealed class CheckRequest
{
    public string Url { get; set; } = "";              // address or file
    public double Seconds { get; set; } = 12;
    public string Passphrase { get; set; } = "";
    public int Latency { get; set; } = 200;
    public string StreamId { get; set; } = "";
    public double LineUp { get; set; } = -20;
    public double SyncTolMs { get; set; } = 25;
}

public sealed class CheckItem
{
    public string Group { get; set; } = ""; public string Name { get; set; } = ""; public string Value { get; set; } = "";
    public string Level { get; set; } = "info";        // ok | warn | error | info
    public string Note { get; set; } = "";
}

public sealed class CheckResult
{
    public DateTime When { get; set; } = DateTime.Now;
    public string Source { get; set; } = "";
    public int Test { get; set; }
    public string TestName { get; set; } = "";
    public string Level { get; set; } = "info";
    public string Verdict { get; set; } = "";
    public string Video { get; set; } = ""; public string Audio { get; set; } = "";
    public double? SyncMs { get; set; } public double? SyncErrorMs { get; set; } public double? DelayMs { get; set; }
    public int? Lost { get; set; } public int? Repeated { get; set; }
    public List<CheckItem> Items { get; set; } = new();
    public List<double[]> SyncPoints { get; set; } = new(); // [seconds, ms]
    public SrtStats? Srt { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// The far end. Records a few seconds of a stream (or reads a file), finds the measurement strip and the beeps, and
/// reports lip sync, lost frames, delay, picture levels, audio channels and transport stream health.
/// </summary>
public sealed class Checker
{
    public string Stage { get; private set; } = ""; public double Progress { get; private set; }
    public SrtStats? LiveSrt => _relay?.Snapshot();
    SrtRelay? _relay;
    const int GW = 960, GH = 540;

    sealed record Frame(int I, double Pts, bool Valid, int N, uint Ms, int Test, bool Flash, bool Beeps, double Mean, double Diff, double Arrived);

    public async Task<CheckResult> RunAsync(CheckRequest q, CancellationToken ct)
    {
        var r = new CheckResult { Source = q.Url }; var dir = Path.Combine(SendSession.Scratch, "check-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(dir);
        try { await Task.Run(() => Run(q, r, dir, ct), ct); }
        catch (OperationCanceledException) { r.Error = "Stopped."; }
        catch (Exception e) { r.Error = e.Message; }
        finally { _relay?.Dispose(); _relay = null; try { Directory.Delete(dir, true); } catch { } }
        if (r.Error != null) { r.Level = "error"; r.Verdict = r.Error; }
        return r;
    }

    static double D(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;

    void Run(CheckRequest q, CheckResult r, string dir, CancellationToken ct)
    {
        string url = q.Url.Trim().Trim('"'); if (url == "") throw new InvalidOperationException("Enter the address of the stream, or choose a file.");
        bool live = url.Contains("://"); string file = url; TsMeter? ts = null; List<(uint ms, double at)>? live1 = null;
        if (live) { file = Path.Combine(dir, "cap.ts"); (ts, live1, file) = Capture(q, url, dir, ct); }
        else if (!File.Exists(file)) throw new InvalidOperationException("That file was not found.");
        else if (Regex.IsMatch(file, @"\.(ts|m2t|mts)$", RegexOptions.IgnoreCase)) { ts = new TsMeter(); using var f = File.OpenRead(file); var b = new byte[188 * 500]; int n; long lim = 400L << 20; while ((n = f.Read(b, 0, b.Length)) > 0 && (lim -= n) > 0) { ct.ThrowIfCancellationRequested(); ts.Feed(b, n); } }
        Analyse(q, r, file, dir, ts, live1, ct);
    }

    // ---------- receiving ----------

    (TsMeter?, List<(uint, double)>, string) Capture(CheckRequest q, string url, string dir, CancellationToken ct)
    {
        Stage = "Connecting"; Progress = 0; FineTimer.Need();
        var stamps = new List<(uint, double)>(); bool raw = Regex.IsMatch(url, @"^(srt|udp|rist)://", RegexOptions.IgnoreCase); string input = url;
        if (url.StartsWith("srt://", StringComparison.OrdinalIgnoreCase))
        {
            var u = new Uri(url); var kv = u.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=', 2)).GroupBy(x => x[0].ToLowerInvariant()).ToDictionary(x => x.Key, x => x.First().Length > 1 ? Uri.UnescapeDataString(x.First()[1]) : "");
            string mode = kv.GetValueOrDefault("mode", u.Host is "" or "0.0.0.0" or "@" ? "listener" : "caller"); int port = u.Port;
            if (port <= 0) throw new InvalidOperationException("Add the port, for example srt://203.0.113.5:9000.");
            // latency in a pasted address is in milliseconds, or in microseconds the way FFmpeg writes it
            int lat = kv.TryGetValue("latency", out var lt) && int.TryParse(lt, out var l) ? (l >= 10000 ? l / 1000 : l) : q.Latency;
            var s = new Settings { Latency = lat, Passphrase = kv.GetValueOrDefault("passphrase", q.Passphrase), StreamId = kv.GetValueOrDefault("streamid", q.StreamId), KeyLen = int.TryParse(kv.GetValueOrDefault("pbkeylen", "16"), out var kl) ? (kl > 32 ? kl / 8 : kl) : 16, PktSize = 1316 };
            if (mode == "rendezvous") input = FfmpegOutput.SrtUrl(s, u.Host, port, mode);
            else { _relay = mode == "listener" ? SrtRelay.Listener(port) : SrtRelay.Caller(u.Host, port); input = FfmpegOutput.SrtUrl(s, "127.0.0.1", _relay.LocalPort, mode); }
            input = input.Replace("&connect_timeout=5000", "&connect_timeout=10000");
        }
        else if (url.StartsWith("udp://", StringComparison.OrdinalIgnoreCase)) input += (url.Contains('?') ? "&" : "?") + "fifo_size=1000000&overrun_nonfatal=1&timeout=15000000";
        string file = Path.Combine(dir, raw ? "cap.ts" : "cap.mkv");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (!raw)
        {
            Stage = "Receiving";
            var args = new List<string> { "-v", "warning" }; if (url.StartsWith("rtp://")) args.AddRange(new[] { "-protocol_whitelist", "rtp,udp,file" });
            args.AddRange(new[] { "-i", url, "-map", "0:v:0?", "-map", "0:a?", "-c", "copy", "-t", q.Seconds.ToString("0.#", CultureInfo.InvariantCulture), "-y", file });
            limit.CancelAfter(TimeSpan.FromSeconds(q.Seconds * 2 + 30));
            try { Ffmpeg.RunIn(null, args.ToArray(), limit.Token); } catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new InvalidOperationException("Nothing arrived from that address in time."); }
            return (null, stamps, file);
        }
        // raw bytes: receiver → this program (file + TS meter) → decoder, so timing is measured on live frames
        using var rx = Ffmpeg.Start(new[] { "-v", "warning", "-fflags", "+nobuffer", "-raw_packet_size", "1316", "-f", "data", "-i", input, "-map", "0", "-c", "copy", "-flush_packets", "1", "-f", "data", "pipe:1" }); rx.StandardInput.Close();
        var tail = new Queue<string>(); var te = Task.Run(() => { string? l; while ((l = rx.StandardError.ReadLine()) != null) { tail.Enqueue(l); while (tail.Count > 6) tail.Dequeue(); } });
        Process? dec = null; Task? tv = null;
        try
        {
            dec = Ffmpeg.Start(new[] { "-v", "error", "-fflags", "+nobuffer", "-flags", "low_delay", "-threads", "1", "-probesize", "500000", "-analyzeduration", "500000", "-f", "mpegts", "-i", "pipe:0", "-map", "0:v:0", "-fps_mode", "passthrough", "-vf", $"scale={GW}:{GH}:flags=area,crop={GW}:36:0:0,format=gray", "-flush_packets", "1", "-f", "rawvideo", "pipe:1" });
            var d = dec; _ = Task.Run(() => { try { d.StandardError.ReadToEnd(); } catch { } });
            tv = Task.Run(() => { var b = new byte[GW * 36]; var s = d.StandardOutput.BaseStream; try { while (Fill(s, b)) { double at = Unix(); var c = ReadStrip(b, GW, 36, GH, null); if (c.valid) lock (stamps) stamps.Add((c.ms, at)); } } catch { } });
            var ts = new TsMeter(); using var o = File.Create(file); var buf = new byte[65536]; var src = rx.StandardOutput.BaseStream; var sw = Stopwatch.StartNew(); double first = -1; long total = 0;
            var feed = new System.Collections.Concurrent.BlockingCollection<byte[]>(20000); var tf = Task.Run(() => { try { foreach (var x in feed.GetConsumingEnumerable()) { d.StandardInput.BaseStream.Write(x); d.StandardInput.BaseStream.Flush(); } d.StandardInput.Close(); } catch { } });
            using var reg = ct.Register(() => Ffmpeg.Kill(rx)); using var tm = new Timer(_ => { if (first < 0 && sw.Elapsed.TotalSeconds > 25) Ffmpeg.Kill(rx); else if (first >= 0 && sw.Elapsed.TotalSeconds - first > q.Seconds + 8) Ffmpeg.Kill(rx); }, null, 1000, 500);
            while (true)
            {
                int n = src.Read(buf, 0, buf.Length); if (n <= 0) break; double t = sw.Elapsed.TotalSeconds; if (first < 0) { first = t; Stage = "Receiving"; }
                o.Write(buf, 0, n); ts.Feed(buf, n); total += n; var c = new byte[n]; Buffer.BlockCopy(buf, 0, c, 0, n); feed.TryAdd(c); Progress = Math.Min(1, (t - first) / q.Seconds) * .6;
                if (t - first >= q.Seconds) break;
            }
            r_srt = _relay?.Snapshot(); feed.CompleteAdding(); Ffmpeg.Kill(rx); tf.Wait(3000); tv.Wait(4000); ct.ThrowIfCancellationRequested();
            if (total < 188 * 20)
            {
                if (r_srt?.Reject is { } rej) throw new InvalidOperationException("The SRT connection was refused: " + rej + ".");
                if (r_srt is { Packets: 0, Connected: false }) throw new InvalidOperationException("Nothing arrived. " + (url.Contains("listener") ? "No sender connected to this port." : "Check the address and port, and that the far end is sending."));
                throw new InvalidOperationException("Connected, but no picture data arrived." + (r_srt != null ? " If the sender is running, its packets may be too large for the path: try a packet size of 1128." : ""));
            }
            return (ts, stamps, file);
        }
        finally { Ffmpeg.Kill(rx); Ffmpeg.Kill(dec); }
    }
    SrtStats? r_srt;
    static double Unix() => (DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds;
    static bool Fill(Stream s, byte[] b) { int h = 0; while (h < b.Length) { int n = s.Read(b, h, b.Length - h); if (n <= 0) return false; h += n; } return true; }

    // ---------- the strip ----------

    /// <summary>Reads the cells. Each bit is stored with its inverse, so damaged or missing strips are recognised.</summary>
    static (bool valid, int n, uint ms, int test, bool flash, bool beeps) ReadStrip(byte[] g, int w, int rows, int fullH, (int w, int h)? srcSize)
    {
        // cells are found in proportion to the picture, so a scaled picture still reads
        var (sw, sh) = srcSize ?? (0, 0); int[][] tries = sw > 0 ? new[] { new[] { sw, sh } } : Sizes;
        foreach (var t in tries)
        {
            var (x, y, c, rh) = Graph.StripBox(t[0], t[1]); double kx = (double)w / t[0], ky = (double)fullH / t[1];
            int y1 = (int)((y + rh * .5) * ky), y2 = (int)((y + rh * 1.5) * ky); if (y2 >= rows) continue;
            Span<bool> b = stackalloc bool[Graph.Cells]; bool ok = true;
            for (int i = 0; i < Graph.Cells && ok; i++)
            {
                int cx = (int)((x + (i + .5) * c) * kx); int a = g[y1 * w + cx], z = g[y2 * w + cx];
                if (Math.Abs(a - z) < 40) ok = false; b[i] = a > z;
            }
            if (!ok || !b[0] || b[1] || !b[2] || !b[3] || !b[68] || b[69] || b[70] || !b[71]) continue;
            int n = 0, test = 0; uint ms = 0; for (int i = 0; i < 20; i++) if (b[4 + i]) n |= 1 << i; for (int i = 0; i < 32; i++) if (b[24 + i]) ms |= 1u << i; for (int i = 0; i < 10; i++) if (b[56 + i]) test |= 1 << i;
            return (true, n, ms, test, b[66], b[67]);
        }
        return default;
    }
    static readonly int[][] Sizes = { new[] { 1920, 1080 }, new[] { 1280, 720 }, new[] { 3840, 2160 }, new[] { 640, 360 }, new[] { 960, 540 }, new[] { 720, 480 }, new[] { 720, 576 }, new[] { 1080, 1920 } };

    // ---------- analysis ----------

    void Analyse(CheckRequest q, CheckResult r, string file, string dir, TsMeter? ts, List<(uint ms, double at)>? stamps, CancellationToken ct)
    {
        Stage = "Measuring picture"; Progress = Math.Max(Progress, .6);
        var (_, info) = Ffmpeg.RunIn(null, new[] { "-i", file }, ct, false);
        var vline = Regex.Match(info, @"Stream #\S+.*?: Video: (.*)"); var alines = Regex.Matches(info, @"Stream #\S+.*?: Audio: (.*)");
        if (!vline.Success && alines.Count == 0) throw new InvalidOperationException("No picture or sound was found in what arrived.");
        r.Video = vline.Success ? Clean(vline.Groups[1].Value) : "none"; r.Audio = alines.Count == 0 ? "none" : string.Join(" | ", alines.Select(m => Clean(m.Groups[1].Value)));
        var dim = Regex.Match(r.Video, @"\b(\d{3,4})x(\d{3,4})\b"); var size = dim.Success ? (w: int.Parse(dim.Groups[1].Value), h: int.Parse(dim.Groups[2].Value)) : (w: 0, h: 0);
        double fps = D(Regex.Match(r.Video, @"([\d.]+) fps").Groups[1].Value); string lim = ((q.Seconds > 0 ? q.Seconds : 30) + 5).ToString("0.#", CultureInfo.InvariantCulture);
        var fr = vline.Success ? Frames(file, size, lim, ct) : new List<Frame>();
        var good = fr.Where(f => f.Valid).ToList(); TestDef? t = null;
        if (good.Count > 0) { r.Test = good.GroupBy(f => f.Test).OrderByDescending(g => g.Count()).First().Key; good = good.Where(f => f.Test == r.Test).ToList(); t = Catalog.Get(r.Test); r.TestName = t?.Name ?? $"test {r.Test}"; }
        void Add(string g, string n, string v, string l = "info", string note = "") => r.Items.Add(new() { Group = g, Name = n, Value = v, Level = l, Note = note });
        string soft = t?.Hard == true ? "info" : "error"; string softNote = t?.Hard == true ? "This test is meant to break the picture." : "";

        // frames
        if (vline.Success)
        {
            Add("Picture", "Format", r.Video);
            if (good.Count == 0) Add("Picture", "Measurement strip", "not found", "warn", fr.Count == 0 ? "No frame could be decoded." : "Lost frames, delay and lip sync need the strip. Turn it on at the sender, and check that nothing crops the top of the picture.");
            else
            {
                // a capture or recording is cut off in the middle of a picture group: the last pictures can be half there or out of order
                if (good.Count > 40) good.RemoveRange(good.Count - 10, 10);
                var seg = Continuity(good); r.Lost = seg.lost; r.Repeated = seg.repeated;
                Add("Picture", "Lost frames", $"{seg.lost} of {seg.total}", seg.lost == 0 ? "ok" : soft, seg.lost == 0 ? "" : softNote);
                Add("Picture", "Repeated frames", seg.repeated.ToString(), seg.repeated == 0 ? "ok" : "warn", seg.repeated > seg.total / 10 ? "A regular pattern of repeats means a frame-rate conversion in the path." : "");
                if (seg.disorder > 0) Add("Picture", "Frames out of order", seg.disorder.ToString(), soft, "The decoder or a converter shows frames in the wrong order.");
                int bad = fr.Count - fr.Count(f => f.Valid); if (bad > 0) Add("Picture", "Unreadable frames", $"{bad} of {fr.Count}", bad > fr.Count / 20 + 2 ? soft == "info" ? "info" : "warn" : "info", "Damaged picture, or frames before the first keyframe.");
                if (t != null && Settings.Rate(t.Over?.Fps ?? "0") is > 0 and var want && !double.IsNaN(fps) && Math.Abs(want - fps) > .02 && t.Over!.Scan == null) Add("Picture", "Frame rate", $"{fps:0.##}", "error", $"This test is sent at {want:0.##}. Something converts the frame rate.");
            }
            int black = 0, run = 0; double freeze = 0; foreach (var f in fr) { if (f.Mean < 18) black++; if (f.Diff < .02 && f.I > 0) { run++; freeze = Math.Max(freeze, run / (fps > 0 ? fps : 25)); } else run = 0; }
            if (good.Count == 0) { Add("Picture", "Black picture", black == 0 ? "none" : $"{100.0 * black / Math.Max(1, fr.Count):0} % of the time", black > fr.Count / 4 ? "warn" : "ok"); Add("Picture", "Longest freeze", $"{freeze:0.0} s", freeze > 1 ? "warn" : "ok"); }
        }

        if (vline.Success && fr.Count > 0 && (_cc > 0 || t?.Captions != null))
        {
            string text = "";
            if (_cc > 0 && dir != "")
                try
                {
                    var link = Path.Combine(dir, "cc-in.ts"); if (Path.GetFullPath(file) != link && new FileInfo(file).Length < 200_000_000) File.Copy(file, link, true);
                    if (File.Exists(link)) { var (srt, _) = Ffmpeg.RunIn(dir, new[] { "-v", "error", "-f", "lavfi", "-i", "movie=cc-in.ts[out+subcc]", "-map", "0:s", "-f", "srt", "-" }, ct, false); text = Regex.Replace(string.Join(" / ", System.Text.Encoding.UTF8.GetString(srt).Split('\n').Select(l => Regex.Replace(l, @"<[^>]*>|\{[^}]*\}", "").Trim()).Where(l => l != "" && !Regex.IsMatch(l, @"^\d+$|-->")).Distinct().Take(3)), @"\s+", " "); }
                }
                catch (Exception e) when (e is not OperationCanceledException) { }
            Add("Picture", "Captions (CEA-608)", _cc == 0 ? "missing" : $"in {Math.Min(100, 100.0 * _cc / fr.Count):0} % of frames", _cc == 0 ? "error" : "ok", _cc == 0 ? "The test sends captions, but none arrived. Something re-encoded the picture without them." : text == "" ? "" : "Reads: " + text);
        }

        // delay: when each frame was made (in the strip) against when it was decoded here
        if (stamps is { Count: > 20 })
        {
            var ds = stamps.Skip(stamps.Count / 2).Select(s => { double d = (s.at - s.ms) % 4294967296.0; if (d < 0) d += 4294967296.0; if (d > 2147483648.0) d -= 4294967296.0; return d; }).OrderBy(x => x).ToList(); double md = ds[ds.Count / 2];
            if (md is > -50 and < 60000) { r.DelayMs = md; Add("Timing", "Delay, sender to here", $"{md:0} ms", "info", "From making the frame to decoding it here, with encoder and SRT latency included. On two computers this is only as good as the match between their clocks."); }
            else Add("Timing", "Delay, sender to here", "not measurable", "info", "The clocks of the two computers don't agree, or this is a recording.");
        }

        Stage = "Measuring sound"; Progress = .8; ct.ThrowIfCancellationRequested();
        var tracks = new List<(float[] pcm, int ch)>();
        for (int i = 0; i < alines.Count && i < 16; i++)
        {
            int ch = Channels(alines[i].Groups[1].Value);
            var (raw, _) = Ffmpeg.RunIn(null, new[] { "-v", "error", "-i", file, "-map", $"0:a:{i}", "-t", lim, "-af", "aresample=48000:async=1:first_pts=0", "-ac", ch.ToString(), "-f", "f32le", "pipe:1", "-map", "0:v?", "-map", "0:a?", "-c", "copy", "-f", "null", "-" }, ct, false);
            tracks.Add((MemoryMarshal.Cast<byte, float>(raw).ToArray(), ch));
        }
        // (every run above also maps all streams to a null output: FFmpeg counts time from the first stream it uses,
        //  so picture and sound would otherwise start from different zeros)
        // lip sync
        if (t?.SyncMs != null && good.Count > 0 && tracks.Count > 0) Sync(q, r, t, good, tracks[0].pcm, tracks[0].ch, Add);
        Sound(q, r, t, tracks, alines, Add);
        if (tracks.Count > 0 && !(t?.SyncMs != null)) Loudness(file, ct, Add);

        // picture levels against the original chart
        if (t?.Still != null && t.Video == null && good.Count > 3 && size.w > 0) { Stage = "Comparing levels"; Progress = .9; Levels(r, t, file, dir, good[good.Count / 2].Pts, size, ct, Add); }

        if (ts != null) Stream(ts, t, Add);
        r.Srt = r_srt;
        if (r_srt is { } s)
        {
            double pct = s.Packets > 0 ? 100.0 * s.ReportedLost / s.Packets : 0;
            Add("SRT", "Round trip", $"{s.RttMs:0.0} ms", "info"); Add("SRT", "Latency agreed", $"{s.LatencyMs} ms", s.RttMs > 1 && s.LatencyMs < 3 * s.RttMs ? "warn" : "ok", s.RttMs > 1 && s.LatencyMs < 3 * s.RttMs ? $"Use at least 4 round trips: {Math.Ceiling(s.RttMs * 4 / 10) * 10:0} ms." : "");
            Add("SRT", "Packets lost on the way", $"{s.ReportedLost} ({pct:0.00} %)", pct < 1 ? "ok" : t?.Net != null ? "info" : "warn", "SRT asks for these again."); Add("SRT", "Sent again", s.Retransmitted.ToString()); if (s.Misaligned > s.Packets / 100) Add("SRT", "Packets not aligned", $"{100.0 * s.Misaligned / Math.Max(1, s.Packets):0} %", "warn", "SRT packets should hold whole 188-byte transport packets. As sent, one lost packet also damages its neighbours."); if (s.PeerVersion != "") Add("SRT", "Far-end SRT version", s.PeerVersion);
        }
        bool err = r.Items.Any(i => i.Level == "error"), warn = r.Items.Any(i => i.Level == "warn");
        r.Items = r.Items.GroupBy(i => i.Group).SelectMany(g => g).ToList(); // one block per group
        r.Level = err ? "error" : warn ? "warn" : "ok";
        var firsts = r.Items.Where(i => i.Level == (err ? "error" : "warn")).Select(i => $"{i.Name.ToLowerInvariant()}: {i.Value}").Take(2);
        r.Verdict = err ? "Problem found: " + string.Join("; ", firsts) : warn ? "Passed, with a remark: " + string.Join("; ", firsts) : "All checks passed"; Stage = "Done"; Progress = 1;
    }

    static string Clean(string s) => Regex.Replace(Regex.Replace(s, @"\(\[[^\)]*\)\s*(\([^)]*\))?", ""), @", (start [\d.]+|\d+k? tbn|[\d.]+k? tbr|SAR \S+ DAR [^\],]+)|\[SAR [^\]]*\]", "").Replace(" ,", ",").Replace(" (default)", "").Trim();
    static int Channels(string a) => a.Contains("7.1") ? 8 : a.Contains("5.1") ? 6 : a.Contains("mono") ? 1 : Regex.Match(a, @"(\d+) channels") is { Success: true } m ? int.Parse(m.Groups[1].Value) : a.Contains("quad") || a.Contains("4.0") ? 4 : 2;

    int _cc; // pictures that carried caption data
    List<Frame> Frames(string file, (int w, int h) size, string lim, CancellationToken ct)
    {
        var l = new List<Frame>(); var pts = new System.Collections.Concurrent.BlockingCollection<double>();
        using var p = Ffmpeg.Start(new[] { "-v", "info", "-i", file, "-map", "0:v:0", "-t", lim, "-fps_mode", "passthrough", "-vf", $"scale={GW}:{GH}:flags=area,format=gray,showinfo=checksum=0", "-f", "rawvideo", "pipe:1", "-map", "0:v?", "-map", "0:a?", "-c", "copy", "-f", "null", "-" }); p.StandardInput.Close();
        using var reg = ct.Register(() => Ffmpeg.Kill(p)); var rx = new Regex(@"\] n:\s*\d+ pts:\s*\S+ pts_time:(\S+)");
        var te = Task.Run(() => { string? s; while ((s = p.StandardError.ReadLine()) != null) { var m = rx.Match(s); if (m.Success) pts.Add(D(m.Groups[1].Value)); else if (s.Contains("A53") || s.Contains("Closed Captions")) _cc++; } pts.CompleteAdding(); });
        var b = new byte[GW * GH]; byte[]? prev = null; int i = 0;
        while (Fill(p.StandardOutput.BaseStream, b))
        {
            if (!pts.TryTake(out var t, 5000)) break; var c = ReadStrip(b, GW, GH, GH, Sizes.Any(z => z[0] == size.w && z[1] == size.h) ? size : null); if (!c.valid) c = ReadStrip(b, GW, GH, GH, null);
            long sum = 0, df = 0; int k = 0; for (int j = GW * 40; j < b.Length; j += 37, k++) { sum += b[j]; if (prev != null) df += Math.Abs(b[j] - prev[j]); }
            l.Add(new Frame(i++, t, c.valid, c.n, c.ms, c.test, c.flash, c.beeps, (double)sum / k, prev == null ? 255 : (double)df / k, 0)); prev ??= new byte[b.Length]; Buffer.BlockCopy(b, 0, prev, 0, b.Length);
        }
        Ffmpeg.Kill(p); return l;
    }

    static (int lost, int repeated, int disorder, int total) Continuity(List<Frame> g)
    {
        int lost = 0, rep = 0, dis = 0;
        for (int i = 1; i < g.Count; i++) { int d = g[i].N - g[i - 1].N; if (d == 0) rep++; else if (d > 1 && d < 5000) lost += Math.Max(0, d - (g[i].I - g[i - 1].I)); /* a picture that came but can't be read is not lost */ else if (d < 0 && d > -200 && g[i].Ms + 5000 > g[i - 1].Ms && g[i].Ms < g[i - 1].Ms) dis++; }
        return (lost, rep, dis, g.Count + lost - rep);
    }

    void Sync(CheckRequest q, CheckResult r, TestDef t, List<Frame> f, float[] pcm, int ch, Action<string, string, string, string, string> add)
    {
        // flashes: the first frame of each; "major" when the generator's count is a multiple of four periods
        var fl = new List<(double pts, int n)>(); for (int i = 1; i < f.Count; i++) if (f[i].Flash && !f[i - 1].Flash && f[i].N == f[i - 1].N + 1) fl.Add((f[i].Pts, f[i].N));
        if (fl.Count < 2) { add("Timing", "Lip sync", "not measurable", "warn", "Too few flashes arrived."); return; }
        var gaps = fl.Zip(fl.Skip(1), (a, b) => b.n - a.n).OrderBy(x => x).ToList(); int P = gaps[gaps.Count / 2]; if (P <= 0) return;
        int len = pcm.Length / ch; float peak = 0; for (int i = 0; i < len; i++) peak = Math.Max(peak, Math.Abs(pcm[i * ch]));
        if (peak < .002) { add("Timing", "Lip sync", "no sound", "error", "The beeps are missing."); return; }
        var bp = new List<(double t, bool major)>(); int quiet = 0; float th = peak * .22f;
        for (int i = 0; i < len; i++)
        {
            if (Math.Abs(pcm[i * ch]) < th) { quiet++; continue; }
            if (quiet > 9600 && i + 1200 < len) { int z = 0; for (int j = i + 48; j < i + 48 + 960; j++) if (pcm[j * ch] >= 0 != pcm[(j + 1) * ch] >= 0) z++; double hz = z / 2.0 / .02; bp.Add((i / 48000.0, hz > 1500)); }
            quiet = 0;
        }
        foreach (var (pts, n) in fl)
        {
            bool major = n / P % 4 == 0; var m = bp.Where(b => b.major == major).Select(b => b.t - pts).Where(d => Math.Abs(d) < (major ? 2 : .7)).OrderBy(Math.Abs).ToList();
            if (m.Count > 0) r.SyncPoints.Add(new[] { pts, Math.Round(m[0] * 1000, 1) });
        }
        // minor beeps are only sure to about half a period, so follow the major ones when they say otherwise
        var maj = fl.Where(x => x.n / P % 4 == 0).Select(x => r.SyncPoints.FirstOrDefault(s => s[0] == x.pts)).Where(x => x != null).Select(x => x![1]).OrderBy(x => x).ToList();
        if (maj.Count > 0) { double c = maj[maj.Count / 2]; r.SyncPoints.RemoveAll(s => Math.Abs(s[1] - c) > 350); }
        if (r.SyncPoints.Count < 2) { add("Timing", "Lip sync", "not measurable", "warn", "Beeps and flashes could not be matched."); return; }
        var v = r.SyncPoints.Select(s => s[1]).OrderBy(x => x).ToList(); double med = v[v.Count / 2], want = t.SyncMs ?? 0; bool drift = t.SyncPpm != 0;
        r.SyncMs = med; r.SyncErrorMs = med - want; double e = Math.Abs(med - want);
        string Say(double ms) => Math.Abs(ms) < 1 ? "exact" : $"sound {Math.Abs(ms):0} ms {(ms > 0 ? "late" : "early")}";
        add("Timing", "Lip sync", Say(med), drift ? "info" : e <= q.SyncTolMs ? "ok" : t.Hard ? "info" : e <= 60 ? "warn" : "error", drift ? "This test drifts on purpose." : want != 0 ? $"The test sends {Say(want)}, so the path adds {med - want:+0;-0;0} ms." : e <= q.SyncTolMs ? "" : "Set an audio delay of the opposite amount in the encoder or decoder.");
        double spread = v[(int)(v.Count * .9)] - v[(int)(v.Count * .1)]; if (spread > 15 && !drift) add("Timing", "Lip sync wander", $"{spread:0} ms", t.Hard ? "info" : "warn", "The offset changes during the check.");
        var pt = r.SyncPoints; double mx = pt.Average(x => x[0]), my = pt.Average(x => x[1]), sl = pt.Sum(x => (x[0] - mx) * (x[1] - my)) / Math.Max(1e-9, pt.Sum(x => (x[0] - mx) * (x[0] - mx)));
        if (drift || pt.Count > 20 && Math.Abs(sl) * 60 > 5) add("Timing", "Drift", $"{sl * 60:+0.0;-0.0} ms per minute", drift ? (Math.Abs(sl * 1000 + t.SyncPpm) < Math.Max(150, Math.Abs(t.SyncPpm) * .25) ? "ok" : "info") : "warn", drift ? $"The test sends {-t.SyncPpm * .06:+0.0;-0.0} ms per minute." : "");
    }

    static double Db(double v) => 20 * Math.Log10(Math.Max(v, 1e-6));

    void Sound(CheckRequest q, CheckResult r, TestDef? t, List<(float[] pcm, int ch)> tracks, MatchCollection lines, Action<string, string, string, string, string> add)
    {
        if (tracks.Count == 0) { bool ok = t?.Over?.AudioCodec == "none"; add("Sound", "Audio", "none", ok ? "ok" : "error", ok ? "This test has no sound." : "No audio track arrived."); return; }
        add("Sound", "Format", r.Audio, "info", ""); int want = t == null ? 0 : t.Id == "tracks-4" ? 4 : t.Id == "tracks-8" ? 8 : 1;
        if (want > 1) add("Sound", "Audio tracks", $"{tracks.Count} of {want}", tracks.Count == want ? "ok" : "error", tracks.Count == want ? "" : "Some tracks were dropped on the way.");
        string[] nm = tracks[0].ch switch { 1 => new[] { "M" }, 2 => new[] { "L", "R" }, 6 => Tones.Names51, 8 => Tones.Names71, var n => Enumerable.Range(1, n).Select(i => "Ch " + i).ToArray() };
        for (int k = 0; k < tracks.Count; k++)
        {
            var (pcm, ch) = tracks[k]; int len = pcm.Length / ch; if (len < 24000) { if (k == 0) add("Sound", "Audio", "too short", "warn", ""); continue; }
            int from = Math.Min(len / 5, 48000), to = len - Math.Min(len / 10, 24000); var sum = new List<(string n, double rms, double hz, double pk)>();
            for (int c = 0; c < ch; c++)
            {
                double pk = 0; for (int i = from; i < to; i++) pk = Math.Max(pk, Math.Abs(pcm[i * ch + c]));
                // level of a tone = median of 50 ms blocks, so idents and short gaps don't count
                var bl = new List<double>(); for (int i = from; i + 2400 <= to; i += 2400) { double s = 0; for (int j = 0; j < 2400; j++) { double x = pcm[(i + j) * ch + c]; s += x * x; } bl.Add(Math.Sqrt(s / 2400)); }
                bl.Sort(); double rms = bl.Count == 0 ? 0 : bl[bl.Count / 2]; sum.Add((nm[Math.Min(c, nm.Length - 1)], Db(rms * Math.Sqrt(2)), rms < 1e-4 ? 0 : Pitch(pcm, ch, c, from, to), Db(pk)));
            }
            string T = tracks.Count > 1 ? $"Track {k + 1} " : ""; ChanExpect[]? ex = t?.Channels;
            if (want > 1) ex = new[] { new ChanExpect("L", 400 + 200 * k, double.NaN), new ChanExpect("R", 500 + 200 * k, double.NaN) };
            if (ex != null && ex.Length != ch) { add("Sound", T + "Channels", $"{ch} instead of {ex.Length}", "error", "The path mixed or dropped channels."); ex = null; }
            for (int c = 0; c < ch; c++)
            {
                var (n, lv, hz, pk) = sum[c]; string v = lv < -85 ? "silent" : $"{lv:0.0} dBFS" + (hz > 0 && ex != null ? $", {hz:0} Hz" : ""); if (ex == null) { if (t?.SyncMs == null) add("Sound", T + "Level " + n, lv < -85 && pk > -80 ? $"peaks at {pk:0.0} dBFS" : v, "info", ""); continue; }
                var e = ex[c]; double wl = double.IsNaN(e.Db) ? q.LineUp : e.Db; string l = "ok", note = "";
                if (e.Freq == 0) { if (lv > -70) { l = lv > -50 ? "error" : "warn"; note = "This channel should be silent."; } }
                else if (lv < -85) { l = "error"; note = "This channel is silent."; }
                else if (Math.Abs(hz - e.Freq) > Math.Max(3, e.Freq * .01)) { l = "error"; int o = Array.FindIndex(ex, x => Math.Abs(x.Freq - hz) < 5); note = o >= 0 && o != c ? $"This is the {ex[o].Name} channel's note: the channels are swapped or mixed." : $"Expected {e.Freq:0} Hz."; }
                else if (Math.Abs(lv - wl) > 1) { l = Math.Abs(lv - wl) > 3 ? "error" : "warn"; note = $"Expected {wl:0.0} dBFS" + (double.IsNaN(e.Db) ? ", your line-up level." : "."); }
                add("Sound", T + "Level " + n, v, l, note);
            }
            if (ch == 2 && k == 0)
            {
                double ab = 0, aa = 0, bb = 0; for (int i = from; i < to; i += 3) { double a = pcm[i * 2], b = pcm[i * 2 + 1]; ab += a * b; aa += a * a; bb += b * b; }
                double co = aa > 1e-6 && bb > 1e-6 ? ab / Math.Sqrt(aa * bb) : 0; bool inv = t?.Id == "polarity";
                if (co < -.5 || inv) add("Sound", "Phase", $"{co:0.00}", inv ? co < -.9 ? "ok" : "error" : "error", inv ? co < -.9 ? "Inverted on purpose, and it arrived that way." : "The inversion was lost: something changed the polarity or mixed to mono." : "One side is inverted.");
            }
            if (k == 0 && t != null && ex != null && ex[0].Freq > 0 && t.Id is not ("tone-1k-pip" or "glits") && t.Audio != Tones.LineUp)
            {
                // holes shorter than a block show up as a block well below the tone
                int gaps = 0; bool low = false; double rf = Math.Pow(10, sum[0].rms / 20); for (int i = from; i + 480 <= to; i += 480) { float m = 0; for (int j = 0; j < 480; j++) m = Math.Max(m, Math.Abs(pcm[(i + j) * ch])); bool lo = m < rf * .5; if (lo && !low) gaps++; low = lo; }
                add("Sound", "Gaps", gaps.ToString(), gaps == 0 ? "ok" : t.Hard ? "info" : "error", gaps == 0 ? "" : "The tone was interrupted.");
            }
        }
    }

    /// <summary>Strongest frequency, from a windowed transform refined between bins.</summary>
    static double Pitch(float[] pcm, int ch, int c, int from, int to)
    {
        int N = 16384; while (N > to - from) N /= 2; if (N < 1024) return 0; int at = from + Math.Max(0, (to - from - N) / 2);
        var re = new double[N]; var im = new double[N]; for (int i = 0; i < N; i++) re[i] = pcm[(at + i) * ch + c] * (.5 - .5 * Math.Cos(2 * Math.PI * i / N)); Fft(re, im);
        int b = 1; double m = 0; for (int i = 2; i < N / 2; i++) { double v = re[i] * re[i] + im[i] * im[i]; if (v > m) { m = v; b = i; } }
        double L(int i) => Math.Log(Math.Max(1e-20, re[i] * re[i] + im[i] * im[i])); double a = L(b - 1), z = L(b), y = L(b + 1); return (b + (a - y) / (2 * (a - 2 * z + y))) * 48000 / N;
    }
    static void Fft(double[] re, double[] im)
    {
        int n = re.Length; for (int i = 1, j = 0; i < n; i++) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); } }
        for (int len = 2; len <= n; len <<= 1) { double an = -2 * Math.PI / len; for (int i = 0; i < n; i += len) for (int k = 0; k < len / 2; k++) { double wr = Math.Cos(an * k), wi = Math.Sin(an * k); int u = i + k, v = u + len / 2; double xr = re[v] * wr - im[v] * wi, xi = re[v] * wi + im[v] * wr; re[v] = re[u] - xr; im[v] = im[u] - xi; re[u] += xr; im[u] += xi; } }
    }

    static void Loudness(string file, CancellationToken ct, Action<string, string, string, string, string> add)
    {
        var (_, e) = Ffmpeg.RunIn(null, new[] { "-i", file, "-map", "0:a:0", "-t", "60", "-af", "ebur128=peak=true:framelog=quiet", "-f", "null", "-" }, ct, false);
        var i = Regex.Matches(e, @"I:\s+(-?[\d.]+) LUFS"); var p = Regex.Matches(e, @"Peak:\s+(-?[\d.]+) dBFS"); if (i.Count == 0) return;
        add("Sound", "Loudness", $"{i[^1].Groups[1].Value} LUFS", "info", ""); if (p.Count > 0) add("Sound", "True peak", $"{p[^1].Groups[1].Value} dBTP", "info", "");
    }

    /// <summary>Compares flat areas of the received chart with the original, and names the usual mistakes.</summary>
    void Levels(CheckResult r, TestDef t, string file, string dir, double at, (int w, int h) size, CancellationToken ct, Action<string, string, string, string, string> add)
    {
        var m = t.Over?.Color != null ? Matrix.Bt2020 : size.h < 720 ? Matrix.Bt601 : Matrix.Bt709; var o = Patterns.Render(t.Still!, size.w, size.h, m);
        var (raw, _) = Ffmpeg.RunIn(null, new[] { "-v", "error", "-i", file, "-map", "0:v:0", "-frames:v", "1", "-vf", "select=gte(t\\," + Math.Max(0, at - .02).ToString("0.###", CultureInfo.InvariantCulture) + "),scale=sws_dither=none:flags=neighbor,format=yuv444p10le", "-f", "rawvideo", "-" }, ct, false);
        int N = size.w * size.h; if (raw.Length < N * 6) return; var d = MemoryMarshal.Cast<byte, ushort>(raw);
        var sb = Graph.StripBox(size.w, size.h); int top = sb.y + sb.row * 2 + size.h / 12; int gx = 48, gy = 27; var ys = new List<(Yuv o, double y, double u, double v)>();
        for (int j = 0; j < gy; j++) for (int i = 0; i < gx; i++)
        {
            int x0 = size.w * i / gx + 4, x1 = size.w * (i + 1) / gx - 4, y0 = size.h * j / gy + 3, y1 = size.h * (j + 1) / gy - 3; if (y0 < top) continue; int k = y0 * size.w + x0; var c = new Yuv(o.Y[k], o.U[k], o.V[k]); bool flat = true; double a = 0, b = 0, e = 0; int n = 0;
            // the cell and a margin round it must be one flat colour in the original
            for (int y = Math.Max(0, y0 - 6); y < Math.Min(size.h, y1 + 6) && flat; y++) for (int x = Math.Max(0, x0 - 12); x < Math.Min(size.w, x1 + 12); x++) { int q = y * size.w + x; if (o.Y[q] != c.Y || o.U[q] != c.U || o.V[q] != c.V) { flat = false; break; } }
            if (!flat) continue; for (int y = y0; y < y1; y += 2) for (int x = x0; x < x1; x += 2) { int q = y * size.w + x; a += d[q]; b += d[N + q]; e += d[2 * N + q]; n++; }
            ys.Add((c, a / n, b / n, e / n));
        }
        if (ys.Count < 8) return; double Err(Func<Yuv, (double y, double u, double v)> f) => ys.Average(p => { var z = f(p.o); return (Math.Abs(p.y - z.y) + Math.Abs(p.u - z.u) + Math.Abs(p.v - z.v)) / 3; });
        double id = Err(c => (c.Y, c.U, c.V)), my = ys.Average(p => Math.Abs(p.y - p.o.Y)), mx = ys.Max(p => Math.Max(Math.Abs(p.y - p.o.Y), Math.Max(Math.Abs(p.u - p.o.U), Math.Abs(p.v - p.o.V))));
        (double, double, double) Mat(Yuv c, Matrix a, Matrix b) { var (kr, kb) = Canvas.Coef(a); double y = (c.Y - 64) / 876.0, u = (c.U - 512) / 896.0, v = (c.V - 512) / 896.0, R = y + 2 * (1 - kr) * v, B = y + 2 * (1 - kb) * u, G = (y - kr * R - kb * B) / (1 - kr - kb); var z = Canvas.FromRgb(R, G, B, b); return (z.Y, z.U, z.V); }
        double C(double v) => Math.Clamp(v, 0, 1023); var h = new (string name, double e)[]
        {
            ("Range stretched: full-range conversion applied to a video-range signal. Blacks are crushed and whites are clipped.", Err(c => (C((c.Y - 64) * 1023 / 876.0), C(512 + (c.U - 512) * 1023 / 896.0), C(512 + (c.V - 512) * 1023 / 896.0)))),
            ("Range squeezed: the signal was treated as full range. Blacks are grey and the picture looks washed out.", Err(c => (64 + c.Y * 876 / 1023.0, 512 + (c.U - 512) * 896 / 1023.0, 512 + (c.V - 512) * 896 / 1023.0))),
            ("Wrong colour matrix: BT.709 colours were converted with BT.601.", Err(c => Mat(c, Matrix.Bt709, Matrix.Bt601))), ("Wrong colour matrix: BT.601 colours were converted with BT.709.", Err(c => Mat(c, Matrix.Bt601, Matrix.Bt709))),
            ("Colour is missing: the picture is black and white.", Err(c => (c.Y, 512, 512))), ("Cb and Cr are swapped: blue and red trade places.", Err(c => (c.Y, c.V, c.U))),
        };
        var best = h.OrderBy(x => x.e).First(); bool named = best.e < id * .5 && id > 6;
        add("Picture", "Level accuracy", $"average error {my / 8.76:0.0} %, largest {mx / 8.76:0.0} %", id < 5 && mx < 40 ? "ok" : id < 12 ? "warn" : "error", named ? best.name : id < 5 ? $"Compared {ys.Count} flat areas with the original chart." : "Levels or colours were changed on the way.");
    }

    static void Stream(TsMeter m, TestDef? t, Action<string, string, string, string, string> add)
    {
        string f = t?.Fault?.Kind ?? ""; bool Exp(params string[] k) => k.Contains(f); string L(bool ok, params string[] k) => ok ? "ok" : Exp(k) ? "info" : "error"; const string made = "The test does this on purpose.";
        add("Stream", "Bitrate", $"{m.Mbps:0.00} Mb/s", "info", m.Nulls > 0 ? $"{100.0 * m.Nulls / Math.Max(1, m.Packets):0} % null packets." : "");
        add("Stream", "Contents", string.Join(", ", m.Streams.Select(s => $"{TsMeter.TypeName(s.type)} (PID {s.pid})")), "info", m.Service);
        add("Stream", "Continuity errors", m.CcErrors.ToString(), t?.Hard == true && m.CcErrors > 0 ? "info" : L(m.CcErrors == 0, "drop", "cc", "junk"), m.CcErrors > 0 ? Exp("drop", "cc") ? made : "Packets went missing on the way." : "");
        if (m.Tei > 0) add("Stream", "Packets marked faulty", m.Tei.ToString(), t?.Hard == true ? "info" : L(false, "tei"), Exp("tei") ? made : "");
        if (m.SyncLoss > 0) add("Stream", "Sync losses", m.SyncLoss.ToString(), t?.Hard == true ? "info" : "error", "The stream has bytes in it that aren't transport packets.");
        add("Stream", "Longest clock (PCR) gap", $"{m.MaxPcrGapMs:0} ms", m.MaxPcrGapMs <= 100 ? "ok" : Exp("nopcr", "drop", "stall", "pcrjit") || t?.Hard == true ? "info" : "warn", m.MaxPcrGapMs > 100 ? Exp("nopcr") ? made : "The limit is 100 ms." : "");
        if (m.PcrJumps > 0) add("Stream", "Clock jumps", m.PcrJumps.ToString(), Exp("ptsjump") || t?.Hard == true ? "info" : "warn", Exp("ptsjump") ? made : "");
        if (m.MaxPatGapMs > 500) add("Stream", "Longest PAT gap", $"{m.MaxPatGapMs:0} ms", L(false, "nopat") == "error" ? "warn" : "info", Exp("nopat") ? made : "The limit is 500 ms.");
        if (m.PmtChanges > 0) add("Stream", "PMT version changes", m.PmtChanges.ToString(), Exp("pmtver") ? "info" : "warn", Exp("pmtver") ? made : "");
        if (m.Cues > 0 || Exp("scte35")) add("Stream", "SCTE-35 cues", m.Cues.ToString(), "info", m.Cues == 0 ? "Cues come every 20 seconds, so check for longer than that." : "");
    }
}
