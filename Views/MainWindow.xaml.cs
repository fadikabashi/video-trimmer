using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LibVLCSharp.WPF;
using Microsoft.Win32;
using VideoTrimmer.Localization;
using VideoTrimmer.Models;
using VideoTrimmer.Services;
using VideoTrimmer.ViewModels;
using static VideoTrimmer.ViewModels.EditorViewModel;

namespace VideoTrimmer.Views;

public partial class MainWindow : Window
{
    private readonly SettingsService settings = new();
    private readonly Preferences preferences;
    private readonly LocalizationService language;
    private readonly RecentFilesService recent;
    private readonly EditorViewModel editor = new();
    private readonly FFprobeService probe;
    private readonly VideoTrimmingService trimmer;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private VideoPlaybackService? playback;
    private readonly VideoView view = new() { FlowDirection = FlowDirection.LeftToRight };
    private Grid preview = null!;
    private StackPanel header = null!;
    private StackPanel controls = null!;
    private TextBlock placeholder = null!;
    private TextBlock status = null!;
    private TextBlock times = null!;
    private TextBlock selectionTimes = null!;
    private TextBox start = null!;
    private TextBox end = null!;
    private Grid layout = null!;
    private Grid previewArea = null!;
    private ColumnDefinition playbackColumn = null!;
    private Viewbox playbackPanel = null!;
    private UniformGrid mainActions = null!;
    private WindowState previousState;
    private bool fullscreen;
    private bool refreshingSelection;
    private bool busy;
    private bool closeAfterWork;
    private CancellationTokenSource? operation;
    private long? pendingSeek;
    private bool pauseAfterSeek;
    private long? previewUntil;
    private readonly List<UIElement> requiresVideo = [];

    private Brush foreground = null!;
    private Brush surface = null!;
    private Brush field = null!;
    private Brush accent = null!;
    private Brush background = null!;
    private string L(string ar, string en) => language.Text(ar, en);

    public MainWindow()
    {
        InitializeComponent();
        preferences = settings.Load();
        language = new(preferences);
        recent = new(preferences);
        var ffmpeg = new FFmpegService();
        frameReader = ffmpeg;
        probe = new(ffmpeg);
        trimmer = new(ffmpeg, probe);
        DataContext = editor;
        Width = Math.Clamp(preferences.Width, MinWidth, Math.Max(MinWidth, SystemParameters.WorkArea.Width));
        Height = Math.Clamp(preferences.Height, MinHeight, Math.Max(MinHeight, SystemParameters.WorkArea.Height));
        Build();
        timer.Tick += (_, _) => Tick();
        timer.Start();
        Drop += async (_, e) =>
        {
            if (!busy && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                await OpenAsync(files[0]);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && fullscreen) { ToggleFullscreen(); e.Handled = true; }
            if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control && !busy)
            { ChooseVideo(); e.Handled = true; }
        };
    }

    private static Brush Color(string value) => (Brush)new BrushConverter().ConvertFromString(value)!;

    private void Build()
    {
        if (view.Parent is Panel parent) parent.Children.Remove(view);
        requiresVideo.Clear();
        thumbnailWork?.Cancel();
        Title = language.Name + " — " + L("إهداء إلى الكندري", "Dedicated to Al-Kandari");
        FlowDirection = preferences.Arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        FontSize = Math.Clamp(preferences.FontSize, 18, 28);
        FontFamily = new("Segoe UI");
        var highContrast = SystemParameters.HighContrast;
        background = highContrast ? SystemColors.WindowBrush : Color(preferences.Dark ? "#101A25" : "#EEF3F6");
        surface = highContrast ? SystemColors.WindowBrush : Color(preferences.Dark ? "#1B2B3C" : "#FFFFFF");
        field = highContrast ? SystemColors.ControlBrush : Color(preferences.Dark ? "#2B435B" : "#E2EBF4");
        foreground = highContrast ? SystemColors.WindowTextBrush : Color(preferences.Dark ? "#F4F8FC" : "#122338");
        accent = highContrast ? SystemColors.HighlightBrush : Color(preferences.Dark ? "#8BE5C9" : "#00765B");
        Background = background;
        Foreground = foreground;

        layout = new Grid { Margin = new(18, 10, 18, 6) };
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        Content = layout;
        header = new StackPanel();
        layout.Children.Add(header);
        var top = new UniformGrid { Columns = 3, HorizontalAlignment = HorizontalAlignment.Stretch, MaxWidth = 780 };
        header.Children.Add(top);
        ToolbarButton(top, L("＋ فتح فيديو", "＋ Open Video"), ChooseVideo);
        ToolbarButton(top, L("⚙ الإعدادات", "⚙ Settings"), ShowSettings);
        ToolbarButton(top, L("◷ الملفات الأخيرة", "◷ Recent files"), ShowRecent);
        status = Text(header, "", false);
        status.TextWrapping = TextWrapping.NoWrap;
        status.TextTrimming = TextTrimming.CharacterEllipsis;

        previewArea = new Grid { FlowDirection = FlowDirection.LeftToRight, Margin = new(0, 6, 0, 6) };
        playbackColumn = new ColumnDefinition { Width = new(1, GridUnitType.Star), MaxWidth = 490 };
        previewArea.ColumnDefinitions.Add(playbackColumn);
        previewArea.ColumnDefinitions.Add(new() { Width = new(1.65, GridUnitType.Star) });
        Grid.SetRow(previewArea, 1);
        layout.Children.Add(previewArea);
        BuildPlaybackPanel();
        preview = new Grid { Background = Brushes.Black, Margin = new(12, 0, 0, 0) };
        Grid.SetColumn(preview, 1);
        previewArea.Children.Add(preview);
        placeholder = new TextBlock
        {
            Text = L("افتح فيديو أو اسحبه إلى هنا", "Open a video or drop it here"),
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(16)
        };
        preview.Children.Add(view);
        preview.Children.Add(placeholder);
        mainActions = new UniformGrid { Columns = 4, Background = surface, Margin = new(0, 0, 0, 5) };
        Grid.SetRow(mainActions, 2);
        layout.Children.Add(mainActions);
        ToolbarButton(mainActions, L("◀ تحديد البداية", "◀ Set Start"), () => MarkCurrentPosition(true), needsVideo: true);
        ToolbarButton(mainActions, L("▶ تحديد النهاية", "▶ Set End"), () => MarkCurrentPosition(false), needsVideo: true);
        ToolbarButton(mainActions, L("▶ معاينة المقطع", "▶ Preview Clip"), PreviewClip, needsVideo: true);
        ToolbarButton(mainActions, L("✂ قص وحفظ", "✂ Trim & Save"), async () => await SaveAsync(),
            needsVideo: true, primary: true);

        controls = new StackPanel();
        Grid.SetRow(controls, 3);
        layout.Children.Add(controls);
        BuildTimeline();

        var selection = new UniformGrid { Columns = 3, Margin = new(0, 4, 0, 0) };
        controls.Children.Add(selection);
        start = AddTimeEditor(selection, L("البداية", "Start"), true);
        end = AddTimeEditor(selection, L("النهاية", "End"), false);
        ToolbarButton(selection, L("↺ إعادة التحديد", "↺ Reset Selection"), () =>
        {
            editor.Reset();
            RefreshSelection();
        }, needsVideo: true);
        RefreshVideo();
    }

    private void BuildPlaybackPanel()
    {
        var panel = new StackPanel { Width = 412, Margin = new(4), FlowDirection = FlowDirection };
        playbackPanel = new Viewbox
        {
            Child = panel, StretchDirection = StretchDirection.DownOnly,
            Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center
        };
        previewArea.Children.Add(new Border { Background = surface, CornerRadius = new(8), Child = playbackPanel });
        var buttons = new UniformGrid { Columns = 3 };
        panel.Children.Add(buttons);
        ToolbarButton(buttons, L("▶ تشغيل", "▶ Play"), Play, true);
        ToolbarButton(buttons, L("Ⅱ إيقاف مؤقت", "Ⅱ Pause"),
            () => { playback!.Player.SetPause(true); previewUntil = null; }, true);
        ToolbarButton(buttons, L("■ إيقاف", "■ Stop"), Stop, true);
        ToolbarButton(buttons, L("↶ رجوع ٥ ث", "↶ Back 5 sec"), () => Jump(-5), true);
        ToolbarButton(buttons, L("↷ تقديم ٥ ث", "↷ Forward 5 sec"), () => Jump(5), true);
        ToolbarButton(buttons, L("⛶ ملء الشاشة", "⛶ Full screen"), ToggleFullscreen, true);
        ToolbarButton(buttons, L("↶ رجوع ٣٠ ث", "↶ Back 30 sec"), () => Jump(-30), true);
        ToolbarButton(buttons, L("↷ تقديم ٣٠ ث", "↷ Forward 30 sec"), () => Jump(30), true);
        zoomButton = ToolbarButton(buttons, "", ToggleTimelineZoom, true);
        ToolbarButton(buttons, L("▧ صور المقطع", "▧ Clip images"), ShowThumbnails, true);
        ToolbarButton(buttons, L("▣ مجلد الحفظ", "▣ Saved clips"), OpenSavedFolder);
        ToolbarButton(buttons, L("▧ حفظ صورة", "▧ Save Frame"), async () => await CaptureAsync(), true);

        var volumeRow = new DockPanel { Margin = new(4, 5, 4, 3), LastChildFill = true };
        panel.Children.Add(volumeRow);
        var volumeLabel = new TextBlock { Text = L("مستوى الصوت", "Volume"), VerticalAlignment = VerticalAlignment.Center };
        volumeRow.Children.Add(volumeLabel);
        var volume = Slider(volumeRow, volumeLabel.Text);
        requiresVideo.Add(volume);
        volume.Maximum = 100;
        volume.Value = preferences.Volume;
        volume.ValueChanged += (_, _) =>
        {
            preferences.Volume = (int)volume.Value;
            if (playback is not null) playback.Player.Volume = preferences.Volume;
        };
    }

    private Button ToolbarButton(Panel parent, string label, Action action, bool needsVideo = false, bool primary = false)
    {
        var button = Button(parent, label, action, needsVideo, primary);
        button.Padding = new(6, 7, 6, 7);
        button.Content = new TextBlock
        {
            Text = label, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetName(button, label);
        return button;
    }

    private TextBox AddTimeEditor(Panel parent, string label, bool first)
    {
        var row = new DockPanel();
        parent.Children.Add(row);
        var caption = Text(row, label);
        caption.VerticalAlignment = VerticalAlignment.Center;
        return TimeBox(row, label, first);
    }

    private WrapPanel Row(Panel parent)
    {
        var row = new WrapPanel { Margin = new(0, 2, 0, 2) };
        parent.Children.Add(row);
        return row;
    }

    private TextBlock Text(Panel parent, string value, bool timestamps = false)
    {
        var text = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, Margin = new(5, 4, 5, 4) };
        if (timestamps) text.FlowDirection = FlowDirection.LeftToRight;
        parent.Children.Add(text);
        return text;
    }

    private Button Button(Panel parent, string label, Action action, bool needsVideo = false, bool primary = false)
    {
        var button = new Button
        {
            Content = label, Padding = new(15, 8, 15, 8), Margin = new(4), MinHeight = primary ? 57 : 46,
            FontWeight = primary ? FontWeights.Bold : FontWeights.SemiBold,
            Background = primary ? accent : field,
            Foreground = primary
                ? SystemParameters.HighContrast ? SystemColors.HighlightTextBrush : preferences.Dark ? Color("#102821") : Brushes.White
                : foreground
        };
        button.Click += (_, _) => action();
        parent.Children.Add(button);
        if (needsVideo) requiresVideo.Add(button);
        return button;
    }

    private Slider Slider(Panel parent, string name)
    {
        var slider = new Slider
        {
            FlowDirection = FlowDirection.LeftToRight, Margin = new(8, 2, 8, 2), MinHeight = 27,
            IsMoveToPointEnabled = true, SmallChange = .1, LargeChange = 5
        };
        AutomationProperties.SetName(slider, name);
        parent.Children.Add(slider);
        return slider;
    }

    private TextBox TimeBox(Panel parent, string name, bool first)
    {
        var box = new TextBox
        {
            MinHeight = 44, Margin = new(4), Padding = new(6), FontSize = Math.Min(FontSize, 24),
            Foreground = foreground, Background = surface, CaretBrush = foreground,
            FlowDirection = FlowDirection.LeftToRight
        };
        AutomationProperties.SetName(box, name);
        AutomationProperties.SetHelpText(box, "HH:MM:SS.fff");
        box.LostKeyboardFocus += (_, _) => ApplyTime(box, first);
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplyTime(box, first); e.Handled = true; } };
        parent.Children.Add(box);
        requiresVideo.Add(box);
        return box;
    }

    private void ApplyTime(TextBox box, bool first)
    {
        if (editor.Video is null || busy || refreshingSelection) return;
        var current = first ? editor.Start : editor.End;
        if (box.Text == Stamp(current)) return;
        var normalized = new string(box.Text.Select(c => char.GetNumericValue(c) is >= 0 and <= 9 && char.IsDigit(c)
            ? (char)('0' + (int)char.GetNumericValue(c)) : c).ToArray());
        var parts = normalized.Replace('٫', '.').Split(':');
        if (parts.Length == 3 && long.TryParse(parts[0], out var hours) && hours >= 0 &&
            int.TryParse(parts[1], out var minutes) && minutes is >= 0 and < 60 &&
            double.TryParse(parts[2], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds) &&
            seconds is >= 0 and < 60 && hours <= TimeSpan.MaxValue.TotalHours - 1)
        {
            SetMarker(first, TimeSpan.FromSeconds(hours * 3600d + minutes * 60 + seconds));
            return;
        }
        InvalidSelection();
        RefreshSelection();
    }

    private void MarkCurrentPosition(bool first)
    {
        if (!SetMarker(first, editor.Position)) return;
        selectionTimes.Text = (first ? L("تم تحديد البداية", "Start set") : L("تم تحديد النهاية", "End set")) +
            "  ·  " + selectionTimes.Text;
        System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(selectionTimes)?.RaiseAutomationEvent(
            System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }

    private bool SetMarker(bool first, TimeSpan timestamp)
    {
        if (editor.Video is null) return false;
        if (timestamp < TimeSpan.Zero || timestamp > editor.Video.Duration ||
            (first ? timestamp >= editor.End : timestamp <= editor.Start))
        { InvalidSelection(); RefreshSelection(); return false; }
        SetMarkerValue(first, timestamp);
        return true;
    }

    private void SetMarkerValue(bool first, TimeSpan timestamp)
    {
        if (first) editor.Start = timestamp;
        else editor.End = timestamp;
        RefreshSelection();
    }

    private void InvalidSelection() => Notice(L("اختر بداية قبل النهاية، ضمن مدة الفيديو.", "Choose a start before the end, within the video duration."));

    private void RefreshVideo()
    {
        var loaded = editor.Video is not null;
        foreach (var control in requiresVideo) control.IsEnabled = loaded;
        view.Visibility = loaded ? Visibility.Visible : Visibility.Collapsed;
        placeholder.Visibility = loaded ? Visibility.Collapsed : Visibility.Visible;
        if (editor.Video is { } info)
            status.Text = $"{Path.GetFileName(editor.Source)}  •  {info.Width} × {info.Height}";
        ResetTimelineView();
        RefreshSelection();
        UpdateClock();
    }

    private void RefreshSelection()
    {
        refreshingSelection = true;
        start.Text = Stamp(editor.Start);
        end.Text = Stamp(editor.End);
        refreshingSelection = false;
        selectionTimes.Text = L("مدة المقطع", "Clip duration") + "  " + Stamp(editor.End - editor.Start);
        DrawTimeline();
    }

    private void ChooseVideo()
    {
        if (busy) return;
        var dialog = new OpenFileDialog
        {
            Title = L("افتح فيديو", "Open a video"),
            Filter = L("ملفات الفيديو", "Video files") + "|*.mp4;*.avi;*.mov;*.mkv;*.wmv;*.mpg;*.mpeg;*.mts;*.m2ts;*.vob;*.3gp;*.webm;*.flv;*.asf;*.ts|" +
                L("كل الملفات", "All files") + "|*.*"
        };
        if (dialog.ShowDialog(this) == true) _ = OpenAsync(dialog.FileName);
    }

    private async Task OpenAsync(string path)
    {
        if (busy) return;
        using var cancellation = new CancellationTokenSource();
        operation = cancellation;
        SetBusy(true);
        try
        {
            var info = await Task.Run(() => probe.ReadAsync(path, cancellation.Token), cancellation.Token);
            RememberPosition();
            var remembered = recent.Position(path);
            if (playback is null)
            {
                playback = new();
                view.MediaPlayer = playback.Player;
                playback.Player.EncounteredError += (_, _) => Dispatcher.BeginInvoke(() =>
                    Report(new IOException("LibVLC playback failed."), editor.Source));
            }
            playback.Open(path);
            editor.Open(path, info);
            previewUntil = null;
            pendingSeek = null;
            RefreshVideo();
            Seek(remembered >= info.Duration.TotalSeconds - .1 ? 0 : remembered);
            Play();
            pauseAfterSeek = true;
            SaveSettings();
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { Report(error, path, opening: true); }
        finally { operation = null; SetBusy(false); }
    }

    private void Play()
    {
        previewUntil = null;
        pauseAfterSeek = false;
        playback!.Player.Play();
        playback.Player.Volume = preferences.Volume;
    }

    private void Stop()
    {
        playback!.Player.Stop();
        pendingSeek = null;
        pauseAfterSeek = false;
        previewUntil = null;
        editor.Position = TimeSpan.Zero;
        UpdateClock();
    }

    private void Jump(int seconds) => Seek(editor.Position.TotalSeconds + seconds);

    private void Seek(double seconds)
    {
        if (editor.Video is null || playback is null) return;
        editor.Position = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, editor.Video.Duration.TotalSeconds));
        pendingSeek = (long)editor.Position.TotalMilliseconds;
        if (playback.Player.IsSeekable)
        {
            playback.Player.Time = pendingSeek.Value;
            pendingSeek = null;
        }
        UpdateClock();
    }

    private void PreviewClip()
    {
        if (!editor.HasSelection) { InvalidSelection(); return; }
        Seek(editor.Start.TotalSeconds);
        Play();
        previewUntil = (long)editor.End.TotalMilliseconds;
    }

    private void Tick()
    {
        if (playback is null || editor.Video is null) return;
        var player = playback.Player;
        if (pendingSeek is long requested && player.IsSeekable)
        {
            player.Time = requested;
            pendingSeek = null;
            return;
        }
        if (pendingSeek.HasValue || player.Time < 0) return;
        if (pauseAfterSeek && player.IsPlaying)
        {
            player.SetPause(true);
            pauseAfterSeek = false;
        }
        if (previewUntil is long limit && player.Time >= limit)
        {
            player.SetPause(true);
            player.Time = limit;
            previewUntil = null;
        }
        editor.Position = TimeSpan.FromMilliseconds(Math.Min(player.Time, editor.Video.Duration.TotalMilliseconds));
        if (Mouse.Captured is not Thumb) UpdateClock();
    }

    private void UpdateClock()
    {
        times.Text = $"{Stamp(editor.Position)} / {Stamp(editor.Video?.Duration ?? TimeSpan.Zero)}";
        DrawTimeline();
    }

    private void ToggleFullscreen()
    {
        fullscreen = !fullscreen;
        if (fullscreen)
        {
            previousState = WindowState;
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = previousState;
        }
        layout.Margin = fullscreen ? new(0) : new(18, 10, 18, 6);
        header.Visibility = controls.Visibility = mainActions.Visibility = playbackPanel.Visibility =
            fullscreen ? Visibility.Collapsed : Visibility.Visible;
        playbackColumn.Width = fullscreen ? new(0) : new(1, GridUnitType.Star);
        previewArea.Margin = fullscreen ? new(0) : new(0, 6, 0, 6);
        preview.Margin = fullscreen ? new(0) : new(12, 0, 0, 0);
        if (fullscreen) Notice(L("اضغط Escape للخروج من ملء الشاشة.", "Press Escape to leave full screen."));
    }
}
