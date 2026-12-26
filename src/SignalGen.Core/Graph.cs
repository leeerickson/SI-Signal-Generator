using System.Text;

namespace SignalGen;

/// <summary>
/// Turns one test plus the operator's settings into a single FFmpeg source graph. Picture and sound come from the
/// same graph, so they share one clock and lip sync is exact when they leave the generator.
/// </summary>
public sealed class Graph
{
    public readonly TestDef T; public readonly Settings S; public readonly string Dir;
    public readonly int W, H; public readonly double Fps;
    /// <summary>Frame rate of the picture sources (the field rate when the test is interlaced).</summary>
    public readonly string R; readonly string _out;
    public readonly bool Interlaced;
    /// <summary>Frames between sync flashes, and the same as seconds (1.001 s at 29.97).</summary>
    public readonly int P; public readonly double Period;
    public readonly string Fmt;
    public readonly Matrix M;
    int _seq; public int Next => ++_seq; public int Seq => _seq;
    static string N(double v) => Tones.N(v);

    public Graph(TestDef t, Settings effective, string dir)
    {
        T = t; S = effective; Dir = dir; W = S.W; H = S.H; Fps = S.FpsValue; _out = S.Fps;
        Interlaced = t.Over?.Scan is "tff" or "bff";
        var p = S.Fps.Split('/'); R = Interlaced ? $"{int.Parse(p[0]) * 2}{(p.Length > 1 ? "/" + p[1] : "")}" : S.Fps;
        P = (int)Math.Round(Fps); Period = P / Fps;
        Fmt = $"yuv{S.Chroma}p{(S.Depth > 8 ? "10le" : "")}";
        M = t.Over?.Color != null ? Matrix.Bt2020 : H < 720 ? Matrix.Bt601 : Matrix.Bt709;
        Directory.CreateDirectory(dir);
    }

    // ---------- building blocks used by the catalogue ----------

    /// <summary>A still pattern, drawn once and repeated.</summary>
    public string Still(string id)
    {
        var f = $"pat_{id}.y4m"; var path = Path.Combine(Dir, f);
        if (!File.Exists(path)) Patterns.Render(id, W, H, M).WriteY4m(path, R);
        return $"movie={f},{ToFmt},loop=loop=-1:size=1:start=0,settb=expr=1/({R}),setpts=N";
    }
    string ToFmt => $"scale=sws_dither=none,format={Fmt}";
    /// <summary>A plain FFmpeg source converted to the working format with the right colour matrix.</summary>
    public string Src(string src) => $"{src},scale=out_color_matrix={(M == Matrix.Bt2020 ? "bt2020" : M == Matrix.Bt601 ? "bt601" : "bt709")}:out_range=tv,format={Fmt}";
    public string Size => $"s={W}x{H}:r={R}";
    public string Black => $"color=c=black:{Size},format={Fmt}";
    public string Flat(string color) => $"color=c={color}:{Size},format={Fmt}";
    public string Move => Src($"testsrc2={Size}");

    /// <summary>Text through a file, so no character in it can break the graph.</summary>
    public string Text(string text, string x, string y, double size, string color = "white", string font = "Inter-SemiBold", string extra = "", bool live = false)
    {
        var f = $"txt_{Next}.txt";
        File.WriteAllText(Path.Combine(Dir, f), text, new UTF8Encoding(false));
        FontFile(font);
        return $"drawtext=fontfile={font}.ttf:textfile={f}:expansion={(live ? "normal" : "none")}:x='{x}':y='{y}':fontsize={Math.Max(9, (int)Math.Round(H * size))}:fontcolor={color}{(extra == "" ? "" : ":" + extra)}";
    }
    public void FontFile(string font)
    {
        var p = Path.Combine(Dir, font + ".ttf");
        if (File.Exists(p)) return;
        using var s = typeof(Graph).Assembly.GetManifestResourceStream($"fonts/{font}.ttf")!; using var o = File.Create(p); s.CopyTo(o);
    }
    public string Clock(string x, string y, double size, string color = "white", string extra = "")
    {
        FontFile("IBMPlexMono-Regular");
        // counts frames from 00:00:00:00 at the output rate; field-rate sources tick twice per frame
        return $"drawtext=fontfile=IBMPlexMono-Regular.ttf:timecode='00\\:00\\:00\\:00':rate={R}:x='{x}':y='{y}':fontsize={(int)(H * size)}:fontcolor={color}{(extra == "" ? "" : ":" + extra)}";
    }
    public string Box(double x, double y, double w, double h, string color, string? enable = null) =>
        $"drawbox=x={(int)(W * x)}:y={(int)(H * y)}:w={(int)(W * w)}:h={(int)(H * h)}:color={color}:t=fill{(enable == null ? "" : $":enable='{enable}'")}";

    int FF => Interlaced ? 2 : 1;
    public int FlashFrames => Math.Max(2, (int)Math.Round(Fps * .04));
    public string FlashOn => $"lt(mod(n,{P * FF}),{FlashFrames * FF})";

    /// <summary>The lip-sync panel: a flash box, a ruler in milliseconds and a marker that crosses zero with the flash.</summary>
    public string SyncPanel(double y, double h)
    {
        var sb = new StringBuilder();
        sb.Append(Box(.05, y, .90, h, "0x101020")).Append(',');
        double cx = .5, half = .36, ry = y + h * .62;
        for (int ms = -500; ms <= 500; ms += 50)
        {
            double x = cx + half * ms / 500.0; bool big = ms % 100 == 0;
            sb.Append(Box(x - .0008, ry - h * (big ? .12 : .06), .0016, h * (big ? .12 : .06), ms == 0 ? "0xffd060" : "0xb0b0d0")).Append(',');
            if (ms % 200 == 0 && Math.Abs(ms) < 400 || Math.Abs(ms) == 500) sb.Append(Text((ms > 0 ? "+" : "") + ms, $"{(int)(W * x)}-tw/2", $"{(int)(H * (ry + h * .20))}", h * .11, "0xb0b0d0")).Append(',');
        }
        sb.Append(Text("sound early", $"{(int)(W * .145)}", $"{(int)(H * (y + h * .10))}", h * .11, "0x8080b0")).Append(',');
        sb.Append(Text("sound late", $"{(int)(W * .855)}-tw", $"{(int)(H * (y + h * .10))}", h * .11, "0x8080b0")).Append(',');
        sb.Append(Box(.44, y + h * .08, .12, h * .32, "0x303050")).Append(',');
        sb.Append(Box(.44, y + h * .08, .12, h * .32, "white", FlashOn));
        int mw = Math.Max(4, W / 240), a = Next;
        string pos = $"(mod(t+{N(Period / 2)}+0.0005,{N(Period)})-{N(Period / 2)})";
        return sb + $"[sp{a}];color=c=0xff5cf0:s={mw}x{(int)(H * h * .16) / 2 * 2}:r={R},format={Fmt}[mk{a}];[sp{a}][mk{a}]overlay=x='{(int)(W * cx)}-{mw / 2}+{(int)(W * half)}*{pos}/0.5':y={(int)(H * (ry + h * .01))}:format=auto,format={Fmt}";
    }

    /// <summary>Default picture for stream, load and network tests: detailed motion plus the sync panel.</summary>
    public string Scene() => $"{Move},{SyncPanel(.66, .26)}";

    // ---------- the measurement strip ----------

    public const int Cells = 72;
    public static (int x, int y, int cell, int row) StripBox(int w, int h)
    {
        int cell = Math.Max(4, (int)(w * .6 / Cells)) / 2 * 2, row = Math.Max(4, (int)Math.Round(h / 90.0 / 2) * 2);
        return ((w - cell * Cells) / 2 / 2 * 2, (int)(h * .02) / 4 * 4, cell, row);
    }

    /// <summary>
    /// A row of black and white cells with its inverse below: frame number, wall-clock time in ms, test number, flash and
    /// "beeps in audio" bits. The far-end check reads it to find lost, repeated and late frames without knowing anything else.
    /// </summary>
    string StripSource()
    {
        var (_, _, c, r) = StripBox(W, H);
        var sb = new StringBuilder($"color=c=black:s={c * Cells}x{r * 2}:r={_out},format=gray,drawbox=x=0:y=0:w=iw:h=ih:color=0x141414:t=fill,drawbox=x=0:y={r}:w=iw:h={r}:color=0xc8c8c8:t=fill");
        void Bit(int i, string? enable)
        {
            var e = enable == null ? "" : $":enable='{enable}'";
            sb.Append($",drawbox=x={i * c}:y=0:w={c}:h={r}:color=0xc8c8c8:t=fill{e},drawbox=x={i * c}:y={r}:w={c}:h={r}:color=0x141414:t=fill{e}");
        }
        void Const(int i, bool on) { if (on) Bit(i, null); }
        bool[] head = { true, false, true, true }, tail = { true, false, false, true };
        for (int i = 0; i < 4; i++) { Const(i, head[i]); Const(68 + i, tail[i]); }
        for (int i = 0; i < 10; i++) Const(56 + i, (T.Num >> i & 1) == 1);
        Const(67, T.SyncMs != null);
        Bit(66, $"lt(mod(n,{P}),{FlashFrames})");
        for (int i = 0; i < 20; i++) Bit(4 + i, $"gte(mod(floor(n/{1L << i}),2),1)");
        // RTCTIME is the clock at the moment the frame is made; the timestamps are put back to a steady count afterwards
        sb.Append(",settb=1/1000,setpts='RTCTIME/1000'");
        for (int i = 0; i < 32; i++) Bit(24 + i, $"gte(mod(floor((t*1000+0.5)/{1L << i}),2),1)");
        sb.Append($",settb=expr=1/({_out}),setpts=N");
        return sb.ToString();
    }

    // ---------- assembly ----------

    public string Build()
    {
        var sb = new StringBuilder();
        if (T.Over?.AudioCodec != "video-only" && !NoVideo)
        {
            sb.Append(T.Still != null ? Still(T.Still) + (T.Video != null ? "," + T.Video(this) : "") : T.Video!(this));
            if (T.Captions != null)
            {
                int k = Next; Captions.WriteSeed(Path.Combine(Dir, "cc.mkv"), T.Captions, S.Fps);
                sb.Append($"[ccv{k}];movie=cc.mkv:loop=0,settb=expr=1/({R}),setpts=N,scale={W}:{H}:flags=neighbor,format={Fmt}[ccm{k}];[ccm{k}][ccv{k}]overlay=format=auto:shortest=1");
            }
            var box = StripBox(W, H);
            if (T.Over?.Label ?? S.Label)
            {
                static string Esc(string s) => s.Replace("\\", "").Replace("%", "\\%").Replace("{", "(").Replace("}", ")");
                var txt = $"{(S.Station == "" ? "" : Esc(S.Station) + "   ")}{T.Num}  {Esc(T.Name)}   " + @"%{localtime:%H\:%M\:%S}";
                sb.Append(',').Append(Text(txt, "(w-tw)/2", $"{box.y + box.row * 2 + H / 90}", .024, "white", extra: $"box=1:boxcolor=black@0.65:boxborderw={Math.Max(3, H / 135)}", live: true));
            }
            if (Interlaced) sb.Append($",tinterlace=mode={(T.Over!.Scan == "tff" ? "interleave_top" : "interleave_bottom")}");
            sb.Append($",format={Fmt}");
            if (T.Over?.Strip ?? S.Strip)
            {
                int k = Next;
                sb.Append($"[main{k}];{StripSource()},format={Fmt}[strip{k}];[main{k}][strip{k}]overlay=x={box.x}:y={box.y}:format=auto,format={Fmt}");
            }
            string tag = T.Over?.Color switch
            {
                "hlg" => "bt2020nc:color_primaries=bt2020:color_trc=arib-std-b67", "pq" => "bt2020nc:color_primaries=bt2020:color_trc=smpte2084",
                _ => M == Matrix.Bt601 ? "smpte170m:color_primaries=smpte170m:color_trc=smpte170m" : "bt709:color_primaries=bt709:color_trc=bt709",
            };
            sb.Append($",setsar=1,setparams=range=tv:colorspace={tag}");
            if (Interlaced) sb.Append($":field_mode={T.Over!.Scan}");
            sb.Append("[out0]");
        }
        AudioTracks = 0; AudioLayouts.Clear();
        if (S.AudioCodec != "none")
        {
            foreach (var (layout, e, chain) in T.Audio(this).Tracks)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(chain ? e : $"aevalsrc=exprs='{e}':s=48000:c={layout}").Append($",aformat=sample_rates=48000:channel_layouts={layout}[out{AudioTracks + (NoVideo ? 0 : 1)}]");
                AudioTracks++; AudioLayouts.Add(layout);
            }
        }
        return sb.ToString();
    }
    public bool NoVideo => T.Over?.Codec == "none";
    public int AudioTracks { get; private set; }
    public List<string> AudioLayouts { get; } = new();
}
