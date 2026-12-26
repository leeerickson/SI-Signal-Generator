using System.Globalization;

namespace SignalGen;

/// <summary>Audio signals as FFmpeg expressions of time.</summary>
public static class Tones
{
    public static string N(double v) => v.ToString("0.##########", CultureInfo.InvariantCulture);
    public static double Amp(double db) => Math.Pow(10, db / 20);
    public static string Sin(double f, double db) => $"{N(Amp(db))}*sin(2*PI*{N(f)}*t)";
    /// <summary>1 while the time inside a repeating period is between a and b.</summary>
    static string In(double period, double a, double b) => $"between(mod(t,{N(period)}),{N(a)},{N(b)})";

    public static readonly string[] Names51 = { "L", "R", "C", "LFE", "Ls", "Rs" };
    public static readonly double[] Freq51 = { 400, 500, 600, 60, 800, 900 };
    public static readonly string[] Names71 = { "L", "R", "C", "LFE", "Lb", "Rb", "Ls", "Rs" };
    public static readonly double[] Freq71 = { 400, 500, 600, 60, 800, 900, 1000, 1100 };

    /// <summary>Line-up: 1 kHz on both sides, left broken for a quarter second every 3 s so left and right are obvious.</summary>
    public static AudioSpec LineUp(Graph g) => AudioSpec.Of("stereo", $"{Sin(1000, g.S.LineUp)}*(1-{In(3, 0, .25)})", Sin(1000, g.S.LineUp));
    public static AudioSpec Silent(Graph g) => AudioSpec.Of("stereo", "0", "0");
    public static Func<Graph, AudioSpec> Tone(double f, double? db = null) => g => AudioSpec.Of("stereo", Sin(f, db ?? g.S.LineUp), Sin(f, db ?? g.S.LineUp));

    /// <summary>The sync beep: 40 ms, starting exactly with the flash frame. Every fourth beep is 2 kHz, the rest 1 kHz.</summary>
    public static string BeepExpr(Graph g, double ms = 0, double ppm = 0, double db = -12)
    {
        string t = ppm != 0 ? $"(t*{N(1 + ppm * 1e-6)})" : ms != 0 ? $"(t-({N(ms / 1000)}))" : "t";
        string p = N(g.Period);
        return $"{N(Amp(db))}*gte({t},0)*lt(mod({t}+1e-7,{p}),0.04)*sin(2*PI*(1000+1000*eq(mod(floor(({t}+1e-7)/{p}),4),0))*mod({t}+1e-7,{p}))";
    }
    public static AudioSpec Beep(Graph g) { var b = BeepExpr(g); return AudioSpec.Of("stereo", b, b); }
    public static Func<Graph, AudioSpec> BeepAt(double ms, double ppm = 0) => g => { var b = BeepExpr(g, ms, ppm); return AudioSpec.Of("stereo", b, b); };

    public static AudioSpec Glits(Graph g)
    {
        double a = g.S.LineUp;
        return AudioSpec.Of("stereo", $"{Sin(1000, a)}*(1-{In(4, 0, .25)})", $"{Sin(1000, a)}*(1-{In(4, .5, .75)})*(1-{In(4, 1, 1.25)})");
    }
    public static AudioSpec Blits(Graph g)
    {
        // each channel in turn, then all together: follows the order of EBU Tech 3304
        double[] f = { 880, 880, 1320, 82.5, 660, 660 }; var e = new string[6]; double a = g.S.LineUp;
        int[] order = { 0, 1, 2, 3, 4, 5 };
        for (int i = 0; i < 6; i++)
            e[i] = $"{In(13, order[i] * .8, order[i] * .8 + .6)}*{Sin(f[i], a)}+{In(13, 5, 9)}*{(i < 2 ? $"{Sin(1000, a)}{(i == 0 ? $"*(1-{In(1, .5, .75)})" : "")}" : "0")}+{In(13, 9.4, 12.6)}*{(i == 3 ? Sin(82.5, a - 6) : Sin(2000, a - 6))}";
        return AudioSpec.Of("5.1", e);
    }
    public static AudioSpec Ident(Graph g, string layout, double[] f) => AudioSpec.Of(layout, f.Select(x => Sin(x, g.S.LineUp)).ToArray());
    public static AudioSpec Pairs(Graph g, int pairs)
    {
        var a = new AudioSpec();
        for (int i = 0; i < pairs; i++) a.Add("stereo", Sin(400 + 200 * i, g.S.LineUp), Sin(500 + 200 * i, g.S.LineUp));
        return a;
    }
    public static AudioSpec Round(Graph g, string layout, double[] f) => // one channel after another
        AudioSpec.Of(layout, f.Select((x, i) => $"{In(f.Length, i, i + .85)}*{Sin(x, g.S.LineUp)}").ToArray());

    public static AudioSpec Sweep(Graph g)
    {
        double T = 20, k = Math.Log(1000), a = Amp(g.S.LineUp);
        var e = $"{N(a)}*sin(2*PI*20*{N(T / k)}*(exp({N(k)}*mod(t,{N(T)})/{N(T)})-1))";
        return AudioSpec.Of("stereo", e, e);
    }
    public static AudioSpec Thirds(Graph g) { var e = $"{N(Amp(g.S.LineUp))}*sin(2*PI*1000*pow(2,(mod(floor(t),31)-17)/3)*mod(t,1))*lt(mod(t,1),0.95)"; return AudioSpec.Of("stereo", e, e); }
    public static AudioSpec Ladder(Graph g) { var e = $"pow(10,(-60+6*mod(floor(t),11))/20)*sin(2*PI*1000*t)"; return AudioSpec.Of("stereo", e, e); }
    public static AudioSpec Expr(params string[] e) => AudioSpec.Of(e.Length == 1 ? "mono" : e.Length == 2 ? "stereo" : e.Length == 6 ? "5.1" : "7.1", e);
    public static Func<Graph, AudioSpec> Both(string e) => _ => AudioSpec.Of("stereo", e, e);
    public static Func<Graph, AudioSpec> Noise(string color, double db, bool same = true) => g => new AudioSpec().Chain("stereo",
        same ? $"anoisesrc=color={color}:amplitude={N(Amp(db))}:sample_rate=48000:seed=7,aformat=channel_layouts=mono,pan=stereo|c0=c0|c1=c0"
             : $"anoisesrc=color={color}:amplitude={N(Amp(db))}:sample_rate=48000:seed=7[nl{g.Next}];anoisesrc=color={color}:amplitude={N(Amp(db))}:sample_rate=48000:seed=99[nr{g.Seq}];[nl{g.Seq}][nr{g.Seq}]join=inputs=2:channel_layout=stereo");
    public static ChanExpect[] Expect(string[] names, double[] f) => names.Select((n, i) => new ChanExpect(n, f[i], double.NaN)).ToArray();
    public static ChanExpect[] Stereo(double f, double db = double.NaN) => new[] { new ChanExpect("L", f, db), new ChanExpect("R", f, db) };
}
