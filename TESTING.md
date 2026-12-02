# Test results

Run `dotnet run --project Tests/EngineTests.csproj` from the project root. The suite uses matching `ffmpeg.exe` and `ffprobe.exe` on PATH and generates its fixtures in a temporary folder.

## Verified

- Windows x64 WPF build with zero warnings and zero errors.
- Arabic Unicode filenames and paths with spaces.
- Headless LibVLC playback, seek and pause.
- Accurate and fast H.264/AAC exports, stream dimensions, reported output duration, and alignment of audio and video start timestamps.
- Output-name collisions, same-source rejection, and original-file SHA-256 comparison.
- Invalid ranges, cancellation before launch, cancellation during an active FFmpeg process, and cleanup after an export error.
- Short silent portrait AVI export, rotation metadata converted to correctly oriented pixels, a six-second export near the end of a three-hour source, and PNG frame capture.
- Self-contained Windows release build and startup of the Arabic window.
- Inno Setup compilation.
- Version 1.0.1 WPF layout measurement confirmed that all four trim buttons are immediately below the preview and outside the scroll area in Arabic and English. The checks covered compact and standard window sizes, font settings of 20 and 28, a long filename, and loading the window icon.
- Version 1.1.0 passed the same WPF layout checks with the dedication visible. A WPF check also verified setting and moving markers, rejecting a marker crossing, zooming to 60 seconds, and extracting a thumbnail from an Arabic filename. The export engine regression suite passed.
- Version 1.1.1 WPF checks verified the maximized startup state and the dedication in the native title in Arabic and English. The trim layout checks still passed.
- Version 1.2.0 WPF checks verified the left playback panel, right preview, trim controls, and timeline bounds in Arabic and English at client sizes from 780 × 520 to 1880 × 985 and font settings of 20 and 28. The primary window has no scroll container. The compact layout scales the playback panel when space is limited.

## Manual checks still open

The Windows Computer Use helper denied interaction with the release executable. The full desktop flow has not been observed. Run it with generated sample videos before depending on it for family archives.

- Open videos through the file picker and drag and drop. Mark, preview, save, and repeat from the same source. Check the installer with a clean Windows test account.
- Confirm Arabic RTL and English LTR at multiple display scales, keyboard-only use, full-screen exit, dark/light themes, large fonts, and settings restored after restart.
- Check A/V sync by listening to a known synchronized recording. Check an interlaced recording, VFR, large files, and interactive seeking through a long video.
- Cancel a save through the desktop, fill a disposable test destination, and disconnect a test USB drive during export. Verify that no incomplete clip is presented as saved and that the original is intact.
