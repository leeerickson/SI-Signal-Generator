namespace SignalGen;

public sealed class RunRequest
{
    public int[] Tests { get; set; } = Array.Empty<int>();
    public double Seconds { get; set; } = 20;
    public string Name { get; set; } = "";
    /// <summary>none = only send; loop = through SRT on this computer; url = read the far end back from an address.</summary>
    public string Check { get; set; } = "none";
    public string CheckUrl { get; set; } = "";
    public string Passphrase { get; set; } = "";
}

/// <summary>Steps through a list of tests, and optionally checks each one as it arrives.</summary>
public sealed class AutoRun : IDisposable
{
    readonly CancellationTokenSource _cts = new(); public RunRequest Req { get; } public int Index { get; private set; } = -1; public bool Running { get; private set; } = true; public DateTime Started { get; } = DateTime.Now;
    public List<CheckResult?> Results { get; } = new(); public string? Error { get; private set; } public string Stage { get; private set; } = ""; readonly Settings _s; public SendSession? Session { get; private set; }
    public AutoRun(RunRequest r, Settings s) { Req = r; _s = s; if (r.Tests.Length == 0) throw new InvalidOperationException("Pick at least one test."); if (r.Check == "url" && r.CheckUrl.Trim() == "") throw new InvalidOperationException("Enter the address to read back from."); if (r.Check != "loop" && s.Proto == "file") throw new InvalidOperationException("An automatic run needs a live destination, not a file."); _ = Task.Run(Go); }

    async Task Go()
    {
        try
        {
            if (Req.Check != "loop") { Session = new SendSession(_s); }
            for (int i = 0; i < Req.Tests.Length && !_cts.IsCancellationRequested; i++)
            {
                Index = i; var t = Catalog.Get(Req.Tests[i]); if (t == null) { Results.Add(null); continue; } Stage = "Sending"; var t0 = DateTime.UtcNow;
                if (Req.Check == "loop") { Results.Add(await Loop(_s, t, Math.Max(4, Req.Seconds - 4), _cts.Token)); continue; }
                if (i == 0) Session!.Start(t); else Session!.Switch(t);
                if (Req.Check == "url") { await Task.Delay(4000, _cts.Token); var c = new Checker(); Stage = "Checking"; Results.Add(Want(t, await c.RunAsync(new CheckRequest { Url = Req.CheckUrl, Seconds = Math.Max(4, Req.Seconds - 6), Passphrase = Req.Passphrase, Latency = _s.Latency, LineUp = _s.LineUp }, _cts.Token))); }
                else Results.Add(null);
                var left = Req.Seconds - (DateTime.UtcNow - t0).TotalSeconds; if (left > 0) await Task.Delay(TimeSpan.FromSeconds(left), _cts.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Error = e.Message; }
        finally { Session?.Dispose(); Running = false; Stage = ""; }
    }

    static CheckResult Want(TestDef t, CheckResult r)
    {
        if (r.Test != 0 && r.Test != t.Num) { r.Items.Insert(0, new() { Group = "Picture", Name = "Test on air", Value = $"{r.Test} {r.TestName}", Level = "warn", Note = $"Test {t.Num} was being sent. The path may be slower than the time per test." }); if (r.Level == "ok") { r.Level = "warn"; r.Verdict = "The far end showed another test"; } }
        if (r.Test == 0) { r.Test = t.Num; r.TestName = t.Name; } return r;
    }

    /// <summary>Sends one test over a real SRT connection on this computer and measures it.</summary>
    public static async Task<CheckResult> Loop(Settings s, TestDef t, double seconds, CancellationToken ct)
    {
        s = s.Clone(); s.Proto = "srt"; s.Mode = "caller"; s.Host = "127.0.0.1"; s.Relay = true; s.StreamId = ""; if (s.Port < 1024) s.Port = 21000;
        var c = new Checker(); var e = Encode.Effective(s, t); var rq = new CheckRequest { Url = $"srt://0.0.0.0:{s.Port}?mode=listener", Seconds = seconds, Passphrase = s.Passphrase, Latency = s.Latency, LineUp = s.LineUp };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct); var rx = c.RunAsync(rq, stop.Token); await Task.Delay(500, ct);
        using var ss = new SendSession(s);
        try { ss.Start(t); }
        catch (InvalidOperationException x)
        {
            stop.Cancel(); try { await rx; } catch (OperationCanceledException) { }
            return Want(t, new() { Error = x.Message, Level = "error", Verdict = x.Message });
        }
        var r = await rx; var st = ss.Status();
        if (st.Error != null) { r.Error = st.Error; r.Level = "error"; r.Verdict = st.Error; }
        if (st.Note != null) r.Items.Insert(0, new() { Group = "Sender", Name = "Encoder speed", Value = $"{st.Speed:0.00}×", Level = "warn", Note = st.Note });
        if (st.Note != null && st.Error == null && st.Speed < .97 && r.Level == "error") { r.Level = "warn"; r.Verdict = $"This computer is too slow for this test ({st.Speed:0.00}× speed), so the result says nothing about the link"; }
        // the large-packet test is right when the link connects and nothing gets through
        if (st.Error == null && r.Error != null && t.Net is { Mtu: > 0 } n && e.PktSize > n.Mtu && st.Outputs.Any(o => o.Srt is { Connections: > 0 }))
        { r.Error = null; r.Level = "ok"; r.Verdict = "As expected: it connects, but no picture gets through. Set the packet size to 1128 to cure it."; }
        return Want(t, r);
    }
    public void Stop() => _cts.Cancel();
    public void Dispose() { _cts.Cancel(); Session?.Dispose(); }
}
