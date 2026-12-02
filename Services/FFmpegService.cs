using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using VideoTrimmer.Models;

namespace VideoTrimmer.Services;

public sealed class FFmpegService
{
    public async Task<string> RunAsync(string tool, IEnumerable<string> arguments,
        CancellationToken token, Action<string>? onLine = null)
    {
        token.ThrowIfCancellationRequested();
        var bundled = Path.Combine(AppContext.BaseDirectory, "tools", tool + ".exe");
        var start = new ProcessStartInfo(File.Exists(bundled) ? bundled : tool + ".exe")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException(tool);
        using var cancellation = token.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
            { LoggingService.Write(error); }
        });

        var errors = process.StandardError.ReadToEndAsync();
        var output = new StringBuilder();
        while (await process.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            if (onLine is null) output.AppendLine(line);
            else onLine(line);
        }

        await process.WaitForExitAsync().ConfigureAwait(false);
        var diagnostic = await errors.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (process.ExitCode != 0) throw new IOException(diagnostic);
        return output.ToString();
    }
}

public sealed class FFprobeService(FFmpegService process)
{
    public async Task<VideoInfo> ReadAsync(string path, CancellationToken token)
    {
        FileValidationService.RequireInput(path);
        using var result = JsonDocument.Parse(await process.RunAsync("ffprobe",
            ["-v", "error", "-protocol_whitelist", "file", "-show_format", "-show_streams", "-of", "json", path], token));
        var root = result.RootElement;
        var streams = root.GetProperty("streams").EnumerateArray().ToArray();
        var video = streams.FirstOrDefault(s => s.GetProperty("codec_type").GetString() == "video" &&
            !(s.TryGetProperty("disposition", out var disposition) &&
              disposition.TryGetProperty("attached_pic", out var cover) && cover.GetInt32() == 1));
        if (video.ValueKind == JsonValueKind.Undefined) throw new InvalidDataException("No video stream.");
        var audio = streams.FirstOrDefault(s => s.GetProperty("codec_type").GetString() == "audio");
        var hasAudio = audio.ValueKind != JsonValueKind.Undefined;
        var format = root.GetProperty("format");
        if (!format.TryGetProperty("duration", out var duration) ||
            !double.TryParse(duration.GetString(), System.Globalization.CultureInfo.InvariantCulture, out var seconds) ||
            !double.IsFinite(seconds) || seconds <= 0 || seconds >= TimeSpan.MaxValue.TotalSeconds)
            throw new InvalidDataException("Unknown video duration.");

        return new(TimeSpan.FromSeconds(seconds), video.GetProperty("width").GetInt32(),
            video.GetProperty("height").GetInt32(), video.GetProperty("index").GetInt32(),
            hasAudio ? audio.GetProperty("index").GetInt32() : null,
            video.GetProperty("codec_name").GetString() ?? "",
            hasAudio ? audio.GetProperty("codec_name").GetString() : null);
    }
}

public static class FileValidationService
{
    public static void RequireInput(string path)
    {
        using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    }

    public static string Unique(string path)
    {
        var folder = Path.GetDirectoryName(path)!;
        var basename = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        var candidate = path;
        for (var number = 2; File.Exists(candidate) || Directory.Exists(candidate); number++)
            candidate = Path.Combine(folder, $"{basename}_{number:000}{extension}");
        return candidate;
    }

    public static void RequireSeparate(string source, string target)
    {
        if (StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(source), Path.GetFullPath(target)))
            throw new IOException("Source and destination are the same.");
    }
}
