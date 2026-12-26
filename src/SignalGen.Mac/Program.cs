using System.Diagnostics;
using Photino.NET;

namespace SignalGen.Mac;

/// <summary>
/// macOS shell: a native WebKit window (Photino) showing the interface that UiServer serves on 127.0.0.1,
/// the same pages the Windows app shows in WebView2. FFmpeg and ffprobe (with SRT) sit in the app's
/// Contents/Resources folder.
/// </summary>
static class Program
{
    static PhotinoWindow? _win;

    [STAThread]
    static void Main(string[] args)
    {
        // "SI Signal Generator.app/Contents/MacOS/SISignalGenerator" -> look in "Contents/Resources" first
        var res = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources"));
        if (File.Exists(Path.Combine(res, "ffprobe"))) Ffmpeg.BundledDir = res;

        using var server = new UiServer
        {
            HostName = "mac",
            PickFile = PickAsync,
            Reveal = Open,
        };

        _win = new PhotinoWindow()
            .SetTitle("SI Signal Generator")
            .SetUseOsDefaultSize(false)
            .SetSize(1440, 920)
            .SetMinSize(1100, 700)
            .Center()
            .SetResizable(true)
            .SetContextMenuEnabled(false)
            .SetDevToolsEnabled(Environment.GetEnvironmentVariable("SIGNALGEN_DEVTOOLS") == "1")
            .Load(new Uri(server.Url));
        var icon = Path.Combine(res, "SISignalGenerator.icns");
        if (File.Exists(icon)) _win.SetIconFile(icon);
        _win.WaitForClose();
    }

    static async Task<string?> PickAsync(string kind, string name)
    {
        if (_win == null) return null;
        try
        {
            if (kind == "save")
            {
                var f = await _win.ShowSaveFileAsync("Save the test signal", null, new[] { ("Transport stream", new[] { "ts" }), ("Other video files", new[] { "mp4", "mov", "mkv", "mxf" }) });
                if (string.IsNullOrEmpty(f)) return null;
                return Path.HasExtension(f) ? f : f + ".ts";
            }
            var r = await _win.ShowOpenFileAsync("Pick a recording to check", null, false, new[] { ("Video files", new[] { "ts", "m2ts", "mts", "mp4", "mov", "mkv", "mxf" }), ("All files", new[] { "*" }) });
            return r is { Length: > 0 } ? r[0] : null;
        }
        catch { return null; }
    }

    static void Open(string path)
    {
        try
        {
            var psi = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
            psi.ArgumentList.Add(path);
            Process.Start(psi);
        }
        catch { }
    }
}
