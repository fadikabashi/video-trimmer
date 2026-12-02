namespace VideoTrimmer.Models;

public sealed record VideoInfo(TimeSpan Duration, int Width, int Height, int VideoIndex,
    int? AudioIndex, string VideoCodec, string? AudioCodec)
{
    public bool CanCopy => VideoCodec == "h264" && (AudioCodec is null or "aac");
}

public sealed record ExportProgress(int Percent, TimeSpan? Remaining);

public sealed class Preferences
{
    public bool Arabic { get; set; } = true;
    public bool Dark { get; set; } = true;
    public bool Fast { get; set; }
    public bool AutomaticNames { get; set; } = true;
    public double FontSize { get; set; } = 20;
    public double Width { get; set; } = 1100;
    public double Height { get; set; } = 850;
    public int Volume { get; set; } = 80;
    public string? OutputFolder { get; set; }
    public List<RecentVideo> Videos { get; set; } = [];
    public List<string> Clips { get; set; } = [];
}

public sealed record RecentVideo(string Path, double Seconds);
