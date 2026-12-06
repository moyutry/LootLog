using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows.Threading;
using FortniteHelper.Core;
using FortniteHelper.Infrastructure;

namespace FortniteHelper.Services;

/// <summary>
/// The Sprite tracker: the Sprite list and release calendar, the player's collection, and a heads-up when
/// new Sprites come into the game. Nothing here runs often: a clock check every 15 minutes and a data check
/// on GitHub every 6 hours (one small file; the art only when Sprites are added).
/// </summary>
public sealed class SpriteService
{
    const string CollectionFile = "collection.json";
    const string RemoteBase = "https://raw.githubusercontent.com/moyutry/LootLog/main/data/";
    static readonly TimeSpan RefreshEvery = TimeSpan.FromHours(6);

    readonly Dispatcher _ui;
    readonly DispatcherTimer _save, _clock;
    readonly SpriteCollection _collection;
    DateTime _lastRefresh = DateTime.MinValue;
    bool _refreshing;

    static string BundledDir => Path.Combine(AppContext.BaseDirectory, "Sprites");
    static string DownloadDir => Path.Combine(JsonStore.DataDir, "sprites");

    public SpriteCatalog Catalog { get; private set; }

    /// <summary>The player marked something (UI thread).</summary>
    public event Action? CollectionChanged;
    /// <summary>Newer Sprite data arrived (UI thread).</summary>
    public event Action? DataChanged;

    public SpriteService(Dispatcher ui)
    {
        _ui = ui;
        Catalog = new SpriteCatalog(LoadBestData());
        _collection = JsonStore.Load<SpriteCollection>(CollectionFile);
        _save = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(800) };
        _save.Tick += (_, _) => { _save.Stop(); SaveNow(); };
        _clock = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMinutes(15) };
        _clock.Tick += (_, _) => OnClock();
    }

    public void Start()
    {
        var s = AppServices.Settings.Sprites;
        if (s.LastAlert is null)
        {
            s.LastAlert = DateTimeOffset.UtcNow; // first run: no alerts about drops that already happened
            AppServices.SettingsService.QueueSave();
        }
        _clock.Start();
        _ui.BeginInvoke(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(40)); // after startup and the app update check
            OnClock();
        });
    }

    void OnClock()
    {
        CheckDrops();
        if (DateTime.UtcNow - _lastRefresh > RefreshEvery) _ = RefreshAsync();
    }

    // ---------------- collection ----------------

    public SpriteState Get(string id) => _collection.Get(id);

    public void Set(string id, SpriteState state)
    {
        if (_collection.Get(id) == state) return;
        _collection.Set(id, state);
        Changed();
    }

    public SpriteState Cycle(string id)
    {
        var s = _collection.Cycle(id);
        Changed();
        return s;
    }

    public void SetMany(IEnumerable<string> ids, SpriteState state)
    {
        foreach (var id in ids) _collection.Set(id, state);
        Changed();
    }

    public (int have, int mastered) Count(IEnumerable<string> ids) => _collection.Count(ids);

    void Changed()
    {
        _save.Stop();
        _save.Start();
        CollectionChanged?.Invoke();
    }

    public void SaveNow()
    {
        try { JsonStore.Save(CollectionFile, _collection); }
        catch (Exception ex) { Log.Error("Saving the Sprite collection failed", ex); }
    }

    // ---------------- art ----------------

    /// <summary>Path of a Sprite's picture: a downloaded newer one, else the one that ships with the app.</summary>
    public static string ArtPath(string id)
    {
        if (_useDownloaded)
        {
            var downloaded = Path.Combine(DownloadDir, "img", id + ".png");
            if (File.Exists(downloaded)) return downloaded;
        }
        return Path.Combine(BundledDir, "img", id + ".png");
    }

    /// <summary>The data in use came from GitHub (newer than what the app shipped with), so its art may be too.</summary>
    static bool _useDownloaded;

    // ---------------- "new Sprites are out" ----------------

    void CheckDrops()
    {
        var s = AppServices.Settings.Sprites;
        var now = DateTimeOffset.UtcNow;
        var since = s.LastAlert ?? now;
        var drop = Catalog.DropsBetween(since, now).LastOrDefault();
        if (drop is null) return;
        s.LastAlert = now;
        AppServices.SettingsService.QueueSave();
        if (!s.DropAlerts || now - drop.Date > TimeSpan.FromDays(2)) return; // PC was off: old news

        var named = drop.Parts.Where(p => !p.Leave && p.Species.Count > 0).SelectMany(p => p.Species).ToList();
        int mystery = drop.Parts.Where(p => !p.Leave).Sum(p => p.Mystery);
        string text = named.Count > 0
            ? $"{Catalog.Names(named)} {(named.Count == 1 ? "is" : "are")} back in the game."
            : $"{mystery} new {(mystery == 1 ? "Sprite is" : "Sprites are")} in the game.";
        if (named.Count > 0 && mystery > 0) text += $" Plus {mystery} new.";
        Log.Info("Sprite drop: " + text);
        App.Current.Notify("New Sprites in Fortnite!", text + " Open LootLog to mark what you get.", always: true);
    }

    // ---------------- data ----------------

    static SpriteData LoadBestData()
    {
        SpriteData? best = null;
        foreach (var dir in new[] { DownloadDir, BundledDir })
        {
            try
            {
                var file = Path.Combine(dir, "sprites.json");
                if (!File.Exists(file)) continue;
                var data = SpriteData.Parse(File.ReadAllText(file));
                if (data.Sprites.Count > 0 && (best is null || data.Version > best.Version))
                {
                    best = data;
                    _useDownloaded = dir == DownloadDir;
                }
            }
            catch (Exception ex) { Log.Warn($"Sprite data in {dir}: {ex.Message}"); }
        }
        if (best is null) Log.Warn("No Sprite data found");
        return best ?? new SpriteData();
    }

    static HttpClient? _http;
    static HttpClient Http => _http ??= CreateHttp();

    static HttpClient CreateHttp()
    {
        var h = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            Timeout = TimeSpan.FromSeconds(40),
        };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("LootLog/" + (typeof(App).Assembly.GetName().Version?.ToString(3) ?? "5"));
        return h;
    }

    /// <summary>Gets newer Sprite data from the LootLog repository on GitHub, plus the art of any new Sprites.</summary>
    public async Task<bool> RefreshAsync()
    {
        if (_refreshing || AppServices.Headless || !AppServices.Settings.General.AutoUpdate) return false;
        _refreshing = true;
        _lastRefresh = DateTime.UtcNow;
        try
        {
            var json = await Http.GetStringAsync(RemoteBase + "sprites.json");
            var data = SpriteData.Parse(json);
            if (data.Version <= Catalog.Data.Version || data.Sprites.Count == 0) return false;

            var current = Catalog;
            var imgDir = Path.Combine(DownloadDir, "img");
            Directory.CreateDirectory(imgDir);
            int got = 0;
            foreach (var s in data.Sprites)
            {
                bool same = current.SpriteById.TryGetValue(s.Id, out var old) && old.V == s.V && File.Exists(ArtPath(s.Id));
                if (same) continue;
                var bytes = await Http.GetByteArrayAsync(RemoteBase + "img/" + s.Id + ".png");
                var tmp = Path.Combine(imgDir, s.Id + ".tmp");
                await File.WriteAllBytesAsync(tmp, bytes);
                File.Move(tmp, Path.Combine(imgDir, s.Id + ".png"), overwrite: true);
                got++;
            }
            Directory.CreateDirectory(DownloadDir);
            await File.WriteAllTextAsync(Path.Combine(DownloadDir, "sprites.json"), json);
            _useDownloaded = true;
            Catalog = new SpriteCatalog(data);
            Log.Info($"Sprite data updated to {data.Version} ({got} new pictures)");
            DataChanged?.Invoke();
            CheckDrops();
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("Sprite data check: " + ex.Message);
            _lastRefresh = DateTime.UtcNow - RefreshEvery + TimeSpan.FromMinutes(30); // offline? try again later
            return false;
        }
        finally { _refreshing = false; }
    }

    public void Shutdown()
    {
        _clock.Stop();
        if (_save.IsEnabled) { _save.Stop(); SaveNow(); }
    }
}
