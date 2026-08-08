using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using VoiceInput.App.Services;
using WinRT.Interop;

namespace VoiceInput.App;

public sealed partial class SettingsWindow : Window
{
    private readonly AppConfig config;
    private readonly Func<AppConfig, string?> settingsApplied;
    private readonly RecognitionHistoryStore historyStore;
    private readonly AppWindow appWindow;
    private readonly nint hwnd;
    private bool valuesLoaded;
    private int lastWidthInDips;
    private int lastHeightInDips;

    public SettingsWindow(
        AppConfig config,
        Func<AppConfig, string?> settingsApplied,
        RecognitionHistoryStore historyStore)
    {
        this.config = config;
        this.settingsApplied = settingsApplied;
        this.historyStore = historyStore;
        InitializeComponent();

        hwnd = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(hwnd);
        appWindow = AppWindow.GetFromWindowId(windowId);
        ConfigureWindow();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarDragRegion);
        TryApplyBackdrop();
        LoadValues();
        ApplyTheme();
        ReloadHistory();
        historyStore.Changed += HistoryStore_Changed;
        Closed += (_, _) =>
        {
            historyStore.Changed -= HistoryStore_Changed;
            PersistWindowSize();
        };
    }

    /// <summary>Scale factor between device-independent pixels and this window's physical pixels.</summary>
    private double DpiScale => Math.Max(1.0, GetDpiForWindow(hwnd) / 96.0);

    private void ConfigureWindow()
    {
        // AppWindow.Resize takes physical pixels. Passing raw DIPs made the window shrink
        // to 1/scale of the space its content needs on a scaled display, clipping the
        // controls with no way to recover because resizing was disabled.
        var scale = DpiScale;
        appWindow.Resize(new Windows.Graphics.SizeInt32(
            (int)Math.Round(config.SettingsWindowWidth * scale),
            (int)Math.Round(config.SettingsWindowHeight * scale)));

        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = true;
            presenter.IsMaximizable = true;
        }

        lastWidthInDips = config.SettingsWindowWidth;
        lastHeightInDips = config.SettingsWindowHeight;
        appWindow.Changed += OnAppWindowChanged;
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (!args.DidSizeChange || sender.Size.Width <= 0 || sender.Size.Height <= 0)
        {
            return;
        }

        // Recorded as it changes rather than read back on close, where the window may
        // already report a zero size.
        var scale = DpiScale;
        lastWidthInDips = (int)Math.Round(sender.Size.Width / scale);
        lastHeightInDips = (int)Math.Round(sender.Size.Height / scale);
    }

    /// <summary>Remembers the user's chosen window size, stored DPI-independently.</summary>
    private void PersistWindowSize()
    {
        try
        {
            appWindow.Changed -= OnAppWindowChanged;
            config.SettingsWindowWidth = lastWidthInDips;
            config.SettingsWindowHeight = lastHeightInDips;
            config.CapsuleScale = CapsuleScaleSlider.Value / 100.0;
            config.Save();
        }
        catch (Exception error)
        {
            AppDiagnostics.Error("Failed to persist settings window size", error);
        }
    }

    private void TryApplyBackdrop()
    {
        try
        {
            SystemBackdrop = new DesktopAcrylicBackdrop();
        }
        catch
        {
            // The translucent gradient remains usable when acrylic is unavailable.
        }
    }

    private void LoadValues()
    {
        MicrophoneBox.ItemsSource = WavAudioRecorder.ListDevices();
        MicrophoneBox.SelectedIndex = config.AudioDeviceNumber >= 0
            && config.AudioDeviceNumber < MicrophoneBox.Items.Count
                ? config.AudioDeviceNumber
                : 0;
        HotkeyBox.Text = config.Hotkey;
        ShowAfterInputToggle.IsOn = config.ShowAfterInput;
        AutoCopyToggle.IsOn = config.AutoCopyToClipboard;
        InjectionModeBox.SelectedIndex = config.InjectionMode == TextInjectionMode.Type ? 1 : 0;
        CapsuleScaleSlider.Value = Math.Round(config.CapsuleScale * 100);
        UpdateCapsuleScaleHeader();
        valuesLoaded = true;
    }

    private void CapsuleScaleSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        UpdateCapsuleScaleHeader();
        if (!valuesLoaded)
        {
            return;
        }

        // Applied live so the capsule resizes while the slider moves; the value is
        // persisted on save and when the window closes.
        config.CapsuleScale = e.NewValue / 100.0;
        _ = settingsApplied(config);
    }

    private void UpdateCapsuleScaleHeader()
    {
        // The slider coerces its value into range while the XAML tree is still being
        // built, which can raise ValueChanged before every field is assigned.
        if (CapsuleScaleHeader is null || CapsuleScaleSlider is null)
        {
            return;
        }

        CapsuleScaleHeader.Text = $"胶囊大小：{CapsuleScaleSlider.Value:0}%";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!HotkeyDefinition.TryParse(HotkeyBox.Text, out var hotkeyDefinition, out var validationError))
        {
            StatusText.Text = validationError;
            return;
        }

        var previousHotkey = config.Hotkey;
        var previousAudioDevice = config.AudioDeviceNumber;
        config.AudioDeviceNumber = Math.Max(0, MicrophoneBox.SelectedIndex);
        config.Hotkey = hotkeyDefinition.Display;
        config.ShowAfterInput = ShowAfterInputToggle.IsOn;
        config.AutoCopyToClipboard = AutoCopyToggle.IsOn;
        config.InjectionMode = InjectionModeBox.SelectedIndex == 1
            ? TextInjectionMode.Type
            : TextInjectionMode.Paste;
        config.CapsuleScale = CapsuleScaleSlider.Value / 100.0;
        var applyError = settingsApplied(config);
        if (applyError is not null)
        {
            config.Hotkey = previousHotkey;
            config.AudioDeviceNumber = previousAudioDevice;
            HotkeyBox.Text = previousHotkey;
            MicrophoneBox.SelectedIndex = previousAudioDevice;
            StatusText.Text = applyError;
            return;
        }

        config.Save();
        HotkeyBox.Text = hotkeyDefinition.Display;
        StatusText.Text = "设置已保存，快捷键和麦克风已立即生效。";
    }

    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        config.DarkMode = !config.DarkMode;
        config.Save();
        ApplyTheme();
        _ = settingsApplied(config);
    }

    private void HistoryStore_Changed(object? sender, EventArgs e)
    {
        DispatcherQueue.TryEnqueue(ReloadHistory);
    }

    private void ReloadHistory()
    {
        var items = historyStore.Snapshot()
            .Select(entry => new HistoryViewItem(
                entry.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                entry.Text))
            .ToArray();
        HistoryList.ItemsSource = items;
        EmptyHistoryText.Visibility = items.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CopyHistory_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string text } || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (!ClipboardService.TrySetText(text, out var error))
        {
            StatusText.Text = $"复制失败：{error}";
        }
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        historyStore.Clear();
    }

    private void ApplyTheme()
    {
        Root.RequestedTheme = config.DarkMode ? ElementTheme.Dark : ElementTheme.Light;
        ThemeIcon.Glyph = config.DarkMode ? "\uE706" : "\uE708";
        var background = new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 1),
        };
        if (config.DarkMode)
        {
            background.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(238, 32, 43, 57), Offset = 0 });
            background.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(242, 18, 27, 38), Offset = 1 });
            appWindow.TitleBar.ButtonForegroundColor = Windows.UI.Color.FromArgb(255, 225, 235, 248);
        }
        else
        {
            background.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(242, 255, 255, 255), Offset = 0 });
            background.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(238, 241, 246, 252), Offset = 1 });
            appWindow.TitleBar.ButtonForegroundColor = Windows.UI.Color.FromArgb(255, 34, 48, 66);
        }
        Root.Background = background;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    public sealed record HistoryViewItem(string DisplayTime, string Text);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hWnd);
}
