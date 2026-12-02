using CommunityToolkit.Mvvm.ComponentModel;
using VideoTrimmer.Models;

namespace VideoTrimmer.ViewModels;

public partial class EditorViewModel : ObservableObject
{
    [ObservableProperty] private string? source;
    [ObservableProperty] private VideoInfo? video;
    [ObservableProperty] private TimeSpan start;
    [ObservableProperty] private TimeSpan end;
    [ObservableProperty] private TimeSpan position;

    public bool HasSelection => Video is not null && Start >= TimeSpan.Zero && End > Start && End <= Video.Duration;

    public void Open(string path, VideoInfo info)
    {
        Source = path;
        Video = info;
        Position = TimeSpan.Zero;
        Reset();
    }

    public void Reset()
    {
        Start = TimeSpan.Zero;
        End = Video?.Duration ?? TimeSpan.Zero;
    }

    public static string Stamp(TimeSpan t) => FormattableString.Invariant(
        $"{(long)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds:000}");
}
