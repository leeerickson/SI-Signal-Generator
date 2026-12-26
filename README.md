# SI Signal Generator

Test signals for SRT and other video paths. It makes known pictures and sounds, sends them down the path, and measures what comes out at the far end.

![icon](assets/icon-256.png)

## The tests

319 tests in eight groups. `sisignal list` prints them all, and the app shows each one with a picture, what it checks and what to look for.

| Group | Tests | What is in it |
|---|---|---|
| Video | 76 | SMPTE, EBU and HDR colour bars, PLUGE, ramps, steps, resolution, zone plates, chroma, geometry, SDI stress fields |
| Motion | 23 | Rolls, pans, judder, cuts, fades, flashes, fractal zoom |
| Graphics | 18 | Lower thirds, tickers, credits, logo, scoreboard, small text |
| Audio | 47 | Line-up tone, channel ident in stereo, 5.1 and 7.1, up to 8 tracks, sweeps, noise, phase, loudness, bursts, gaps |
| Sync | 21 | Flash and beep at several frame rates, known offsets of 20 to 500 ms, clock drift, countdowns, latency clock |
| Stream | 68 | Codecs and profiles, frame rates, scan types, sizes, audio codecs, CEA-608 captions, SCTE-35, transport stream faults |
| Load | 26 | Pictures that are hard to encode, bitrate steps and swings, several streams at once |
| Network | 40 | Loss, bursts, jitter, delay, reordering, duplicates, bandwidth limits, outages, small packets, typical real links |

Test numbers are permanent: the number is coded into the picture so the checker knows what it is looking at.

## Sending

SRT (caller, listener, rendezvous, with encryption and stream ID), UDP, RTP, RIST, RTMP, or a file (.ts, .mp4, .mov, .mkv, .mxf). H.264, HEVC and MPEG-2, on the processor or an NVIDIA, Intel, AMD or Apple encoder. Tests can be switched without dropping the SRT connection.

SRT passes through a small relay inside the app. It reads round trip time, loss and resends from the SRT packets, and it is also the network simulator.

## Checking

The checker takes an SRT stream, any other address FFmpeg can read, or a recording, and reports:

- lip sync, and whether it drifts
- delay from sender to receiver (as good as the match between the two computers' clocks)
- lost, repeated and out-of-order frames
- picture levels against the original chart, naming a wrong colour matrix, a range mix-up or swapped colour channels
- which sound channel is which, its level, phase and loudness
- transport stream health (continuity, PCR, PAT/PMT, captions and cues present)
- SRT round trip, latency, loss and resends

It needs the thin measurement strip at the top of the picture, which carries the frame number, send time and test number. The strip survives scaling and heavy compression, but not a crop or a graphic over it.

## Command line

```
sisignal list
sisignal send bars-rp219 --to srt://203.0.113.10:9000 --latency 400
sisignal send sync-basic --to clip.ts --seconds 30
sisignal check "srt://0.0.0.0:9000?mode=listener"
sisignal loop network                 # send to this computer over SRT and measure
sisignal --ui                         # the app's interface in a browser (Linux)
```

It needs FFmpeg with libsrt next to it, on PATH, or in `SIGNALGEN_FFMPEG` and `SIGNALGEN_FFPROBE`. The exit code is 1 when a check finds a problem.

## Limits

- 4K at 50 or 60 fps needs a graphics-card encoder on most computers. The app says so when the encoder falls behind.
- Dolby E is not included.
- The network simulator works on SRT only.
- Some tests flash, are loud or break the stream on purpose. They carry a warning. Don't send those to viewers.

## Building

- Engine and command line: `dotnet build src/SignalGen.Cli -c Release` (.NET 8, any OS).
- `sisignal verify all` renders every test. `tools/smoke-test.sh <sisignal>` sends a selection over SRT and measures it.
- Windows app: put `ffmpeg.exe` and `ffprobe.exe` in `third_party/ffmpeg`, then `dotnet publish src/SignalGen.App -c Release -o publish`.
- Mac app: `tools/make-mac-app.sh osx-arm64|osx-x64 <ffmpeg> <ffprobe>`.
- The interface is in `web/`. Set `SIGNALGEN_WEB` to that folder to edit it without rebuilding.
- CI builds both apps and attaches them to `v*` releases. Signing turns on the same way as in SI FileScope: the variable `SIGNING_ENABLED` for Windows, the `MAC_CERT_…` and `APPLE_…` secrets for Mac.

## Licence

GPL-3.0 (see LICENSE). The bundled FFmpeg build is GPL too. The fonts are under the SIL Open Font License (`src/SignalGen.Core/Fonts/LICENSES.txt`).
