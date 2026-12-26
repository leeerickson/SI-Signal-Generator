using System.Diagnostics;
using System.Text;

namespace SignalGen;

/// <summary>Finds the bundled FFmpeg and runs it.</summary>
public static class Ffmpeg
{
    static string? _ffmpeg, _ffprobe;
    /// <summary>Folder searched first: set by the apps after they unpack or locate their own copy.</summary>
    public static string? BundledDir { get; set; }
    public static string FfmpegPath => _ffmpeg ??= Find("ffmpeg");
    public static string FfprobePath => _ffprobe ??= Find("ffprobe");

    static string Find(string name)
    {
        string exe = OperatingSystem.IsWindows() ? name + ".exe" : name;
        var env = Environment.GetEnvironmentVariable(name == "ffmpeg" ? "SIGNALGEN_FFMPEG" : "SIGNALGEN_FFPROBE");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
        var dirs = new List<string>();
        if (BundledDir != null) dirs.Add(BundledDir);
        dirs.Add(AppContext.BaseDirectory);
        dirs.Add(Path.Combine(AppContext.BaseDirectory, "ffmpeg"));
        dirs.Add(Path.Combine(AppContext.BaseDirectory, "..", "Resources")); // macOS .app bundle
        dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Where(d => d.Trim() != ""));
        foreach (var d in dirs) { var p = Path.Combine(d, exe); if (File.Exists(p)) return Path.GetFullPath(p); }
        return exe;
    }

    public static Process Start(IEnumerable<string> args, string? workDir = null)
    {
        var psi = new ProcessStartInfo(FfmpegPath)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            UseShellExecute = false, CreateNoWindow = true, StandardErrorEncoding = Encoding.UTF8,
        };
        if (workDir != null) psi.WorkingDirectory = workDir;
        psi.ArgumentList.Add("-hide_banner");
        foreach (var a in args) psi.ArgumentList.Add(a);
        var p = new Process { StartInfo = psi };
        try { p.Start(); }
        catch (System.ComponentModel.Win32Exception e) { throw new InvalidOperationException($"FFmpeg could not start: {e.Message}. Put ffmpeg next to the app or on PATH."); }
        return p;
    }

    public static void Kill(Process? p) { try { if (p is { HasExited: false }) p.Kill(true); } catch { } }

    /// <summary>Runs to the end and returns stderr; throws when FFmpeg fails.</summary>
    public static string Run(params string[] args) => RunIn(null, args).err;
    public static (byte[] data, string err) RunIn(string? dir, string[] args, CancellationToken ct = default, bool check = true)
    {
        using var p = Start(args, dir); p.StandardInput.Close();
        using var reg = ct.Register(() => Kill(p));
        var ms = new MemoryStream(); var t = Task.Run(() => p.StandardOutput.BaseStream.CopyTo(ms));
        var err = p.StandardError.ReadToEnd(); t.Wait(); p.WaitForExit(); ct.ThrowIfCancellationRequested();
        if (check && p.ExitCode != 0) throw new InvalidOperationException("FFmpeg failed: " + string.Join(" / ", err.Split('\n').Where(l => l.Trim() != "").TakeLast(4)));
        return (ms.ToArray(), err);
    }

    public static string Version()
    {
        try { using var p = Start(new[] { "-version" }); var s = p.StandardOutput.ReadLine() ?? ""; p.StandardOutput.ReadToEnd(); return s.Split(" Copyright")[0]; }
        catch (Exception e) { return e.Message; }
    }

    static readonly Dictionary<string, bool> Tested = new();
    /// <summary>True when a graphics-card encoder really works on this machine (one short trial encode).</summary>
    public static bool EncoderWorks(string name)
    {
        lock (Tested)
        {
            if (Tested.TryGetValue(name, out var ok)) return ok;
            try { RunIn(null, new[] { "-v", "error", "-f", "lavfi", "-i", "color=s=640x360:r=30:d=0.3", "-pix_fmt", "yuv420p", "-c:v", name, "-f", "null", "-" }); ok = true; } catch { ok = false; }
            return Tested[name] = ok;
        }
    }
}
