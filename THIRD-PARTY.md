# Third-party notices

- CommunityToolkit.Mvvm is MIT licensed. The pinned NuGet package contains its license.
- LibVLCSharp.WPF and LibVLCSharp are LGPL-2.1-or-later. The corresponding source is published by VideoLAN at https://code.videolan.org/videolan/LibVLCSharp.
- VideoLAN.LibVLC.Windows is distributed by VideoLAN. See the package's bundled notices for the engine and modules, and https://code.videolan.org/videolan/vlc for source.
- FFmpeg and FFprobe are separate executables. The exact build determines its license and corresponding source requirements. Builds with libx264 are typically GPL builds. Keep the binary distributor's notices and exact corresponding source and build instructions with any redistribution. See https://ffmpeg.org/legal.html.
- The self-contained Microsoft .NET runtime includes its license and third-party notices. Inno Setup is used to build the installer.

The workspace release uses yt-dlp FFmpeg Builds' Windows x64 GPL static build, N-128251-g6d1bfd7609-20261031. Its upstream FFmpeg revision is available at https://github.com/FFmpeg/FFmpeg/commit/6d1bfd7609. The binary distributor publishes its build scripts and dependency instructions at https://github.com/yt-dlp/FFmpeg-Builds. The publish script records the binary's complete configure flags in `licenses/FFmpeg-build.txt`. Collect the corresponding sources for that exact build and its linked libraries before redistributing the installer.
