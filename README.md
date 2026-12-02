# Video Trimmer

Offline Arabic-first family video trimming for Windows x64. Start by opening a video, move the playback cursor and mark the beginning and end, then preview and save the selection.

## Build

Run `dotnet build VideoTrimmer.csproj` with the .NET 10 SDK. For local development, put matching 64-bit FFmpeg and FFprobe binaries on PATH or pass `-p:FFmpegDirectory=<bin-directory>` to the build. FFmpeg must provide libx264 and AAC encoders. LibVLC and its plugins come from NuGet.

## Release

Run the publish script from PowerShell. The FFmpeg binary directory should have the distributor's `LICENSE.txt` one level above it.

```powershell
./Installer/Publish.ps1 -FFmpegDirectory 'C:\ffmpeg\bin' -Iscc 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
```

Omit `-Iscc` to publish only the self-contained folder in `artifacts/win-x64`. Keep that folder together when copying it to another computer. The installer is written to `artifacts/VideoTrimmer-Setup-x64.exe`. Both deliverables run offline. Rebuilding can require access to NuGet and the upstream license files.

The app display names live in `Product` in `App.xaml.cs`. Update `AppName` in the Inno Setup script to rename the installer and shortcuts. The settings directory is `%LOCALAPPDATA%\VideoTrimmer`.

## Using the app

1. Open a family video, or drag it into the window.
2. Move the playback position and use **Set Start** and **Set End**. Drag the two markers on the shared timeline to adjust the highlighted range. For long videos, **Zoom around clip** shows a 60-second window. You can also enter timestamps as `HH:MM:SS.fff`. Hours can exceed 23.
3. Choose **Preview Selected Clip** to play from the start to the end marker.
4. Choose **Trim & Save**. Check the suggested name and use **Change folder** if needed. After saving, select **Trim Another Clip** to create another clip from the same source.

The preview is on the right and playback controls are on the left. The trim buttons, timeline, and time fields are below the preview. The main window does not use scrolling. Select **Clip images** to open thumbnails near both selection points.

Accurate mode encodes H.264 video and AAC audio in MP4. Fast mode copies H.264 video with AAC or silent audio and may start before the chosen point. An existing file is always preserved. When a name already exists, the app offers a different name.

## Dependency compatibility

The Windows x64 build restored and compiled with .NET SDK 10.0.404, CommunityToolkit.Mvvm 8.4.0, LibVLCSharp.WPF 3.10.2 and VideoLAN.LibVLC.Windows 3.0.21. The supplied local build uses FFmpeg/FFprobe N-128251-g6d1bfd7609 and Inno Setup 6.7.3. Check Microsoft's [.NET Windows support table](https://learn.microsoft.com/en-us/dotnet/core/install/windows#supported-versions) for eligible Windows 10 editions.

## Known limitations

- Accurate cuts are bounded by available video frames and audio samples. Subtitles, chapters, and secondary audio tracks are omitted. Accurate mode uses standard 4:2:0 MP4 encoding, which requires even frame dimensions.
- Some recordings with damaged indexes or no probeable duration may require repair before editing.
- The development installer is unsigned. The interactive acceptance checks and Windows 10 installation have not been verified. See [TESTING.md](TESTING.md).

See [THIRD-PARTY.md](THIRD-PARTY.md) for redistribution details.
