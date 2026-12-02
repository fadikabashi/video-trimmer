using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VideoTrimmer.Services;
using static VideoTrimmer.ViewModels.EditorViewModel;

namespace VideoTrimmer.Views;

public partial class MainWindow
{
    private const double TimelineInset = 20;
    private const double ZoomSeconds = 60;
    private Canvas timeline = null!;
    private Border track = null!;
    private Border highlight = null!;
    private Thumb startHandle = null!;
    private Thumb endHandle = null!;
    private Thumb playhead = null!;
    private Button zoomButton = null!;
    private double visibleStart;
    private double visibleEnd;
    private bool zoomed;
    private CancellationTokenSource? thumbnailWork;
    private readonly FFmpegService frameReader;

    private void BuildTimeline()
    {
        var labels = new WrapPanel { Margin = new(0, 0, 0, 2) };
        controls.Children.Add(labels);
        times = Text(labels, "", true);
        selectionTimes = Text(labels, "");
        AutomationProperties.SetLiveSetting(selectionTimes, AutomationLiveSetting.Polite);
        timeline = new Canvas { Height = 66, Background = surface, ClipToBounds = true,
            FlowDirection = FlowDirection.LeftToRight };
        controls.Children.Add(timeline);
        requiresVideo.Add(timeline);
        track = new Border { Background = field, Height = 9, CornerRadius = new(4), IsHitTestVisible = false };
        highlight = new Border { Background = accent, Height = 9, CornerRadius = new(4), IsHitTestVisible = false };
        timeline.Children.Add(track);
        timeline.Children.Add(highlight);
        startHandle = AddHandle(L("بداية المقطع", "Clip start"), "◀", 0, (value) => MoveEndpoint(true, value), () => editor.Start);
        endHandle = AddHandle(L("نهاية المقطع", "Clip end"), "▶", 38, (value) => MoveEndpoint(false, value), () => editor.End);
        playhead = AddHandle(L("موضع التشغيل", "Playback position"), "●", 19,
            (value) => Seek(value.TotalSeconds), () => editor.Position);
        timeline.SizeChanged += (_, _) => DrawTimeline();
        timeline.MouseLeftButtonDown += (_, e) =>
        {
            if (e.Source != timeline) return;
            Seek(TimeAt(e.GetPosition(timeline).X).TotalSeconds);
            playhead.Focus();
        };
    }

    private Thumb AddHandle(string name, string symbol, double top, Action<TimeSpan> change, Func<TimeSpan> current)
    {
        var thumb = new Thumb
        {
            Width = 38, Height = 28, Focusable = true, Cursor = Cursors.SizeWE,
            Background = field, Foreground = foreground, ToolTip = name
        };
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, field);
        border.SetValue(Border.BorderBrushProperty, foreground);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        var glyph = new FrameworkElementFactory(typeof(TextBlock));
        glyph.SetValue(TextBlock.TextProperty, symbol);
        glyph.SetValue(TextBlock.ForegroundProperty, foreground);
        glyph.SetValue(TextBlock.FontSizeProperty, 15d);
        glyph.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        glyph.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(glyph);
        thumb.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = border };
        AutomationProperties.SetName(thumb, name);
        AutomationProperties.SetHelpText(thumb, L("استخدم السهمين لتحريك العلامة", "Use the arrow keys to move the marker"));
        Canvas.SetTop(thumb, top);
        timeline.Children.Add(thumb);
        thumb.PreviewMouseLeftButtonDown += (_, _) => thumb.Focus();
        thumb.DragDelta += (_, _) => change(TimeAt(Mouse.GetPosition(timeline).X));
        thumb.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Left or Key.Right)) return;
            var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 5 : .1;
            var target = current().TotalSeconds + (e.Key == Key.Left ? -step : step);
            change(TimeSpan.FromSeconds(Math.Clamp(target, visibleStart, visibleEnd)));
            e.Handled = true;
        };
        return thumb;
    }

    private void MoveEndpoint(bool first, TimeSpan value)
    {
        if (editor.Video is null || (first ? value >= editor.End : value <= editor.Start)) return;
        if (value == (first ? editor.Start : editor.End)) return;
        SetMarkerValue(first, value);
    }

    private double TrackWidth => Math.Max(1, timeline.ActualWidth - 2 * TimelineInset);

    private TimeSpan TimeAt(double x)
    {
        var fraction = Math.Clamp((x - TimelineInset) / TrackWidth, 0, 1);
        return TimeSpan.FromSeconds(visibleStart + fraction * (visibleEnd - visibleStart));
    }

    private double PositionAt(TimeSpan time)
    {
        var fraction = (time.TotalSeconds - visibleStart) / Math.Max(.001, visibleEnd - visibleStart);
        return TimelineInset + Math.Clamp(fraction, 0, 1) * TrackWidth;
    }

    private void DrawTimeline()
    {
        var left = PositionAt(editor.Start);
        var right = PositionAt(editor.End);
        Canvas.SetLeft(track, TimelineInset);
        Canvas.SetTop(track, 28);
        track.Width = TrackWidth;
        Canvas.SetLeft(highlight, left);
        Canvas.SetTop(highlight, 28);
        highlight.Width = Math.Max(0, right - left);
        PlaceHandle(startHandle, editor.Start);
        PlaceHandle(endHandle, editor.End);
        PlaceHandle(playhead, editor.Position);
    }

    private void PlaceHandle(Thumb handle, TimeSpan time)
    {
        handle.Visibility = time.TotalSeconds >= visibleStart && time.TotalSeconds <= visibleEnd
            ? Visibility.Visible : Visibility.Hidden;
        Canvas.SetLeft(handle, PositionAt(time) - handle.Width / 2);
        AutomationProperties.SetItemStatus(handle, Stamp(time));
    }

    private void ResetTimelineView()
    {
        zoomed = false;
        visibleStart = 0;
        visibleEnd = editor.Video?.Duration.TotalSeconds ?? 0;
        UpdateZoomButton();
    }

    private void ToggleTimelineZoom()
    {
        if (editor.Video is not { } video) return;
        if (zoomed) ResetTimelineView();
        else
        {
            var duration = video.Duration.TotalSeconds;
            var center = editor.End - editor.Start <= TimeSpan.FromSeconds(ZoomSeconds)
                ? (editor.Start.TotalSeconds + editor.End.TotalSeconds) / 2 : editor.Position.TotalSeconds;
            visibleStart = Math.Clamp(center - ZoomSeconds / 2, 0, Math.Max(0, duration - ZoomSeconds));
            visibleEnd = Math.Min(duration, visibleStart + ZoomSeconds);
            zoomed = true;
            UpdateZoomButton();
        }
        DrawTimeline();
    }

    private void UpdateZoomButton()
    {
        var caption = zoomed ? L("عرض كامل", "Full timeline") : L("تكبير المقطع", "Zoom clip");
        ((TextBlock)zoomButton.Content).Text = caption;
        AutomationProperties.SetName(zoomButton, caption);
        zoomButton.IsEnabled = (editor.Video?.Duration.TotalSeconds ?? 0) > ZoomSeconds;
        zoomButton.ToolTip = zoomed ? $"{Stamp(TimeSpan.FromSeconds(visibleStart))} – {Stamp(TimeSpan.FromSeconds(visibleEnd))}" : null;
    }

    private Image AddThumbnail(Panel parent, string name)
    {
        var panel = new StackPanel { Margin = new(5) };
        parent.Children.Add(panel);
        Text(panel, name);
        var image = new Image { Height = 112, Stretch = Stretch.Uniform };
        AutomationProperties.SetName(image, name);
        panel.Children.Add(image);
        return image;
    }

    private void ShowThumbnails()
    {
        if (editor.Source is not { } source || !editor.HasSelection) return;
        using var work = new CancellationTokenSource();
        thumbnailWork = work;
        var first = editor.Start;
        var last = editor.End - TimeSpan.FromTicks(Math.Min(TimeSpan.FromMilliseconds(100).Ticks, (editor.End - first).Ticks / 2));
        var window = PanelWindow(L("صور المقطع", "Clip images"), out var panel);
        var images = new UniformGrid { Columns = 2 };
        panel.Children.Add(images);
        var startImage = AddThumbnail(images, L("بداية المقطع", "Clip start"));
        var endImage = AddThumbnail(images, L("نهاية المقطع", "Clip end"));
        var status = Text(panel, L("جارٍ تجهيز الصور…", "Loading images…"));
        Button(panel, L("إغلاق", "Close"), window.Close).IsCancel = true;
        window.Closed += (_, _) => work.Cancel();
        window.Loaded += async (_, _) =>
        {
            try
            {
                var frames = await Task.WhenAll(ReadThumbnail(source, first, work.Token), ReadThumbnail(source, last, work.Token));
                if (work.IsCancellationRequested) return;
                startImage.Source = frames[0];
                endImage.Source = frames[1];
                status.Visibility = Visibility.Collapsed;
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                LoggingService.Write(error);
                if (!work.IsCancellationRequested)
                    status.Text = L("تعذّر تحميل صور المقطع.", "The clip images could not be loaded.");
            }
        };
        try
        {
            window.ShowDialog();
        }
        finally
        {
            thumbnailWork = null;
        }
    }

    private async Task<BitmapImage> ReadThumbnail(string source, TimeSpan time, CancellationToken token)
    {
        var path = Path.Combine(Path.GetTempPath(), $"video-trimmer-preview-{Guid.NewGuid():N}.png");
        try
        {
            await frameReader.RunAsync("ffmpeg",
                ["-v", "error", "-nostdin", "-n", "-ss", FormattableString.Invariant($"{time.TotalSeconds:0.######}"),
                 "-protocol_whitelist", "file", "-i", source, "-map", "0:V:0", "-frames:v", "1",
                 "-vf", "scale=320:180:force_original_aspect_ratio=decrease", "-threads", "1", path], token);
            using var stream = File.OpenRead(path);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        finally
        {
            try { File.Delete(path); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { LoggingService.Write(error); }
        }
    }
}
