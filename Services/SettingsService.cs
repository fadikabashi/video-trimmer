using System.IO;
using System.Text.Json;
using VideoTrimmer.Models;

namespace VideoTrimmer.Services;

public sealed class SettingsService
{
    internal static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoTrimmer");
    private static readonly string Pathname = Path.Combine(Folder, "settings.json");

    public Preferences Load()
    {
        try
        {
            return File.Exists(Pathname)
                ? JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Pathname)) ?? new()
                : new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            LoggingService.Write(error);
            return new();
        }
    }

    public void Save(Preferences settings)
    {
        Directory.CreateDirectory(Folder);
        var staging = Path.Combine(Folder, Guid.NewGuid() + ".json");
        try
        {
            File.WriteAllText(staging, JsonSerializer.Serialize(settings));
            File.Move(staging, Pathname, overwrite: true);
        }
        finally { File.Delete(staging); }
    }
}

public static class LoggingService
{
    private static readonly object Sync = new();

    public static void Write(Exception error)
    {
        lock (Sync)
        {
            try
            {
                Directory.CreateDirectory(SettingsService.Folder);
                var log = Path.Combine(SettingsService.Folder, "errors.log");
                if (File.Exists(log) && new FileInfo(log).Length > 2_000_000)
                    File.Move(log, log + ".old", overwrite: true);
                File.AppendAllText(log, $"{DateTimeOffset.Now:O} {error}{Environment.NewLine}");
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
        }
    }
}

public sealed class RecentFilesService(Preferences settings)
{
    public double Position(string path) => settings.Videos
        .Find(item => StringComparer.OrdinalIgnoreCase.Equals(item.Path, path))?.Seconds ?? 0;

    public void Remember(string path, double seconds)
    {
        settings.Videos.RemoveAll(item => StringComparer.OrdinalIgnoreCase.Equals(item.Path, path));
        settings.Videos.Insert(0, new(path, seconds));
        if (settings.Videos.Count > 12) settings.Videos.RemoveAt(12);
    }

    public void Exported(string path)
    {
        settings.Clips.RemoveAll(item => StringComparer.OrdinalIgnoreCase.Equals(item, path));
        settings.Clips.Insert(0, path);
        if (settings.Clips.Count > 12) settings.Clips.RemoveAt(12);
    }
}
