using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Threading;
using FortniteHelper.Core;
using FortniteHelper.Infrastructure;

namespace FortniteHelper.Services;

/// <summary>
/// Knows whether Fortnite is open, in front, and in a match, at almost zero cost:
/// - Windows tells us when the foreground window changes (an event hook, no polling).
/// - Only while Fortnite is open, a 0.5 s timer reads the few new lines of FortniteGame.log to know the match phase.
/// - When Fortnite closes, the timer stops and LootLog sleeps.
/// The game process is never opened or touched: only its window and the log file it writes are looked at.
/// </summary>
public sealed class GameMonitor : IDisposable
{
    const string ProcessName = "FortniteClient-Win64-Shipping";
    const string WindowClass = "UnrealWindow";
    const int TailMs = 500;

    readonly Dispatcher _ui;
    readonly Native.WinEventProc _proc; // keep the delegate alive while hooked
    readonly IntPtr _hookForeground, _hookMinimize;
    readonly MatchTracker _tracker = new();
    readonly object _lock = new();
    Timer? _timer;
    IntPtr _game;
    uint _gamePid;
    long _pos;
    DateTime _logCreated;
    RECT _client;
    bool _running, _focused, _hasRect;
    int _busy;

    public GameMonitor(Dispatcher ui)
    {
        _ui = ui;
        _proc = OnWinEvent;
        _hookForeground = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0,
            Native.WINEVENT_OUTOFCONTEXT);
        _hookMinimize = Native.SetWinEventHook(Native.EVENT_SYSTEM_MINIMIZESTART, Native.EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, _proc, 0, 0,
            Native.WINEVENT_OUTOFCONTEXT);
        _client = Native.PrimaryMonitor();
    }

    public bool IsRunning => _running;
    public bool IsFocused => _focused;
    public MatchPhase Phase => _running ? _tracker.Phase : MatchPhase.NotRunning;
    /// <summary>In a match and able to shoot: warm-up island or after the bus.</summary>
    public bool InMatch => _running && _tracker.CanShoot;
    /// <summary>Fortnite's client area in physical pixels (the primary monitor until Fortnite has been seen).</summary>
    public RECT GameClient { get { lock (_lock) return _client; } }
    public bool HasGameRect => _hasRect;

    /// <summary>Raised on the UI thread whenever running / focus / phase / position changes.</summary>
    public event Action? Changed;

    public string StatusText => Phase switch
    {
        MatchPhase.NotRunning => "Waiting for Fortnite",
        MatchPhase.Lobby => "In the lobby",
        MatchPhase.Loading => "Loading into a match",
        MatchPhase.Bus => "On the Battle Bus",
        MatchPhase.Warmup or MatchPhase.Playing => "In a match",
        MatchPhase.Ending => "Match over",
        _ => "",
    };

    /// <summary>Call once at startup: picks up a Fortnite that is already open.</summary>
    public void Start()
    {
        try
        {
            var pids = FortnitePids();
            if (pids.Count > 0)
            {
                // Find its window without touching the process: top-level windows of class UnrealWindow.
                for (var w = Native.FindWindowEx(IntPtr.Zero, IntPtr.Zero, WindowClass, null); w != IntPtr.Zero;
                     w = Native.FindWindowEx(IntPtr.Zero, w, WindowClass, null))
                {
                    Native.GetWindowThreadProcessId(w, out uint pid);
                    if (pids.Contains(pid)) { SetGame(w, pid); break; }
                }
            }
        }
        catch (Exception ex) { Log.Warn("Game check: " + ex.Message); }
        OnForeground(Native.GetForegroundWindow());
    }

    void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0) return; // OBJID_WINDOW only
        if (ev == Native.EVENT_SYSTEM_FOREGROUND) OnForeground(hwnd);
        else if (hwnd == _game) OnForeground(Native.GetForegroundWindow()); // minimized / restored
    }

    void OnForeground(IntPtr hwnd)
    {
        bool isGame = hwnd != IntPtr.Zero && IsFortniteWindow(hwnd);
        if (isGame && hwnd != _game)
        {
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            SetGame(hwnd, pid);
        }
        bool focused = isGame && !Native.IsIconic(hwnd);
        bool moved = focused && UpdateGeometry();
        if (focused != _focused || moved)
        {
            _focused = focused;
            Changed?.Invoke();
        }
    }

    bool IsFortniteWindow(IntPtr hwnd)
    {
        if (hwnd == _game) return true;
        var cls = new StringBuilder(32);
        if (Native.GetClassName(hwnd, cls, cls.Capacity) == 0 || cls.ToString() != WindowClass) return false;
        Native.GetWindowThreadProcessId(hwnd, out uint pid);
        return pid == _gamePid || FortnitePids().Contains(pid); // other Unreal games use the same window class
    }

    /// <summary>Process IDs from the system's process list. No handle is ever opened to the game.</summary>
    static HashSet<uint> FortnitePids()
    {
        var set = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName(ProcessName)) { set.Add((uint)p.Id); p.Dispose(); }
        return set;
    }

    void SetGame(IntPtr hwnd, uint pid)
    {
        _game = hwnd;
        _gamePid = pid;
        if (_running) return;
        _running = true;
        Log.Info("Fortnite found");
        _timer = new Timer(_ => Tick(), null, 0, TailMs); // first tick catches up with the log
        Changed?.Invoke();
    }

    bool UpdateGeometry()
    {
        if (!Native.GetClientRect(_game, out var rc) || rc.Width < 100 || rc.Height < 100) return false;
        var pt = new POINT();
        if (!Native.ClientToScreen(_game, ref pt)) return false;
        var client = new RECT(pt.X, pt.Y, pt.X + rc.Width, pt.Y + rc.Height);
        lock (_lock)
        {
            if (_hasRect && client.Equals(_client)) return false;
            _client = client;
            _hasRect = true;
            return true;
        }
    }

    // ---- while Fortnite is open: every 0.5 s on a pool thread ----

    void Tick()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            if (!Native.IsWindow(_game))
            {
                _ui.BeginInvoke(Stopped);
                return;
            }
            bool changed = ReadLog();
            if (changed) Log.Info("Phase: " + _tracker.Phase);
            if (_focused && UpdateGeometry()) changed = true; // resolution or window mode changed
            if (changed) _ui.BeginInvoke(() => Changed?.Invoke());
        }
        catch (Exception ex) { Log.Warn("Game tick: " + ex.Message); }
        finally { Volatile.Write(ref _busy, 0); }
    }

    void Stopped()
    {
        if (Native.IsWindow(_game)) return;
        _timer?.Dispose();
        _timer = null;
        _running = false;
        _focused = false;
        _game = IntPtr.Zero;
        _gamePid = 0;
        _tracker.Reset();
        _pos = 0;
        Log.Info("Fortnite closed");
        Changed?.Invoke();
    }

    /// <summary>Reads only the new bytes of the log. Returns true if the match phase changed.</summary>
    bool ReadLog()
    {
        var path = FortnitePaths.CurrentLog;
        var info = new FileInfo(path);
        if (!info.Exists) return false;
        long len = info.Length;
        var created = info.CreationTimeUtc;
        bool changed = false;
        if (created != _logCreated || len < _pos)
        {
            // A new log (Fortnite restarted): start from its last 4 MB, which always covers the current match.
            _logCreated = created;
            _pos = Math.Max(0, len - 4 * 1024 * 1024);
            _tracker.Reset();
            changed = true;
        }
        if (len == _pos) return changed;

        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
        fs.Position = _pos;
        int toRead = (int)Math.Min(len - _pos, 4 * 1024 * 1024);
        var buf = new byte[toRead];
        int read = fs.ReadAtLeast(buf, toRead, throwOnEndOfStream: false);
        int lastNl = Array.LastIndexOf(buf, (byte)'\n', Math.Max(0, read - 1));
        if (lastNl < 0) return changed; // wait for a full line
        var text = Encoding.UTF8.GetString(buf, 0, lastNl + 1).AsSpan();
        _pos += lastNl + 1;

        foreach (var range in text.Split('\n'))
        {
            var line = text[range].TrimEnd('\r');
            if (LogParser.Parse(line) is { } e && _tracker.Process(e)) changed = true;
        }
        return changed;
    }

    public void Dispose()
    {
        _timer?.Dispose();
        if (_hookForeground != IntPtr.Zero) Native.UnhookWinEvent(_hookForeground);
        if (_hookMinimize != IntPtr.Zero) Native.UnhookWinEvent(_hookMinimize);
    }
}
