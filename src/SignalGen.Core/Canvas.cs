using System.Text;

namespace SignalGen;

/// <summary>One colour as 10-bit narrow-range code values.</summary>
public readonly record struct Yuv(int Y, int U, int V)
{
    public static readonly Yuv Black = new(64, 512, 512);
    public static Yuv Gray(double pct) => new((int)Math.Round(64 + 876 * pct / 100), 512, 512);
}

public enum Matrix { Bt601, Bt709, Bt2020 }

/// <summary>
/// A 10-bit 4:4:4 Y'CbCr picture. Patterns are drawn straight in code values, so a bar that should be
/// 721/512/512 is exactly that: no RGB conversion or FFmpeg scaler stands between the standard and the encoder.
/// </summary>
public sealed class Canvas
{
    public readonly int W, H;
    public readonly ushort[] Y, U, V;
    public readonly Matrix M;

    public Canvas(int w, int h, Matrix m)
    {
        W = w; H = h; M = m;
        Y = new ushort[w * h]; U = new ushort[w * h]; V = new ushort[w * h];
        Clear(Yuv.Black);
    }

    public static (double kr, double kb) Coef(Matrix m) => m switch
    {
        Matrix.Bt601 => (0.299, 0.114),
        Matrix.Bt2020 => (0.2627, 0.0593),
        _ => (0.2126, 0.0722),
    };

    /// <summary>Non-linear R'G'B' (0..1, may go outside) to narrow-range 10-bit code values.</summary>
    public static Yuv FromRgb(double r, double g, double b, Matrix m)
    {
        var (kr, kb) = Coef(m);
        double y = kr * r + (1 - kr - kb) * g + kb * b;
        double u = (b - y) / (2 * (1 - kb)), v = (r - y) / (2 * (1 - kr));
        return new Yuv(Clip(64 + 876 * y), Clip(512 + 896 * u), Clip(512 + 896 * v));
    }

    public Yuv Rgb(double r, double g, double b) => FromRgb(r, g, b, M);

    static int Clip(double v) => Math.Clamp((int)Math.Round(v), 4, 1019);

    public void Clear(Yuv c) { Array.Fill(Y, (ushort)c.Y); Array.Fill(U, (ushort)c.U); Array.Fill(V, (ushort)c.V); }

    public void Set(int x, int y, Yuv c)
    {
        if ((uint)x >= (uint)W || (uint)y >= (uint)H) return;
        int i = y * W + x; Y[i] = (ushort)c.Y; U[i] = (ushort)c.U; V[i] = (ushort)c.V;
    }

    /// <summary>Filled box; edges are rounded from fractions so neighbouring boxes always meet.</summary>
    public void Rect(double x0, double y0, double x1, double y1, Yuv c)
    {
        int a = Math.Max(0, (int)Math.Round(x0)), b = Math.Min(W, (int)Math.Round(x1));
        int t = Math.Max(0, (int)Math.Round(y0)), e = Math.Min(H, (int)Math.Round(y1));
        for (int y = t; y < e; y++)
            for (int x = a; x < b; x++) { int i = y * W + x; Y[i] = (ushort)c.Y; U[i] = (ushort)c.U; V[i] = (ushort)c.V; }
    }

    public void Frame(double x0, double y0, double x1, double y1, double th, Yuv c)
    {
        Rect(x0, y0, x1, y0 + th, c); Rect(x0, y1 - th, x1, y1, c);
        Rect(x0, y0, x0 + th, y1, c); Rect(x1 - th, y0, x1, y1, c);
    }

    public void Shade(Func<int, int, Yuv> f) => Shade(0, 0, W, H, f);
    public void Shade(int x0, int y0, int x1, int y1, Func<int, int, Yuv> f)
    {
        Parallel.For(Math.Max(0, y0), Math.Min(H, y1), y => { for (int x = Math.Max(0, x0); x < Math.Min(W, x1); x++) Set(x, y, f(x, y)); });
    }

    void Blend(int x, int y, Yuv c, double a)
    {
        if (a <= 0 || (uint)x >= (uint)W || (uint)y >= (uint)H) return;
        if (a > 1) a = 1;
        int i = y * W + x;
        Y[i] = (ushort)Math.Round(Y[i] + (c.Y - Y[i]) * a);
        U[i] = (ushort)Math.Round(U[i] + (c.U - U[i]) * a);
        V[i] = (ushort)Math.Round(V[i] + (c.V - V[i]) * a);
    }

    /// <summary>Anti-aliased ring.</summary>
    public void Circle(double cx, double cy, double r, double th, Yuv c)
    {
        for (int y = (int)(cy - r - th); y <= cy + r + th; y++)
            for (int x = (int)(cx - r - th); x <= cx + r + th; x++)
            {
                double d = Math.Abs(Math.Sqrt((x + .5 - cx) * (x + .5 - cx) + (y + .5 - cy) * (y + .5 - cy)) - r);
                Blend(x, y, c, th / 2 + .5 - d);
            }
    }

    public void Disc(double cx, double cy, double r, Yuv c)
    {
        for (int y = (int)(cy - r - 1); y <= cy + r + 1; y++)
            for (int x = (int)(cx - r - 1); x <= cx + r + 1; x++)
                Blend(x, y, c, r + .5 - Math.Sqrt((x + .5 - cx) * (x + .5 - cx) + (y + .5 - cy) * (y + .5 - cy)));
    }

    public void Line(double x0, double y0, double x1, double y1, double th, Yuv c)
    {
        double dx = x1 - x0, dy = y1 - y0, len2 = dx * dx + dy * dy;
        for (int y = (int)(Math.Min(y0, y1) - th - 1); y <= Math.Max(y0, y1) + th + 1; y++)
            for (int x = (int)(Math.Min(x0, x1) - th - 1); x <= Math.Max(x0, x1) + th + 1; x++)
            {
                double t = len2 == 0 ? 0 : Math.Clamp(((x + .5 - x0) * dx + (y + .5 - y0) * dy) / len2, 0, 1);
                double ex = x + .5 - x0 - t * dx, ey = y + .5 - y0 - t * dy;
                Blend(x, y, c, th / 2 + .5 - Math.Sqrt(ex * ex + ey * ey));
            }
    }

    /// <summary>Writes a single-frame 10-bit 4:4:4 .y4m that FFmpeg's movie source loops.</summary>
    public void WriteY4m(string path, string fps)
    {
        using var f = File.Create(path);
        f.Write(Encoding.ASCII.GetBytes($"YUV4MPEG2 W{W} H{H} F{fps.Replace('/', ':')}{(fps.Contains('/') ? "" : ":1")} Ip A1:1 C444p10 XYSCSS=444P10\nFRAME\n"));
        foreach (var p in new[] { Y, U, V })
        {
            var b = new byte[p.Length * 2];
            Buffer.BlockCopy(p, 0, b, 0, b.Length); // little endian on every platform we ship
            f.Write(b);
        }
    }
}
