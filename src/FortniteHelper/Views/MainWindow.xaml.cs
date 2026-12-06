using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using FortniteHelper.Infrastructure;
using FortniteHelper.Services;
using FortniteHelper.Views.Pages;

namespace FortniteHelper.Views;

public partial class MainWindow : Window
{
    readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3.2) };
    readonly DispatcherTimer _tick = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(5) };
    SpritesPage? _sprites;
    CrosshairPage? _crosshair;

    public MainWindow()
    {
        InitializeComponent();
        SettingsCard.DataContext = AppServices.Settings;
        VersionRun.Text = "LootLog " + (typeof(App).Assembly.GetName().Version?.ToString(3) ?? "");
        SourceInitialized += (_, _) => ApplyWindowEffects();
        StateChanged += (_, _) => RootGrid.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        Loaded += (_, _) => { UpdateStatus(); UpdateUpdates(); };

        AppServices.Toast += ShowToast;
        AppServices.Game.Changed += UpdateStatus;
        AppServices.Settings.Crosshair.PropertyChanged += OnCrosshair;
        AppServices.Updates.PropertyChanged += OnUpdates;
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); HideToast(); };
        _tick.Tick += (_, _) => _sprites?.Tick();
        _tick.Start();

        (AppServices.Settings.Sprites.Page == "crosshair" ? TabCrosshair : TabSprites).IsChecked = true;

        Closing += OnClosing;
        Closed += (_, _) =>
        {
            _tick.Stop();
            AppServices.Toast -= ShowToast;
            AppServices.Game.Changed -= UpdateStatus;
            AppServices.Settings.Crosshair.PropertyChanged -= OnCrosshair;
            AppServices.Updates.PropertyChanged -= OnUpdates;
            _sprites?.Dispose();
            _crosshair?.Dispose();
            SpriteArt.Clear(); // the window is gone: let the pictures go too
        };
    }

    // ---------------- pages ----------------

    /// <summary>Pages are made the first time they're opened, then kept while the window is open.</summary>
    public void ShowPage(string page)
    {
        var tab = page == "crosshair" ? TabCrosshair : TabSprites;
        if (tab.IsChecked != true) { tab.IsChecked = true; return; } // Tab_Checked comes back here
        UIElement shown;
        if (page == "crosshair") shown = _crosshair ??= Add(new CrosshairPage());
        else shown = _sprites ??= Add(new SpritesPage());
        foreach (UIElement child in PageHost.Children) child.Visibility = child == shown ? Visibility.Visible : Visibility.Collapsed;
        AppServices.Settings.Sprites.Page = page;
    }

    T Add<T>(T page) where T : UIElement
    {
        PageHost.Children.Add(page);
        return page;
    }

    public SpritesPage Sprites => _sprites ??= Add(new SpritesPage());

    void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string page }) ShowPage(page);
    }

    // ---------------- header ----------------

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
        if (mode == CrosshairMode.Off) { text = g.IsRunning ? g.StatusText : "Waiting for Fortnite"; color = g.IsRunning ? "Accent" : "TextMuted"; }
        else if (mode == CrosshairMode.Always) { text = "Crosshair always on"; color = "Green"; }
        else if (!g.IsRunning) { text = "Waiting for Fortnite"; color = "TextMuted"; }
        else if (mode == CrosshairMode.InMatch && !g.InMatch) { text = $"{g.StatusText} · crosshair in matches"; color = "Accent"; }
        else { text = $"{g.StatusText} · crosshair on"; color = "Green"; }
        StatusText.Text = text;
        StatusDot.Fill = (Brush)FindResource(color);
    }

    // ---------------- settings + updates ----------------

    void Settings_Click(object sender, RoutedEventArgs e) => SettingsPopup.IsOpen = !SettingsPopup.IsOpen;

    void OnUpdates(object? s, PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(UpdateUpdates);

    void UpdateUpdates()
    {
        var u = AppServices.Updates;
        UpdateText.Text = u.StatusText;
        UpdateDot.Visibility = u.State == UpdateState.Ready ? Visibility.Visible : Visibility.Collapsed;
        UpdateBtn.IsEnabled = u.State is not (UpdateState.Checking or UpdateState.Downloading);
        UpdateBtn.Content = u.State switch
        {
            UpdateState.Ready => "Restart & update",
            UpdateState.Failed => "Try again",
            _ => "Check for updates",
        };
    }

    async void Update_Click(object sender, RoutedEventArgs e)
    {
        var u = AppServices.Updates;
        if (u.State == UpdateState.Ready)
        {
            u.InstallNow(showWindow: true);
            return;
        }
        await u.CheckAsync(userAsked: true);
        if (u.State == UpdateState.UpToDate) ShowToast("You have the newest version");
    }

    // ---------------- toast ----------------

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
