using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace SignalGen;

/// <summary>What the SRT link is doing, read from SRT's own packets as they pass.</summary>
public sealed class SrtStats
{
    public bool Connected { get; set; }
    public string State { get; set; } = "waiting";
    public string Peer { get; set; } = "";
    public string PeerVersion { get; set; } = "";
    public int LatencyMs { get; set; }
    public double RttMs { get; set; }
    public double RttVarMs { get; set; }
    public double Mbps { get; set; }
    public double RetransMbps { get; set; }
    public long Packets { get; set; }
    public long Retransmitted { get; set; }
    public long ReportedLost { get; set; }      // from NAK reports (the receiver's loss list)
    public long DroppedLate { get; set; }       // sender gave up
    public double CapacityMbps { get; set; }
    public int RecvBufferPkts { get; set; }
    public long SimLost { get; set; }           // taken out by the network simulator
    public long SimDelayed { get; set; }
    public int Connections { get; set; }
    /// <summary>SRT packets that don't hold whole transport packets: when one is lost, two others are damaged.</summary>
    public long Misaligned { get; set; }
    public bool Encrypted { get; set; }
    public string? Reject { get; set; }
    public double SilentSec { get; set; }
}

/// <summary>
/// A UDP relay between FFmpeg's SRT socket on this computer and the far end. SRT headers are never encrypted, so the
/// relay can read round-trip time, loss and retransmissions, and it can lose, delay, reorder or cut packets on purpose.
/// </summary>
public sealed class SrtRelay : IDisposable
{
    readonly Socket _local, _remote; readonly bool _listener; readonly IPEndPoint? _dest; EndPoint? _localPeer, _remotePeer;
    readonly int _innerPort;
    readonly CancellationTokenSource _cts = new(); readonly Stopwatch _sw = Stopwatch.StartNew();
    readonly PriorityQueue<(byte[] b, int n, bool outgoing), double> _q = new(); readonly object _ql = new();
    readonly SrtStats _s = new(); readonly object _sl = new(); readonly Random _rnd = new();
    NetSim? _sim; double _simStart; int _burst; readonly double[] _freeAt = new double[2]; double _lastRemote = -1; long _bytes, _rbytes; double _rateAt;
    readonly HashSet<uint> _lostSeen = new(); readonly Queue<uint> _lostOrder = new();

    /// <summary>The port on 127.0.0.1 that FFmpeg connects to (caller) or listens on (listener).</summary>
    public int LocalPort => _listener ? _innerPort : ((IPEndPoint)_local.LocalEndPoint!).Port;

    SrtRelay(bool listener, IPEndPoint? dest, int publicPort)
    {
        _listener = listener; _dest = dest;
        _local = New(); _local.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        var fam = dest?.AddressFamily ?? AddressFamily.InterNetwork;
        _remote = New(fam); _remote.Bind(new IPEndPoint(fam == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, listener ? publicPort : 0));
        if (listener) { using var t = New(); t.Bind(new IPEndPoint(IPAddress.Loopback, 0)); _innerPort = ((IPEndPoint)t.LocalEndPoint!).Port; _localPeer = new IPEndPoint(IPAddress.Loopback, _innerPort); }
        else { _remotePeer = dest; _s.Peer = dest!.ToString(); }
        new Thread(() => Loop(_local, true)) { IsBackground = true, Name = "srt-out" }.Start();
        new Thread(() => Loop(_remote, false)) { IsBackground = true, Name = "srt-in" }.Start();
        new Thread(Pump) { IsBackground = true, Name = "srt-delay", Priority = ThreadPriority.AboveNormal }.Start();
    }
    static Socket New(AddressFamily f = AddressFamily.InterNetwork)
    {
        var s = new Socket(f, SocketType.Dgram, ProtocolType.Udp) { ReceiveBufferSize = 8 << 20, SendBufferSize = 8 << 20, ReceiveTimeout = 250 };
        if (OperatingSystem.IsWindows()) try { s.IOControl(unchecked((int)0x9800000C), new byte[] { 0 }, null); } catch { } // no exceptions for ICMP port unreachable
        return s;
    }
    public static SrtRelay Caller(string host, int port)
    {
        IPAddress ip;
        if (!IPAddress.TryParse(host, out ip!)) { var a = Dns.GetHostAddresses(host); ip = a.FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork) ?? a.FirstOrDefault() ?? throw new InvalidOperationException($"{host} was not found."); }
        return new SrtRelay(false, new IPEndPoint(ip, port), 0);
    }
    public static SrtRelay Listener(int port)
    {
        try { return new SrtRelay(true, null, port); }
        catch (SocketException) { throw new InvalidOperationException($"UDP port {port} is already in use on this computer. Pick another port."); }
    }

    public void SetSim(NetSim? n) { lock (_ql) { _sim = n; _simStart = _sw.Elapsed.TotalSeconds; _burst = 0; _freeAt[0] = _freeAt[1] = 0; } if (n != null) FineTimer.Need(); }

    public SrtStats Snapshot()
    {
        lock (_sl)
        {
            double t = _sw.Elapsed.TotalSeconds, dt = t - _rateAt;
            if (dt >= .9) { _s.Mbps = _bytes * 8 / dt / 1e6; _s.RetransMbps = _rbytes * 8 / dt / 1e6; _bytes = _rbytes = 0; _rateAt = t; }
            _s.SilentSec = _lastRemote < 0 ? t : t - _lastRemote;
            if (_s.Connected && _s.SilentSec > 5) { _s.Connected = false; _s.State = "lost"; }
            return (SrtStats)_s.GetType().GetMethod("MemberwiseClone", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(_s, null)!;
        }
    }
    public void ResetCounts() { lock (_sl) { _s.Packets = _s.Retransmitted = _s.ReportedLost = _s.DroppedLate = _s.SimLost = _s.SimDelayed = 0; } }

    void Loop(Socket s, bool outgoing)
    {
        var buf = new byte[2048]; EndPoint any = new IPEndPoint(s.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, 0);
        while (!_cts.IsCancellationRequested)
        {
            int n; EndPoint from = any;
            try { n = s.ReceiveFrom(buf, ref from); } catch (SocketException) { continue; } catch { break; }
            if (n < 16) continue;
            if (outgoing) { if (!_listener) _localPeer = from; }
            else
            {
                bool shake = n >= 48 && (buf[0] & 0x80) != 0 && (buf[0] & 0x7f) == 0 && buf[1] == 0;
                if (_remotePeer == null || !from.Equals(_remotePeer))
                {
                    // only the known far end gets through; in listener mode a new caller may take over once the old one is quiet
                    if (!_listener || !shake || (_remotePeer != null && _sw.Elapsed.TotalSeconds - _lastRemote < 3 && _s.Connected)) continue;
                    _remotePeer = from; lock (_sl) _s.Peer = from.ToString()!;
                }
                _lastRemote = _sw.Elapsed.TotalSeconds;
            }
            Inspect(buf, n, outgoing);
            Route(buf, n, outgoing);
        }
    }

    void Send(byte[] b, int n, bool outgoing)
    {
        try { if (outgoing) { if (_remotePeer != null) _remote.SendTo(b, 0, n, SocketFlags.None, _remotePeer); } else if (_localPeer != null) _local.SendTo(b, 0, n, SocketFlags.None, _localPeer); } catch { }
    }

    void Route(byte[] b, int n, bool outgoing)
    {
        NetSim? m; double t = _sw.Elapsed.TotalSeconds, at = t; bool lost = false; int copies = 1;
        lock (_ql)
        {
            m = _sim; bool busy = _q.Count > 0;
            if (m == null || (m.OneWay && !outgoing)) { if (!busy) goto direct; _q.Enqueue(((byte[])b.Clone(), n, outgoing), t); return; }
            double el = t - _simStart, k = m.Ramp > 0 ? el % m.Ramp / m.Ramp : 1;
            if (m.OutLen > 0 && el % m.OutEvery > m.OutEvery - m.OutLen) lost = true;
            if (m.Mtu > 0 && n > m.Mtu) lost = true;
            // random loss spares the handshake: many receivers take one caller only and hang on a half-made connection
            bool hello = b[0] == 0x80 && b[1] == 0;
            if (!lost && !hello && m.Loss > 0)
            {
                // each start removes a run with mean length Burst, so the average stays at Loss
                if (_burst > 0) { _burst--; lost = true; }
                else
                {
                    double L = m.Loss * k / 100, B = Math.Max(1, m.Burst), start = L / (B * (1 - L) + 1e-9);
                    if (_rnd.NextDouble() < start) { lost = true; if (B > 1) _burst = (int)Math.Round(-Math.Log(1 - _rnd.NextDouble()) * (B - .5)); }
                }
            }
            if (!lost)
            {
                double d = (m.Delay * k + (m.Jitter > 0 ? (_rnd.NextDouble() * 2 - 1) * m.Jitter : 0)) / 1000; if (d < 0) d = 0;
                if (m.Reorder > 0 && _rnd.NextDouble() * 100 < m.Reorder) d += .004 + _rnd.NextDouble() * .012;
                if (m.Kbps > 0)
                {
                    int q = outgoing ? 0 : 1; double start = Math.Max(t, _freeAt[q]);
                    if (start - t > m.QueueMs / 1000) lost = true; else { _freeAt[q] = start + (n + 28) * 8 / (m.Kbps * 1000); d += _freeAt[q] - t; }
                }
                at = t + d; if (m.Dup > 0 && _rnd.NextDouble() * 100 < m.Dup) copies = 2;
            }
            if (!lost) for (int i = 0; i < copies; i++) _q.Enqueue(((byte[])b.Clone(), n, outgoing), at + i * .001);
        }
        lock (_sl) { if (lost) _s.SimLost++; else if (at > t + .0005) _s.SimDelayed++; }
        return;
    direct: Send(b, n, outgoing);
    }

    void Pump()
    {
        while (!_cts.IsCancellationRequested)
        {
            double wait = .001;
            while (true)
            {
                (byte[] b, int n, bool o) p;
                lock (_ql) { if (!_q.TryPeek(out p, out var at)) { wait = _sim == null ? .01 : .001; break; } if (at > _sw.Elapsed.TotalSeconds) break; _q.Dequeue(); }
                Send(p.b, p.n, p.o);
            }
            Thread.Sleep(wait > .005 ? 5 : 1);
        }
    }

    // ---------- reading SRT ----------
    static uint U32(byte[] b, int o) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(o));

    void Inspect(byte[] b, int n, bool outgoing)
    {
        lock (_sl)
        {
            if ((b[0] & 0x80) == 0) // data
            {
                _s.Packets++; _bytes += n + 28; uint w = U32(b, 4);
                if ((w & 0x04000000) != 0) { _s.Retransmitted++; _rbytes += n + 28; }
                _s.Encrypted = (w & 0x18000000) != 0;
                if (!_s.Encrypted && ((n - 16) % 188 != 0 || n > 16 && b[16] != 0x47)) _s.Misaligned++;
                if (!_s.Connected) { _s.Connected = true; _s.State = "connected"; _s.Connections++; _s.Reject = null; }
                return;
            }
            int type = (b[0] & 0x7f) << 8 | b[1];
            switch (type)
            {
                case 0: Handshake(b, n, outgoing); break;
                case 2 when n >= 44: _s.RttMs = U32(b, 20) / 1000.0; _s.RttVarMs = U32(b, 24) / 1000.0; _s.RecvBufferPkts = (int)U32(b, 28); _s.CapacityMbps = U32(b, 36) * 1500.0 * 8 / 1e6; break;
                case 3: // loss report: single numbers and ranges; repeats of the same number are counted once
                    for (int i = 16; i + 4 <= n; i += 4)
                    {
                        uint a = U32(b, i);
                        if ((a & 0x80000000) != 0 && i + 8 <= n) { a &= 0x7fffffff; uint e = U32(b, i + 4); i += 4; for (uint q = a; q <= e && q - a < 5000; q++) Lost(q); }
                        else Lost(a);
                    }
                    break;
                case 5: if (_s.Connected) { _s.Connected = false; _s.State = "closed"; } break;
                case 7: if (n >= 24) { uint a = U32(b, 16), e = U32(b, 20); if (e >= a && e - a < 100000) _s.DroppedLate += e - a + 1; } break;
            }
        }
    }
    void Lost(uint q) { if (!_lostSeen.Add(q)) return; _s.ReportedLost++; _lostOrder.Enqueue(q); if (_lostOrder.Count > 20000) _lostSeen.Remove(_lostOrder.Dequeue()); }

    static readonly Dictionary<uint, string> Rejects = new()
    {
        [1000] = "unknown reason", [1001] = "system error", [1002] = "the far end refused the connection", [1003] = "not enough resources at the far end", [1004] = "incorrect data in the handshake", [1005] = "the far end's connection queue is full",
        [1006] = "internal error", [1007] = "the far end is closing", [1008] = "the SRT version is too old", [1009] = "rendezvous failed", [1010] = "wrong passphrase", [1011] = "a passphrase is needed on both ends, or on neither", [1012] = "message settings don't match", [1013] = "congestion control doesn't match", [1014] = "packet filter settings don't match", [1015] = "group settings don't match", [1016] = "timeout",
        [1400] = "bad request", [1401] = "not authorised: check the stream ID", [1402] = "server overloaded", [1403] = "forbidden: check the stream ID", [1404] = "stream ID not found", [1405] = "wrong mode (publish or play)", [1406] = "unacceptable parameters", [1407] = "unacceptable parameters", [1409] = "that stream ID is already in use",
    };

    void Handshake(byte[] b, int n, bool outgoing)
    {
        if (n < 64) return;
        uint t = U32(b, 16 + 20);
        if (t is >= 1000 and < 3000) { _s.Reject = Rejects.GetValueOrDefault(t, $"code {t}"); _s.State = "refused"; _s.Connected = false; return; }
        if (t != 0xffffffff) { if (!_s.Connected && _s.State != "refused") _s.State = "connecting"; return; }
        // conclusion: walk the extensions for the version and the agreed latency
        for (int o = 64; o + 4 <= n;)
        {
            int et = b[o] << 8 | b[o + 1], el = (b[o + 2] << 8 | b[o + 3]) * 4; o += 4;
            if (el == 0 || o + el > n) break;
            if (et is 1 or 2 && el >= 12)
            {
                uint v = U32(b, o); int rcv = b[o + 8] << 8 | b[o + 9], snd = b[o + 10] << 8 | b[o + 11];
                if (!outgoing) _s.PeerVersion = $"{v >> 16}.{v >> 8 & 255}.{v & 255}";
                _s.LatencyMs = et == 2 ? Math.Max(rcv, snd) : Math.Max(_s.LatencyMs, Math.Max(rcv, snd));
            }
            o += el;
        }
    }

    public void Dispose() { _cts.Cancel(); try { _local.Dispose(); } catch { } try { _remote.Dispose(); } catch { } }
}

/// <summary>Windows sleeps in 15 ms steps unless asked for better; the simulator and the pacer need about 1 ms.</summary>
public static class FineTimer
{
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    static int _done;
    public static void Need() { if (OperatingSystem.IsWindows() && Interlocked.Exchange(ref _done, 1) == 0) try { timeBeginPeriod(1); } catch { } }
}
