using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using VideoTrimmer.Models;
using VideoTrimmer.Services;
using static VideoTrimmer.ViewModels.EditorViewModel;

namespace VideoTrimmer.Views;

public partial class MainWindow
{
    private async Task SaveAsync()
    {
        if (busy || editor.Source is not { } source || editor.Video is not { } info) return;
        if (!editor.HasSelection) { InvalidSelection(); return; }
        var fast = preferences.Fast;
        if (fast && !info.CanCopy)
        {
            if (Ask(L("هذا الفيديو يحتاج إلى القص الدقيق. هل تريد المتابعة؟",
                "This video needs Accurate trimming. Continue?")) != MessageBoxResult.Yes) return;
            fast = false;
        }
        if (fast && Ask(L("القص السريع قد يبدأ قبل الوقت المحدد. هل تريد المتابعة؟",
            "Fast trimming may start before the selected time. Continue?")) != MessageBoxResult.Yes) return;

        var folder = SavedFolder();
        var baseName = Path.GetFileNameWithoutExtension(source);
        var suggested = "";
        if (preferences.AutomaticNames)
        {
            for (var number = 1; ; number++)
            {
                suggested = $"{baseName}_Clip_{number:000}.mp4";
                if (!File.Exists(Path.Combine(folder, suggested))) break;
            }
        }
        var destination = ChooseDestination(folder, suggested);
        if (destination is null) return;
        if (StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(source), Path.GetFullPath(destination)))
        {
            Notice(L("اختر اسماً آخر لحفظ المقطع في ملف منفصل.",
                "Choose another name to save the clip as a separate file."));
            return;
        }
        var unique = FileValidationService.Unique(destination);
        if (unique != destination && Ask(L($"يوجد ملف بهذا الاسم. هل تريد الحفظ باسم {Path.GetFileName(unique)}؟",
                $"That name is taken. Save as {Path.GetFileName(unique)}?")) != MessageBoxResult.Yes) return;

        playback?.Player.SetPause(true);
        previewUntil = null;
        using var cancellation = new CancellationTokenSource();
        operation = cancellation;
        var dialogWindow = PanelWindow(L("جارٍ حفظ المقطع", "Saving the clip"), out var panel);
        Text(panel, Path.GetFileName(unique));
        var detail = Text(panel, "0%");
        var bar = new ProgressBar { Height = 28, Minimum = 0, Maximum = 100, Margin = new(4) };
        AutomationProperties.SetName(bar, L("تقدم الحفظ", "Save progress"));
        panel.Children.Add(bar);
        var cancel = Button(panel, L("✕ إلغاء", "✕ Cancel"), () => cancellation.Cancel());
        cancel.IsCancel = true;
        var finished = false;
        dialogWindow.Closing += (_, e) =>
        {
            if (finished) return;
            e.Cancel = true;
            cancellation.Cancel();
            detail.Text = L("جارٍ الإلغاء…", "Cancelling…");
            cancel.IsEnabled = false;
        };

        SetBusy(true);
        string? saved = null;
        try
        {
            dialogWindow.Show();
            cancel.Focus();
            var progress = new Progress<ExportProgress>(value =>
            {
                if (finished || cancellation.IsCancellationRequested) return;
                bar.Value = value.Percent;
                detail.Text = $"{value.Percent}%" + (value.Remaining is TimeSpan eta
                    ? "  •  " + L("الوقت المتبقي تقريباً", "Estimated time left") + " " + Stamp(eta)[..^4] : "");
            });
            var selectionStart = editor.Start;
            var selectionEnd = editor.End;
            saved = await Task.Run(() => trimmer.ExportAsync(source, info, unique, selectionStart,
                selectionEnd, fast, progress, cancellation.Token), cancellation.Token);
            preferences.OutputFolder = Path.GetDirectoryName(saved);
            recent.Exported(saved);
            SaveSettings();
        }
        catch (OperationCanceledException)
        {
            status.Text = L("أُلغي الحفظ.", "Saving cancelled.");
        }
        catch (Exception error)
        {
            finished = true;
            dialogWindow.Close();
            Report(error, source, destination: unique);
        }
        finally
        {
            if (!finished) { finished = true; dialogWindow.Close(); }
            operation = null;
            SetBusy(false);
        }

        if (saved is not null && !closeAfterWork) ShowSuccess(saved);
    }

    private string? ChooseDestination(string folder, string suggested)
    {
        var window = PanelWindow(L("احفظ المقطع", "Save the clip"), out var panel);
        var fileLabel = L("اسم المقطع", "Clip name");
        Text(panel, fileLabel);
        var name = new TextBox { Text = suggested, MinHeight = 42, Margin = new(4), Padding = new(7) };
        AutomationProperties.SetName(name, fileLabel);
        panel.Children.Add(name);
        Text(panel, L("مجلد الحفظ", "Save folder"));
        var folderLabel = Text(panel, folder);
        folderLabel.FlowDirection = FlowDirection.LeftToRight;
        Button(panel, L("▣ تغيير المجلد", "▣ Change folder"), () =>
        {
            var picker = new OpenFolderDialog { Title = L("اختر مجلد الحفظ", "Choose a save folder"),
                InitialDirectory = Directory.Exists(folder) ? folder : SavedFolder() };
            if (picker.ShowDialog(window) != true) return;
            folder = picker.FolderName;
            folderLabel.Text = folder;
        });
        var hint = Text(panel, "");
        string? destination = null;
        var actions = Row(panel);
        Button(actions, L("✓ احفظ المقطع", "✓ Save Clip"), () =>
        {
            var entry = name.Text.Trim();
            var stem = entry.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) ? entry[..^4] : entry;
            var device = stem.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (stem.Length == 0 || stem[^1] is '.' or ' ' || stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                device is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
                (device.Length == 4 && (device.StartsWith("COM") || device.StartsWith("LPT")) &&
                 "123456789¹²³".Contains(device[^1])) || stem.Length > 240)
            {
                hint.Text = L("اكتب اسماً صالحاً للمقطع.", "Enter a valid name for the clip.");
                name.Focus();
                return;
            }
            if (!Directory.Exists(folder))
            {
                hint.Text = L("اختر مجلد حفظ متاحاً.", "Choose an available save folder.");
                return;
            }
            destination = Path.Combine(folder, stem + ".mp4");
            window.DialogResult = true;
        }, primary: true).IsDefault = true;
        Button(actions, L("✕ إلغاء", "✕ Cancel"), window.Close).IsCancel = true;
        window.Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
        return window.ShowDialog() == true ? destination : null;
    }

    private async Task CaptureAsync()
    {
        if (busy || editor.Source is not { } source) return;
        var dialog = new SaveFileDialog
        {
            Title = L("احفظ صورة من الفيديو", "Save a frame"), Filter = "PNG|*.png",
            FileName = Path.GetFileNameWithoutExtension(source) + "_Frame.png",
            OverwritePrompt = false, InitialDirectory = SavedFolder()
        };
        if (dialog.ShowDialog(this) != true) return;
        using var cancellation = new CancellationTokenSource();
        operation = cancellation;
        SetBusy(true);
        try
        {
            var saved = await trimmer.CaptureAsync(source, Path.ChangeExtension(dialog.FileName, ".png"),
                editor.Position, cancellation.Token);
            Notice(L("تم حفظ الصورة.", "The frame was saved.") + Environment.NewLine + saved);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { Report(error, source, destination: dialog.FileName); }
        finally { operation = null; SetBusy(false); }
    }

    private void ShowSuccess(string path)
    {
        var window = PanelWindow(L("تم حفظ الفيديو", "Video saved"), out var panel);
        Text(panel, Path.GetFileName(path));
        Button(panel, L("▶ تشغيل الفيديو", "▶ Play Saved Video"), () => Launch(path));
        Button(panel, L("▣ فتح المجلد", "▣ Open Folder"), () => Launch(Path.GetDirectoryName(path)!));
        var close = Button(panel, L("↩ قص مقطع آخر", "↩ Trim Another Clip"), window.Close, primary: true);
        close.IsCancel = true;
        window.ShowDialog();
    }

    private void ShowSettings()
    {
        if (busy) return;
        var window = PanelWindow(L("الإعدادات", "Settings"), out var panel);
        Text(panel, "اللغة / Language");
        var language = Combo(panel, "اللغة / Language", ["العربية", "English"], preferences.Arabic ? 0 : 1);
        Text(panel, L("المظهر", "Theme"));
        var theme = Combo(panel, L("المظهر", "Theme"), [L("داكن", "Dark"), L("فاتح", "Light")], preferences.Dark ? 0 : 1);
        Text(panel, L("حجم الخط", "Text size"));
        var font = Combo(panel, L("حجم الخط", "Text size"), ["18", "20", "22", "24", "26", "28"],
            Math.Clamp(((int)preferences.FontSize - 18) / 2, 0, 5));
        Text(panel, L("طريقة القص", "Trim mode"));
        var mode = Combo(panel, L("طريقة القص", "Trim mode"),
            [L("دقيق", "Accurate"), L("سريع", "Fast")], preferences.Fast ? 1 : 0);
        Text(panel, L("القص السريع قد يبدأ قبل الوقت المحدد.", "Fast trimming may start before the selected time."));
        var names = new CheckBox
        {
            Content = L("اقتراح أسماء تلقائياً", "Suggest filenames automatically"), IsChecked = preferences.AutomaticNames,
            Foreground = foreground, Margin = new(4), MinHeight = 36, VerticalContentAlignment = VerticalAlignment.Center
        };
        panel.Children.Add(names);
        var buttons = Row(panel);
        Button(buttons, L("✓ حفظ الإعدادات", "✓ Save Settings"), () =>
        {
            preferences.Arabic = language.SelectedIndex == 0;
            preferences.Dark = theme.SelectedIndex == 0;
            preferences.FontSize = 18 + 2 * font.SelectedIndex;
            preferences.Fast = mode.SelectedIndex == 1;
            preferences.AutomaticNames = names.IsChecked == true;
            window.DialogResult = true;
        }, primary: true).IsDefault = true;
        Button(buttons, L("✕ إلغاء", "✕ Cancel"), window.Close).IsCancel = true;
        if (window.ShowDialog() == true)
        {
            SaveSettings();
            Build();
        }
    }

    private static ComboBox Combo(Panel panel, string name, string[] values, int selected)
    {
        var combo = new ComboBox { ItemsSource = values, SelectedIndex = selected, Margin = new(4), MinHeight = 42 };
        AutomationProperties.SetName(combo, name);
        panel.Children.Add(combo);
        return combo;
    }

    private void ShowRecent()
    {
        if (busy) return;
        var window = PanelWindow(L("الملفات الأخيرة", "Recent files"), out var panel);
        Text(panel, L("فيديوهات فُتحت مؤخراً", "Recently opened videos"));
        foreach (var item in preferences.Videos.ToArray())
        {
            var button = Button(panel, Path.GetFileName(item.Path), () => { window.Close(); _ = OpenAsync(item.Path); });
            button.ToolTip = item.Path;
        }
        Text(panel, L("مقاطع حُفظت مؤخراً", "Recently saved clips"));
        foreach (var item in preferences.Clips.ToArray())
        {
            var button = Button(panel, Path.GetFileName(item), () => Launch(item));
            button.ToolTip = item;
        }
        Button(panel, L("✕ إغلاق", "✕ Close"), window.Close).IsCancel = true;
        window.ShowDialog();
    }

    private Window PanelWindow(string title, out StackPanel panel)
    {
        panel = new StackPanel { Margin = new(18) };
        return new Window
        {
            Owner = this, Title = title, Width = Math.Min(560, ActualWidth), MaxHeight = SystemParameters.WorkArea.Height,
            SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Background = background,
            Foreground = foreground, FontFamily = FontFamily, FontSize = FontSize, FlowDirection = FlowDirection,
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel }
        };
    }

    private void RememberPosition()
    {
        if (editor.Source is { } path) recent.Remember(path, editor.Position.TotalSeconds);
    }

    private void SaveSettings()
    {
        try { settings.Save(preferences); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { LoggingService.Write(error); }
    }

    private string SavedFolder()
    {
        if (Directory.Exists(preferences.OutputFolder)) return preferences.OutputFolder!;
        var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        return Directory.Exists(videos) ? videos : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    }

    private void OpenSavedFolder() => Launch(SavedFolder());

    private void Launch(string path)
    {
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path)) throw new FileNotFoundException(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception error) { Report(error, path); }
    }

    private MessageBoxOptions DialogDirection => preferences.Arabic
        ? MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading : MessageBoxOptions.None;

    private void Notice(string message) =>
        MessageBox.Show(this, message, Title, MessageBoxButton.OK, MessageBoxImage.Information,
            MessageBoxResult.OK, DialogDirection);

    private MessageBoxResult Ask(string message) =>
        MessageBox.Show(this, message, Title, MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No, DialogDirection);

    private void Report(Exception error, string? source = null, bool opening = false, string? destination = null)
    {
        LoggingService.Write(error);
        var code = error is Win32Exception native ? native.NativeErrorCode : error.HResult & 0xffff;
        var message = error switch
        {
            DllNotFoundException or BadImageFormatException or TypeInitializationException or Win32Exception { NativeErrorCode: 2 }
                => L("بعض ملفات البرنامج مفقودة. أعد تثبيت البرنامج.", "Some application files are missing. Reinstall the app."),
            _ when code is 39 or 112 || error.Message.Contains("No space left", StringComparison.OrdinalIgnoreCase)
                => L("لا توجد مساحة كافية. اختر مجلداً على قرص آخر.", "There is too little disk space. Choose a folder on another drive."),
            _ when code is 21 or 1117 or 1167 || DeviceUnavailable(source) || DeviceUnavailable(destination)
                => L("أعد توصيل قرص الفيديو ثم حاول مرة أخرى.", "Reconnect the video drive and try again."),
            UnauthorizedAccessException => L("لا يمكن الوصول إلى الملف. اختر مجلداً آخر أو تحقق من الأذونات.",
                "The file cannot be accessed. Choose another folder or check its permissions."),
            FileNotFoundException or DirectoryNotFoundException
                => L("لم يتم العثور على الملف أو المجلد.", "The file or folder could not be found."),
            _ when opening => L("تعذّر فتح هذا الفيديو. ربما يكون تالفاً أو بتنسيق غير مدعوم.",
                "This video could not be opened. It may be damaged or use an unsupported format."),
            _ => L("تعذّرت معالجة الفيديو. حاول مرة أخرى أو اختر مجلداً آخر.", "The video could not be processed. Try again or choose another folder.")
        };
        if (!closeAfterWork) Notice(message);
    }

    private static bool DeviceUnavailable(string? path)
    {
        var root = Path.GetPathRoot(path);
        return !string.IsNullOrEmpty(root) && !Directory.Exists(root);
    }

    private void SetBusy(bool value)
    {
        busy = value;
        layout.IsEnabled = !value;
        if (!value && closeAfterWork) Dispatcher.BeginInvoke(Close);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (busy)
        {
            e.Cancel = true;
            closeAfterWork = true;
            operation?.Cancel();
        }
        else
        {
            RememberPosition();
            preferences.Width = RestoreBounds.Width;
            preferences.Height = RestoreBounds.Height;
            SaveSettings();
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        thumbnailWork?.Cancel();
        timer.Stop();
        view.MediaPlayer = null;
        playback?.Dispose();
        base.OnClosed(e);
    }
}
