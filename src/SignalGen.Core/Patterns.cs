namespace SignalGen;

/// <summary>Every still test picture, drawn in exact 10-bit code values.</summary>
public static class Patterns
{
    static readonly (int r, int g, int b)[] BarOrder = { (1, 1, 1), (1, 1, 0), (0, 1, 1), (0, 1, 0), (1, 0, 1), (1, 0, 0), (0, 0, 1) };

    public static readonly Dictionary<string, Action<Canvas>> All = new()
    {
        ["rp219"] = Rp219,
        ["bars75"] = c => EbuBars(c, .75, 1),
        ["bars100"] = c => EbuBars(c, 1, 1),
        ["bars75w75"] = c => EbuBars(c, .75, .75),
        ["smpte-sd"] = SmpteSd,
        ["bars-red"] = c => { EbuBars(c, .75, .75); c.Rect(0, c.H / 2.0, c.W, c.H, c.Rgb(.75, 0, 0)); },
        ["bars-rev"] = c => { EbuBars(c, .75, .75); for (int i = 0; i < 8; i++) { double k = i == 0 ? 0 : .75; var b = i == 0 ? (0, 0, 0) : BarOrder[7 - i]; c.Rect(c.W * i / 8.0, c.H / 2.0, c.W * (i + 1) / 8.0, c.H, c.Rgb(b.Item1 * k, b.Item2 * k, b.Item3 * k)); } },
        ["hlg-bars"] = c => HdrBars(c, false),
        ["pq-bars"] = c => HdrBars(c, true),
        ["pq-steps"] = PqSteps,
        ["hlg-steps"] = c => StepsFrom(c, new double[] { 0, 5, 10, 22, 38, 50, 58, 75, 85, 95, 100, 109 }),
        ["gamut2020"] = Gamut2020,
        ["pluge"] = Pluge,
        ["near-black"] = c => { for (int i = 0; i < 10; i++) c.Rect(c.W * (.05 + .09 * i), c.H * .25, c.W * (.05 + .09 * i + .075), c.H * .75, Yuv.Gray(i < 2 ? -4 + 2 * i : i - 1)); },
        ["near-white"] = c => { c.Clear(Yuv.Gray(100)); for (int i = 0; i < 10; i++) c.Rect(c.W * (.05 + .09 * i), c.H * .25, c.W * (.05 + .09 * i + .075), c.H * .75, Yuv.Gray(92 + i * 1.8)); },
        ["excursion"] = c => { c.Clear(new(64, 512, 512)); int[] v = { 4, 32, 64, 96, 502, 908, 940, 972, 1019 }; for (int i = 0; i < 9; i++) c.Rect(c.W * i / 9.0, c.H * .2, c.W * (i + 1) / 9.0, c.H * .8, new(v[i], 512, 512)); },
        ["ramp-h"] = c => c.Shade((x, y) => new(64 + (int)Math.Round(876.0 * x / (c.W - 1)), 512, 512)),
        ["ramp-v"] = c => c.Shade((x, y) => new(64 + (int)Math.Round(876.0 * y / (c.H - 1)), 512, 512)),
        ["ramp-shallow"] = c => c.Shade((x, y) => new(180 + (int)Math.Round(60.0 * x / (c.W - 1)), 512, 512)),
        ["ramp-dark"] = c => c.Shade((x, y) => { double d = Math.Sqrt(Math.Pow((x - c.W / 2.0) / c.W, 2) + Math.Pow((y - c.H / 2.0) / c.H, 2)); return new(64 + (int)Math.Round(Math.Max(0, 1 - d * 1.5) * 150), 512, 512); }),
        ["ramp-rgb"] = c => c.Shade((x, y) => { double t = (double)x / (c.W - 1); int b = y * 7 / c.H; var k = BarOrder[b]; return c.Rgb(k.r * t, k.g * t, k.b * t); }),
        ["ramp-chroma"] = c => c.Shade((x, y) => { int d = (int)Math.Round(-448 + 896.0 * x / (c.W - 1)); return y < c.H / 2 ? new(502, 512 + d, 512) : new(502, 512, 512 + d); }),
        ["ramp-code"] = c => c.Shade((x, y) => new(4 + (int)Math.Round(1015.0 * x / (c.W - 1)), 512, 512)),
        ["steps-11"] = c => Steps(c, 11),
        ["steps-21"] = c => Steps(c, 21),
        ["steps-5"] = c => Steps(c, 5),
        ["steps-cross"] = c => { Steps(c, 11); for (int i = 0; i < 11; i++) c.Rect(c.W * i / 11.0, c.H / 2.0, c.W * (i + 1) / 11.0, c.H, Yuv.Gray(100 - i * 10)); },
        ["crosshatch"] = c => { double s = c.H / 18.0; for (int i = 0; i <= 32 * 2; i++) c.Rect(i * s, 0, i * s + 2, c.H, Yuv.Gray(100)); for (int i = 0; i <= 18; i++) c.Rect(0, i * s, c.W, i * s + 2, Yuv.Gray(100)); c.Frame(0, 0, c.W, c.H, 2, Yuv.Gray(100)); },
        ["crosshatch-circle"] = Geometry,
        ["dots"] = c => { double s = c.H / 18.0; for (double y = s / 2; y < c.H; y += s) for (double x = s / 2; x < c.W; x += s) c.Disc(x, y, Math.Max(1.2, c.H / 540.0), Yuv.Gray(100)); },
        ["border-1px"] = c => { c.Clear(Yuv.Gray(20)); var cols = new[] { Yuv.Gray(100), c.Rgb(1, 0, 0), c.Rgb(0, 1, 0), c.Rgb(0, 0, 1), Yuv.Gray(100) }; for (int i = 0; i < 5; i++) c.Frame(i * 2, i * 2, c.W - i * 2, c.H - i * 2, 2, cols[i]); c.Frame(0, 0, c.W, c.H, 1, Yuv.Gray(100)); Arrows(c); },
        ["safe-areas"] = SafeAreas,
        ["centre-cut"] = c => { SafeAreas(c); double w = c.H * 4 / 3.0, v = c.H * 9 / 16.0; c.Frame((c.W - w) / 2, 0, (c.W + w) / 2, c.H, 3, c.Rgb(1, .8, 0)); c.Frame((c.W - v) / 2, 0, (c.W + v) / 2, c.H, 3, c.Rgb(1, 0, 1)); c.Frame((c.W - c.H) / 2.0, 0, (c.W + c.H) / 2.0, c.H, 3, c.Rgb(0, 1, 1)); },
        ["siemens"] = c => { double cx = c.W / 2.0, cy = c.H / 2.0, r = c.H * .46; c.Clear(Yuv.Gray(50)); c.Shade((x, y) => { double dx = x + .5 - cx, dy = y + .5 - cy; if (dx * dx + dy * dy > r * r) return Yuv.Gray(50); return Yuv.Gray(50 + 50 * Math.Sin(Math.Atan2(dy, dx) * 72)); }); },
        ["wedges"] = c => { c.Clear(Yuv.Gray(50)); c.Shade((x, y) => { double u = (double)x / c.W; double f = .02 + .48 * u; return Yuv.Gray(50 + 50 * (y < c.H / 2 ? Math.Sign(Math.Sin(2 * Math.PI * f * y + .01)) : Math.Sign(Math.Sin(2 * Math.PI * (.02 * x + .24 * u * x) + .01)))); }); },
        ["checker-1"] = c => c.Shade((x, y) => Yuv.Gray(((x ^ y) & 1) * 100)),
        ["checker-2"] = c => c.Shade((x, y) => Yuv.Gray((((x >> 1) ^ (y >> 1)) & 1) * 100)),
        ["checker-8"] = c => c.Shade((x, y) => Yuv.Gray((((x >> 3) ^ (y >> 3)) & 1) * 100)),
        ["checker-8off"] = c => c.Shade((x, y) => Yuv.Gray(((((x + 4) >> 3) ^ ((y + 4) >> 3)) & 1) * 100)),
        ["checker-64"] = c => c.Shade((x, y) => Yuv.Gray((((x >> 6) ^ (y >> 6)) & 1) * 100)),
        ["checker-ansi"] = c => c.Shade((x, y) => Yuv.Gray(((x * 4 / c.W + y * 4 / c.H) & 1) * 100)),
        ["hlines-1"] = c => c.Shade((x, y) => Yuv.Gray((y & 1) * 100)),
        ["hlines-2"] = c => c.Shade((x, y) => Yuv.Gray(((y >> 1) & 1) * 100)),
        ["vlines-1"] = c => c.Shade((x, y) => Yuv.Gray((x & 1) * 100)),
        ["vlines-2"] = c => c.Shade((x, y) => Yuv.Gray(((x >> 1) & 1) * 100)),
        ["multiburst"] = c => { Multiburst(c, false); },
        ["multiburst-c"] = c => Multiburst(c, true),
        ["sweep-h"] = c => c.Shade((x, y) => Yuv.Gray(50 + 50 * Math.Cos(Math.PI * .5 * x * (double)x / c.W))),
        ["sweep-v"] = c => c.Shade((x, y) => Yuv.Gray(50 + 50 * Math.Cos(Math.PI * .5 * y * (double)y / c.H))),
        ["zone"] = c => c.Shade((x, y) => { double dx = x - c.W / 2.0, dy = y - c.H / 2.0; return Yuv.Gray(50 + 50 * Math.Cos(Math.PI * (dx * dx + dy * dy) / c.W)); }),
        ["zone-c"] = c => c.Shade((x, y) => { double dx = x - c.W / 2.0, dy = y - c.H / 2.0; double k = 300 * Math.Cos(Math.PI * (dx * dx + dy * dy) / (2.0 * c.W)); return new(502, 512 + (int)k, 512 - (int)k); }),
        ["chroma-420"] = c => c.Shade((x, y) => { int q = x * 3 / c.W; bool a = q == 0 ? (x & 1) == 0 : q == 1 ? (y & 1) == 0 : (x / 4 & 1) == 0; return a ? c.Rgb(.75, 0, 0) : c.Rgb(0, 0, .75); }),
        ["chroma-edge"] = c => { (double, double, double)[] a = { (1, 0, 0), (0, 0, 1), (0, 1, 0), (1, 0, 1), (0, 1, 1), (1, 1, 0) }; for (int i = 0; i < 6; i++) { var k = a[i]; var n = a[(i + 3) % 6]; c.Rect(c.W * i / 6.0, 0, c.W * (i + 1) / 6.0, c.H, c.Rgb(k.Item1 * .75, k.Item2 * .75, k.Item3 * .75)); double x0 = c.W * (i + .3) / 6.0; for (int j = 0; j < 9; j++) c.Rect(x0, c.H * (.1 + .09 * j), x0 + c.W * .066, c.H * (.1 + .09 * j) + 1 + j, c.Rgb(n.Item1 * .75, n.Item2 * .75, n.Item3 * .75)); } },
        ["matrix"] = c => { var p = new[] { (0.0, .75, 0.0), (.75, 0.0, .75), (.75, 0.0, 0.0), (0.0, .75, .75), (.8, .55, .45), (.5, .5, .5) }; for (int i = 0; i < 6; i++) c.Rect(c.W * (i % 3) / 3.0, c.H * (i / 3) / 2.0, c.W * (i % 3 + 1) / 3.0, c.H * (i / 3 + 1) / 2.0, c.Rgb(p[i].Item1, p[i].Item2, p[i].Item3)); },
        ["colorchecker"] = ColorChecker,
        ["skin"] = c => { (int, int, int)[] s = { (255, 224, 196), (241, 194, 164), (224, 172, 125), (198, 134, 90), (165, 104, 66), (141, 85, 50), (107, 62, 38), (72, 41, 26) }; for (int i = 0; i < 8; i++) for (int j = 0; j < 4; j++) { double k = 1 - j * .2; c.Rect(c.W * i / 8.0, c.H * j / 4.0, c.W * (i + 1) / 8.0, c.H * (j + 1) / 4.0, c.Rgb(s[i].Item1 / 255.0 * k, s[i].Item2 / 255.0 * k, s[i].Item3 / 255.0 * k)); } },
        ["patho-check"] = c => { c.Rect(0, 0, c.W, c.H / 2.0, new(0x198, 0x300, 0x300)); c.Rect(0, c.H / 2.0, c.W, c.H, new(0x110, 0x200, 0x200)); },
        ["patho-eq"] = c => c.Clear(new(0x198, 0x300, 0x300)),
        ["patho-pll"] = c => c.Clear(new(0x110, 0x200, 0x200)),
        ["window-10"] = c => Window(c, .10), ["window-25"] = c => Window(c, .25), ["window-50"] = c => Window(c, .50),
        ["needle"] = c => c.Rect(c.W * .5 - 2, c.H * .5 - 2, c.W * .5 + 2, c.H * .5 + 2, Yuv.Gray(100)),
        ["pulse-bar"] = c => { c.Rect(c.W * .55, 0, c.W * .85, c.H, Yuv.Gray(100)); foreach (var (cx, w) in new[] { (.1, 2.0), (.2, 4.0), (.3, 8.0), (.4, 40.0) }) c.Shade((int)(c.W * cx - w), 0, (int)(c.W * cx + w) + 1, c.H, (x, y) => Yuv.Gray(100 * Math.Pow(Math.Cos(Math.PI / 2 * Math.Clamp((x - c.W * cx) / w, -1, 1)), 2))); },
        ["quadrants"] = c => { var k = new[] { c.Rgb(.75, 0, 0), c.Rgb(0, .75, 0), c.Rgb(0, 0, .75), c.Rgb(.75, .75, 0) }; for (int i = 0; i < 4; i++) c.Rect(c.W * (i % 2) / 2.0, c.H * (i / 2) / 2.0, c.W * (i % 2 + 1) / 2.0, c.H * (i / 2 + 1) / 2.0, k[i]); },
        ["f-black"] = c => c.Clear(Yuv.Black), ["f-white"] = c => c.Clear(Yuv.Gray(100)), ["f-gray50"] = c => c.Clear(Yuv.Gray(50)), ["f-gray18"] = c => c.Clear(Yuv.Gray(18)),
        ["f-red"] = c => c.Clear(c.Rgb(1, 0, 0)), ["f-green"] = c => c.Clear(c.Rgb(0, 1, 0)), ["f-blue"] = c => c.Clear(c.Rgb(0, 0, 1)),
        ["f-cyan"] = c => c.Clear(c.Rgb(0, 1, 1)), ["f-magenta"] = c => c.Clear(c.Rgb(1, 0, 1)), ["f-yellow"] = c => c.Clear(c.Rgb(1, 1, 0)),
        ["f-saturated"] = c => c.Clear(c.Rgb(.75, 0, 0)),
        ["studio"] = Studio,
        ["graph-thin"] = c => { c.Clear(Yuv.Gray(12)); for (int i = 1; i <= 8; i++) { double y = c.H * (.1 + .09 * i); c.Rect(c.W * .06, y, c.W * .48, y + i, Yuv.Gray(100)); c.Rect(c.W * .52, y, c.W * .94, y + i, c.Rgb(1, .15, .15)); } for (int i = 1; i <= 20; i++) c.Line(c.W * .06, c.H * .95, c.W * (.06 + .045 * i), c.H * .84, 1.4, Yuv.Gray(90)); },
        ["graph-grad"] = c => c.Shade((x, y) => { double t = (x / (double)c.W + y / (double)c.H) / 2; return c.Rgb(.05 + .12 * t, .08 + .1 * t, .30 + .25 * t); }),
        ["graph-table"] = Table,
        ["graph-redblue"] = c => { c.Clear(c.Rgb(0, 0, .6)); },
        ["graph-chart"] = c => { c.Clear(c.Rgb(.06, .07, .15)); (double, double, double)[] p = { (.3, .8, 1), (1, .5, .3), (.4, .9, .5), (.9, .8, .3), (.8, .4, .9) }; for (int i = 0; i < 12; i++) { double h = .15 + .5 * Math.Abs(Math.Sin(i * 1.3 + 1)); var k = p[i % 5]; c.Rect(c.W * (.08 + .072 * i), c.H * (.85 - h), c.W * (.08 + .072 * i + .05), c.H * .85, c.Rgb(k.Item1, k.Item2, k.Item3)); } c.Rect(c.W * .06, c.H * .85, c.W * .94, c.H * .85 + 2, Yuv.Gray(90)); for (int i = 1; i < 6; i++) c.Rect(c.W * .06, c.H * (.85 - .12 * i), c.W * .94, c.H * (.85 - .12 * i) + 1, Yuv.Gray(35)); },
    };

    public static Canvas Render(string id, int w, int h, Matrix m)
    {
        var c = new Canvas(w, h, m);
        All[id](c);
        return c;
    }

    static void EbuBars(Canvas c, double k, double white)
    {
        for (int i = 0; i < 8; i++)
        {
            var b = i < 7 ? BarOrder[i] : (0, 0, 0); double v = i == 0 ? white : k;
            c.Rect(c.W * i / 8.0, 0, c.W * (i + 1) / 8.0, c.H, c.Rgb(b.Item1 * v, b.Item2 * v, b.Item3 * v));
        }
    }

    /// <summary>SMPTE RP 219-1 HD bars, column edges as published for 1920 samples.</summary>
    static void Rp219(Canvas c)
    {
        double S = c.W / 1920.0, H = c.H;
        double[] x = { 240, 446, 652, 858, 1062, 1268, 1474, 1680 };
        double y1 = H * 7 / 12, y2 = H * 8 / 12, y3 = H * 9 / 12;
        c.Rect(0, 0, c.W, y1, Yuv.Gray(40));
        for (int i = 0; i < 7; i++) c.Rect(x[i] * S, 0, x[i + 1] * S, y1, c.Rgb(BarOrder[i].r * .75, BarOrder[i].g * .75, BarOrder[i].b * .75));
        c.Rect(0, y1, 240 * S, y2, c.Rgb(0, 1, 1));
        c.Rect(240 * S, y1, 446 * S, y2, Yuv.Gray(100));
        c.Rect(446 * S, y1, 1680 * S, y2, Yuv.Gray(75));
        c.Rect(1680 * S, y1, c.W, y2, c.Rgb(0, 0, 1));
        c.Rect(0, y2, 240 * S, y3, c.Rgb(1, 1, 0));
        c.Rect(240 * S, y2, 446 * S, y3, Yuv.Black);
        int r0 = (int)Math.Round(446 * S), r1 = (int)Math.Round(1474 * S);
        c.Shade(r0, (int)Math.Round(y2), r1, (int)Math.Round(y3), (px, _) => Yuv.Gray(100.0 * (px - r0) / (r1 - r0 - 1)));
        c.Rect(1474 * S, y2, 1680 * S, y3, Yuv.Gray(100));
        c.Rect(1680 * S, y2, c.W, y3, c.Rgb(1, 0, 0));
        double[] e = { 0, 240, 549, 960, 1131, 1200, 1268, 1337, 1405, 1474, 1680, 1920 };
        double[] v = { 15, 0, 100, 0, -2, 0, 2, 0, 4, 0, 15 };
        for (int i = 0; i < v.Length; i++) c.Rect(e[i] * S, y3, e[i + 1] * S, H, Yuv.Gray(v[i]));
    }

    static void SmpteSd(Canvas c)
    {
        double w = c.W / 7.0, H = c.H; var o = BarOrder;
        for (int i = 0; i < 7; i++)
        {
            c.Rect(i * w, 0, (i + 1) * w, H * 2 / 3, c.Rgb(o[i].r * .75, o[i].g * .75, o[i].b * .75));
            var b = (i & 1) == 1 ? (0, 0, 0) : o[6 - i];
            c.Rect(i * w, H * 2 / 3, (i + 1) * w, H * 3 / 4, c.Rgb(b.Item1 * .75, b.Item2 * .75, b.Item3 * .75));
        }
        double q = c.W * 5 / 28.0;
        c.Rect(0, H * .75, q, H, new(244, 612, 395));            // -I
        c.Rect(q, H * .75, 2 * q, H, Yuv.Gray(100));
        c.Rect(2 * q, H * .75, 3 * q, H, new(141, 697, 606));    // +Q
        c.Rect(3 * q, H * .75, 5 * w, H, Yuv.Black);
        for (int i = 0; i < 3; i++) c.Rect(5 * w + i * w / 3, H * .75, 5 * w + (i + 1) * w / 3, H, Yuv.Gray(i == 0 ? -4 : i == 1 ? 0 : 4));
    }

    static double PqInv(double nits)
    {
        double m1 = 2610 / 16384.0, m2 = 2523 / 4096.0 * 128, c1 = 3424 / 4096.0, c2 = 2413 / 4096.0 * 32, c3 = 2392 / 4096.0 * 32;
        double y = Math.Pow(nits / 10000, m1); return Math.Pow((c1 + c2 * y) / (1 + c3 * y), m2);
    }
    static double HlgOetf(double e) => e <= 1 / 12.0 ? Math.Sqrt(3 * e) : 0.17883277 * Math.Log(12 * e - 0.28466892) + 0.55991073;

    /// <summary>HDR colour bars after the BT.2111 layout: 100 % row, main bars, steps, ramp, BT.709 colours and PLUGE.</summary>
    static void HdrBars(Canvas c, bool pq)
    {
        double S = c.W / 1920.0, H = c.H; double main = pq ? .58 : .75;
        double[] x = { 240, 446, 652, 858, 1062, 1268, 1474, 1680 };
        c.Rect(0, 0, c.W, H * 7 / 12, Yuv.Gray(40));
        for (int i = 0; i < 7; i++)
        {
            var b = BarOrder[i];
            c.Rect(x[i] * S, 0, x[i + 1] * S, H / 12, c.Rgb(b.r, b.g, b.b));
            c.Rect(x[i] * S, H / 12, x[i + 1] * S, H * 7 / 12, c.Rgb(b.r * main, b.g * main, b.b * main));
        }
        double[] st = { main * 100, -7, 0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 109, main * 100 };
        double[] ed = new double[16]; ed[0] = 0; ed[1] = 240; for (int i = 0; i < 13; i++) ed[2 + i] = 240 + 1440 * (i + 1) / 13.0; ed[15] = 1920;
        for (int i = 0; i < 15; i++) c.Rect(ed[i] * S, H * 7 / 12, ed[i + 1] * S, H * 8 / 12, Yuv.Gray(st[i]));
        int rx = (int)(240 * S);
        c.Rect(0, H * 8 / 12, rx, H * 9 / 12, Yuv.Black);
        c.Shade(rx, (int)Math.Round(H * 8 / 12), c.W, (int)Math.Round(H * 9 / 12), (px, _) => Yuv.Gray(-7 + 116.0 * (px - rx) / (c.W - rx - 1)));
        for (int i = 0; i < 7; i++)
        {
            var b = BarOrder[i]; double R = b.r, G = b.g, B = b.b; // linear BT.709 to linear BT.2020
            double r2 = .6274 * R + .3293 * G + .0433 * B, g2 = .0691 * R + .9195 * G + .0114 * B, b2 = .0164 * R + .0880 * G + .8956 * B;
            double Enc(double l) => pq ? PqInv(203 * l) : HlgOetf(.2645 * l);
            c.Rect(i * 100 * S, H * 9 / 12, (i + 1) * 100 * S, H, c.Rgb(Enc(r2), Enc(g2), Enc(b2)));
        }
        double[] pe = { 700, 1000, 1070, 1140, 1210, 1280, 1350, 1500, 1920 }; double[] pv = { 0, -2, 0, 2, 0, 4, 0, main * 100 };
        for (int i = 0; i < 8; i++) c.Rect(pe[i] * S, H * 9 / 12, pe[i + 1] * S, H, Yuv.Gray(pv[i]));
    }

    public static readonly int[] PqNits = { 0, 1, 5, 10, 50, 100, 203, 400, 600, 1000, 2000, 4000 };
    static void PqSteps(Canvas c) => StepsFrom(c, PqNits.Select(n => n == 0 ? 0 : PqInv(n) * 100).ToArray());
    static void StepsFrom(Canvas c, double[] pct) { for (int i = 0; i < pct.Length; i++) c.Rect(c.W * i / (double)pct.Length, c.H * .2, c.W * (i + 1) / (double)pct.Length, c.H * .8, Yuv.Gray(pct[i])); }
    static void Steps(Canvas c, int n) { for (int i = 0; i < n; i++) c.Rect(c.W * i / (double)n, 0, c.W * (i + 1) / (double)n, c.H, Yuv.Gray(100.0 * i / (n - 1))); }

    static void Gamut2020(Canvas c)
    {
        // left half of each patch: BT.709 primary carried inside BT.2020; right half: the full BT.2020 primary
        c.Clear(Yuv.Gray(30));
        for (int i = 1; i < 7; i++)
        {
            var b = BarOrder[i]; double R = b.r, G = b.g, B = b.b;
            double r2 = .6274 * R + .3293 * G + .0433 * B, g2 = .0691 * R + .9195 * G + .0114 * B, b2 = .0164 * R + .0880 * G + .8956 * B;
            int k = i - 1; double x0 = c.W * (.06 + .3 * (k % 3)), y0 = c.H * (.14 + .4 * (k / 3)), w = c.W * .14, h = c.H * .34;
            double E(double l) => HlgOetf(.2645 * l);
            c.Rect(x0, y0, x0 + w, y0 + h, c.Rgb(E(r2), E(g2), E(b2))); c.Rect(x0 + w, y0, x0 + 2 * w, y0 + h, c.Rgb(E(R), E(G), E(B)));
        }
    }

    static void Pluge(Canvas c)
    {
        // three-bar PLUGE: below black, black, just above black, with a grey stack for white level
        double W = c.W, H = c.H;
        c.Rect(W * .15, H * .2, W * .20, H * .8, Yuv.Gray(-2)); c.Rect(W * .25, H * .2, W * .30, H * .8, Yuv.Gray(2)); c.Rect(W * .35, H * .2, W * .40, H * .8, Yuv.Gray(4));
        double[] g = { 100, 75, 50, 25 };
        for (int i = 0; i < 4; i++) c.Rect(W * .55, H * (.2 + .15 * i), W * .80, H * (.2 + .15 * (i + 1)), Yuv.Gray(g[i]));
    }

    static void Geometry(Canvas c)
    {
        c.Clear(Yuv.Gray(15)); double s = c.H / 12.0; var w = Yuv.Gray(85);
        double ox = (c.W / 2.0) % s;
        for (double x = ox; x < c.W; x += s) c.Rect(x - 1, 0, x + 1, c.H, Yuv.Gray(45));
        for (int i = 0; i <= 12; i++) c.Rect(0, i * s - 1, c.W, i * s + 1, Yuv.Gray(45));
        double th = Math.Max(2, c.H / 360.0);
        c.Circle(c.W / 2.0, c.H / 2.0, c.H * .46, th, w); c.Circle(c.W / 2.0, c.H / 2.0, c.H * .23, th, w);
        foreach (var (x, y) in new[] { (.0, .0), (1.0, .0), (.0, 1.0), (1.0, 1.0) }) c.Circle(c.H * .14 + x * (c.W - c.H * .28), c.H * .14 + y * (c.H * .72), c.H * .12, th, w);
        c.Line(0, 0, c.W, c.H, 1.5, Yuv.Gray(60)); c.Line(c.W, 0, 0, c.H, 1.5, Yuv.Gray(60));
        c.Frame(0, 0, c.W, c.H, 2, Yuv.Gray(100));
    }

    static void Arrows(Canvas c)
    {
        var w = Yuv.Gray(100); double k = c.H * .06, cx = c.W / 2.0, cy = c.H / 2.0;
        void A(double x, double y, double dx, double dy) { c.Line(x, y, x + dx * k, y + dy * k, 3, w); c.Line(x, y, x + (dx + dy) * k * .4, y + (dy + dx) * k * .4, 3, w); c.Line(x, y, x + (dx - dy) * k * .4, y + (dy - dx) * k * .4, 3, w); }
        A(cx, 12, 0, 1); A(cx, c.H - 12, 0, -1); A(12, cy, 1, 0); A(c.W - 12, cy, -1, 0);
    }

    static void SafeAreas(Canvas c)
    {
        c.Clear(Yuv.Gray(18));
        void F(double p, Yuv k) { double m = (1 - p) / 2; c.Frame(c.W * m, c.H * m, c.W * (1 - m), c.H * (1 - m), Math.Max(2, c.H / 360.0), k); }
        F(1, Yuv.Gray(100)); F(.93, c.Rgb(0, 1, .4)); F(.90, c.Rgb(1, .8, 0)); F(.80, c.Rgb(1, .2, .2));
        c.Line(c.W / 2.0 - 40, c.H / 2.0, c.W / 2.0 + 40, c.H / 2.0, 2, Yuv.Gray(100)); c.Line(c.W / 2.0, c.H / 2.0 - 40, c.W / 2.0, c.H / 2.0 + 40, 2, Yuv.Gray(100));
    }

    public static readonly double[] BurstCpp = { .02, .05, .10, .20, .30, .40, .50 }; // cycles per pixel
    static void Multiburst(Canvas c, bool chroma)
    {
        c.Clear(Yuv.Gray(50)); double w = c.W / 8.0;
        c.Rect(0, c.H * .1, w * .45, c.H * .9, Yuv.Gray(100)); c.Rect(w * .45, c.H * .1, w * .9, c.H * .9, Yuv.Black);
        for (int i = 0; i < 7; i++)
        {
            int x0 = (int)(w * (i + 1)), x1 = (int)(w * (i + 1.9)); double f = BurstCpp[i];
            c.Shade(x0, (int)(c.H * .1), x1, (int)(c.H * .9), (x, y) =>
            {
                double s = Math.Cos(2 * Math.PI * f * (x - x0));
                return chroma ? new(502, 512 + (int)(300 * s), 512 - (int)(300 * s)) : Yuv.Gray(50 + 50 * s);
            });
        }
    }

    static void Window(Canvas c, double area) { double k = Math.Sqrt(area) / 2; c.Rect(c.W * (.5 - k), c.H * (.5 - k), c.W * (.5 + k), c.H * (.5 + k), Yuv.Gray(100)); }

    static void ColorChecker(Canvas c)
    {
        int[] v = { 0x735244, 0xc29682, 0x627a9d, 0x576c43, 0x8580b1, 0x67bdaa, 0xd67e2c, 0x505ba6, 0xc15a63, 0x5e3c6c, 0x9dbc40, 0xe0a32e, 0x383d96, 0x469449, 0xaf363c, 0xe7c71f, 0xbb5695, 0x0885a1, 0xf3f3f2, 0xc8c8c8, 0xa0a0a0, 0x7a7a79, 0x555555, 0x343434 };
        c.Clear(Yuv.Gray(10)); double cw = c.W * .94 / 6, ch = c.H * .82 / 4;
        for (int i = 0; i < 24; i++) { double x = c.W * .03 + (i % 6) * cw, y = c.H * .09 + (i / 6) * ch; c.Rect(x + cw * .05, y + ch * .06, x + cw * .95, y + ch * .94, c.Rgb((v[i] >> 16) / 255.0, (v[i] >> 8 & 255) / 255.0, (v[i] & 255) / 255.0)); }
    }

    static void Table(Canvas c)
    {
        c.Clear(c.Rgb(.05, .07, .16)); int n = 9;
        for (int i = 0; i < n; i++) { double y = c.H * (.12 + .085 * i); c.Rect(c.W * .08, y, c.W * .92, y + c.H * .08, i == 0 ? c.Rgb(.1, .3, .7) : (i & 1) == 0 ? c.Rgb(.10, .13, .26) : c.Rgb(.14, .18, .34)); }
        foreach (var x in new[] { .08, .45, .62, .77, .92 }) c.Rect(c.W * x, c.H * .12, c.W * x + 1, c.H * .88, Yuv.Gray(45));
    }

    /// <summary>A plain studio-like backdrop for graphics tests: soft gradient, desk and a neutral figure.</summary>
    static void Studio(Canvas c)
    {
        c.Shade((x, y) => { double u = x / (double)c.W - .5, v = y / (double)c.H - .35; double g = Math.Exp(-(u * u * 5 + v * v * 6)); double s = .5 + .5 * Math.Sin(x * 24.0 / c.W); return c.Rgb(.10 + .16 * g + .02 * s, .14 + .22 * g + .02 * s, .26 + .32 * g + .03 * s); });
        double cx = c.W * .5, h = c.H;
        c.Disc(cx, h * .92, h * .34, c.Rgb(.16, .18, .28)); c.Rect(cx - h * .05, h * .48, cx + h * .05, h * .62, c.Rgb(.70, .50, .40)); c.Disc(cx, h * .40, h * .13, c.Rgb(.78, .57, .46));
        c.Rect(0, h * .82, c.W, h, c.Rgb(.12, .10, .14)); c.Rect(0, h * .82, c.W, h * .828, c.Rgb(.75, .55, .30));
    }
}
