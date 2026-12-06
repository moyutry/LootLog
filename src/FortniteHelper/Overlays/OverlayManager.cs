using System.Windows.Threading;
using FortniteHelper.Infrastructure;
using FortniteHelper.Services;

namespace FortniteHelper.Overlays;

/// <summary>Shows the crosshair exactly when it should be there, centred on the game. Nothing runs while it's hidden.</summary>
public sealed class OverlayManager
{
    readonly SettingsService _settings;
    readonly GameMonitor _game;
    readonly Dispatcher _ui;
    readonly CrosshairOverlay _crosshair = new();
    readonly DispatcherTimer _topmost;
    bool _aiming;

    public OverlayManager(SettingsService settings, GameMonitor game, RawInputService input, Dispatcher ui)
    {
        _settings = settings;
        _game = game;
        _ui = ui;

        settings.CrosshairChanged += Update;
        settings.Settings.General.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GeneralSettings.HideOverlaysFromCapture))
                _crosshair.ExcludeFromCapture = settings.Settings.General.HideOverlaysFromCapture;
        };
        game.Changed += Update;
        input.Input += e =>
        {
            if (e.IsMouse && e.Code == (int)MouseCode.Right)
                _ui.BeginInvoke(() => { _aiming = e.Down; Update(); });
        };

        // Games sometimes push themselves above top-most windows: re-assert, but only while the crosshair is showing.
        _topmost = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(2) };
        _topmost.Tick += (_, _) => _crosshair.BringToTop();

        _crosshair.ExcludeFromCapture = settings.Settings.General.HideOverlaysFromCapture;
        _crosshair.EnsureCreated();
        Update();
    }

    /// <summary>Is the crosshair on screen right now?</summary>
    public bool CrosshairVisible => _crosshair.IsVisible;

    public void Update()
    {
        var cs = _settings.Settings.Crosshair;
        bool show = cs.Mode switch
        {
            CrosshairMode.InMatch => _game.IsFocused && _game.InMatch,
            CrosshairMode.FortniteOnly => _game.IsFocused,
            CrosshairMode.Always => true,
            _ => false,
        };
        if (show && cs.HideWhileAiming && _aiming && _game.IsFocused) show = false;

        if (!show)
        {
            if (_crosshair.IsVisible) _crosshair.Hide();
            _topmost.Stop();
            return;
        }
        _crosshair.Profile = cs.Active;
        _crosshair.ShowNoActivate(); // show first: WPF may re-apply Left/Top when a window is first shown
        _crosshair.CenterOn(_game.HasGameRect && _game.IsRunning ? _game.GameClient : Native.PrimaryMonitor());
        _crosshair.Redraw();
        _topmost.Start();
    }

    public void CloseAll()
    {
        _topmost.Stop();
        _crosshair.Close();
    }
}
