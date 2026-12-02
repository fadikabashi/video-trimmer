using LibVLCSharp.Shared;

namespace VideoTrimmer.Services;

public sealed class VideoPlaybackService : IDisposable
{
    private readonly LibVLC engine;
    public MediaPlayer Player { get; }

    public VideoPlaybackService(params string[] outputOptions)
    {
        Core.Initialize();
        engine = new LibVLC(["--no-video-title-show", "--no-metadata-network-access", .. outputOptions]);
        Player = new MediaPlayer(engine);
    }

    public void Open(string path)
    {
        Player.Stop();
        using var media = new Media(engine, path, FromType.FromPath);
        Player.Media = media;
    }

    public void Dispose()
    {
        Player.Dispose();
        engine.Dispose();
    }
}
