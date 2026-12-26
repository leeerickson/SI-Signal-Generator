using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SignalGen.App;

/// <summary>The window: WebView2 showing the interface that UiServer serves on 127.0.0.1.</summary>
public sealed class MainForm : Form
{
    readonly WebView2 _web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(0x23, 0x21, 0x3d) };
    UiServer? _server;
    static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SI Signal Generator");

    public MainForm()
    {
        Text = "SI Signal Generator";
        BackColor = Color.FromArgb(0x23, 0x21, 0x3d);
        MinimumSize = new Size(1100, 700);
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1600, 1000);
        Size = new Size(Math.Min(1500, wa.Width - 80), Math.Min(980, wa.Height - 80));
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        Controls.Add(_web);
        Load += async (_, _) => await StartAsync();
        FormClosed += (_, _) => _server?.Dispose();
    }

    async Task StartAsync()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(DataDir, "WebView2"));
            await _web.EnsureCoreWebView2Async(env);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show(this, "SI Signal Generator needs the Microsoft Edge WebView2 Runtime (part of Windows 10/11 updates).\n\nGet it from https://developer.microsoft.com/microsoft-edge/webview2/",
                "WebView2 Runtime missing", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }
        var core = _web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.NavigateToString("<html><body style='background:#23213d;color:#a9a5c4;font:15px Segoe UI;display:grid;place-items:center;height:95vh'>Starting SI Signal Generator…</body></html>");

        // unpack the bundled FFmpeg once per version
        await Task.Run(UnpackFfmpeg);

        _server = new UiServer
        {
            HostName = "windows",
            PickFile = PickAsync,
        };
        // links that leave the app (help pages) open in the browser
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri) { UseShellExecute = true }); } catch { }
        };
        core.Navigate(_server.Url);
    }

    static void UnpackFfmpeg()
    {
        using var s = typeof(MainForm).Assembly.GetManifestResourceStream("ffmpeg-bundle.zip");
        if (s == null) return; // not bundled: FFmpeg next to the exe or on PATH is used
        var ms = new MemoryStream(); s.CopyTo(ms);
        var hash = Convert.ToHexString(SHA256.HashData(ms.ToArray()))[..12];
        var dir = Path.Combine(DataDir, "ffmpeg-" + hash);
        if (!File.Exists(Path.Combine(dir, "ffprobe.exe")))
        {
            var tmp = dir + ".part";
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            ms.Position = 0;
            ZipFile.ExtractToDirectory(ms, tmp);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.Move(tmp, dir);
            // older unpacked versions
            foreach (var old in Directory.GetDirectories(DataDir, "ffmpeg-*"))
                if (!string.Equals(old, dir, StringComparison.OrdinalIgnoreCase)) try { Directory.Delete(old, true); } catch { }
        }
        Ffmpeg.BundledDir = dir;
    }

    const string Kinds = "Transport stream|*.ts;*.m2ts;*.mts|MP4, MOV, MKV, MXF|*.mp4;*.mov;*.mkv;*.mxf|All files|*.*";

    Task<string?> PickAsync(string kind, string name)
    {
        var tcs = new TaskCompletionSource<string?>();
        BeginInvoke(() =>
        {
            try
            {
                using FileDialog dlg = kind == "save"
                    ? new SaveFileDialog { Title = "Save the test signal", FileName = name, DefaultExt = "ts", Filter = "Transport stream|*.ts|MP4|*.mp4|QuickTime|*.mov|Matroska|*.mkv|MXF|*.mxf" }
                    : new OpenFileDialog { Title = "Pick a recording to check", Filter = Kinds };
                tcs.SetResult(dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileName : null);
            }
            catch (Exception e) { tcs.TrySetException(e); }
        });
        return tcs.Task;
    }
}
