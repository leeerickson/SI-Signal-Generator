using System.Globalization;
using System.Text.Json;
using SignalGen;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var pos = new List<string>();
for (int i = 0; i < args.Length; i++)
    if (args[i].StartsWith("--")) { var k = args[i][2..]; if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) o[k] = args[++i]; else o[k] = "true"; }
    else pos.Add(args[i]);
string Opt(string k, string d = "") => o.GetValueOrDefault(k, d);
double Num(string k, double d) => o.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : d;
var cts = new CancellationTokenSource(); Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

Settings Read()
{
    // every setting has an option with the same name, for example --latency 400 --codec hevc
    var d = new Dictionary<string, object?>();
    foreach (var p in typeof(Settings).GetProperties().Where(p => p.CanWrite && p.Name != "Net"))
        if (o.TryGetValue(p.Name, out var v)) d[JsonNamingPolicy.CamelCase.ConvertName(p.Name)] = p.PropertyType == typeof(bool) ? v is "true" or "1" or "on" : p.PropertyType == typeof(string) ? v : double.Parse(v, CultureInfo.InvariantCulture);
    var s = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(d), Json.Opt)!;
    if (o.TryGetValue("to", out var to))
    {
        if (!to.Contains("://")) { s.Proto = "file"; s.File = to; }
        else if (to.StartsWith("rtmp")) { s.Proto = "rtmp"; s.Url = to; }
        else { var u = new Uri(to); s.Proto = u.Scheme; s.Port = u.Port; s.Host = u.Host; if (to.Contains("mode=listener")) s.Mode = "listener"; }
    }
    return s;
}

static void Print(CheckResult r)
{
    Console.WriteLine($"{(r.Level == "ok" ? "PASS" : r.Level == "warn" ? "PASS*" : "FAIL")}  {(r.Test > 0 ? r.Test + " " + r.TestName + ": " : "")}{r.Verdict}");
    foreach (var g in r.Items.GroupBy(i => i.Group)) { Console.WriteLine("  " + g.Key); foreach (var i in g) Console.WriteLine($"    {(i.Level == "ok" ? "ok  " : i.Level == "info" ? "    " : i.Level == "warn" ? "WARN" : "FAIL")} {i.Name,-26} {i.Value}{(i.Note != "" ? "  (" + i.Note + ")" : "")}"); }
}

switch (pos.FirstOrDefault())
{
    case "list":
        foreach (var c in Catalog.Cats) { Console.WriteLine($"\n{c.name.ToUpperInvariant()}: {c.blurb}"); foreach (var t in Catalog.All.Where(t => t.Cat == c.id)) Console.WriteLine($"  {t.Num,4}  {t.Id,-20} {t.Name}"); }
        Console.WriteLine($"\n{Catalog.All.Count} tests"); return 0;
    case "send":
    {
        var t = Catalog.Get(pos.ElementAtOrDefault(1) ?? "") ?? throw new ArgumentException("Which test? See: sisignal list"); var s = Read(); using var ss = new SendSession(s); ss.Start(t); double sec = s.Seconds;
        while (!cts.IsCancellationRequested && ss.Running)
        {
            await Task.Delay(1000); var st = ss.Status(); if (s.Proto == "file") { if (st.FileProgress >= 1) Console.WriteLine("Written: " + s.File); if (st.Error != null) { Console.Error.WriteLine(st.Error); return 1; } continue; }
            var r = st.Outputs.FirstOrDefault(); Console.WriteLine($"{st.Seconds,6:0}s  {t.Num} {t.Name}  {st.Mbps:0.00} Mb/s  x{st.Speed:0.00}  {r?.State}{(r?.Srt is { } q ? $"  rtt {q.RttMs:0.0} ms  lost {q.ReportedLost}  resent {q.Retransmitted}  dropped {q.DroppedLate}" : "")}  {st.Error ?? r?.Error}"); if (sec > 0 && st.Seconds > sec) break;
        }
        return ss.Status().Error != null ? 1 : 0;
    }
    case "check":
    {
        var c = new Checker(); var r = await c.RunAsync(new CheckRequest { Url = pos.ElementAtOrDefault(1) ?? "", Seconds = Num("seconds", 12), Passphrase = Opt("passphrase"), Latency = (int)Num("latency", 200), LineUp = Num("lineup", -20) }, cts.Token);
        if (o.ContainsKey("json")) Console.WriteLine(JsonSerializer.Serialize(r, Json.Opt)); else Print(r); return r.Level == "error" ? 1 : 0;
    }
    case "loop": // send to this computer over SRT and check what arrives
    {
        var list = pos.Skip(1).SelectMany(x => x == "all" ? Catalog.All : Catalog.Cats.Any(c => c.id == x) ? Catalog.All.Where(t => t.Cat == x) : new[] { Catalog.Get(x) ?? throw new ArgumentException("no test " + x) }).ToList();
        if (o.TryGetValue("from", out var fr)) list = list.Where(t => t.Num >= int.Parse(fr)).ToList(); if (o.TryGetValue("upto", out var up)) list = list.Where(t => t.Num <= int.Parse(up)).ToList();
        int fails = 0; var all = new List<CheckResult>();
        foreach (var t in list)
        {
            if (cts.IsCancellationRequested) break; var s = Read(); if (!o.ContainsKey("port")) s.Port = 21000 + Random.Shared.Next(4000) * 2; var r = await AutoRun.Loop(s, t, Num("check", 6), cts.Token); all.Add(r); if (r.Level == "error") fails++;
            if (o.ContainsKey("full")) Print(r); else Console.WriteLine($"{(r.Level == "ok" ? "PASS " : r.Level == "warn" ? "PASS*" : "FAIL ")} {t.Num,4} {t.Id,-20} sync {(r.SyncMs is { } y ? $"{y,6:0}" : "     -")} ms  lost {r.Lost?.ToString() ?? "-",3}  delay {(r.DelayMs is { } d ? $"{d,5:0}" : "    -")} ms  {(r.Level == "ok" ? "" : r.Verdict)}");
        }
        if (o.TryGetValue("out", out var of)) File.WriteAllText(of, JsonSerializer.Serialize(all, Json.Opt)); Console.WriteLine($"{all.Count - fails} of {all.Count} passed"); return fails > 0 ? 1 : 0;
    }
    case "verify": // builds and encodes a moment of every test without sending it: finds broken graphs quickly
    {
        int bad = 0; var root = Path.Combine(SendSession.Scratch, "verify-" + Guid.NewGuid().ToString("N")[..6]);
        Parallel.ForEach(Catalog.All.Where(t => pos.Count < 2 || pos.Contains(t.Id) || pos.Contains(t.Cat)), new ParallelOptions { MaxDegreeOfParallelism = (int)Num("jobs", 4) }, t =>
        {
            var dir = Path.Combine(root, t.Num.ToString()); Directory.CreateDirectory(dir);
            try
            {
                var (a, g) = Encode.Args(Read(), t, dir, t.Over?.TsOffset ?? 1, false, "out.ts", Num("seconds", .5), false); var (_, err) = Ffmpeg.RunIn(dir, a.ToArray());
                var warn = err.Split('\n').Where(l => l.Contains("[") && !l.Contains("Last message")).Take(2).ToArray(); if (warn.Length > 0) Console.WriteLine($"note {t.Num} {t.Id}: {string.Join(" / ", warn)}");
                if (o.TryGetValue("stills", out var sd) && !g.NoVideo) { Directory.CreateDirectory(sd); Ffmpeg.RunIn(dir, new[] { "-v", "error", "-i", "out.ts", "-frames:v", "1", "-vf", "select=gte(n\\,8),scale=" + (int)Num("width", 480) + ":-2", "-q:v", "5", "-y", Path.GetFullPath(Path.Combine(sd, $"{t.Num:000}.jpg")) }); }
            }
            catch (Exception e) { Interlocked.Increment(ref bad); Console.WriteLine($"FAIL {t.Num} {t.Id}: {e.Message}"); }
            if (!o.ContainsKey("keep")) try { Directory.Delete(dir, true); } catch { }
        });
        Console.WriteLine($"{bad} broken"); return bad > 0 ? 1 : 0;
    }
    default:
        if (o.ContainsKey("ui"))
        {
            using var ui = new UiServer((int)Num("port", 0)); Console.WriteLine(ui.Url);
            if (!o.ContainsKey("no-browser")) try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ui.Url) { UseShellExecute = true }); } catch { }
            try { await Task.Delay(-1, cts.Token); } catch (OperationCanceledException) { } return 0;
        }
        Console.WriteLine("""
            SI Signal Generator, command line

              sisignal list                                   every test, with its number
              sisignal send <test> --to srt://host:9000       send a test (add ?mode=listener to wait for a caller)
              sisignal send <test> --to test.ts --seconds 30  save it as a file (.ts .mp4 .mov .mkv .mxf)
              sisignal check <address or file>                measure what arrives
              sisignal loop <tests|group|all>                 send to this computer over SRT and check it
              sisignal --ui                                   the full interface in a browser

            Settings use the same names as in the app: --size 1280x720 --fps 50 --codec hevc --kbps 6000 --latency 400
            --passphrase ... --streamid ... --audiocodec ac3 --lineup -18 --station "WXYZ" --seconds 60
            """); return 0;
}
