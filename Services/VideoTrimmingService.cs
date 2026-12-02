using System.Diagnostics;
using System.Globalization;
using System.IO;
using VideoTrimmer.Models;

namespace VideoTrimmer.Services;

public sealed class VideoTrimmingService(FFmpegService ffmpeg, FFprobeService probe)
{
    public async Task<string> ExportAsync(string source, VideoInfo info, string destination, TimeSpan start,
        TimeSpan end, bool fast, IProgress<ExportProgress>? progress, CancellationToken token)
    {
        if (start < TimeSpan.Zero || end <= start || end > info.Duration)
            throw new ArgumentOutOfRangeException(nameof(start));
        if (fast && !info.CanCopy) throw new InvalidOperationException("Incompatible streams.");
        FileValidationService.RequireSeparate(source, destination);
        FileValidationService.RequireInput(source);
        var folder = Path.GetDirectoryName(Path.GetFullPath(destination))!;
        var staging = Path.Combine(folder, $".video-trimmer-{Guid.NewGuid():N}.mp4");
        var duration = end - start;
        var args = new List<string>
        {
            "-hide_banner", "-nostdin", "-loglevel", "error", "-n",
            "-ss", Seconds(start), "-protocol_whitelist", "file", "-i", source,
            "-t", Seconds(duration), "-map", $"0:{info.VideoIndex}"
        };
        if (info.AudioIndex is int audioIndex) args.AddRange(["-map", $"0:{audioIndex}"]);
        if (fast) args.AddRange(["-c", "copy"]);
        else args.AddRange(["-vf", "bwdif=mode=send_frame:deint=interlaced,format=yuv420p",
            "-c:v", "libx264", "-preset", "medium", "-crf", "18", "-fps_mode", "passthrough",
            "-c:a", "aac", "-b:a", "192k"]);
        args.AddRange(["-map_chapters", "-1", "-movflags", "+faststart", "-progress", "pipe:1", staging]);
        var elapsed = Stopwatch.StartNew();
        try
        {
            await ffmpeg.RunAsync("ffmpeg", args, token, line =>
            {
                const string prefix = "out_time_us=";
                if (!line.StartsWith(prefix, StringComparison.Ordinal) ||
                    !long.TryParse(line.AsSpan(prefix.Length), CultureInfo.InvariantCulture, out var us)) return;
                var ratio = Math.Clamp(us / duration.TotalMicroseconds, 0, 1);
                var remaining = ratio is > 0.02 and < 1
                    ? TimeSpan.FromSeconds(elapsed.Elapsed.TotalSeconds * (1 - ratio) / ratio)
                    : (TimeSpan?)null;
                progress?.Report(new(Math.Min(99, (int)(ratio * 100)), remaining));
            });
            var output = await probe.ReadAsync(staging, token);
            if (output.Width <= 0 || output.Height <= 0 || output.VideoCodec != "h264" ||
                (info.AudioIndex.HasValue && output.AudioCodec != "aac"))
                throw new InvalidDataException("Unexpected output streams.");
            token.ThrowIfCancellationRequested();
            destination = FileValidationService.Unique(destination);
            File.Move(staging, destination, overwrite: false);
            progress?.Report(new(100, null));
            return destination;
        }
        finally { DeleteStaging(staging); }
    }

    public async Task<string> CaptureAsync(string source, string destination, TimeSpan position, CancellationToken token)
    {
        FileValidationService.RequireSeparate(source, destination);
        var staging = Path.Combine(Path.GetDirectoryName(destination)!, $".video-trimmer-{Guid.NewGuid():N}.png");
        try
        {
            await ffmpeg.RunAsync("ffmpeg", ["-nostdin", "-v", "error", "-n", "-ss", Seconds(position),
                "-protocol_whitelist", "file", "-i", source, "-map", "0:V:0", "-frames:v", "1", staging], token);
            if (new FileInfo(staging).Length == 0) throw new InvalidDataException("Empty frame.");
            token.ThrowIfCancellationRequested();
            destination = FileValidationService.Unique(destination);
            File.Move(staging, destination);
            return destination;
        }
        finally { DeleteStaging(staging); }
    }

    private static string Seconds(TimeSpan value) => value.TotalSeconds.ToString("0.######", CultureInfo.InvariantCulture);

    private static void DeleteStaging(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { LoggingService.Write(error); }
    }
}
