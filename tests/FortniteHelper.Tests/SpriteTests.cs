using FortniteHelper.Core;
using Xunit;

namespace FortniteHelper.Tests;

public class SpriteCatalogTests
{
    static readonly DateTimeOffset Made = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    static SpriteCatalog Sample()
    {
        SpriteInfo S(string id, string sp, string v = "base") => new() { Id = id, Species = sp, Variant = v, Name = id };
        var data = new SpriteData
        {
            Updated = Made.ToString("o"),
            Current = "ch8s1",
            Seasons = [new() { Id = "ch8s1", Name = "Infinite Season 1", Live = true }],
            Species =
            [
                new() { Id = "nox", Name = "Nox" }, new() { Id = "water", Name = "Water" },
                new() { Id = "seven", Name = "Seven" }, new() { Id = "air", Name = "Air" },
            ],
            Sprites = [S("nox", "nox"), S("i-nox", "nox", "i"), S("water", "water"), S("gold-water", "water", "gold"), S("seven", "seven"), S("gold-seven", "seven", "gold"), S("air", "air")],
            InGame = ["nox", "i-nox", "water", "gold-water"],
            VariantBonus = new() { ["i"] = "Infinite bonus", ["default"] = "Unvaulted bonus" },
            Calendar =
            [
                new() { Date = Made.AddDays(6), Parts = [new() { Text = "Seven and Air come back", Species = ["seven", "air"] }] },
                new() { Date = Made.AddDays(11), Parts = [new() { Text = "4 new sprites", Mystery = 4 }] },
                new() { Date = Made.AddDays(33), Parts = [new() { Text = "Water leaves", Species = ["water"], Leave = true }] },
            ],
            Mastery = new() { Total = 36, Rewards = ["2 Portable Crate", "40,000 XP"] },
        };
        return new SpriteCatalog(data);
    }

    [Fact]
    public void TheCalendarDecidesWhatIsInTheGame()
    {
        var c = Sample();
        Assert.Equal(["gold-water", "i-nox", "nox", "water"], c.InGameAt(Made).Order(StringComparer.Ordinal));
        // Dec 12: Seven (with all its variants) and Air come back
        var later = c.InGameAt(Made.AddDays(7));
        Assert.Contains("gold-seven", later);
        Assert.Contains("air", later);
        // Jan 8: Water leaves the game but stays in this season's collection
        var afterLeave = Made.AddDays(40);
        Assert.DoesNotContain("water", c.InGameAt(afterLeave));
        Assert.Contains("water", c.SeasonRosterAt(afterLeave));
        Assert.Contains("seven", c.SeasonRosterAt(afterLeave));
    }

    [Fact]
    public void KnowsWhatComesNext()
    {
        var c = Sample();
        Assert.Equal(Made.AddDays(6), c.NextDrop(Made)!.Date);
        Assert.Equal(Made.AddDays(11), c.NextDrop(Made.AddDays(6))!.Date);
        Assert.Null(c.NextDrop(Made.AddDays(12))); // only a "leave" is left
        Assert.Equal(Made.AddDays(6), c.ComingBack(Made)["seven"]);
        Assert.False(c.ComingBack(Made.AddDays(7)).ContainsKey("seven"));
        Assert.Equal(Made.AddDays(33), c.Leaving(Made)["water"]);
        Assert.Single(c.DropsBetween(Made, Made.AddDays(8)));
        Assert.Equal("Seven and Air", c.Names(["seven", "air"]));
    }

    [Fact]
    public void RewardsAndBonuses()
    {
        var c = Sample();
        Assert.Equal("40,000 XP", c.MasteryReward(2));
        Assert.Null(c.MasteryReward(3)); // not revealed yet
        Assert.Equal("Infinite bonus", c.VariantBonus(c.SpriteById["i-nox"]));
        Assert.Equal("Unvaulted bonus", c.VariantBonus(c.SpriteById["gold-water"]));
        Assert.Equal("", c.VariantBonus(c.SpriteById["nox"]));
    }

    [Fact]
    public void OneClickCyclesHaveMasteredMissing()
    {
        var col = new SpriteCollection();
        Assert.Equal(SpriteState.Have, col.Cycle("nox"));
        Assert.Equal(SpriteState.Mastered, col.Cycle("nox"));
        Assert.Equal(SpriteState.Missing, col.Cycle("nox"));
        Assert.Empty(col.Sprites); // missing isn't stored
        col.Set("water", SpriteState.Mastered);
        col.Set("nox", SpriteState.Have);
        Assert.Equal((2, 1), col.Count(["nox", "water", "air"]));
    }
}

/// <summary>The data file that ships with the app: complete and consistent.</summary>
public class SpriteDataFileTests
{
    static string DataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "data", "sprites.json"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "data");
    }

    [Fact]
    public void EverySpriteHasArtAndEveryReferenceResolves()
    {
        var dir = DataDir();
        var c = new SpriteCatalog(SpriteData.Parse(File.ReadAllText(Path.Combine(dir, "sprites.json"))));
        Assert.True(c.Data.Sprites.Count > 300);
        Assert.NotNull(c.CurrentSeason);
        foreach (var s in c.Data.Sprites)
        {
            Assert.True(File.Exists(Path.Combine(dir, "img", s.Id + ".png")), "missing art: " + s.Id);
            Assert.True(c.SpeciesById.ContainsKey(s.Species), "unknown species: " + s.Species);
            Assert.True(c.VariantById.ContainsKey(s.Variant), "unknown variant: " + s.Variant);
        }
        foreach (var id in c.Data.InGame) Assert.True(c.SpriteById.ContainsKey(id), "in game but unknown: " + id);
        foreach (var stop in c.Data.Calendar)
            foreach (var p in stop.Parts)
                foreach (var sp in p.Species) Assert.True(c.SpeciesById.ContainsKey(sp), "calendar species unknown: " + sp);
        foreach (var sp in c.Data.Species.Where(s => s.Season == c.Data.Current))
            Assert.False(string.IsNullOrWhiteSpace(sp.Ability), "no ability text: " + sp.Id);
    }
}
