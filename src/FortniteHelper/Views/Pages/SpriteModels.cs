using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FortniteHelper.Core;
using FortniteHelper.Infrastructure;
using FortniteHelper.Services;

namespace FortniteHelper.Views.Pages;

/// <summary>Sprite pictures, decoded once and shared while the window is open. Cleared when it closes.</summary>
public static class SpriteArt
{
    static readonly Dictionary<string, ImageSource?> Cache = [];

    public static ImageSource? Get(string id)
    {
        if (Cache.TryGetValue(id, out var img)) return img;
        try
        {
            var path = SpriteService.ArtPath(id);
            if (File.Exists(path))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad; // read now, don't keep the file open
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.UriSource = new Uri(path);
                bmp.EndInit();
                bmp.Freeze();
                img = bmp;
            }
        }
        catch (Exception ex) { Log.Warn($"Sprite art {id}: {ex.Message}"); }
        Cache[id] = img;
        return img;
    }

    public static void Clear() => Cache.Clear();
}

/// <summary>Colours used by the Sprite cards.</summary>
public static class SpritePalette
{
    static readonly Dictionary<string, Brush> Brushes = [];

    public static Color Hex(string hex, Color fallback = default)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch { return fallback == default ? Color.FromRgb(0x10, 0x41, 0x72) : fallback; }
    }

    public static Brush Solid(string hex) => Cached("s" + hex, () => new SolidColorBrush(Hex(hex)));

    public static Color RarityColor(string rarity) => rarity switch
    {
        "uncommon" => Color.FromRgb(0x5F, 0xD2, 0x3C),
        "rare" => Color.FromRgb(0x3E, 0xA6, 0xFF),
        "epic" => Color.FromRgb(0xC0, 0x5C, 0xFF),
        "legendary" => Color.FromRgb(0xFF, 0x9F, 0x38),
        "mythic" => Color.FromRgb(0xFF, 0xD2, 0x3F),
        _ => Color.FromRgb(0xA5, 0xA1, 0xAC),
    };

    public static Brush Rarity(string rarity) => Cached("r" + rarity, () => new SolidColorBrush(RarityColor(rarity)));

    /// <summary>The card: the Sprite's colour at the top, fading into the dark at the bottom where the name is.</summary>
    public static Brush Card(string bgHex) => Cached("c" + bgHex, () =>
    {
        var c = Hex(bgHex);
        return new LinearGradientBrush(
            [
                new GradientStop(Mix(c, Colors.White, 0.18), 0),
                new GradientStop(c, 0.42),
                new GradientStop(Mix(c, Color.FromRgb(0x0B, 0x0D, 0x26), 0.82), 0.78),
                new GradientStop(Color.FromRgb(0x0B, 0x0D, 0x26), 1),
            ], new Point(0, 0), new Point(0, 1));
    });

    /// <summary>A round face (calendar, hero) in the Sprite's colour.</summary>
    public static Brush Face(string bgHex) => Cached("f" + bgHex, () =>
    {
        var c = Hex(bgHex);
        return new RadialGradientBrush(Mix(c, Colors.White, 0.25), Mix(c, Colors.Black, 0.25)) { GradientOrigin = new Point(0.5, 0.35) };
    });

    public static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    static Brush Cached(string key, Func<Brush> make)
    {
        if (!Brushes.TryGetValue(key, out var b))
        {
            b = make();
            b.Freeze();
            Brushes[key] = b;
        }
        return b;
    }
}

/// <summary>One Sprite card.</summary>
public sealed class SpriteVm : ObservableObject
{
    SpriteState _state;
    bool _pop;

    public SpriteVm(SpriteInfo info, SpriteCatalog catalog, SpriteState state, string note, NoteKind noteKind)
    {
        Info = info;
        Species = catalog.SpeciesOf(info);
        Variant = catalog.VariantById.GetValueOrDefault(info.Variant);
        _state = state;
        Note = note;
        NoteKind = noteKind;
        Bonus = catalog.VariantBonus(info);
    }

    public SpriteInfo Info { get; }
    public SpeciesInfo? Species { get; }
    public VariantInfo? Variant { get; }

    public string Id => Info.Id;
    public string Name => Info.Name;
    public string RarityName => Info.Rarity.Length > 0 ? char.ToUpperInvariant(Info.Rarity[0]) + Info.Rarity[1..] : "";
    public Brush RarityBrush => SpritePalette.Rarity(Info.Rarity);
    public bool IsVariant => !Info.IsBase;
    public string VariantTag => IsVariant ? (Variant?.Name ?? Info.Variant).ToUpperInvariant() : "";
    /// <summary>The variant's name under its picture in the list ("Normal", "Gold", "Gummy"...).</summary>
    public string ChipName => IsVariant ? Variant?.Name ?? Info.Variant : "Normal";
    public Brush VariantBrush => SpritePalette.Solid(Variant?.Color ?? "#a5a1ac");
    public Brush CardBrush => SpritePalette.Card(Info.Bg);
    public Brush FaceBrush => SpritePalette.Face(Info.Bg);
    public ImageSource? Art => SpriteArt.Get(Info.Id);

    /// <summary>"Back Dec 12", "Leaves Jan 8", "In the game"...</summary>
    public string Note { get; }
    public NoteKind NoteKind { get; }

    public SpriteState State
    {
        get => _state;
        set
        {
            if (!Set(ref _state, value)) return;
            OnPropertyChanged(nameof(IsMissing));
            OnPropertyChanged(nameof(IsHave));
            OnPropertyChanged(nameof(IsMastered));
        }
    }
    public bool IsMissing => _state == SpriteState.Missing;
    public bool IsHave => _state == SpriteState.Have;
    public bool IsMastered => _state == SpriteState.Mastered;

    /// <summary>Flips to true for a moment after a click, to play the "pop" animation.</summary>
    public bool Pop { get => _pop; set => Set(ref _pop, value); }

    // Tooltip
    public string Perk => Species?.Perk ?? "";
    public string Ability => string.IsNullOrWhiteSpace(Species?.Ability) ? "Ability not known yet." : Species!.Ability;
    public string Bonus { get; }
    public bool HasBonus => Bonus.Length > 0;
    public string How => Info.How ?? "";
    public bool HasHow => How.Length > 0;
    public string TipSub => $"{RarityName}{(IsVariant ? $" · {Variant?.Name} variant" : "")}";
    public string StateHint => _state switch
    {
        SpriteState.Missing => "Click when you get it",
        SpriteState.Have => "You have it · click again when you master it",
        _ => "Mastered · click to clear",
    };

    public void Refresh() => OnPropertyChanged(nameof(StateHint));
}

public enum NoteKind { None, InGame, Soon, Leaving, Vaulted }

/// <summary>One row of the list: a Sprite with all its variants side by side, each one marked on its own.</summary>
public sealed class SpeciesRowVm : ObservableObject
{
    public SpeciesRowVm(SpriteVm first, IReadOnlyList<SpriteVm> variants)
    {
        Head = first;
        Variants = variants;
        foreach (var v in variants)
            v.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SpriteVm.State)) OnPropertyChanged(nameof(Summary)); };
    }

    /// <summary>The normal look (or the first variant), for the big picture and the tooltip.</summary>
    public SpriteVm Head { get; }
    public IReadOnlyList<SpriteVm> Variants { get; }
    public string Name => Head.Species?.Name ?? Head.Name;
    public string RarityName => Head.RarityName;
    public Brush RarityBrush => Head.RarityBrush;
    public string Perk => Head.Perk;
    public string Note => Head.Note;
    public bool HasNote => Note.Length > 0;
    public Brush CardBrush => Head.CardBrush;
    public ImageSource? Art => Head.Art;

    /// <summary>"3 / 7 · 1 mastered"</summary>
    public string Summary
    {
        get
        {
            int have = Variants.Count(v => !v.IsMissing), mastered = Variants.Count(v => v.IsMastered);
            return $"{have} / {Variants.Count}" + (mastered > 0 ? $"  ·  {mastered} mastered" : "");
        }
    }
}

/// <summary>A row of cards (the list is virtualized by rows, so only what's on screen exists).</summary>
public sealed class CardRow(IReadOnlyList<SpriteVm> items, int columns)
{
    public IReadOnlyList<SpriteVm> Items { get; } = items;
    public int Columns { get; } = columns;
}

/// <summary>One round Sprite face in the calendar and the "next drop" box.</summary>
public sealed record FaceVm
{
    public string Name { get; init; } = "";
    public string Tip { get; init; } = "";
    public ImageSource? Art { get; init; }
    public Brush Background { get; init; } = Brushes.Transparent;
    public bool Mystery { get; init; }
    public bool Faded { get; init; }
}

public sealed class CalendarPartVm
{
    public string Text { get; init; } = "";
    public bool Leave { get; init; }
    public List<FaceVm> Faces { get; init; } = [];
}

public sealed class CalendarStopVm
{
    public string Month { get; init; } = "";
    public string Day { get; init; } = "";
    public string When { get; init; } = "";
    public string Badge { get; init; } = "";
    public Brush BadgeBrush { get; init; } = Brushes.Transparent;
    public bool Past { get; init; }
    public bool IsNow { get; init; }
    public bool IsEnd { get; init; }
    public List<CalendarPartVm> Parts { get; init; } = [];
}
