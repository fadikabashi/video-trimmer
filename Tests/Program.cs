using System.Security.Cryptography;
using VideoTrimmer.Services;

var scratch = Path.Combine(Path.GetTempPath(), "اختبار الفيديو " + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
var ffmpeg = new FFmpegService();
var probe = new FFprobeService(ffmpeg);
var engine = new VideoTrimmingService(ffmpeg, probe);
var token = CancellationToken.None;
try
{
    var source = Path.Combine(scratch, "فيديو العائلة.mp4");
    await ffmpeg.RunAsync("ffmpeg", ["-v", "error", "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=30",
        "-f", "lavfi", "-i", "sine=frequency=440", "-t", "5", "-c:v", "libx264", "-g", "30", "-c:a", "aac", source], token);
    var digest = SHA256.HashData(await File.ReadAllBytesAsync(source));
    var info = await probe.ReadAsync(source, token);
    Require(info.CanCopy, "H.264/AAC compatibility");
    using (var playback = new VideoPlaybackService("--vout=dummy", "--aout=dummy"))
    {
        playback.Open(source);
        Require(playback.Player.Play(), "Start local playback");
        await WaitFor(() => playback.Player.IsSeekable && playback.Player.Time > 0, "Playback clock");
        playback.Player.Time = 2000;
        await WaitFor(() => playback.Player.Time >= 1900, "Playback seek");
        playback.Player.SetPause(true);
        await WaitFor(() => playback.Player.State == LibVLCSharp.Shared.VLCState.Paused, "Playback pause");
        playback.Player.Stop();
    }
    foreach (var fast in new[] { false, true })
    {
        var requested = Path.Combine(scratch, "مقطع.mp4");
        var output = await engine.ExportAsync(source, info, requested, TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(3), fast, null, token);
        var result = await probe.ReadAsync(output, token);
        Require(result.Duration.TotalSeconds is > 1.9 and < 2.2, "Duration");
        Require(result.Width == info.Width && result.Height == info.Height && result.AudioCodec == "aac", "Streams");
        Require(fast == (output != requested), "Existing clip preserved");
        var streamTiming = await ffmpeg.RunAsync("ffprobe", ["-v", "error", "-show_entries",
            "stream=start_time", "-of", "csv=p=0", output], token);
        var starts = streamTiming.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(value => double.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Require(starts.Length == 2 && Math.Abs(starts[0] - starts[1]) < .15, "Audio and video start timestamps");
    }

    await Throws<IOException>(() => engine.ExportAsync(source, info, source, TimeSpan.Zero, info.Duration, false, null, token));
    await Throws<ArgumentOutOfRangeException>(() => engine.ExportAsync(source, info, Path.Combine(scratch, "bad.mp4"),
        info.Duration, info.Duration, false, null, token));
    using var cancelled = new CancellationTokenSource();
    cancelled.Cancel();
    var cancelledPath = Path.Combine(scratch, "cancelled.mp4");
    await Throws<OperationCanceledException>(() => engine.ExportAsync(source, info, cancelledPath,
        TimeSpan.Zero, info.Duration, false, null, cancelled.Token));
    Require(!File.Exists(cancelledPath) && !Directory.EnumerateFiles(scratch, ".video-trimmer-*").Any(), "Cancellation cleanup");
    using var activeCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    var started = false;
    await Throws<OperationCanceledException>(() => ffmpeg.RunAsync("ffmpeg",
        ["-v", "error", "-re", "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=30",
         "-t", "30", "-progress", "pipe:1", "-f", "null", "-"], activeCancellation.Token, line =>
        {
            if (line != "progress=continue") return;
            started = true;
            activeCancellation.Cancel();
        }));
    Require(started, "A running FFmpeg process was cancelled.");

    var failedPath = Path.Combine(scratch, "failed.mp4");
    await Throws<IOException>(() => engine.ExportAsync(source, info with { VideoIndex = 999 }, failedPath,
        TimeSpan.Zero, info.Duration, false, null, token));
    Require(!File.Exists(failedPath) && !Directory.EnumerateFiles(scratch, ".video-trimmer-*").Any(), "Failure cleanup");

    var portrait = Path.Combine(scratch, "صامت.avi");
    await ffmpeg.RunAsync("ffmpeg", ["-v", "error", "-f", "lavfi", "-i", "testsrc2=size=120x240:rate=30",
        "-t", "2", "-c:v", "mpeg4", portrait], token);
    var portraitInfo = await probe.ReadAsync(portrait, token);
    Require(!portraitInfo.CanCopy && portraitInfo.AudioIndex is null, "Legacy silent video");
    var shortClip = await engine.ExportAsync(portrait, portraitInfo, Path.Combine(scratch, "short.mp4"),
        TimeSpan.FromSeconds(.5), TimeSpan.FromSeconds(.6), false, null, token);
    var shortInfo = await probe.ReadAsync(shortClip, token);
    Require(shortInfo.Duration.TotalSeconds is > 0 and < .2 && shortInfo.Height == 240 &&
        shortInfo.Width == 120 && shortInfo.AudioIndex is null, "Short silent portrait");
    var rotated = Path.Combine(scratch, "تم تدويره.mp4");
    await ffmpeg.RunAsync("ffmpeg", ["-v", "error", "-display_rotation:v:0", "90", "-i", source,
        "-c", "copy", rotated], token);
    var rotatedInfo = await probe.ReadAsync(rotated, token);
    var rotatedOutput = await engine.ExportAsync(rotated, rotatedInfo, Path.Combine(scratch, "upright.mp4"),
        TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), false, null, token);
    var upright = await probe.ReadAsync(rotatedOutput, token);
    Require(upright.Width == info.Height && upright.Height == info.Width, "Rotation preserved visually");

    var longVideo = Path.Combine(scratch, "long.mp4");
    await ffmpeg.RunAsync("ffmpeg", ["-v", "error", "-f", "lavfi", "-i", "color=size=32x32:rate=1/2",
        "-t", "10800", "-c:v", "libx264", "-preset", "ultrafast", longVideo], token);
    var longInfo = await probe.ReadAsync(longVideo, token);
    Require(longInfo.Duration == TimeSpan.FromHours(3), "Three-hour source duration");
    var tail = await engine.ExportAsync(longVideo, longInfo, Path.Combine(scratch, "tail.mp4"),
        TimeSpan.FromSeconds(10794), longInfo.Duration, false, null, token);
    Require((await probe.ReadAsync(tail, token)).Duration == TimeSpan.FromSeconds(6), "Trim near end of long source");
    var snapshot = await engine.CaptureAsync(source, Path.Combine(scratch, "صورة.png"), TimeSpan.FromSeconds(1), token);
    Require((await File.ReadAllBytesAsync(snapshot)).Take(4).SequenceEqual(new byte[] { 137, 80, 78, 71 }), "PNG snapshot");
    var afterExport = await File.ReadAllBytesAsync(source);
    Require(digest.SequenceEqual(SHA256.HashData(afterExport)), "Original file unchanged");
    Console.WriteLine("PASS: Unicode paths, VLC playback/seek/pause, accurate and fast exports, collisions, original protection, invalid selection, cancellation, processing failure, short silent portrait AVI, rotation, a three-hour source, and PNG capture.");
}
finally { Directory.Delete(scratch, recursive: true); }

static void Require(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
}

static async Task Throws<T>(Func<Task> run) where T : Exception
{
    try { await run(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

static async Task WaitFor(Func<bool> ready, string label)
{
    for (var attempt = 0; attempt < 100; attempt++)
    {
        if (ready()) return;
        await Task.Delay(50);
    }
    throw new InvalidOperationException(label);
}
