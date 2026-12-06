using System.Collections.ObjectModel;
using FortniteHelper.Core;
using FortniteHelper.Infrastructure;

namespace FortniteHelper.Services;

/// <summary>When the crosshair shows. InMatch: Fortnite in front and you're in a match (not the lobby or the bus).</summary>
public enum CrosshairMode { Off, FortniteOnly, Always, InMatch }

public sealed class AppSettings : ObservableObject
{
    public int Version { get; set; } = 5;
    public GeneralSettings General { get; set; } = new();
    public CrosshairSettings Crosshair { get; set; } = new();
    public HotkeySettings Hotkeys { get; set; } = new();
    public SpriteSettings Sprites { get; set; } = new();

    public IEnumerable<ObservableObject> Sections() => [General, Crosshair, Hotkeys, Sprites];
}

/// <summary>The Sprite tracker. The collection itself (what you have / mastered) is in collection.json.</summary>
public sealed class SpriteSettings : ObservableObject
{
    bool _dropAlerts = true;
    string _page = "sprites", _view = "now", _layout = "grid";

    /// <summary>A tray notification when new Sprites come into the game.</summary>
    public bool DropAlerts { get => _dropAlerts; set => Set(ref _dropAlerts, value); }
    /// <summary>The last calendar drop the player was told about.</summary>
    public DateTimeOffset? LastAlert { get; set; }
    /// <summary>Main window tab: "sprites" or "crosshair".</summary>
    public string Page { get => _page; set => Set(ref _page, value); }
    /// <summary>Sprites tab view: "now" (in the game now) or "calendar".</summary>
    public string View { get => _view; set => Set(ref _view, value); }
    /// <summary>How the Sprites in the game are shown: "grid" (one card each) or "list" (one row per Sprite, variants side by side).</summary>
    public string Layout { get => _layout; set => Set(ref _layout, value); }
}

public sealed class GeneralSettings : ObservableObject
{
    bool _startWithWindows, _startMinimized, _closeToTray = true, _showTips = true, _hideFromCapture = true, _autoUpdate = true;

    public bool StartWithWindows { get => _startWithWindows; set => Set(ref _startWithWindows, value); }
    public bool StartMinimized { get => _startMinimized; set => Set(ref _startMinimized, value); }
    public bool CloseToTray { get => _closeToTray; set => Set(ref _closeToTray, value); }
    public bool ShowTrayTips { get => _showTips; set => Set(ref _showTips, value); }
    /// <summary>The crosshair is invisible to screenshots and recordings.</summary>
    public bool HideOverlaysFromCapture { get => _hideFromCapture; set => Set(ref _hideFromCapture, value); }
    /// <summary>Download new versions from GitHub Releases and install them when Fortnite is closed.</summary>
    public bool AutoUpdate { get => _autoUpdate; set => Set(ref _autoUpdate, value); }
    public bool SeenTrayTip { get; set; }
    public bool LegacyImported { get; set; }
}

public sealed class CrosshairSettings : ObservableObject
{
    CrosshairMode _mode = CrosshairMode.InMatch, _lastOnMode = CrosshairMode.InMatch;
    int _activeIndex;
    bool _hideWhileAiming;

    public CrosshairMode Mode
    {
        get => _mode;
        set { if (Set(ref _mode, value) && value != CrosshairMode.Off) LastOnMode = value; }
    }
    public CrosshairMode LastOnMode { get => _lastOnMode; set => Set(ref _lastOnMode, value); }
    public ObservableCollection<CrosshairProfile> Profiles { get; set; } = [];
    public int ActiveIndex { get => _activeIndex; set => Set(ref _activeIndex, value); }
    /// <summary>Hide the custom crosshair while the right mouse button (aim) is held.</summary>
    public bool HideWhileAiming { get => _hideWhileAiming; set => Set(ref _hideWhileAiming, value); }

    public CrosshairProfile Active
    {
        get
        {
            if (Profiles.Count == 0) Profiles.Add(new CrosshairProfile { Name = "My Crosshair" });
            if (ActiveIndex < 0 || ActiveIndex >= Profiles.Count) ActiveIndex = 0;
            return Profiles[ActiveIndex];
        }
    }
}

/// <summary>One optional hotkey. It only works while Fortnite is the active window.</summary>
public sealed class HotkeySettings : ObservableObject
{
    KeyBind _crosshair = KeyBind.None;

    public KeyBind ToggleCrosshair { get => _crosshair; set => Set(ref _crosshair, value); }
}
