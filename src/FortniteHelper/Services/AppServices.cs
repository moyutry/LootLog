using System.Windows.Threading;
using FortniteHelper.Core;
using FortniteHelper.Infrastructure;
using FortniteHelper.Overlays;

namespace FortniteHelper.Services;

/// <summary>Everything the app needs, created once at startup: the crosshair (and what decides when it shows) and the Sprite tracker.</summary>
public static class AppServices
{
    public static SettingsService SettingsService { get; private set; } = null!;
    public static AppSettings Settings => SettingsService.Settings;
    public static GameMonitor Game { get; private set; } = null!;
    public static RawInputService Input { get; private set; } = null!;
    public static HotkeyService Hotkeys { get; private set; } = null!;
    public static OverlayManager Overlays { get; private set; } = null!;
    public static UpdateService Updates { get; private set; } = null!;
    public static SpriteService Sprites { get; private set; } = null!;

    /// <summary>Snapshot mode (--snap): no overlays, no input, no autostart changes.</summary>
    public static bool Headless { get; set; }

    public static event Action<string>? Toast;

    public static void Init(Dispatcher ui)
    {
        SettingsService = new SettingsService();
        Game = new GameMonitor(ui);
        Input = new RawInputService();
        Hotkeys = new HotkeyService(SettingsService, Game, Input, ui);
        if (!Headless) Overlays = new OverlayManager(SettingsService, Game, Input, ui);
        Updates = new UpdateService(Game, ui);
        Sprites = new SpriteService(ui);

        Hotkeys.ToggleCrosshair += ToggleCrosshair;
        Settings.General.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GeneralSettings.StartWithWindows) && !Headless) Autostart.Apply(Settings.General.StartWithWindows);
        };
        foreach (var section in new ObservableObject[] { Settings.Hotkeys, Settings.Crosshair })
            section.PropertyChanged += (_, _) => RefreshInputNeeds();
        RefreshInputNeeds();
        if (Settings.General.StartWithWindows && !Headless) Autostart.Apply(true); // keeps the path current after updates

        if (!Headless) Game.Start();
        Updates.Start();
        if (!Headless) Sprites.Start();
    }

    /// <summary>Listen to keys / mouse buttons only when a hotkey or "hide while aiming" needs them.</summary>
    public static void RefreshInputNeeds()
    {
        if (Headless) return;
        Input.SetNeeds(Hotkeys.NeedsKeyboard, Hotkeys.NeedsMouse);
    }

    public static void ToggleCrosshair()
    {
        var c = Settings.Crosshair;
        c.Mode = c.Mode == CrosshairMode.Off ? (c.LastOnMode == CrosshairMode.Off ? CrosshairMode.InMatch : c.LastOnMode) : CrosshairMode.Off;
    }

    public static void ShowToast(string text) => Toast?.Invoke(text);

    public static void Shutdown()
    {
        try
        {
            Sprites.Shutdown();
            SettingsService.SaveNow();
            Overlays?.CloseAll();
            Input.Dispose();
            Game.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error("Shutdown", ex);
        }
    }
}
