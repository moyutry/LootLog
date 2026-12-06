using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FortniteHelper.Core;
using FortniteHelper.Services;
using FortniteHelper.Views.Controls;

namespace FortniteHelper.Views.Pages;

/// <summary>
/// The Sprite tracker: every Sprite that is in Fortnite right now, all together (as cards, or as a list with
/// each Sprite's variants side by side), and the release calendar. One click = you have it, two = mastered.
/// </summary>
public partial class SpritesPage : UserControl, IDisposable
{
    static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
    static readonly string[] RarityRank = ["mythic", "legendary", "epic", "rare", "uncommon"];

    readonly DispatcherTimer _searchDelay = new() { Interval = TimeSpan.FromMilliseconds(180) };
    List<SpriteVm> _all = [];
    List<SpeciesRowVm> _species = [];
    string _view = "now", _layout = "grid", _filter = "all", _search = "";
    int _columns;
    bool _ready;
    DateTimeOffset _builtAt;

    SpriteService Svc => AppServices.Sprites;
    SpriteCatalog Cat => Svc.Catalog;
    SpriteSettings Prefs => AppServices.Settings.Sprites;

    public SpritesPage()
    {
        InitializeComponent();
        _view = Prefs.View == "calendar" ? "calendar" : "now";
        _layout = Prefs.Layout == "list" ? "list" : "grid";
        _searchDelay.Tick += (_, _) => { _searchDelay.Stop(); Relayout(force: true); };
        Svc.CollectionChanged += OnCollectionChanged;
        Svc.DataChanged += OnDataChanged;
        Rows.SizeChanged += (_, _) => Relayout();
        ((FrameworkElement)HeroArt.Parent).SizeChanged += (_, _) => FitHeroArt();
        Loaded += (_, _) =>
        {
            if (_ready) return;
            (_view == "calendar" ? ViewCalendar : ViewNow).IsChecked = true; // not ready yet: no build
            (_layout == "list" ? LayoutList : LayoutGrid).IsChecked = true;
            _ready = true;
            BuildAll();
        };
    }

    // ================= building =================

    void BuildAll()
    {
        var now = DateTimeOffset.UtcNow;
        _builtAt = now;
        BuildHero(now);
        BuildDrop(now);
        BuildView(now);
    }

    void BuildHero(DateTimeOffset now)
    {
        var season = Cat.CurrentSeason;
        SeasonTitle.Text = (season?.Name ?? "Sprites").ToUpperInvariant();
        var sub = season?.Sub ?? "";
        if (Cat.Data.Mastery?.Ends is { } ends && DateTime.TryParse(ends, En, DateTimeStyles.AssumeLocal, out var endDate))
        {
            int days = (int)Math.Ceiling((endDate.Date - DateTime.Today).TotalDays);
            sub += days >= 0 ? $"   ·   mastery track ends {endDate.ToString("MMM d", En)} ({days} days left)" : "   ·   mastery track over";
        }
        SeasonSub.Text = sub;
        UpdateCounts();

        // The season's best Sprites, big and slightly tilted, anchored to the right edge
        HeroArt.Children.Clear();
        var best = Cat.Data.Species.Where(s => s.Season == Cat.Data.Current)
            .OrderBy(s => Array.IndexOf(RarityRank, s.Rarity)).ThenByDescending(s => s.Dex).Take(3).ToList();
        (double right, double top, double size, double angle)[] spots = [(10, 12, 146, 6), (120, 44, 112, -8), (204, 70, 88, 4)];
        for (int i = best.Count - 1; i >= 0; i--)
        {
            var (right, top, size, angle) = spots[i];
            var img = new Image
            {
                Source = SpriteArt.Get(best[i].Id), Width = size, Height = size, Tag = right + size,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(angle),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45 },
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            Canvas.SetRight(img, right);
            Canvas.SetTop(img, top);
            HeroArt.Children.Add(img);
        }
        FitHeroArt();
    }

    /// <summary>The art gets the room right of the stats; Sprites that don't fit are left out (small windows).</summary>
    void FitHeroArt()
    {
        if (HeroArt.Parent is not FrameworkElement hero || hero.ActualWidth <= 0) return;
        double room = Math.Max(0, hero.ActualWidth - 536);
        HeroArt.Width = room;
        foreach (UIElement img in HeroArt.Children)
            img.Visibility = img is Image { Tag: double reach } && reach <= room + 24 ? Visibility.Visible : Visibility.Collapsed;
    }

    void UpdateCounts()
    {
        // The counters match the page: the Sprites in the game now
        var now = DateTimeOffset.UtcNow;
        var inGame = Cat.InGameAt(now);
        var (have, mastered) = Svc.Count(inGame);
        int total = inGame.Count;
        HaveNum.Text = have.ToString(En);
        HaveOf.Text = $"  / {total}";
        HaveBar.Value = total == 0 ? 0 : (double)have / total;
        MasterNum.Text = mastered.ToString(En);
        MasterOf.Text = $"  / {total}";
        MasterBar.Value = total == 0 ? 0 : (double)mastered / total;

        // The reward track counts everything mastered this season (also Sprites that already left)
        int next = Svc.Count(Cat.SeasonRosterAt(now)).mastered + 1;
        int rewards = Cat.Data.Mastery?.Total ?? 0;
        if (rewards > 0 && next > rewards)
        {
            RewardText.Text = "Track complete!";
            RewardSub.Text = $"All {rewards} rewards earned";
        }
        else
        {
            RewardText.Text = Cat.MasteryReward(next) is { } r ? $"#{next}  ·  {r}" : $"#{next}  ·  not revealed yet";
            RewardSub.Text = rewards > 0 ? $"One per mastered Sprite · {rewards} in total" : "One per mastered Sprite";
        }

        if (_all.Count > 0) UpdateFilterLabels();
    }

    void BuildDrop(DateTimeOffset now)
    {
        var drop = Cat.NextDrop(now);
        if (drop is null)
        {
            DropDate.Text = "NOTHING ANNOUNCED";
            DropBadgeBox.Visibility = Visibility.Collapsed;
            DropFaces.ItemsSource = null;
            DropText.Text = "New Sprites show up here as soon as Epic schedules them.";
            return;
        }
        var local = drop.Date.ToLocalTime();
        DropDate.Text = local.ToString("ddd, MMM d  ·  HH:mm", En).ToUpperInvariant();
        DropBadgeBox.Visibility = Visibility.Visible;
        DropBadge.Text = Countdown(drop.Date, now);
        var faces = new List<FaceVm>();
        foreach (var part in drop.Parts.Where(p => !p.Leave))
        {
            faces.AddRange(part.Species.Select(Face));
            for (int i = 0; i < part.Mystery; i++) faces.Add(MysteryFace());
        }
        DropFaces.ItemsSource = faces.Take(6).ToList();
        DropText.Text = string.Join("  +  ", drop.Parts.Where(p => !p.Leave).Select(p => p.Text));
        DropText.ToolTip = DropText.Text;
    }

    void BuildView(DateTimeOffset now)
    {
        bool calendar = _view == "calendar";
        CalendarView.Visibility = calendar ? Visibility.Visible : Visibility.Collapsed;
        CardsView.Visibility = calendar ? Visibility.Collapsed : Visibility.Visible;
        FilterBar.Visibility = calendar ? Visibility.Hidden : Visibility.Visible;
        if (calendar) { BuildCalendar(now); return; }
        BuildNow(now);
        UpdateFilterLabels();
        Relayout(force: true);
    }

    /// <summary>
    /// Every Sprite (and variant) that is in Fortnite right now, all together. No groups: new or returned
    /// doesn't matter. The only note is when one is about to leave.
    /// </summary>
    void BuildNow(DateTimeOffset now)
    {
        var leaving = Cat.Leaving(now);
        var variantOrder = Cat.Data.Variants.Select(v => v.Id).ToList();
        _all = Cat.InGameAt(now).Select(id => Cat.SpriteById[id])
            .OrderBy(s => Cat.SpeciesOf(s)?.Dex ?? 999).ThenBy(s => s.Species)
            .ThenBy(s => variantOrder.IndexOf(s.Variant) is var i && i < 0 ? 99 : i)
            .Select(s => leaving.TryGetValue(s.Species, out var l) ? Vm(s, $"Leaves {Short(l)}", NoteKind.Leaving) : Vm(s, "", NoteKind.None))
            .ToList();
        _species = _all.GroupBy(v => v.Info.Species)
            .Select(g => new SpeciesRowVm(g.FirstOrDefault(v => !v.IsVariant) ?? g.First(), g.ToList()))
            .ToList();
    }

    SpriteVm Vm(SpriteInfo s, string note, NoteKind kind) => new(s, Cat, Svc.Get(s.Id), note, kind);

    // ================= filtering + virtualized rows =================

    bool Matches(SpriteVm vm)
    {
        bool stateOk = _filter switch
        {
            "missing" => vm.IsMissing,
            "have" => !vm.IsMissing,
            "mastered" => vm.IsMastered,
            _ => true,
        };
        if (!stateOk) return false;
        if (_search.Length == 0) return true;
        return vm.Name.Contains(_search, StringComparison.OrdinalIgnoreCase)
            || vm.Perk.Contains(_search, StringComparison.OrdinalIgnoreCase)
            || (vm.Species?.Name.Contains(_search, StringComparison.OrdinalIgnoreCase) ?? false)
            || vm.VariantTag.Contains(_search, StringComparison.OrdinalIgnoreCase);
    }

    void Relayout(bool force = false)
    {
        if (!_ready || _view == "calendar") return;
        var rows = new List<object>();
        int shown;
        if (_layout == "list")
        {
            if (!force) return; // rows wrap by themselves
            // A Sprite shows if any of its variants passes the filter; the row always has all its variants
            rows.AddRange(_species.Where(r => r.Variants.Any(Matches)));
            shown = rows.Count;
            _columns = 0;
        }
        else
        {
            double width = Rows.ActualWidth - 6 - 12; // scrollbar gutter
            if (width <= 0) return;
            int cols = Math.Max(2, (int)((width + 12) / (150 + 12)));
            if (!force && cols == _columns) return;
            _columns = cols;
            var visible = _all.Where(Matches).ToList();
            shown = visible.Count;
            for (int i = 0; i < visible.Count; i += cols)
                rows.Add(new CardRow(visible.Skip(i).Take(cols).ToList(), cols));
        }
        Rows.ItemsSource = rows;

        EmptyBox.Visibility = shown == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (shown == 0)
        {
            EmptyTitle.Text = _filter switch { "mastered" => "NOTHING MASTERED YET", "have" => "NOTHING MARKED YET", "missing" => "YOU HAVE THEM ALL!", _ => "NO MATCH" };
            EmptyText.Text = _search.Length > 0 ? $"No Sprite matches \"{_search}\"." : _filter == "missing" ? "Every Sprite here is in your collection." : "Click a Sprite to mark it.";
        }
    }

    void UpdateFilterLabels()
    {
        int have = _all.Count(v => !v.IsMissing), mastered = _all.Count(v => v.IsMastered);
        FilterAll.Content = $"All  {_all.Count}";
        FilterMissing.Content = $"Missing  {_all.Count - have}";
        FilterHave.Content = $"Have  {have}";
        FilterMastered.Content = $"Mastered  {mastered}";
    }

    // ================= calendar =================

    void BuildCalendar(DateTimeOffset now)
    {
        var stops = new List<CalendarStopVm>();
        var inGame = Cat.InGameAt(now);
        var species = inGame.Select(id => Cat.SpriteById[id].Species).Distinct()
            .OrderBy(sp => Cat.SpeciesById.TryGetValue(sp, out var s) && s.Season == Cat.Data.Current ? 0 : 1)
            .ThenBy(sp => Cat.SpeciesById.TryGetValue(sp, out var s) ? s.Dex : 999).ToList();
        var today = DateTime.Now;
        stops.Add(new CalendarStopVm
        {
            Month = "IN GAME", Day = "NOW", When = today.ToString("MMM d", En), IsNow = true,
            Badge = "LIVE", BadgeBrush = SpritePalette.Solid("#3DDC84"),
            Parts = [new CalendarPartVm { Text = $"{species.Count} Sprites in the game ({inGame.Count} with variants)", Faces = species.Select(Face).ToList() }],
        });

        foreach (var stop in Cat.Data.Calendar.OrderBy(c => c.Date))
        {
            bool past = stop.Date <= now;
            var local = stop.Date.ToLocalTime();
            stops.Add(new CalendarStopVm
            {
                Month = local.ToString("MMM", En).ToUpperInvariant(),
                Day = local.Day.ToString(En),
                When = local.ToString("ddd HH:mm", En),
                Past = past,
                Badge = past ? "OUT NOW" : Countdown(stop.Date, now),
                BadgeBrush = past ? SpritePalette.Solid("#3DDC84") : SpritePalette.Solid("#2CE6FF"),
                Parts = stop.Parts.Select(p => new CalendarPartVm
                {
                    Text = Pretty(p.Text),
                    Leave = p.Leave,
                    Faces = p.Species.Select(sp => Face(sp) with { Faded = p.Leave })
                        .Concat(Enumerable.Range(0, p.Mystery).Select(_ => MysteryFace())).ToList(),
                }).ToList(),
            });
        }

        if (Cat.Data.Mastery?.Ends is { } ends && DateTime.TryParse(ends, En, DateTimeStyles.AssumeLocal, out var endDate))
        {
            stops.Add(new CalendarStopVm
            {
                Month = endDate.ToString("MMM", En).ToUpperInvariant(), Day = endDate.Day.ToString(En), When = endDate.ToString("ddd", En),
                IsEnd = true, Badge = "SEASON END", BadgeBrush = SpritePalette.Solid("#FFD23F"),
                Parts = [new CalendarPartVm { Text = $"Mastery track ends · {Cat.Data.Mastery!.Total} rewards for mastering Sprites" }],
            });
        }
        Stops.ItemsSource = stops;
        CalendarNote.Text = $"Times are in your time zone. Release calendar from the in-game Sprite calendar (via spritetrading.com), updated {UpdatedText()}. Unannounced Sprites show as \"?\" until their day.";
    }

    string UpdatedText() => DateTimeOffset.TryParse(Cat.Data.Updated, out var u) ? u.ToLocalTime().ToString("MMM d", En) : "recently";

    static string Pretty(string text) => text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;

    FaceVm Face(string species)
    {
        var sp = Cat.SpeciesById.GetValueOrDefault(species);
        var info = Cat.VariantsOf(species).FirstOrDefault(v => v.IsBase) ?? Cat.VariantsOf(species).FirstOrDefault();
        var state = info is null ? SpriteState.Missing : Svc.Get(info.Id);
        return new FaceVm
        {
            Name = sp?.Name ?? species,
            Tip = sp is null ? species : $"{sp.Name} · {char.ToUpperInvariant(sp.Rarity[0]) + sp.Rarity[1..]}\n{sp.Perk}: {sp.Ability}"
                + (state == SpriteState.Mastered ? "\n★ You mastered it" : state == SpriteState.Have ? "\n✓ You have it" : ""),
            Art = info is null ? null : SpriteArt.Get(info.Id),
            Background = SpritePalette.Face(info?.Bg ?? "#104172"),
        };
    }

    static FaceVm MysteryFace() => new()
    {
        Name = "New",
        Tip = "Not revealed yet. It shows up here on its release day.",
        Mystery = true,
        Background = SpritePalette.Face("#2A2F6E"),
    };

    static string Short(DateTimeOffset d) => d.ToLocalTime().ToString("MMM d", En);

    static string Countdown(DateTimeOffset when, DateTimeOffset now)
    {
        var left = when - now;
        if (left <= TimeSpan.Zero) return "OUT NOW";
        if (left < TimeSpan.FromHours(1)) return $"IN {Math.Max(1, (int)left.TotalMinutes)} MIN";
        if (left < TimeSpan.FromHours(20)) return $"IN {(int)Math.Ceiling(left.TotalHours)} H";
        int days = (when.ToLocalTime().Date - now.ToLocalTime().Date).Days;
        return days <= 1 ? "TOMORROW" : $"IN {days} DAYS";
    }

    // ================= clicks =================

    void Card_Click(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SpriteVm vm) return;
        Apply(vm, Svc.Cycle(vm.Id));
        e.Handled = true;
    }

    void Apply(SpriteVm vm, SpriteState state)
    {
        vm.State = state;
        vm.Refresh();
        vm.Pop = false;
        vm.Pop = true;
        if (state == SpriteState.Mastered && Cat.SeasonRosterAt(DateTimeOffset.UtcNow).Contains(vm.Id))
        {
            var (_, mastered) = Svc.Count(Cat.SeasonRosterAt(DateTimeOffset.UtcNow));
            AppServices.ShowToast(Cat.MasteryReward(mastered) is { } r ? $"{vm.Name} mastered!  Reward #{mastered}: {r}" : $"{vm.Name} mastered!");
        }
    }

    void Card_RightClick(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SpriteVm vm) return;
        e.Handled = true;
        var sp = vm.Species?.Name ?? vm.Name;
        var variants = Cat.VariantsOf(vm.Info.Species).Select(v => v.Id).ToList();
        var menu = new QuickMenu();
        menu.Add("I have it", "IconCheck", "#3DDC84", () => Apply(vm, Set(vm, SpriteState.Have)));
        menu.Add("Mastered", "IconCrown", "#FFD23F", () => Apply(vm, Set(vm, SpriteState.Mastered)));
        menu.Add("Missing", "IconClose", "#FF8FA3", () => Apply(vm, Set(vm, SpriteState.Missing)));
        if (variants.Count > 1)
        {
            menu.Separator($"ALL {variants.Count} {sp.ToUpperInvariant()} VARIANTS");
            menu.Add("I have them all", "IconCheck", "#3DDC84", () => SetSpecies(variants, SpriteState.Have));
            menu.Add("All mastered", "IconCrown", "#FFD23F", () => SetSpecies(variants, SpriteState.Mastered));
            menu.Add("All missing", "IconClose", "#FF8FA3", () => SetSpecies(variants, SpriteState.Missing));
        }
        menu.Show((UIElement)sender);
    }

    SpriteState Set(SpriteVm vm, SpriteState s)
    {
        Svc.Set(vm.Id, s);
        return s;
    }

    void SetSpecies(List<string> ids, SpriteState state)
    {
        Svc.SetMany(ids, state);
        foreach (var vm in _all.Where(v => ids.Contains(v.Id))) { vm.State = state; vm.Refresh(); vm.Pop = false; vm.Pop = true; }
    }

    void OnCollectionChanged() => UpdateCounts();

    void OnDataChanged() => Dispatcher.BeginInvoke(() => { SpriteArt.Clear(); if (_ready) BuildAll(); });

    /// <summary>Called every few minutes while the window is open so countdowns and "in the game" stay right.</summary>
    public void Tick()
    {
        if (!_ready) return;
        var now = DateTimeOffset.UtcNow;
        if (Cat.Data.Calendar.Any(c => c.Date > _builtAt && c.Date <= now)) { BuildAll(); return; } // Sprites came or went
        BuildDrop(now);
        if (_view == "calendar") BuildCalendar(now);
    }

    // ================= view / filter / search =================

    void View_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string view }) return;
        _view = view;
        Prefs.View = view;
        if (_ready) BuildView(DateTimeOffset.UtcNow);
    }

    void Layout_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string layout }) return;
        _layout = layout;
        Prefs.Layout = layout;
        HintLead.Text = layout == "list" ? "Click each variant:" : "Click a Sprite:";
        HintTail.Text = layout == "list" ? ". Right-click a Sprite to mark all its variants." : ". Right-click for more.";
        Relayout(force: true);
    }

    /// <summary>Right-click on a Sprite's name in the list: the menu for it and all its variants.</summary>
    void Row_RightClick(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SpeciesRowVm row) return;
        e.Handled = true;
        var ids = row.Variants.Select(v => v.Id).ToList();
        var menu = new QuickMenu();
        menu.Separator($"ALL {ids.Count} {row.Name.ToUpperInvariant()} VARIANTS");
        menu.Add("I have them all", "IconCheck", "#3DDC84", () => SetSpecies(ids, SpriteState.Have));
        menu.Add("All mastered", "IconCrown", "#FFD23F", () => SetSpecies(ids, SpriteState.Mastered));
        menu.Add("All missing", "IconClose", "#FF8FA3", () => SetSpecies(ids, SpriteState.Missing));
        menu.Show((UIElement)sender);
    }

    void Filter_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string f }) return;
        _filter = f;
        Relayout(force: true);
    }

    void Search_Changed(object sender, TextChangedEventArgs e)
    {
        _search = SearchBox.Text.Trim();
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _searchDelay.Stop();
        _searchDelay.Start();
    }

    /// <summary>Used by the screenshot tool.</summary>
    public void ShowView(string view)
    {
        (view == "calendar" ? ViewCalendar : ViewNow).IsChecked = true;
    }

    /// <summary>Used by the screenshot tool: "grid" or "list".</summary>
    public void ShowLayout(string layout)
    {
        (layout == "list" ? LayoutList : LayoutGrid).IsChecked = true;
    }

    public void Dispose()
    {
        Svc.CollectionChanged -= OnCollectionChanged;
        Svc.DataChanged -= OnDataChanged;
        _searchDelay.Stop();
    }
}

/// <summary>A small dark pop-up menu at the mouse (prettier than the stock context menu).</summary>
public sealed class QuickMenu
{
    readonly StackPanel _items = new();
    readonly Popup _popup;

    public QuickMenu()
    {
        _popup = new Popup
        {
            AllowsTransparency = true, StaysOpen = false, Placement = PlacementMode.MousePoint, PopupAnimation = PopupAnimation.Fade,
            Child = new Border
            {
                Margin = new Thickness(0, 0, 14, 14), Padding = new Thickness(6), CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x1F, 0x52)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.55 },
                Child = _items, MinWidth = 210,
            },
        };
    }

    public void Add(string text, string icon, string color, Action action)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new Icon { Data = (Geometry)Application.Current.FindResource(icon), Width = 15, Height = 15, Foreground = SpritePalette.Solid(color), StrokeThickness = 2.6 });
        row.Children.Add(new TextBlock { Text = text, Margin = new Thickness(10, 0, 0, 0), Foreground = Brushes.White, FontSize = 13 });
        var b = new Button { Content = row, Style = (Style)Application.Current.FindResource("GhostBtn"), HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 7, 14, 7) };
        b.Click += (_, _) => { _popup.IsOpen = false; action(); };
        _items.Children.Add(b);
    }

    public void Separator(string title)
    {
        _items.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(6, 6, 6, 4) });
        _items.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.FindResource("Caps"), Margin = new Thickness(10, 4, 10, 2), FontSize = 10.5 });
    }

    public void Show(UIElement target)
    {
        _popup.PlacementTarget = target;
        _popup.IsOpen = true;
    }
}
