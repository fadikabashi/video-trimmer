# Development plan

1. Pin .NET 10 WPF, CommunityToolkit.Mvvm and LibVLCSharp/LibVLC 3. Verify the build with the Windows SDK toolchain.
2. Build a bilingual high-contrast window with keyboard-accessible controls.
3. Connect local playback, seeking and remembered positions.
4. Add range markers, timestamp editing and clip preview.
5. Export to a staging file with FFmpeg and validate using FFprobe before committing.
6. Add settings, history, snapshots and diagnostics.
7. Exercise export with generated fixtures and run desktop acceptance checks.
8. Publish win-x64 and package with Inno Setup when available.
