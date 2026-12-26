Put Windows `ffmpeg.exe` and `ffprobe.exe` with libsrt, librist, libx264 and libx265 in this folder before building the Windows app. They are zipped into the exe and unpacked on first run.

CI downloads the BtbN static GPL build (https://github.com/BtbN/FFmpeg-Builds) and checks that it has SRT.
