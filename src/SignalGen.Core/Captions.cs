using System.Diagnostics;

namespace SignalGen;

/// <summary>
/// CEA-608 captions. FFmpeg can't make them from nothing, but it carries them from a decoded picture to the encoder,
/// so a one-minute black MPEG-2 clip is built with ATSC A/53 caption data in every frame and used as the base layer.
/// </summary>
public static class Captions
{
    static byte Par(int b) { b &= 0x7f; int n = 0; for (int i = 0; i < 7; i++) n += b >> i & 1; return (byte)((n & 1) == 0 ? b | 0x80 : b); }

    public static readonly string[] Lines =
    {
        "SI SIGNAL GENERATOR", "CAPTION TEST LINE TWO", "THE QUICK BROWN FOX", "JUMPS OVER THE LAZY DOG",
        "0123456789 $ & ( ) ?", "ARE YOU STILL READING?", "CAPTIONS ARE PASSING", "THIS LINE ENDS THE LOOP",
    };

    /// <summary>Byte pairs for one minute, one pair per 1/29.97 s.</summary>
    public static List<(byte, byte)> Pairs(string style, int count)
    {
        int f = style == "cc3" ? 1 : 0;                       // field 2 uses 0x15 for its control codes
        int misc = f == 1 ? 0x15 : 0x14;
        var o = new List<(byte, byte)>();
        void Ctl(int a, int b) { o.Add((Par(a), Par(b))); o.Add((Par(a), Par(b))); }
        void Txt(string s) { for (int i = 0; i < s.Length; i += 2) o.Add((Par(s[i]), Par(i + 1 < s.Length ? s[i + 1] : 0))); }
        void Wait(int until) { while (o.Count < until) o.Add((0x80, 0x80)); }
        int n = 0;
        while (o.Count < count - 90)
        {
            string a = Lines[n % 8], b = Lines[(n + 1) % 8]; int start = o.Count;
            switch (style)
            {
                case "rollup":
                    Ctl(misc, 0x26); Ctl(misc, 0x2d); Ctl(0x14, 0x70); Txt(a); n++; Wait(start + 60); break;
                case "painton":
                    Ctl(misc, 0x29); Ctl(misc, 0x2c); Ctl(0x14, 0x50); Txt(a); Ctl(0x14, 0x70); Txt(b); n += 2; Wait(start + 90); break;
                default: // pop-on, also for CC3 and the dense test
                    Ctl(misc, 0x20); Ctl(misc, 0x2e); Ctl(0x14, 0x50); Txt(a); Ctl(0x14, 0x70); Txt(b); Ctl(misc, 0x2f); n += 2; Wait(start + (style == "dense" ? 32 : 90)); break;
            }
        }
        Ctl(misc, 0x2c); Wait(count);
        return o.Take(count).ToList();
    }

    public static void WriteSeed(string path, string style, string fps)
    {
        // older versions drop the caption data without a word, and the test would then blame the path
        if (System.Text.RegularExpressions.Regex.Match(Ffmpeg.Version(), @"^ffmpeg version n?(\d+)\.") is { Success: true } old && int.Parse(old.Groups[1].Value) < 7)
            throw new InvalidOperationException($"This FFmpeg is too old for caption tests: it drops the captions ({Ffmpeg.Version()}). Use the copy that comes with the app.");
        double r = Settings.Rate(fps); int frames = (int)Math.Round(r * 60);
        var dir = Path.GetDirectoryName(path)!; string es = Path.Combine(dir, "cc0.m2v"), es2 = Path.Combine(dir, "cc1.m2v");
        Ffmpeg.Run("-y", "-v", "error", "-f", "lavfi", "-i", $"color=black:s=128x96:r={fps}", "-frames:v", frames.ToString(), "-c:v", "mpeg2video", "-bf", "0", "-g", "15", "-strict", "-1", "-f", "mpeg2video", es);
        var d = File.ReadAllBytes(es);
        // at 50/60 fps field 1 and field 2 bytes alternate between frames; slower rates carry both in each frame
        bool alt = r > 31; double perFrame = 29.97 / r;
        var pairs = Pairs(style, 1800); int field2 = style == "cc3" ? 1 : 0;
        using var o = File.Create(es2);
        int pic = 0, last = 0;
        for (int i = 0; i + 3 < d.Length; i++)
        {
            if (d[i] != 0 || d[i + 1] != 0 || d[i + 2] != 1 || d[i + 3] != 1) continue; // first slice of a picture
            o.Write(d, last, i - last); last = i;
            int count = Math.Clamp((int)Math.Round(600 / r), 2, 31);
            var u = new List<byte> { 0, 0, 1, 0xB2, 0x47, 0x41, 0x39, 0x34, 3, (byte)(0xC0 | count), 0xFF };
            var ps = new List<(int f, byte a, byte b)>();
            if (alt)
            {
                int k = (int)(pic * perFrame), prev = (int)((pic - 1) * perFrame - 1e-9); bool fresh = pic == 0 || k != prev;
                int fld = fresh ? 0 : 1; var v = fld == field2 && k < pairs.Count ? pairs[k] : ((byte)0x80, (byte)0x80);
                ps.Add((fld, v.Item1, v.Item2));
            }
            else
            {
                int k0 = (int)Math.Round(pic * perFrame), k1 = (int)Math.Round((pic + 1) * perFrame);
                for (int k = k0; k < k1; k++) for (int f = 0; f < 2; f++) { var v = f == field2 && k < pairs.Count ? pairs[k] : ((byte)0x80, (byte)0x80); ps.Add((f, v.Item1, v.Item2)); }
            }
            for (int k = 0; k < count; k++)
                if (k < ps.Count) { u.Add((byte)(0xFC | ps[k].f)); u.Add(ps[k].a); u.Add(ps[k].b); }
                else { u.Add(0xFA); u.Add(0); u.Add(0); }
            u.Add(0xFF);
            o.Write(u.ToArray()); pic++;
            // skip the picture's remaining slices (0x02..0xAF); the next slice 1 belongs to the next picture
            i += 3;
        }
        o.Write(d, last, d.Length - last); o.Close();
        Ffmpeg.Run("-y", "-v", "error", "-f", "mpegvideo", "-framerate", fps, "-i", es2, "-c", "copy", "-bsf:v", $"setts=pts=N:dts=N:duration=1:time_base=1/({fps})".Replace("1/(30000/1001)", "1001/30000").Replace("1/(60000/1001)", "1001/60000").Replace("1/(24000/1001)", "1001/24000").Replace("(", "").Replace(")", ""), path);
        File.Delete(es); File.Delete(es2);
    }
}
