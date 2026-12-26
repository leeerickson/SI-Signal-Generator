using System.Text.Json;
using System.Text.Json.Serialization;

namespace SignalGen;

public static class Json
{
    public static readonly JsonSerializerOptions Opt = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals | JsonNumberHandling.AllowReadingFromString,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
}

/// <summary>What the operator chooses: format, codec, labels and where the signal goes.</summary>
public sealed class Settings
{
    // picture
    public string Size { get; set; } = "1920x1080";
    public string Fps { get; set; } = "30000/1001";
    public string Codec { get; set; } = "h264";        // h264 | hevc | mpeg2
    public string Encoder { get; set; } = "cpu";       // cpu | nvenc | qsv | amf | videotoolbox
    public int Depth { get; set; } = 8;
    public string Chroma { get; set; } = "420";
    public int Kbps { get; set; } = 8000;
    public double GopSec { get; set; } = 1;
    public bool Cbr { get; set; } = true;
    // sound
    public string AudioCodec { get; set; } = "aac";    // aac | mp2 | ac3 | eac3 | opus | s302m | none
    public int AudioKbps { get; set; } = 192;
    public double LineUp { get; set; } = -20;          // dBFS: -20 SMPTE, -18 EBU
    // overlays
    public bool Label { get; set; } = true;
    public bool Strip { get; set; } = true;
    public string Station { get; set; } = "";
    // where it goes
    public string Proto { get; set; } = "srt";         // srt | udp | rtp | rist | rtmp | file
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 9000;
    public string Mode { get; set; } = "caller";       // caller | listener | rendezvous
    public int Latency { get; set; } = 200;            // ms
    public string Passphrase { get; set; } = "";
    public int KeyLen { get; set; } = 16;
    public string StreamId { get; set; } = "";
    public int PktSize { get; set; } = 1316;
    public int Overhead { get; set; } = 25;            // SRT recovery bandwidth, %
    public int Copies { get; set; } = 1;
    public string Url { get; set; } = "";              // rtmp(s):// address
    public string File { get; set; } = "";
    public double Seconds { get; set; }                // 0 = until stopped (files: 30 s)
    /// <summary>SRT statistics and the network simulator: SRT goes through a small relay inside the app.</summary>
    public bool Relay { get; set; } = true;
    public NetSim? Net { get; set; }                   // operator's own network simulation

    public Settings Clone() => JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(this, Json.Opt), Json.Opt)!;
    [JsonIgnore] public int W => int.Parse(Size.Split('x')[0]);
    [JsonIgnore] public int H => int.Parse(Size.Split('x')[1]);
    [JsonIgnore] public double FpsValue => Rate(Fps);
    public static double Rate(string f) { var p = f.Split('/'); var c = System.Globalization.CultureInfo.InvariantCulture; return p.Length == 2 ? double.Parse(p[0], c) / double.Parse(p[1], c) : double.Parse(p[0], c); }
}

/// <summary>What a test changes about the operator's settings while it runs. Null = leave alone.</summary>
public sealed class Override
{
    public string? Size { get; set; }
    public string? Fps { get; set; }
    public string? Codec { get; set; }
    public string? Profile { get; set; }
    public int? Depth { get; set; }
    public string? Chroma { get; set; }
    public int? Kbps { get; set; }
    public double? GopSec { get; set; }
    public int? BFrames { get; set; }
    public bool? Cbr { get; set; }
    public string? Scan { get; set; }              // tff | bff | psf
    public string? AudioCodec { get; set; }
    public int? AudioKbps { get; set; }
    public int? AudioRate { get; set; }
    public string? VArgs { get; set; }             // extra FFmpeg encoder options, space separated
    public string? MuxArgs { get; set; }
    public double? TsOffset { get; set; }          // first timestamp, seconds
    public string? Color { get; set; }             // hlg | pq
    public int? PktSize { get; set; }
    public int? Copies { get; set; }
    public bool? Strip { get; set; }
    public bool? Label { get; set; }

    public string Describe()
    {
        var l = new List<string>();
        if (Codec != null || Profile != null) l.Add(string.Join(" ", new[] { Codec switch { "h264" => "H.264", "hevc" => "HEVC", "mpeg2" => "MPEG-2", _ => null }, Profile }.Where(x => x != null)));
        if (Size != null) l.Add(Size);
        if (Fps != null) l.Add($"{Settings.Rate(Fps):0.###} fps");
        if (Scan != null) l.Add(Scan switch { "tff" => "interlaced, top field first", "bff" => "interlaced, bottom field first", _ => "progressive sent as interlaced (PsF)" });
        if (Depth != null) l.Add($"{Depth}-bit");
        if (Chroma != null) l.Add("4:" + Chroma[1] + ":" + Chroma[2]);
        if (Kbps != null) l.Add(Kbps >= 1000 ? $"{Kbps / 1000.0:0.#} Mb/s video" : $"{Kbps} kb/s video");
        if (GopSec != null) l.Add(GopSec == 0 ? "every frame a keyframe" : $"keyframe every {GopSec:0.##} s");
        if (BFrames != null) l.Add($"{BFrames} B-frames");
        if (Cbr == false) l.Add("variable bitrate");
        if (Color != null) l.Add(Color == "hlg" ? "BT.2020 HLG" : "BT.2020 PQ");
        if (AudioCodec != null) l.Add(AudioCodec == "none" ? "no audio" : "audio " + AudioCodec switch { "s302m" => "SMPTE 302M PCM", "ac3" => "Dolby Digital", "eac3" => "Dolby Digital Plus", "mp2" => "MPEG Layer II", "opus" => "Opus", _ => "AAC" });
        if (AudioKbps != null) l.Add($"audio {AudioKbps} kb/s");
        if (AudioRate != null) l.Add($"audio {AudioRate / 1000.0:0.#} kHz");
        if (PktSize != null) l.Add($"{PktSize}-byte packets");
        if (Copies != null) l.Add($"{Copies} streams at once");
        if (TsOffset != null) l.Add("timestamps start near the 26.5-hour rollover");
        return string.Join(" · ", l);
    }
}

/// <summary>Network conditions applied to every packet in both directions.</summary>
public sealed class NetSim
{
    public double Loss { get; set; }          // %
    public double Burst { get; set; } = 1;    // mean lost packets in a row
    public double Delay { get; set; }         // ms, one way
    public double Jitter { get; set; }        // ms, +/-
    public double Reorder { get; set; }       // %
    public double Dup { get; set; }           // %
    public double Kbps { get; set; }          // capacity, 0 = unlimited
    public double QueueMs { get; set; } = 300;// router buffer when capacity is limited
    public double OutEvery { get; set; }      // s between outages
    public double OutLen { get; set; }        // s
    public int Mtu { get; set; }              // drop UDP payloads larger than this
    public double Ramp { get; set; }          // s: loss (or delay) climbs from 0 to full over this time, then restarts
    public bool OneWay { get; set; }          // only the outgoing direction

    public string Describe()
    {
        var l = new List<string>();
        if (Loss > 0) l.Add($"{Loss:0.##} % loss" + (Burst > 1 ? $" in bursts of about {Burst:0}" : ""));
        if (Delay > 0) l.Add($"{Delay:0} ms delay each way");
        if (Jitter > 0) l.Add($"±{Jitter:0} ms jitter");
        if (Reorder > 0) l.Add($"{Reorder:0.#} % out of order");
        if (Dup > 0) l.Add($"{Dup:0.#} % duplicated");
        if (Kbps > 0) l.Add($"{Kbps / 1000:0.#} Mb/s limit");
        if (OutLen > 0) l.Add($"link cut for {OutLen:0.##} s every {OutEvery:0} s");
        if (Mtu > 0) l.Add($"packets over {Mtu} bytes dropped");
        if (Ramp > 0) l.Add($"rising over {Ramp:0} s");
        if (OneWay && l.Count > 0) l.Add("outgoing direction only");
        return string.Join(" · ", l);
    }
}

/// <summary>Damage or extra data put into the transport stream after the encoder.</summary>
public sealed class TsFault
{
    public string Kind { get; set; } = "";
    public double Every { get; set; } = 5;    // seconds
    public double Amount { get; set; }        // meaning depends on Kind
}

/// <summary>Total stream bitrate schedule, made by adding null packets to the encoder's output.</summary>
public sealed class LoadPlan
{
    public double[] Mbps { get; set; } = Array.Empty<double>();
    public double StepSec { get; set; } = 10;
    public bool Smooth { get; set; }
}

/// <summary>What the far-end check should find for one audio channel.</summary>
public sealed record ChanExpect(string Name, double Freq, double Db);

public sealed class TestDef
{
    public int Num { get; set; }
    public string Id { get; set; } = "";
    public string Cat { get; set; } = "";
    public string Group { get; set; } = "";
    public string Name { get; set; } = "";
    public string What { get; set; } = "";
    public string Look { get; set; } = "";
    /// <summary>Flashing pictures, loud sound, or something that can upset gear on air.</summary>
    public string? Warn { get; set; }
    /// <summary>The signal is meant to break; lost frames are information, not a fail.</summary>
    public bool Hard { get; set; }
    public string? Still { get; set; }
    [JsonIgnore] public Func<Graph, string>? Video { get; set; }
    [JsonIgnore] public Func<Graph, AudioSpec> Audio { get; set; } = Tones.LineUp;
    public Override? Over { get; set; }
    public NetSim? Net { get; set; }
    public TsFault? Fault { get; set; }
    public LoadPlan? Load { get; set; }
    public string? Captions { get; set; }          // popon | rollup | painton | cc3 | dense
    public double ReconnectEvery { get; set; }
    /// <summary>The audio carries the sync beep, so lip sync can be measured. The value is the deliberate offset (ms, + = audio late).</summary>
    public double? SyncMs { get; set; }
    public double SyncPpm { get; set; }
    public ChanExpect[]? Channels { get; set; }
    public string Sets => Over?.Describe() ?? "";
    public string NetText => Net?.Describe() ?? "";
}

public sealed class AudioSpec
{
    /// <summary>One entry per audio track: channel layout and an aevalsrc expression list, or a full source chain.</summary>
    public List<(string layout, string expr, bool chain)> Tracks { get; } = new();
    public AudioSpec Add(string layout, params string[] expr) { Tracks.Add((layout, string.Join("|", expr), false)); return this; }
    public AudioSpec Chain(string layout, string chain) { Tracks.Add((layout, chain, true)); return this; }
    public static AudioSpec Of(string layout, params string[] expr) => new AudioSpec().Add(layout, expr);
}
