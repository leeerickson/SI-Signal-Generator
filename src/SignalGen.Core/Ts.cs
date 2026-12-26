using System.Diagnostics;

namespace SignalGen;

/// <summary>MPEG transport stream helpers.</summary>
public static class Ts
{
    public const long Wrap = 1L << 33;
    public static int Pid(ReadOnlySpan<byte> p) => (p[1] & 0x1f) << 8 | p[2];
    public static bool HasPayload(ReadOnlySpan<byte> p) => (p[3] & 0x10) != 0;
    public static bool HasAf(ReadOnlySpan<byte> p) => (p[3] & 0x20) != 0 && p[4] > 0;
    public static bool Pusi(ReadOnlySpan<byte> p) => (p[1] & 0x40) != 0;
    public static int PayloadAt(ReadOnlySpan<byte> p) => (p[3] & 0x20) != 0 ? 5 + p[4] : 4;
    public static bool HasPcr(ReadOnlySpan<byte> p) => HasAf(p) && (p[5] & 0x10) != 0 && p[4] >= 7;
    public static double Pcr(ReadOnlySpan<byte> p)
    {
        long b = (long)p[6] << 25 | (long)p[7] << 17 | (long)p[8] << 9 | (long)p[9] << 1 | (long)p[10] >> 7;
        return (b * 300 + ((p[10] & 1) << 8 | p[11])) / 27e6;
    }
    public static void SetPcr(Span<byte> p, double sec)
    {
        long v = (long)Math.Round(sec * 27e6); long b = (v / 300 % Wrap + Wrap) % Wrap; int e = (int)(v % 300);
        p[6] = (byte)(b >> 25); p[7] = (byte)(b >> 17); p[8] = (byte)(b >> 9); p[9] = (byte)(b >> 1); p[10] = (byte)((b & 1) << 7 | 0x7e | e >> 8); p[11] = (byte)e;
    }
    public static long ReadStamp(ReadOnlySpan<byte> s) => (long)(s[0] >> 1 & 7) << 30 | (long)s[1] << 22 | (long)(s[2] >> 1) << 15 | (long)s[3] << 7 | (long)s[4] >> 1;
    static void AddStamp(Span<byte> s, long d)
    {
        long v = ((ReadStamp(s) + d) % Wrap + Wrap) % Wrap;
        s[0] = (byte)(s[0] & 0xf1 | (int)(v >> 30 & 7) << 1); s[1] = (byte)(v >> 22); s[2] = (byte)((v >> 15 & 0x7f) << 1 | 1); s[3] = (byte)(v >> 7); s[4] = (byte)((v & 0x7f) << 1 | 1);
    }
    /// <summary>Moves the PCR, PTS and DTS in a packet.</summary>
    public static void Shift(Span<byte> p, double sec)
    {
        if (HasPcr(p)) SetPcr(p, Pcr(p) + sec);
        if (!Pusi(p) || !HasPayload(p)) return;
        int o = PayloadAt(p); if (o + 19 > 188 || p[o] != 0 || p[o + 1] != 0 || p[o + 2] != 1) return;
        long d = (long)Math.Round(sec * 90000); int f = p[o + 7] >> 6;
        if ((f & 2) != 0) AddStamp(p.Slice(o + 9, 5), d);
        if (f == 3) AddStamp(p.Slice(o + 14, 5), d);
    }
    static readonly uint[] Crc = Enumerable.Range(0, 256).Select(i => { uint c = (uint)i << 24; for (int k = 0; k < 8; k++) c = (c & 0x80000000) != 0 ? c << 1 ^ 0x04c11db7 : c << 1; return c; }).ToArray();
    public static uint Crc32(ReadOnlySpan<byte> d) { uint c = 0xffffffff; foreach (var b in d) c = c << 8 ^ Crc[c >> 24 ^ b]; return c; }
    public static byte[] Null() { var p = new byte[188]; Array.Fill(p, (byte)0xff); p[0] = 0x47; p[1] = 0x1f; p[2] = 0xff; p[3] = 0x10; return p; }
    public static byte[] Section(int pid, byte[] s)
    {
        var p = new byte[188]; Array.Fill(p, (byte)0xff); p[0] = 0x47; p[1] = (byte)(0x40 | pid >> 8); p[2] = (byte)pid; p[3] = 0x10; p[4] = 0; s.CopyTo(p, 5); return p;
    }
    public static byte[] WithCrc(List<byte> s) { uint c = Crc32(s.ToArray()); s.Add((byte)(c >> 24)); s.Add((byte)(c >> 16)); s.Add((byte)(c >> 8)); s.Add((byte)c); return s.ToArray(); }

    /// <summary>SCTE-35 splice_insert: break starting at pts, with automatic return.</summary>
    public static byte[] SpliceInsert(uint id, long pts, double sec)
    {
        long d = (long)(sec * 90000);
        var c = new List<byte> { (byte)(id >> 24), (byte)(id >> 16), (byte)(id >> 8), (byte)id, 0x7f, 0xef, // out_of_network, program_splice, duration
            (byte)(0xfe | (int)(pts >> 32 & 1)), (byte)(pts >> 24), (byte)(pts >> 16), (byte)(pts >> 8), (byte)pts,
            (byte)(0xfe | (int)(d >> 32 & 1)), (byte)(d >> 24), (byte)(d >> 16), (byte)(d >> 8), (byte)d, 0, 1, 0, 0 };
        int len = 11 + c.Count + 2 + 4;
        var s = new List<byte> { 0xfc, (byte)(0x30 | len >> 8), (byte)len, 0, 0, 0, 0, 0, 0, 0, 0xff, (byte)(0xf0 | c.Count >> 8), (byte)c.Count, 5 };
        s.AddRange(c); s.Add(0); s.Add(0);
        return WithCrc(s);
    }
}

/// <summary>
/// Sits between the encoder and the senders. Keeps continuity counters running across encoder restarts, applies the
/// test's stream fault, and tops the stream up with null packets when a bitrate schedule asks for it.
/// </summary>
public sealed class TsPipe
{
    readonly Action<byte[], int> _out;
    readonly byte[] _outBuf = new byte[188 * 7]; int _outN;
    readonly Dictionary<int, int> _cc = new();
    TsFault? _fault; LoadPlan? _load;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _t0; double _nextFault; double _until; int _count; double _shift; double _lastPcr; int _pmtVer; uint _cue = 100; double _nextJunk; long _seen;
    readonly List<byte[]> _held = new(); double _nextFlush;
    int _pmtPid = 0x1000; readonly Random _rnd = new(1);
    double _budget, _lastPad;
    readonly object _lock = new();
    public const int CuePid = 0x1f0, JunkPid = 0x1abc;

    public long Packets, Nulls, Faults, MediaPackets;
    public double TargetMbps { get; private set; }
    public double LastPcr => _lastPcr;

    public TsPipe(Action<byte[], int> output) { _out = output; }

    public void Configure(TsFault? f, LoadPlan? l)
    {
        lock (_lock)
        {
            FlushHeld();
            _fault = f; _load = l; _t0 = _clock.Elapsed.TotalSeconds; _nextFault = f == null ? double.MaxValue : _t0 + Math.Min(f.Every <= 0 ? 0 : f.Every, 5); _count = 0; _shift = 0; _budget = 0; _lastPad = _t0; _nextFlush = _t0; _nextJunk = _t0; TargetMbps = 0;
        }
    }

    /// <summary>One packet from the encoder.</summary>
    public void Feed(ReadOnlySpan<byte> src)
    {
        lock (_lock)
        {
            var p = src.ToArray(); int pid = Ts.Pid(p); double now = _clock.Elapsed.TotalSeconds; MediaPackets++;
            if (pid == 0 && Ts.Pusi(p) && p[4] == 0) _pmtPid = (p[5 + 10] & 0x1f) << 8 | p[5 + 11];
            if (Ts.HasPcr(p)) _lastPcr = Ts.Pcr(p);
            if (_fault != null) { if (!Damage(p, pid, now)) return; }
            Renumber(p, pid); Emit(p);
            if (_fault?.Kind == "junk") while (_nextJunk < now) { var j = new byte[188]; _rnd.NextBytes(j); j[0] = 0x47; j[1] = JunkPid >> 8; j[2] = JunkPid & 255; j[3] = 0x10; Renumber(j, JunkPid); Emit(j); _nextJunk += 1 / Math.Max(1, _fault.Amount); }
        }
    }

    void Renumber(byte[] p, int pid)
    {
        if (pid == 0x1fff) return;
        if (Ts.HasPayload(p)) { int c = _cc.TryGetValue(pid, out var l) ? l + 1 & 15 : p[3] & 15; _cc[pid] = c; p[3] = (byte)(p[3] & 0xf0 | c); }
        else if (_cc.TryGetValue(pid, out var l)) p[3] = (byte)(p[3] & 0xf0 | l);
    }

    /// <summary>Applies the fault to one packet; false = the packet is swallowed.</summary>
    bool Damage(byte[] p, int pid, double now)
    {
        var f = _fault!; bool due = now >= _nextFault;
        bool media = pid != 0 && pid != _pmtPid && pid != 0x1fff && pid != 0x11;
        void Again() { _nextFault = now + f.Every; Interlocked.Increment(ref Faults); }
        switch (f.Kind)
        {
            case "drop":
                if (due && media) { _count = (int)f.Amount; Again(); }
                if (_count > 0 && media && !Ts.HasPcr(p)) { _count--; Bump(pid, 1); return false; }
                break;
            case "cc": if (due && media && Ts.HasPayload(p)) { Bump(pid, 5); Again(); } break;
            case "corrupt":
                if (due && media) { _count = (int)f.Amount; Again(); }
                if (_count > 0 && media && !Ts.Pusi(p)) { _count--; for (int i = Ts.PayloadAt(p) + 4; i < 188; i += 3) p[i] ^= (byte)_rnd.Next(1, 256); }
                break;
            case "tei":
                if (due && media) { _count = (int)f.Amount; Again(); }
                if (_count > 0 && media) { _count--; p[1] |= 0x80; }
                break;
            case "nopat":
                if (due) { _until = now + f.Amount; Again(); }
                if (now < _until && (pid == 0 || pid == _pmtPid)) { return false; }
                break;
            case "nopcr":
                if (due) { _until = now + f.Amount; Again(); }
                if (now < _until && Ts.HasPcr(p)) { p[5] &= 0xef; for (int i = 6; i < 12; i++) p[i] = 0xff; }
                break;
            case "pmtver":
                if (due) { _pmtVer = _pmtVer + 1 & 31; Again(); }
                if (pid == _pmtPid && Ts.Pusi(p)) RewritePmt(p, _pmtVer, false);
                break;
            case "pcrjit": if (Ts.HasPcr(p)) { Ts.SetPcr(p, Ts.Pcr(p) + (_rnd.NextDouble() * 2 - 1) * f.Amount / 1000); Interlocked.Increment(ref Faults); } break;
            case "ptsjump":
                if (due && Ts.HasPcr(p)) { _shift += f.Amount; Again(); }
                if (_shift != 0) Ts.Shift(p, _shift);
                break;
            case "scte35":
                if (pid == _pmtPid && Ts.Pusi(p)) RewritePmt(p, 1, true);
                if (due && _lastPcr > 0)
                {
                    var q = Ts.Section(CuePid, Ts.SpliceInsert(_cue++, (long)((_lastPcr + 4) * 90000) % Ts.Wrap, 10)); Renumber(q, CuePid); Emit(q); Again();
                }
                break;
        }
        return true;
    }
    void Bump(int pid, int n) { if (_cc.TryGetValue(pid, out var c)) _cc[pid] = c + n & 15; }

    static void RewritePmt(byte[] p, int ver, bool cue)
    {
        int o = Ts.PayloadAt(p); o += 1 + p[o]; int len = (p[o + 1] & 15) << 8 | p[o + 2];
        var s = p.AsSpan(o, 3 + len - 4).ToArray().ToList();
        s[5] = (byte)(s[5] & 0xc1 | (ver & 31) << 1);
        if (cue)
        {
            int pil = (s[10] & 15) << 8 | s[11]; s.InsertRange(12 + pil, new byte[] { 5, 4, 0x43, 0x55, 0x45, 0x49 }); pil += 6; s[10] = (byte)(0xf0 | pil >> 8); s[11] = (byte)pil;
            s.AddRange(new byte[] { 0x86, 0xe0 | CuePid >> 8, CuePid & 255, 0xf0, 0 });
        }
        int nl = s.Count - 3 + 4; if (o + 3 + nl > 188) return;
        s[1] = (byte)(s[1] & 0xf0 | nl >> 8); s[2] = (byte)nl;
        var full = Ts.WithCrc(s); Array.Fill(p, (byte)0xff, o, 188 - o); full.CopyTo(p, o);
    }

    void Emit(byte[] p)
    {
        Packets++; _seen++;
        if (_fault?.Kind is "burst" or "stall") { _held.Add(p); return; }
        Push(p);
    }
    void Push(byte[] p)
    {
        Buffer.BlockCopy(p, 0, _outBuf, _outN, 188); _outN += 188;
        if (_outN == _outBuf.Length) { _out(_outBuf, _outN); _outN = 0; }
        _budget -= 188 * 8;
    }
    void FlushHeld() { foreach (var p in _held) Push(p); _held.Clear(); }

    /// <summary>Called every few milliseconds: null packets, held bursts, and partly filled buffers.</summary>
    public void Tick()
    {
        lock (_lock)
        {
            double now = _clock.Elapsed.TotalSeconds;
            if (_fault?.Kind == "burst" && now >= _nextFlush) { FlushHeld(); _nextFlush = now + _fault.Amount / 1000; Interlocked.Increment(ref Faults); }
            if (_fault?.Kind == "stall")
            {
                if (now >= _nextFault) { _until = now + _fault.Amount; _nextFault = now + _fault.Every; Interlocked.Increment(ref Faults); }
                if (now >= _until) FlushHeld();
            }
            if (_load is { Mbps.Length: > 0 } l && _seen > 0)
            {
                double t = (now - _t0) / l.StepSec; int i = (int)t % l.Mbps.Length;
                double m = l.Smooth ? l.Mbps[0] + (l.Mbps[^1] - l.Mbps[0]) * (.5 - .5 * Math.Cos(t * Math.PI)) : l.Mbps[i];
                TargetMbps = m; double dt = Math.Min(.25, now - _lastPad); _lastPad = now;
                _budget = Math.Min(_budget + dt * m * 1e6, m * 1e6 * .05); // never more than 50 ms of catching up
                _budget = Math.Max(_budget, -m * 1e6 * .5);
                var n = Ts.Null();
                while (_budget > 188 * 8) { Packets++; Nulls++; Push(n); }
            }
            else if (_outN > 0) { _out(_outBuf, _outN); _outN = 0; }
        }
    }
}

/// <summary>Reads a transport stream like a monitoring receiver: continuity, clocks, tables, bitrate.</summary>
public sealed class TsMeter
{
    readonly Dictionary<int, int> _cc = new(); readonly Dictionary<int, long> _count = new();
    readonly byte[] _part = new byte[188]; int _have; int _pmt = -1;
    double _firstPcr = -1, _lastPcr = -1, _pcrSpan; int _pcrPid = -1; long _pktAtPcr, _pktFirstPcr; double _patAt = -1, _pmtAt = -1;
    public long Packets, Nulls, CcErrors, Tei, SyncLoss, Cues, PcrJumps, Bytes; public int PmtChanges, PmtVersion = -1;
    public double MaxPcrGapMs, MaxPatGapMs, MaxPmtGapMs, PcrErrMaxMs; double _rate;
    public string Service = ""; public readonly List<(int pid, int type)> Streams = new(); public readonly List<double> CuePts = new();
    public Dictionary<int, long> PidCounts => _count; public Dictionary<int, int> PidErrors { get; } = new();
    public double Seconds => _pcrSpan;
    public double Mbps => _pcrSpan > .5 ? (_pktAtPcr - _pktFirstPcr) * 188 * 8 / _pcrSpan / 1e6 : 0;

    public void Feed(byte[] b, int n)
    {
        Bytes += n; int i = 0;
        while (i < n)
        {
            if (_have == 0 && b[i] != 0x47) { SyncLoss++; while (i < n && b[i] != 0x47) i++; continue; }
            int k = Math.Min(188 - _have, n - i); Buffer.BlockCopy(b, i, _part, _have, k); _have += k; i += k;
            if (_have == 188) { _have = 0; Packet(_part); }
        }
    }
    void Packet(byte[] p)
    {
        Packets++; int pid = Ts.Pid(p); _count[pid] = _count.GetValueOrDefault(pid) + 1;
        if (pid == 0x1fff) { Nulls++; return; }
        if ((p[1] & 0x80) != 0) Tei++;
        if (Ts.HasPayload(p))
        {
            int c = p[3] & 15; bool disc = Ts.HasAf(p) && (p[5] & 0x80) != 0;
            if (_cc.TryGetValue(pid, out var l) && !disc && c != (l + 1 & 15) && c != l) { CcErrors++; PidErrors[pid] = PidErrors.GetValueOrDefault(pid) + 1; }
            _cc[pid] = c;
        }
        double now = _lastPcr;
        if (Ts.HasPcr(p) && (_pcrPid < 0 || pid == _pcrPid))
        {
            double t = Ts.Pcr(p); _pcrPid = pid;
            if (_firstPcr < 0) { _firstPcr = t; _pktFirstPcr = Packets; }
            else
            {
                double d = t - _lastPcr; if (d < -47721) d += Ts.Wrap / 90000.0;
                if (d < 0 || d > 5) PcrJumps++;
                else
                {
                    MaxPcrGapMs = Math.Max(MaxPcrGapMs, d * 1000); _pcrSpan += d;
                    double r = (Packets - _pktAtPcr) / Math.Max(d, 1e-6); if (_rate > 0) PcrErrMaxMs = Math.Max(PcrErrMaxMs, Math.Abs((Packets - _pktAtPcr) / _rate - d) * 1000); _rate = _rate == 0 ? r : _rate * .95 + r * .05;
                }
            }
            _lastPcr = t; _pktAtPcr = Packets;
        }
        if (!Ts.Pusi(p) || !Ts.HasPayload(p)) return;
        int o = Ts.PayloadAt(p); if (o >= 180) return;
        if (pid == 0) { if (_patAt >= 0 && now >= _patAt && now - _patAt < 60) MaxPatGapMs = Math.Max(MaxPatGapMs, (now - _patAt) * 1000); _patAt = now; o += 1 + p[o]; if (o + 12 < 188) _pmt = (p[o + 10] & 0x1f) << 8 | p[o + 11]; }
        else if (pid == _pmt)
        {
            if (_pmtAt >= 0 && now >= _pmtAt && now - _pmtAt < 60) MaxPmtGapMs = Math.Max(MaxPmtGapMs, (now - _pmtAt) * 1000); _pmtAt = now;
            o += 1 + p[o]; if (o + 12 >= 188) return; int len = (p[o + 1] & 15) << 8 | p[o + 2], ver = p[o + 5] >> 1 & 31, end = Math.Min(188, o + 3 + len - 4);
            if (ver != PmtVersion) { if (PmtVersion >= 0) PmtChanges++; PmtVersion = ver; Streams.Clear(); int q = o + 12 + ((p[o + 10] & 15) << 8 | p[o + 11]); while (q + 5 <= end) { Streams.Add(((p[q + 1] & 0x1f) << 8 | p[q + 2], p[q])); q += 5 + ((p[q + 3] & 15) << 8 | p[q + 4]); } }
        }
        else if (pid == 0x11) { o += 1 + p[o]; if (o + 20 < 188 && p[o] == 0x42) { int q = o + 11 + 5; if (q + 3 < 188 && p[q] == 0x48) { int pl = p[q + 3]; int s = q + 4 + pl; if (s < 188 && s + 1 + p[s] <= 188) Service = System.Text.Encoding.Latin1.GetString(p, s + 1, p[s]).Trim('\u0015', ' '); } } }
        else if (Streams.Any(s => s.pid == pid && s.type == 0x86)) { o += 1 + p[o]; if (o + 30 < 188 && p[o] == 0xfc && p[o + 13] == 5) { Cues++; CuePts.Add(((long)(p[o + 20] & 1) << 32 | (long)p[o + 21] << 24 | (long)p[o + 22] << 16 | (long)p[o + 23] << 8 | p[o + 24]) / 90000.0); } }
    }
    public static string TypeName(int t) => t switch { 0x1b => "H.264", 0x24 => "HEVC", 0x02 => "MPEG-2", 0x0f => "AAC", 0x11 => "AAC LATM", 0x03 or 0x04 => "MPEG audio", 0x81 => "AC-3", 0x87 => "E-AC-3", 0x86 => "SCTE-35", 0x06 => "private (302M, Opus, AC-3)", 0x33 => "VVC", _ => $"type 0x{t:x2}" };
}
