using System.Runtime;
using System.Windows.Threading;
using FortniteHelper.Infrastructure;
using Microsoft.Win32;

namespace FortniteHelper.Services;

/// <summary>The optional crosshair hotkey. It only reacts while Fortnite is the active window, and keys are only
/// observed, never blocked.</summary>
public sealed class HotkeyService
{
    readonly SettingsService _settings;
    readonly GameMonitor _game;
    readonly Dispatcher _ui;

    public HotkeyService(SettingsService settings, GameMonitor game, RawInputService input, Dispatcher ui)
    {
        _settings = settings;
        _game = game;
        _ui = ui;
        input.Input += OnInput;
    }

    /// <summary>While a key-binding box is listening, the hotkey is paused.</summary>
    public bool Suspended { get; set; }

    public event Action? ToggleCrosshair;
    /// <summary>Every key/button press (UI thread) - used by binding boxes to capture mouse buttons.</summary>
    public event Action<InputEvent>? AnyPress;

    void OnInput(InputEvent e)
    {
        if (!e.Down) return;
        _ui.BeginInvoke(() =>
        {
            AnyPress?.Invoke(e);
            if (Suspended || !_game.IsFocused) return;
            if (_settings.Settings.Hotkeys.ToggleCrosshair.Matches(e.Code, e.IsMouse, e.Ctrl, e.Shift, e.Alt)) ToggleCrosshair?.Invoke();
        });
    }

    public bool NeedsKeyboard => _settings.Settings.Hotkeys.ToggleCrosshair is { IsEmpty: false } k && (!k.IsMouse || k.Ctrl || k.Shift || k.Alt);
    public bool NeedsMouse => _settings.Settings.Crosshair.HideWhileAiming || _settings.Settings.Hotkeys.ToggleCrosshair is { IsEmpty: false, IsMouse: true };
}

public static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "LootLog";
    const string LegacyName = "FortniteHelper";

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (key.GetValue(LegacyName) is not null) key.DeleteValue(LegacyName, false); // from before the rename
            if (enabled)
            {
                var exe = Environment.ProcessPath;
                if (exe is null) return;
                key.SetValue(Name, $"\"{exe}\" --minimized");
            }
            else if (key.GetValue(Name) is not null)
            {
                key.DeleteValue(Name, false);
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Autostart: " + ex.Message);
        }
    }
}

/// <summary>Gives memory back to Windows when LootLog goes back to the tray.</summary>
public static class Memory
{
    public static void Trim()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        Native.EmptyWorkingSet(Native.GetCurrentProcess());
    }
}
