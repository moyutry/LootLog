using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using FortniteHelper.Infrastructure;
using FortniteHelper.Services;

namespace FortniteHelper.Views;

public partial class MainWindow : Window
{
    readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ApplyWindowEffects();
        StateChanged += (_, _) => RootGrid.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        Loaded += (_, _) => UpdateStatus();

        AppServices.Toast += ShowToast;
        AppServices.Game.Changed += UpdateStatus;
        AppServices.Settings.Crosshair.PropertyChanged += OnCrosshair;
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); HideToast(); };

        Closing += OnClosing;
        Closed += (_, _) =>
        {
            AppServices.Toast -= ShowToast;
            AppServices.Game.Changed -= UpdateStatus;
            AppServices.Settings.Crosshair.PropertyChanged -= OnCrosshair;
            Page.Dispose();
        };
    }

    void OnCrosshair(object? s, PropertyChangedEventArgs e) => UpdateStatus();

    void ApplyWindowEffects()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        int round = 2, dark = 1;
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        int border = 0x00402A1E; // COLORREF (BGR): subtle navy border
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_BORDER_COLOR, ref border, sizeof(int));
    }

    /// <summary>One line that says what the crosshair is doing right now.</summary>
    void UpdateStatus()
    {
        var g = AppServices.Game;
        var mode = AppServices.Settings.Crosshair.Mode;
        string text, color;
        if (mode == CrosshairMode.Off) { text = "Crosshair is off"; color = "TextMuted"; }
        else if (mode == CrosshairMode.Always) { text = "Crosshair always on"; color = "Green"; }
        else if (!g.IsRunning) { text = "Waiting for Fortnite"; color = "TextMuted"; }
        else if (mode == CrosshairMode.InMatch && !g.InMatch) { text = $"{g.StatusText} · crosshair shows in a match"; color = "Accent"; }
        else { text = $"{g.StatusText} · crosshair on"; color = "Green"; }
        StatusText.Text = text;
        StatusDot.Fill = (Brush)FindResource(color);
    }

    public void ShowToast(string text)
    {
        ToastText.Text = text;
        var tt = (TranslateTransform)ToastBox.RenderTransform;
        ToastBox.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)));
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 } });
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    void HideToast()
    {
        var tt = (TranslateTransform)ToastBox.RenderTransform;
        ToastBox.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(250)));
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(20, TimeSpan.FromMilliseconds(250)));
    }

    void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!App.Current.IsQuitting) App.Current.OnMainClosing();
    }

    void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Max_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Close_Click(object sender, RoutedEventArgs e) => Close();
}
