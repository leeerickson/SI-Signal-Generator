using System.Globalization;

namespace SignalGen;

/// <summary>FFmpeg arguments for one test: source graph, encoder and transport stream.</summary>
public static class Encode
{
    /// <summary>The operator's settings with the test's own changes on top.</summary>
    public static Settings Effective(Settings s, TestDef t)
    {
        var e = s.Clone(); var o = t.Over; if (o == null) return e;
        e.Size = o.Size ?? e.Size; e.Fps = o.Fps ?? e.Fps;
        if (o.Codec is { } c && c != "none" && c != e.Codec) { e.Codec = c; }
        e.Depth = o.Depth ?? e.Depth; e.Chroma = o.Chroma ?? e.Chroma; e.Kbps = o.Kbps ?? e.Kbps; e.GopSec = o.GopSec ?? e.GopSec; e.Cbr = o.Cbr ?? e.Cbr;
        if (o.AudioCodec != null) e.AudioCodec = o.AudioCodec; else if (o.AudioKbps != null && e.AudioCodec is "none") e.AudioCodec = "aac";
        e.AudioKbps = o.AudioKbps ?? e.AudioKbps; e.PktSize = o.PktSize ?? e.PktSize; e.Copies = Math.Max(1, o.Copies ?? e.Copies);
        if (e.Codec == "mpeg2") { e.Depth = 8; if (e.Chroma != "422") e.Chroma = "420"; }
        return e;
    }

    static readonly Dictionary<(string, string), string> Hw = new()
    {
        [("h264", "nvenc")] = "h264_nvenc", [("hevc", "nvenc")] = "hevc_nvenc", [("h264", "qsv")] = "h264_qsv", [("hevc", "qsv")] = "hevc_qsv",
        [("h264", "amf")] = "h264_amf", [("hevc", "amf")] = "hevc_amf", [("h264", "videotoolbox")] = "h264_videotoolbox", [("hevc", "videotoolbox")] = "hevc_videotoolbox",
    };
    /// <summary>Graphics-card encoders that work here.</summary>
    public static string[] Available() => new[] { "nvenc", "qsv", "amf", "videotoolbox" }.Where(e => (e == "videotoolbox") == OperatingSystem.IsMacOS() && Ffmpeg.EncoderWorks(Hw[("h264", e)])).ToArray();

    /// <summary>Tests that pin a profile or encoder options always use the CPU encoder, which is the only one that honours them all.</summary>
    public static string EncoderName(Settings e, TestDef t)
    {
        bool pinned = t.Over is { } o && (o.Profile != null || o.VArgs != null || o.BFrames != null || o.Scan != null) || e.Chroma != "420" || t.Captions != null;
        if (!pinned && e.Encoder != "cpu" && !(e.Codec == "h264" && e.Depth > 8) && Hw.TryGetValue((e.Codec, e.Encoder), out var h)) return h;
        return e.Codec switch { "hevc" => "libx265", "mpeg2" => "mpeg2video", _ => "libx264" };
    }

    static string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

    static List<string> Video(Graph g, TestDef t)
    {
        var e = g.S; var o = t.Over ?? new Override(); var a = new List<string>();
        string enc = EncoderName(e, t); int gop = e.GopSec == 0 ? 1 : Math.Max(1, (int)Math.Round(e.GopSec * g.Fps)); string k = e.Kbps + "k";
        int bf = o.BFrames ?? (enc == "mpeg2video" || enc.EndsWith("videotoolbox") ? 0 : 2);
        a.AddRange(new[] { "-c:v", enc, "-pix_fmt", enc.EndsWith("_nvenc") || enc.EndsWith("_qsv") ? (e.Depth > 8 ? "p010le" : "nv12") : g.Fmt, "-b:v", k, "-g", gop.ToString() });
        if (gop == 1) bf = 0;
        switch (enc)
        {
            case "libx264":
                a.AddRange(new[] { "-preset", g.W * g.H * g.Fps > 130e6 ? "superfast" : "veryfast", "-bf", bf.ToString(), "-sc_threshold", "0" });
                if (o.Profile != null) a.AddRange(new[] { "-profile:v", o.Profile });
                a.AddRange(new[] { "-maxrate", k, "-bufsize", (e.Cbr ? e.Kbps : e.Kbps * 2) + "k" });
                if (e.Cbr) a.AddRange(new[] { "-minrate", k, "-nal-hrd", "cbr" });
                if (g.Interlaced) a.AddRange(new[] { "-flags", "+ilme+ildct" });
                break;
            case "libx265":
                a.AddRange(new[] { "-preset", "ultrafast", "-tag:v", "hvc1", "-maxrate", k, "-bufsize", k });
                if (o.Profile != null) a.AddRange(new[] { "-profile:v", o.Profile });
                a.AddRange(new[] { "-x265-params", $"log-level=error:keyint={gop}:min-keyint={gop}:scenecut=0:open-gop=0:bframes={bf}:repeat-headers=1" + (e.Cbr ? ":strict-cbr=1" : "") + (o.Color == "pq" ? ":hdr-opt=1" : "") });
                break;
            case "mpeg2video":
                a.AddRange(new[] { "-maxrate", k, "-minrate", e.Cbr ? k : "0", "-bufsize", Math.Min(e.Kbps, 9780) + "k", "-bf", bf.ToString(), "-strict", "-1" });
                if (g.Interlaced) a.AddRange(new[] { "-flags", "+ilme+ildct" });
                break;
            case var n when n.EndsWith("_nvenc"): a.AddRange(new[] { "-preset", "p4", "-rc", e.Cbr ? "cbr" : "vbr", "-maxrate", k, "-bufsize", k, "-bf", bf.ToString() }); break;
            default: a.AddRange(new[] { "-maxrate", k, "-bufsize", k }); break;
        }
        string col = g.M == Matrix.Bt2020 ? "bt2020" : g.M == Matrix.Bt601 ? "smpte170m" : "bt709";
        a.AddRange(new[] { "-color_primaries", col, "-color_trc", o.Color == "hlg" ? "arib-std-b67" : o.Color == "pq" ? "smpte2084" : col, "-colorspace", g.M == Matrix.Bt2020 ? "bt2020nc" : col, "-color_range", "tv" });
        if (o.VArgs != null) a.AddRange(o.VArgs.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return a;
    }

    static List<string> Audio(Graph g)
    {
        var e = g.S; var a = new List<string>();
        string c = e.AudioCodec switch { "mp2" => "mp2", "ac3" => "ac3", "eac3" => "eac3", "opus" => "libopus", "s302m" => "s302m", "pcm" => "pcm_s24le", _ => "aac" };
        a.AddRange(new[] { "-c:a", c });
        if (c == "s302m") a.AddRange(new[] { "-strict", "-2", "-sample_fmt", "s32", "-bits_per_raw_sample:a", "24" });
        else if (c != "pcm_s24le")
        {
            int ch = g.AudioLayouts.Count == 0 ? 2 : g.AudioLayouts.Max(l => l == "5.1" ? 6 : l == "7.1" ? 8 : l == "mono" ? 1 : 2), kb = e.AudioKbps;
            if (c == "mp2") kb = kb <= 192 ? 192 : 256;
            if (ch > 2 && kb < 64 * ch) kb = 64 * ch;
            a.AddRange(new[] { "-b:a", kb + "k" });
        }
        a.AddRange(new[] { "-ar", (g.T.Over?.AudioRate ?? 48000).ToString() });
        return a;
    }

    /// <param name="container">null = transport stream on stdout; otherwise a file path.</param>
    public static (List<string> args, Graph graph) Args(Settings s, TestDef t, string dir, double tsOffset, bool realtime, string? container, double seconds, bool preview)
    {
        var e = Effective(s, t); var g = new Graph(t, e, dir);
        if (e.AudioCodec == "s302m") { } // PCM carries 2, 4, 6 or 8 channels: mono tests are sent as AAC instead
        var graph = g.Build();
        if (e.AudioCodec == "s302m" && g.AudioLayouts.Contains("mono")) e.AudioCodec = "aac";
        if (e.AudioCodec is "ac3" or "eac3" or "mp2" && g.AudioLayouts.Any(l => l == "7.1" || l == "5.1" && e.AudioCodec == "mp2")) e.AudioCodec = "aac";
        if (container?.EndsWith(".mxf", StringComparison.OrdinalIgnoreCase) == true && e.AudioCodec != "none") e.AudioCodec = "pcm"; // MXF takes uncompressed sound only
        var a = new List<string> { "-v", "warning", "-stats_period", "1", "-progress", "pipe:2", "-nostats" };
        if (realtime) a.AddRange(new[] { "-re", "-readrate_initial_burst", "0.05" });
        // the graph goes through a file: long graphs pass the command-line limit on Windows
        File.WriteAllText(Path.Combine(dir, "graph.txt"), graph);
        a.AddRange(new[] { "-f", "lavfi", "-graph_file", "graph.txt", "-i", "" });
        if (preview && !g.NoVideo) { a.AddRange(new[] { "-map", "0:v", "-vf", "fps=2,scale=640:-2:flags=fast_bilinear", "-c:v", "mjpeg", "-q:v", "5", "-pix_fmt", "yuvj420p", "-strict", "-1", "-an", "-f", "image2", "-update", "1", "-atomic_writing", "1", "-y", "preview.jpg" }); }
        a.AddRange(new[] { "-map", "0" });
        if (!g.NoVideo) a.AddRange(Video(g, t));
        if (g.AudioTracks > 0) a.AddRange(Audio(g));
        if (seconds > 0) a.AddRange(new[] { "-t", N(seconds) });
        a.AddRange(new[] { "-metadata", "service_provider=Streaming Idiot", "-metadata", $"service_name=SI Signal Generator {t.Num}", "-metadata", $"title={t.Num} {t.Name}" });
        if (container == null || container.EndsWith(".ts", StringComparison.OrdinalIgnoreCase))
        {
            a.AddRange(new[] { "-output_ts_offset", N(tsOffset), "-muxdelay", "0.2", "-muxpreload", "0", "-pcr_period", "20", "-pat_period", "0.1", "-sdt_period", "0.5", "-flush_packets", "1", "-f", "mpegts" });
            if (t.Over?.MuxArgs != null) a.AddRange(t.Over.MuxArgs.Split(' '));
            if (container == null) a.Add("pipe:1"); else a.AddRange(new[] { "-y", container });
        }
        else
        {
            if (container.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) || container.EndsWith(".mov", StringComparison.OrdinalIgnoreCase)) a.AddRange(new[] { "-movflags", "+faststart" });
            a.AddRange(new[] { "-y", container });
        }
        return (a, g);
    }
}
