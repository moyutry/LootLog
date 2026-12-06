using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using FortniteHelper.Infrastructure;
using FortniteHelper.Services;
using FortniteHelper.Views;

namespace FortniteHelper;

public partial class App : Application
{
    const string MutexName = "FortniteHelper.SingleInstance.v2";
    const string ShowEventName = "FortniteHelper.ShowWindow.v2";

    Mutex? _mutex;
    EventWaitHandle? _showEvent;
    TrayService? _tray;
    MainWindow? _main;

    public static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Build aid: --render-splash <file.png> draws the installer's splash image, then quits.
        int splash = Array.IndexOf(e.Args, "--render-splash");
        if (splash >= 0 && splash + 1 < e.Args.Length)
        {
            try { RenderSplash(e.Args[splash + 1]); } catch (Exception ex) { Log.Error("Splash", ex); }
            Shutdown();
            return;
        }

        // Developer aid: --snap <folder> renders the window to a PNG without overlays or input (for screenshots).
        int snap = Array.IndexOf(e.Args, "--snap");
        AppServices.Headless = snap >= 0;

        if (!AppServices.Headless)
        {
            _mutex = new Mutex(true, MutexName, out bool first);
            if (!first)
            {
                // Already running: ask the running copy to show its window.
                try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
                Shutdown();
                return;
            }
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            new Thread(() =>
            {
                while (_showEvent.WaitOne())
                    Dispatcher.BeginInvoke(ShowMainWindow);
            }) { IsBackground = true, Name = "ShowSignal" }.Start();
        }

        DispatcherUnhandledException += OnUnhandled;
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Error("Fatal", ex.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Error("Task", ex.Exception); ex.SetObserved(); };

        Log.Info($"Starting LootLog {typeof(App).Assembly.GetName().Version}{(AppServices.Headless ? " (snapshot mode)" : "")}");
        AppServices.Init(Dispatcher);
        if (!AppServices.Headless) _tray = new TrayService(this);

        if (snap >= 0 && snap + 1 < e.Args.Length) { _ = SnapshotAsync(e.Args[snap + 1]); return; }

        bool minimized = e.Args.Contains("--minimized") || AppServices.Settings.General.StartMinimized;
        if (!minimized) ShowMainWindow();
        else Dispatcher.BeginInvoke(Memory.Trim, DispatcherPriority.ApplicationIdle);
    }

    async Task SnapshotAsync(string folder)
    {
        try
        {
            System.IO.Directory.CreateDirectory(folder);
            _main = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = 0, ShowActivated = false };
            _main.Show();
            await Task.Delay(2500);
            SaveSnapshot(_main, System.IO.Path.Combine(folder, "crosshair.png"));
            Log.Info("Snapshot saved to " + folder);
        }
        catch (Exception ex) { Log.Error("Snapshot", ex); }
        finally { Quit(); }
    }

    /// <summary>The picture shown while LootLog-Setup.exe installs: a crosshair and the name.</summary>
    void RenderSplash(string file)
    {
        const int W = 560, H = 320;
        var display = (FontFamily)FindResource("DisplayFont");
        var ui = (FontFamily)FindResource("UiFont");
        var root = new Grid { Width = W, Height = H };
        root.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromRgb(0x2E, 0x24, 0x70), Color.FromRgb(0x10, 0x13, 0x36), 45) });
        root.Children.Add(new Ellipse
        {
            Width = 320, Height = 320, Margin = new Thickness(20, -30, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Fill = new RadialGradientBrush(Color.FromArgb(0x60, 0x2C, 0xE6, 0xFF), Color.FromArgb(0, 0x2C, 0xE6, 0xFF)),
        });

        // A big crosshair: four lines with a gap, an outline, a centre dot.
        var mark = new Canvas { Width = 130, Height = 130 };
        var green = new SolidColorBrush(Color.FromRgb(0x3D, 0xFF, 0x7A));
        void Bar(double x, double y, double w, double h)
        {
            var outline = new Rectangle { Width = w + 6, Height = h + 6, Fill = new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)), RadiusX = 2, RadiusY = 2 };
            Canvas.SetLeft(outline, x - 3); Canvas.SetTop(outline, y - 3);
            var bar = new Rectangle { Width = w, Height = h, Fill = green };
            Canvas.SetLeft(bar, x); Canvas.SetTop(bar, y);
            mark.Children.Add(outline);
            mark.Children.Add(bar);
        }
        Bar(59, 8, 12, 36); Bar(59, 86, 12, 36); Bar(8, 59, 36, 12); Bar(86, 59, 36, 12); Bar(60, 60, 10, 10);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 30) };
        row.Children.Add(mark);
        var words = new StackPanel { Margin = new Thickness(26, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = "LOOT", FontFamily = display, FontSize = 64, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, -22) });
        words.Children.Add(new TextBlock { Text = "LOG", FontFamily = display, FontSize = 64, Foreground = (Brush)FindResource("Yellow") });
        row.Children.Add(words);
        root.Children.Add(row);
        root.Children.Add(new TextBlock
        {
            Text = "Custom crosshair for Fortnite  ·  installing...", FontFamily = ui, FontSize = 15,
            Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 34),
        });
        root.Measure(new Size(W, H));
        root.Arrange(new Rect(0, 0, W, H));
        root.UpdateLayout();
        var bmp = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = System.IO.File.Create(file);
        enc.Save(f);
    }

    static void SaveSnapshot(Window w, string file)
    {
        var dpi = VisualTreeHelper.GetDpi(w);
        var rtb = new RenderTargetBitmap((int)(w.ActualWidth * dpi.DpiScaleX), (int)(w.ActualHeight * dpi.DpiScaleY),
            96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        rtb.Render(w);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = System.IO.File.Create(file);
        enc.Save(fs);
    }

    void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("UI exception", e.Exception);
        e.Handled = true; // keep the app (and the crosshair) alive
    }

    public void ShowMainWindow()
    {
        if (_main is null)
        {
            _main = new MainWindow();
            _main.Closed += (_, _) =>
            {
                _main = null;
                // Back to the tray: give the window's memory back to Windows.
                Dispatcher.BeginInvoke(Memory.Trim, DispatcherPriority.ApplicationIdle);
            };
            _main.Show();
        }
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
        _main.Topmost = true;
        _main.Topmost = false;
        _main.Focus();
    }

    /// <summary>The window's close button: hide to the tray (or quit, if the user turned that off).</summary>
    public void OnMainClosing()
    {
        var g = AppServices.Settings.General;
        if (!g.CloseToTray)
        {
            Dispatcher.BeginInvoke(Quit);
            return;
        }
        if (!g.SeenTrayTip)
        {
            g.SeenTrayTip = true;
            AppServices.SettingsService.QueueSave();
            _tray?.Balloon("Still running in the background", "Your crosshair shows up when you're in a match. Right-click the tray icon to quit.");
        }
    }

    public bool IsQuitting { get; private set; }
    public bool MainWindowOpen => _main is { IsVisible: true };

    /// <summary>A tray notification (if the player allows them).</summary>
    public void Notify(string title, string text)
    {
        if (AppServices.Settings.General.ShowTrayTips) _tray?.Balloon(title, text);
    }

    public void Quit()
    {
        if (IsQuitting) return;
        IsQuitting = true;
        AppServices.Updates?.OnQuit();
        _tray?.Dispose();
        _main?.Close();
        AppServices.Shutdown();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _mutex?.Dispose();
        _showEvent?.Dispose();
        base.OnExit(e);
    }
}
