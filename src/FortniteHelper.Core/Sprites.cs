using System.Text.Json;
using System.Text.Json.Serialization;

namespace FortniteHelper.Core;

/// <summary>What the player has marked for one Sprite (a base Sprite or one of its variants).</summary>
public enum SpriteState { Missing = 0, Have = 1, Mastered = 2 }

// ---------------- data/sprites.json (made by tools/update_sprites.py) ----------------

public sealed class SpriteData
{
    public long Version { get; set; }
    public string Updated { get; set; } = "";
    public string Current { get; set; } = "";
    public List<SeasonInfo> Seasons { get; set; } = [];
    public List<VariantInfo> Variants { get; set; } = [];
    public Dictionary<string, string> VariantBonus { get; set; } = [];
    public List<SpeciesInfo> Species { get; set; } = [];
    public List<SpriteInfo> Sprites { get; set; } = [];
    /// <summary>Sprite ids in the game when the data was made (<see cref="Updated"/>).</summary>
    public List<string> InGame { get; set; } = [];
    public List<CalendarStop> Calendar { get; set; } = [];
    public MasteryInfo? Mastery { get; set; }

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public static SpriteData Parse(string json) => JsonSerializer.Deserialize<SpriteData>(json, Json) ?? new SpriteData();
}

public sealed class SeasonInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Sub { get; set; } = "";
    public bool Live { get; set; }
}

public sealed class VariantInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#a5a1ac";
    public string Bg { get; set; } = "";
}

public sealed class SpeciesInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Season { get; set; } = "";
    public int Dex { get; set; }
    public string Rarity { get; set; } = "rare";
    public string Perk { get; set; } = "";
    public string Ability { get; set; } = "";
}

public sealed class SpriteInfo
{
    public string Id { get; set; } = "";
    public string Species { get; set; } = "";
    public string Variant { get; set; } = "base";
    public string Name { get; set; } = "";
    public string Rarity { get; set; } = "rare";
    public string Bg { get; set; } = "#104172";
    /// <summary>Art version; the art is downloaded again when it changes.</summary>
    public string V { get; set; } = "";
    /// <summary>How to get it, when it's special (Infinite variants).</summary>
    public string? How { get; set; }

    public bool IsBase => Variant == "base";
}

public sealed class CalendarStop
{
    public DateTimeOffset Date { get; set; }
    public List<CalendarPart> Parts { get; set; } = [];
}

public sealed class CalendarPart
{
    public string Text { get; set; } = "";
    /// <summary>Species that come back (or leave, when <see cref="Leave"/>).</summary>
    public List<string> Species { get; set; } = [];
    /// <summary>Not-yet-revealed new Sprites or variants.</summary>
    public int Mystery { get; set; }
    public bool Leave { get; set; }
}

public sealed class MasteryInfo
{
    public int Total { get; set; }
    public List<string> Rewards { get; set; } = [];
    public string? Ends { get; set; }
}

// ---------------- what's in the game, what's coming ----------------

/// <summary>The Sprite data with lookups, and the release calendar applied to a date.</summary>
public sealed class SpriteCatalog
{
    readonly Dictionary<string, List<SpriteInfo>> _bySpecies = [];
    readonly DateTimeOffset _madeAt;

    public SpriteData Data { get; }
    public IReadOnlyDictionary<string, SpeciesInfo> SpeciesById { get; }
    public IReadOnlyDictionary<string, SpriteInfo> SpriteById { get; }
    public IReadOnlyDictionary<string, VariantInfo> VariantById { get; }
    public SeasonInfo? CurrentSeason { get; }

    public SpriteCatalog(SpriteData data)
    {
        Data = data;
        SpeciesById = data.Species.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
        SpriteById = data.Sprites.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
        VariantById = data.Variants.GroupBy(v => v.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (var s in data.Sprites)
        {
            if (!_bySpecies.TryGetValue(s.Species, out var list)) _bySpecies[s.Species] = list = [];
            list.Add(s);
        }
        CurrentSeason = data.Seasons.FirstOrDefault(s => s.Id == data.Current) ?? data.Seasons.FirstOrDefault(s => s.Live);
        _madeAt = DateTimeOffset.TryParse(data.Updated, out var t) ? t : DateTimeOffset.MinValue;
    }

    public IReadOnlyList<SpriteInfo> VariantsOf(string species) => _bySpecies.TryGetValue(species, out var l) ? l : [];
    public SpeciesInfo? SpeciesOf(SpriteInfo s) => SpeciesById.GetValueOrDefault(s.Species);

    /// <summary>Calendar stops that happen after the data was made (earlier ones are already in <see cref="SpriteData.InGame"/>).</summary>
    IEnumerable<CalendarStop> StopsAfterData => Data.Calendar.Where(c => c.Date > _madeAt).OrderBy(c => c.Date);

    /// <summary>Sprite ids in the game at <paramref name="now"/>: the snapshot, then the calendar up to now.</summary>
    public HashSet<string> InGameAt(DateTimeOffset now)
    {
        var set = new HashSet<string>(Data.InGame.Where(SpriteById.ContainsKey));
        foreach (var stop in StopsAfterData.Where(c => c.Date <= now))
            foreach (var part in stop.Parts)
                foreach (var sp in part.Species)
                    foreach (var s in VariantsOf(sp))
                        if (part.Leave) set.Remove(s.Id); else set.Add(s.Id);
        return set;
    }

    /// <summary>This season's collection so far: everything that has been in the game this season (including what left).</summary>
    public HashSet<string> SeasonRosterAt(DateTimeOffset now)
    {
        var set = new HashSet<string>(Data.InGame.Where(SpriteById.ContainsKey));
        foreach (var stop in StopsAfterData.Where(c => c.Date <= now))
            foreach (var part in stop.Parts.Where(p => !p.Leave))
                foreach (var sp in part.Species)
                    foreach (var s in VariantsOf(sp)) set.Add(s.Id);
        return set;
    }

    /// <summary>When each species that isn't in the game yet comes back (the first future return).</summary>
    public Dictionary<string, DateTimeOffset> ComingBack(DateTimeOffset now)
    {
        var inGame = InGameAt(now);
        var result = new Dictionary<string, DateTimeOffset>();
        foreach (var stop in Data.Calendar.Where(c => c.Date > now).OrderBy(c => c.Date))
            foreach (var part in stop.Parts.Where(p => !p.Leave))
                foreach (var sp in part.Species)
                    if (!result.ContainsKey(sp) && VariantsOf(sp).Any(v => !inGame.Contains(v.Id)))
                        result[sp] = stop.Date;
        return result;
    }

    /// <summary>When each in-game species leaves (the first future "leave").</summary>
    public Dictionary<string, DateTimeOffset> Leaving(DateTimeOffset now)
    {
        var result = new Dictionary<string, DateTimeOffset>();
        foreach (var stop in Data.Calendar.Where(c => c.Date > now).OrderBy(c => c.Date))
            foreach (var part in stop.Parts.Where(p => p.Leave))
                foreach (var sp in part.Species)
                    result.TryAdd(sp, stop.Date);
        return result;
    }

    /// <summary>The next calendar stop that brings something new (not just Sprites leaving).</summary>
    public CalendarStop? NextDrop(DateTimeOffset now) =>
        Data.Calendar.Where(c => c.Date > now && c.Parts.Any(p => !p.Leave)).OrderBy(c => c.Date).FirstOrDefault();

    /// <summary>Calendar stops that happened in (from, to]: used for "new Sprites are in the game" alerts.</summary>
    public IEnumerable<CalendarStop> DropsBetween(DateTimeOffset from, DateTimeOffset to) =>
        Data.Calendar.Where(c => c.Date > from && c.Date <= to && c.Parts.Any(p => !p.Leave)).OrderBy(c => c.Date);

    /// <summary>Mastery reward for the n-th mastered Sprite (1-based), if it's known.</summary>
    public string? MasteryReward(int n) =>
        Data.Mastery is { } m && n >= 1 && n <= m.Rewards.Count ? m.Rewards[n - 1] : null;

    public string VariantBonus(SpriteInfo s)
    {
        if (s.IsBase) return "";
        return Data.VariantBonus.TryGetValue(s.Variant, out var t) ? t : Data.VariantBonus.GetValueOrDefault("default", "");
    }

    /// <summary>"Seven, Aura and Air" from species ids.</summary>
    public string Names(IEnumerable<string> species)
    {
        var names = species.Select(id => SpeciesById.TryGetValue(id, out var s) ? s.Name : id).ToList();
        return names.Count switch
        {
            0 => "",
            1 => names[0],
            _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
        };
    }
}

// ---------------- the player's marks ----------------

/// <summary>Which Sprites the player has and has mastered. Saved as collection.json.</summary>
public sealed class SpriteCollection
{
    public int Version { get; set; } = 1;
    public Dictionary<string, SpriteState> Sprites { get; set; } = [];

    public SpriteState Get(string id) => Sprites.GetValueOrDefault(id);

    public void Set(string id, SpriteState state)
    {
        if (state == SpriteState.Missing) Sprites.Remove(id);
        else Sprites[id] = state;
    }

    /// <summary>One click: Missing → Have → Mastered → Missing.</summary>
    public SpriteState Cycle(string id)
    {
        var next = Get(id) switch
        {
            SpriteState.Missing => SpriteState.Have,
            SpriteState.Have => SpriteState.Mastered,
            _ => SpriteState.Missing,
        };
        Set(id, next);
        return next;
    }

    public (int have, int mastered) Count(IEnumerable<string> ids)
    {
        int have = 0, mastered = 0;
        foreach (var id in ids)
        {
            var s = Get(id);
            if (s != SpriteState.Missing) have++;
            if (s == SpriteState.Mastered) mastered++;
        }
        return (have, mastered);
    }
}
