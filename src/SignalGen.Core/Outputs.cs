using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace SignalGen;

/// <summary>Takes transport stream bytes and gets them to one destination.</summary>
public interface IOutput : IDisposable
{
    void Write(byte[] b, int n);
    string State { get; }
    string? Error { get; }
    string Target { get; }
    SrtRelay? Relay { get; }
    long Sent { get; }
    void Reconnect();
    void SetNet(NetSim? n);
}

/// <summary>SRT, RIST and RTMP through FFmpeg. It runs apart from the encoder, so a lost link never stops the signal and a new test never drops the link.</summary>
public sealed class FfmpegOutput : IOutput
{
    int _msg => Math.Max(188, _s.PktSize / 188 * 188);
    readonly Settings _s; readonly int _index; readonly BlockingCollection<byte[]> _q = new(4000);
    readonly CancellationTokenSource _cts = new(); Process? _p; SrtRelay? _relay; NetSim? _net; volatile string _state = "starting"; string? _err; long _sent; long _dropped; int _fails; volatile bool _kick;
    public string State { get { var r = _relay?.Snapshot(); return r != null && _state == "sending" ? r.Connected ? "connected" : r.State == "refused" ? "refused" : r.State : _state; } }
    public string? Error { get { var r = _relay?.Snapshot(); return r?.Reject ?? _err; } }
    public SrtRelay? Relay => _relay; public long Sent => _sent; public long Dropped => _dropped;
    public string Target { get; }

    public FfmpegOutput(Settings s, int index)
    {
        _s = s; _index = index; int port = s.Port + index;
        Target = s.Proto == "rtmp" ? s.Url : $"{s.Proto}://{(s.Mode == "listener" && s.Proto == "srt" ? "0.0.0.0" : s.Host)}:{port}";
        if (s.Proto == "srt" && s.Relay && s.Mode != "rendezvous") _relay = s.Mode == "listener" ? SrtRelay.Listener(port) : SrtRelay.Caller(s.Host, port);
        new Thread(Run) { IsBackground = true, Name = "sender" }.Start();
    }

    public static string SrtUrl(Settings s, string host, int port, string mode)
    {
        var q = new List<string> { "mode=" + mode, $"latency={s.Latency * 1000L}", "transtype=live", $"pkt_size={s.PktSize}", $"payload_size={s.PktSize}", $"oheadbw={Math.Clamp(s.Overhead, 5, 100)}", "connect_timeout=5000", "sndbuf=12582912", "rcvbuf=12582912", "ffs=25600" };
        if (s.Passphrase != "") { q.Add("passphrase=" + Uri.EscapeDataString(s.Passphrase)); q.Add("pbkeylen=" + s.KeyLen); }
        if (s.StreamId != "") q.Add("streamid=" + Uri.EscapeDataString(s.StreamId));
        return $"srt://{(host.Contains(':') ? "[" + host + "]" : host)}:{port}?{string.Join("&", q)}";
    }

    List<string> Args()
    {
        int port = _s.Port + _index; var s = _s;
        if (_index > 0 && s.StreamId.Contains("{n}") || s.StreamId.Contains("{n}")) { s = s.Clone(); s.StreamId = s.StreamId.Replace("{n}", (_index + 1).ToString()); }
        if (s.Proto == "rtmp") return new() { "-v", "warning", "-fflags", "+genpts", "-probesize", "2M", "-analyzeduration", "2M", "-f", "mpegts", "-i", "pipe:0", "-map", "0:v:0?", "-map", "0:a:0?", "-c", "copy", "-f", "flv", "-flvflags", "no_duration_filesize", s.Url };
        string url = s.Proto == "rist"
            ? $"rist://{s.Host}:{port}?buffer_size={s.Latency}&pkt_size={s.PktSize}" + (s.Passphrase != "" ? $"&encryption={s.KeyLen * 8}&secret={Uri.EscapeDataString(s.Passphrase)}" : "")
            : _relay != null ? SrtUrl(s, "127.0.0.1", _relay.LocalPort, s.Mode) : SrtUrl(s, s.Mode == "listener" ? "0.0.0.0" : s.Host, port, s.Mode);
        return new() { "-v", "warning", "-fflags", "+nobuffer", "-blocksize", _msg.ToString(), "-raw_packet_size", _msg.ToString(), "-f", "data", "-i", "pipe:0", "-map", "0", "-c", "copy", "-flush_packets", "1", "-f", "data", url };
    }

    public void Write(byte[] b, int n)
    {
        // while nobody is connected only the newest data is kept, so the far end starts live and not minutes behind
        var c = new byte[n]; Buffer.BlockCopy(b, 0, c, 0, n);
        while (!_q.TryAdd(c)) { if (_q.TryTake(out var _)) _dropped++; }
    }
    public void Reconnect() => _kick = true;
    public void SetNet(NetSim? n) { _net = n; _relay?.SetSim(n); }

    void Run()
    {
        while (!_cts.IsCancellationRequested)
        {
            _kick = false; var tail = new ConcurrentQueue<string>(); var born = Stopwatch.StartNew();
            try
            {
                _p = Ffmpeg.Start(Args()); var p = _p;
                _state = "sending";
                var er = Task.Run(() => { string? l; while ((l = p.StandardError.ReadLine()) != null) { if (l.Trim() == "") continue; tail.Enqueue(l); while (tail.Count > 12) tail.TryDequeue(out _); } });
                while (_q.TryTake(out _)) { }
                var si = p.StandardInput.BaseStream; var block = new byte[_msg]; int fill = 0;
                while (!_cts.IsCancellationRequested && !p.HasExited && !_kick)
                {
                    if (!_q.TryTake(out var b, 100)) continue;
                    // one write is one message: always whole transport packets, seven in a normal SRT packet
                    for (int i = 0; i < b.Length;) { int n = Math.Min(_msg - fill, b.Length - i); Buffer.BlockCopy(b, i, block, fill, n); fill += n; i += n; if (fill == _msg) { si.Write(block, 0, fill); fill = 0; } }
                    si.Flush(); _sent += b.Length;
                    if (born.Elapsed.TotalSeconds > 8) { _fails = 0; if (_relay == null) _err = null; }
                }
                if (_kick) { try { si.Close(); } catch { } if (!p.WaitForExit(1500)) Ffmpeg.Kill(p); }
            }
            catch (IOException) { }
            catch (Exception e) { _err = e.Message; }
            if (_cts.IsCancellationRequested) break;
            if (!_kick)
            {
                try { _p?.WaitForExit(500); } catch { }
                _fails++; _err = Explain(tail.ToArray(), _relay == null || _relay.Snapshot().Connections > 0); _state = "retrying";
                _cts.Token.WaitHandle.WaitOne(Math.Min(5000, 500 * _fails));
            }
            else { _state = "reconnecting"; _cts.Token.WaitHandle.WaitOne(1000); }
            Ffmpeg.Kill(_p);
        }
        Ffmpeg.Kill(_p); _state = "stopped";
    }

    static string Explain(string[] tail, bool everConnected)
    {
        var s = string.Join("\n", tail);
        if (!everConnected && !s.Contains("refused") && !s.Contains("resolve") && !s.Contains("Name or service") && !s.Contains("getaddrinfo")) return "No answer from the far end. Check the address, the port, and that UDP is open in the firewall.";
        if (s.Contains("Connection refused")) return "Nothing is listening at that address and port.";
        if (s.Contains("timed out") || s.Contains("Connection setup failure") || s.Contains("Connection does not exist")) return "No answer from the far end. Check the address, the port, and that UDP is open in the firewall.";
        if (s.Contains("Name or service") || s.Contains("resolve") || s.Contains("getaddrinfo")) return "That host name was not found.";
        if (s.Contains("Input/output error") || s.Contains("Connection was broken") || s.Contains("Broken pipe")) return "The far end closed the connection.";
        var l = tail.LastOrDefault(x => x.Contains("rror")) ?? tail.LastOrDefault();
        return l == null ? "The connection ended." : System.Text.RegularExpressions.Regex.Replace(l, @"^\[[^\]]*\]\s*", "");
    }

    public void Dispose() { _cts.Cancel(); try { _p?.StandardInput.Close(); } catch { } var p = _p; Task.Run(async () => { await Task.Delay(400); Ffmpeg.Kill(p); _relay?.Dispose(); }); }
}

/// <summary>Plain UDP, or RTP carrying a transport stream. Multicast works too.</summary>
public sealed class UdpOutput : IOutput
{
    readonly UdpClient _u; readonly bool _rtp; readonly int _size; ushort _seq = (ushort)Random.Shared.Next(65536); readonly uint _ssrc = (uint)Random.Shared.Next(); readonly Stopwatch _sw = Stopwatch.StartNew(); readonly byte[] _pkt; int _n; long _sent; string? _err;
    public string State => _err == null ? "sending" : "error"; public string? Error => _err; public string Target { get; } public SrtRelay? Relay => null; public long Sent => _sent;
    public UdpOutput(Settings s, int index)
    {
        _rtp = s.Proto == "rtp"; _size = s.PktSize / 188 * 188; int port = s.Port + index; Target = $"{s.Proto}://{s.Host}:{port}";
        var ip = IPAddress.TryParse(s.Host, out var a) ? a : Dns.GetHostAddresses(s.Host).First(x => x.AddressFamily == AddressFamily.InterNetwork);
        _u = new UdpClient(ip.AddressFamily); _u.Client.SendBufferSize = 4 << 20;
        if (ip.GetAddressBytes()[0] is >= 224 and < 240 && ip.AddressFamily == AddressFamily.InterNetwork) _u.Ttl = 16;
        _u.Connect(ip, port); _pkt = new byte[12 + _size]; _n = 0;
    }
    public void Write(byte[] b, int n)
    {
        for (int i = 0; i + 188 <= n; i += 188)
        {
            Buffer.BlockCopy(b, i, _pkt, 12 + _n, 188); _n += 188;
            if (_n < _size) continue;
            _n = 0; _seq++;
            if (_rtp)
            {
                uint ts = (uint)(long)(_sw.Elapsed.TotalSeconds * 90000);
                _pkt[0] = 0x80; _pkt[1] = 33; _pkt[2] = (byte)(_seq >> 8); _pkt[3] = (byte)_seq; _pkt[4] = (byte)(ts >> 24); _pkt[5] = (byte)(ts >> 16); _pkt[6] = (byte)(ts >> 8); _pkt[7] = (byte)ts; _pkt[8] = (byte)(_ssrc >> 24); _pkt[9] = (byte)(_ssrc >> 16); _pkt[10] = (byte)(_ssrc >> 8); _pkt[11] = (byte)_ssrc;
            }
            try { _u.Client.Send(_pkt, _rtp ? 0 : 12, _size + (_rtp ? 12 : 0), SocketFlags.None); _sent += _size; _err = null; }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionRefused || e.SocketErrorCode == SocketError.ConnectionReset) { _sent += _size; } // nobody listening: UDP doesn't mind
            catch (SocketException e) { _err = e.Message; }
        }
    }
    public void Reconnect() { } public void SetNet(NetSim? n) { } public void Dispose() => _u.Dispose();
}

public sealed class FileOutput : IOutput
{
    readonly FileStream _f; long _sent; public string State => "writing"; public string? Error => null; public string Target { get; } public SrtRelay? Relay => null; public long Sent => _sent;
    public FileOutput(string path) { Target = path; _f = File.Create(path); }
    public void Write(byte[] b, int n) { _f.Write(b, 0, n); _sent += n; }
    public void Reconnect() { } public void SetNet(NetSim? n) { } public void Dispose() => _f.Dispose();
}
