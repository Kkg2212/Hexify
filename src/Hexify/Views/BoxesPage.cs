using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Theme;
using PKHeX.Core;

namespace Hexify.Views;

/// <summary>Boxes, party and every other place the save keeps Pokémon, all on one screen.</summary>
public sealed class BoxesPage : AppPage
{
    private static Session S => Session.Current;
    public override string Title => S.Sav.HasBox ? Loc.T("Main.Tab_Box", "Boxes") : Loc.T("Main.Tab_PartyBattle", "Party");

    private readonly BoxView _box = new();
    private readonly BoxView _party = new();
    private readonly Picker _names = new() { MinWidth = 86, DropWidth = 230 };
    private readonly TextBox _search = new() { PlaceholderText = "Search Pokémon", MinWidth = 100, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _matches = Ui.Txt("", "muted small num");
    private readonly Button _next, _previous;
    private readonly ContentControl _center = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly List<BoxView> _all = [];
    private readonly List<BoxView> _others = [];
    private readonly StackPanel _extra = Ui.V(10);
    private readonly DispatcherTimer _searchTimer;
    private bool _showAll;
    private List<(int Box, int Slot)> _hits = [];

    public int CurrentBox { get; private set; }
    private int _saved; // the box the save had open when this page last looked

    public BoxesPage()
    {
        _searchTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(220), DispatcherPriority.Background, (_, _) => { _searchTimer!.Stop(); ApplySearch(); }) { IsEnabled = false };
        _search.TextChanged += (_, _) =>
        {
            _searchTimer.Stop();
            if (this.IsAttachedToVisualTree()) _searchTimer.Start();
        };
        _search.KeyDown += (_, e) => { if (e.Key == Key.Enter) { _searchTimer.Stop(); ApplySearch(); Seek(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1); e.Handled = true; } else if (e.Key == Key.Escape) { _search.Text = ""; e.Handled = true; } };
        _search.Id("box-search").Tip("Search by name, move, item, shiny or level, like lv50");
        _previous = Ui.IconBtn("chevron-up", "Previous match", () => Seek(-1), "ghost small");
        _next = Ui.IconBtn("chevron-down", "Next match", () => Seek(1), "ghost small");
        _names.Edited += ShowBox;
        _names.Id("box-name");
        FollowSave();

        Content = Build();
        Reload();
        AttachedToVisualTree += (_, _) => Subscribe(true);
        DetachedFromVisualTree += (_, _) => Subscribe(false);
        PointerWheelChanged += OnWheel;
    }

    private void Subscribe(bool on)
    {
        S.SlotsChanged -= OnSlots;
        S.Reloaded -= Reload;
        if (SlotActions.Editor is Entity.EntityEditor old)
            old.TargetChanged -= UpdateSelection;
        if (!on)
            return;
        S.SlotsChanged += OnSlots;
        S.Reloaded += Reload;
        if (SlotActions.Editor is Entity.EntityEditor ed)
            ed.TargetChanged += UpdateSelection;
    }

    private readonly TextBlock _space = Ui.Txt("", "muted small num");

    private Control Build()
    {
        var sav = S.Sav;
        Control? party = null;
        if (sav.HasParty)
        {
            party = new Border { Child = Ui.V(8, Ui.Row("*,Auto", 4, Ui.Txt(Loc.T("Main.Tab_PartyBattle", "Party"), "h3").Pad(4, 0, 0, 0), PartyMenu()), _party) }.Cls("panel");
            party.VerticalAlignment = VerticalAlignment.Top;
        }
        if (!sav.HasBox)
            return Ui.Scroll(Ui.V(16, party, _extra).Pad(24, 8, 24, 32));

        var left = Ui.IconBtn("chevron-left", "Previous box", () => Step(-1)).Id("box-prev");
        var right = Ui.IconBtn("chevron-right", "Next box", () => Step(1)).Id("box-next");
        var view = Ui.IconBtn("layout-grid", "Show all boxes", ToggleAll).Id("box-all");
        var tools = Ui.MenuBtn("Organize", "arrow-down-up", OrganizeMenu, "small").Id("box-organize");
        var data = Ui.MenuBtn(null, "ellipsis", DataMenu, "ghost", "Import and export");
        var bar = Ui.Row("Auto,Auto,*,Auto,Auto,Auto", 5, view, left, _names, right, tools, data);
        var main = Ui.G("*", "Auto,*", bar.Pad(0, 0, 0, 10).At(0), _center.At(1));
        var body = Ui.Row(party is null ? "*" : "Auto,*", 12, party is null ? [main] : [party, main]);
        var add = Ui.Btn("Add Pokémon", SelectEmpty, "plus", "primary").Id("box-add")
            .Tip("Select the first empty slot in this box");
        var search = Ui.Row("*,Auto,Auto,Auto", 8, _search, Ui.Hz(4, _matches, _previous, _next), _space, add);
        return Ui.Scroll(Ui.V(16, search, body, _extra).Pad(24, 8, 24, 32));
    }

    private void SelectEmpty()
    {
        var view = _showAll ? _all.First(b => b.Box == CurrentBox) : _box;
        var empty = view.Slots.FirstOrDefault(v => v.IsEmpty && !v.ReadOnly && v.Slot?.CanWriteTo(S.Sav) == true);
        if (empty is null)
        {
            Dialogs.Toast("This box is full. Choose another box", "info");
            return;
        }
        empty.Focus(NavigationMethod.Tab);
        empty.BringIntoView();
        SlotActions.View(empty.Slot!).Forget();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // Let the grid use the height that is left, so a whole box is visible without scrolling.
        if (double.IsFinite(availableSize.Height))
            _box.MaxGridHeight = availableSize.Height - 136;
        return base.MeasureOverride(availableSize);
    }

    // Loading
    /// <summary>
    /// The save remembers which box is open, and imports go there. Undoing a change can bring back another box,
    /// so the page has to show that one, not the one it was on.
    /// </summary>
    private void FollowSave()
    {
        if (!S.Sav.HasBox) return;
        _saved = S.Sav.CurrentBox;
        CurrentBox = Math.Clamp(_saved, 0, Math.Max(0, S.Sav.BoxCount - 1));
    }

    private void SetCurrentBox(int box)
    {
        CurrentBox = box;
        if (S.Sav.CurrentBox != box)
            S.Sav.CurrentBox = box; // the game opens the PC on this box
        _saved = S.Sav.CurrentBox;
    }

    private void Reload()
    {
        var sav = S.Sav;
        if (sav.HasBox)
        {
            if (sav.CurrentBox != _saved) FollowSave();
            UpdateNames();
            if (_showAll) ShowAll();
            else { _box.ShowBox(CurrentBox); _center.Content = _box; }
        }
        if (sav.HasParty)
            _party.ShowSlots([.. Enumerable.Range(0, 6).Select(i => ((ISlotInfo)new SlotInfoParty(i), (string?)null))], 1, 80);
        LoadExtra();
        CountMatches();
    }

    private void UpdateNames() // the count helps to find free space
    {
        var sav = S.Sav;
        var names = new List<ComboItem>(sav.BoxCount);
        for (int i = 0; i < sav.BoxCount; i++)
            names.Add(new ComboItem(S.BoxName(i), i));
        _names.Items = names;
        _names.Value = CurrentBox;
        _names.UpdateText();
    }

    private void LoadExtra()
    {
        _extra.Children.Clear();
        _others.Clear();
        var sav = S.Sav;
        var cards = Ui.Wrap(16);

        if (sav.State.Exportable)
        {
            if (sav is IDaycareMulti multi)
            {
                for (int i = 0; i < multi.DaycareCount; i++)
                    cards.Children.Add(DaycareCard(multi[i], multi.DaycareCount > 1 ? $"Daycare {i + 1}" : "Daycare"));
            }
            else if (sav is IDaycareStorage one)
            {
                cards.Children.Add(DaycareCard(one, Loc.T("Main.GB_Daycare", "Daycare")));
            }

            // Everything else the save stores outside the boxes, grouped by kind.
            foreach (var group in sav.GetExtraSlots(Session.HaX).GroupBy(s => Loc.Enum(SafeType(s.Type))))
            {
                var view = new BoxView();
                var slots = group.ToList();
                view.ShowSlots([.. slots.Select(s => ((ISlotInfo)s, (string?)null))], Math.Min(6, slots.Count), 84);
                _others.Add(view);
                cards.Children.Add(new Border { Child = Ui.V(8, Ui.Hz(8, Ui.Txt(group.Key, "h3"), slots.All(s => s.Mutable) || Session.HaX ? null : Lock()), view) }.Cls("panel"));
            }
        }
        if (cards.Children.Count != 0)
            _extra.Children.Add(cards);
    }

    private static StorageSlotType SafeType(StorageSlotType t) => t switch
    {
        StorageSlotType.FusedKyurem or StorageSlotType.FusedCalyrex or StorageSlotType.FusedNecrozmaS or StorageSlotType.FusedNecrozmaM => StorageSlotType.Fused,
        _ => t,
    };

    private static Icon Lock() => Ui.Ico("lock", 13).Res(Icon.ForegroundProperty, "Faint").Tip("Read-only: the game manages these");

    /// <summary>The daycare can be looked at but not changed: the game keeps its Pokémon, experience and egg in step with each other.</summary>
    private Control DaycareCard(IDaycareStorage d, string title)
    {
        var f = new Form { ReadOnly = () => true };
        Switch State(string text, Func<bool> get) => f.Toggle(text, get, _ => { }).Also(s => s.IsEnabled = false);
        var count = d.DaycareSlotCount;
        var view = new BoxView();
        view.ShowSlots([.. Enumerable.Range(0, count).Select(i => ((ISlotInfo)new SlotInfoMisc(d.GetDaycareSlot(i), i) { Type = StorageSlotType.Daycare }, (string?)null))], Math.Min(2, count), 84);
        _others.Add(view);
        var rows = Ui.V(6);
        for (int i = 0; i < count; i++)
        {
            var n = i;
            rows.Children.Add(Ui.Hz(8, State(count > 1 ? $"Occupied {i + 1}" : "Occupied", () => d.IsDaycareOccupied(n)),
                d is IDaycareExperience x ? f.Num(() => (decimal)x.GetDaycareEXP(n), _ => { }, 0, uint.MaxValue, 86).Cls("compact").Also(b => b.IsReadOnly = true).Tip("Experience gained").Named("Experience gained") : null));
        }
        if (d is IDaycareEggState egg)
            rows.Children.Add(State(Loc.T("Main.DayCare_HasEgg", "Egg waiting"), () => egg.IsEggAvailable));
        if (Seed(d, f) is { } seed)
            rows.Children.Add(f.Secret(Ui.Hz(8, Ui.Txt(Loc.T("Main.L_DaycareSeed", "Egg seed"), "muted small"), seed.Also(b => b.IsReadOnly = true))));
        return new Border { Child = Ui.V(8, Ui.Hz(8, Ui.Txt(title, "h3"), Lock()), Ui.Hz(12, view, rows)) }.Cls("panel readonly").Id("daycare");
    }

    private static TextBox? Seed(IDaycareStorage d, Form f) => d switch
    {
        IDaycareRandomState<ushort> s => f.Hex(() => s.Seed, _ => { }, 4, 64).Cls("compact"),
        IDaycareRandomState<uint> s => f.Hex(() => s.Seed, _ => { }, 8, 96).Cls("compact"),
        IDaycareRandomState<ulong> s => f.Hex(() => s.Seed, _ => { }, 16, 156).Cls("compact"),
        IDaycareRandomState<UInt128> s => f.Text(() => s.Seed.ToString("X32"), _ => { }, 32, 268).Cls("mono compact"),
        _ => null,
    };

    private void OnSlots(IReadOnlyList<ISlotInfo> slots, SlotTouchType type)
    {
        foreach (var v in Views())
            v.ReloadSlots(slots);
        CountMatches();
    }

    private IEnumerable<BoxView> Views() => [_party, .. _showAll ? _all : [_box], .. _others];
    private void UpdateSelection() { foreach (var v in Views()) v.UpdateSelection(); }

    // Moving between boxes
    public void ShowBox(int box)
    {
        var count = S.Sav.BoxCount;
        int before = CurrentBox;
        SetCurrentBox((box % count + count) % count);
        _names.Value = CurrentBox;
        UpdateSpace();
        if (_showAll) _all.FirstOrDefault(b => b.Box == CurrentBox)?.BringIntoView();
        else
        {
            // One box goes and the next comes from the side you are paging to, also when it wraps around. With the keyboard it is just there.
            if (box == before || Motion.Keyboard || !Motion.On(MotionPart.Slots)) { _box.ShowBox(CurrentBox); return; }
            int side = box > before ? 1 : -1;
            Motion.Swap(_box, MotionPart.Slots, () => _box.ShowBox(CurrentBox), -28 * side, 0, 150);
            Motion.Enter(_box, MotionPart.Slots, 28 * side, 0, 220);
        }
    }

    private void Step(int by) => ShowBox(CurrentBox + by);

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        double d = e.Delta.X;
        if (_showAll || !S.Sav.HasBox || !_box.IsPointerOver || Math.Abs(d) <= Math.Abs(e.Delta.Y))
            return;
        e.Handled = true;
        if (_swipe.Turns(d, Environment.TickCount64)) Step(d > 0 ? -1 : 1); // sideways swipe turns the page
    }

    private readonly Swipe _swipe = new();

    /// <summary>Tells one swipe from the next. A trackpad sends dozens of small steps for one, and goes on for a while after the fingers have left it.</summary>
    internal sealed class Swipe
    {
        private const double Far = 0.8;
        private const int Pause = 160;
        private double _sum, _high, _low;
        private int _turned;
        private long _last = long.MinValue / 2;

        /// <summary>Whether this step is the one that turns the page.</summary>
        public bool Turns(double delta, long now)
        {
            bool fresh = now - _last > Pause || _turned != 0 && (Math.Sign(delta) == -_turned
                || _low < 0.35 * _high && Math.Abs(delta) > 2 * _low + 0.5); // it was running out and speeds up again: a new push
            _last = now;
            if (fresh) (_sum, _turned) = (0, 0);
            if (_turned != 0)
            {
                var size = Math.Abs(delta);
                if (size > _high) _high = _low = size;
                _low = Math.Min(_low, size);
                return false;
            }
            _sum += delta;
            if (Math.Abs(_sum) < Far)
                return false;
            (_turned, _high, _low) = (Math.Sign(_sum), Math.Abs(delta), Math.Abs(delta));
            return true;
        }
    }

    private void ToggleAll()
    {
        _showAll = !_showAll;
        Reload();
        Motion.Enter((Control)_center.Content!, MotionPart.Slots, 0, 10, 200);
    }

    private void OpenBox(int box)
    {
        _showAll = false;
        SetCurrentBox(box);
        Reload();
        ShowBox(box);
        Motion.Enter(_box, MotionPart.Slots, 0, 10, 200);
    }

    private void ShowAll()
    {
        _all.Clear();
        var panel = Ui.Wrap(14);
        for (int i = 0; i < S.Sav.BoxCount; i++)
        {
            var box = i;
            var view = new BoxView(true) { Width = 296 };
            view.ShowBox(i);
            _all.Add(view);
            var name = Ui.Btn(S.BoxName(i), () => OpenBox(box), null, "link");
            panel.Children.Add(Ui.V(4, name.Left(), view));
        }
        _center.Content = panel;
    }

    // Search
    private void ApplySearch()
    {
        _hit = -1;
        S.SetFilter(PkmSearch.Parse(_search.Text)); // Reload counts the matches.
    }

    private void UpdateSpace()
    {
        if (!S.Sav.HasBox) return;
        var slots = S.Sav.GetBoxData(CurrentBox);
        _space.Text = $"{slots.Count(p => p.Species == 0)} free";
    }

    private void CountMatches()
    {
        UpdateSpace();
        _hits = [];
        if (S.Filter is { } filter && S.Sav.HasBox)
        {
            var all = S.Sav.BoxData;
            var per = S.Sav.BoxSlotCount;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Species != 0 && filter(all[i]))
                    _hits.Add((i / per, i % per));
            }
        }
        bool on = S.Filter is not null;
        _matches.Text = !on ? "" : _hits.Count == 1 ? "1 match" : $"{_hits.Count:N0} matches";
        _matches.IsVisible = _next.IsVisible = _previous.IsVisible = on;
        _next.IsEnabled = _previous.IsEnabled = _hits.Count != 0;
    }

    private int _hit = -1;

    private void Seek(int by)
    {
        if (_hits.Count == 0)
            return;
        _hit = _hit < 0 ? (by > 0 ? Math.Max(0, _hits.FindIndex(h => h.Box >= CurrentBox)) : _hits.Count - 1) : (_hit + by + _hits.Count) % _hits.Count;
        var (box, slot) = _hits[Math.Min(_hit, _hits.Count - 1)];
        if (box != CurrentBox || _showAll)
            ShowBox(box);
        var view = _showAll ? _all.First(b => b.Box == box) : _box;
        view.Slots[slot].Focus(NavigationMethod.Tab);
        view.Slots[slot].BringIntoView();
    }

    public override void Leaving()
    {
        _searchTimer.Stop();
        if (S.Filter is not null)
            S.SetFilter(null);
    }

    // Menus
    private static Control PartyMenu() => Ui.MenuBtn(null, "ellipsis", () =>
    [
        Ui.Item("Copy team as Showdown sets", () => Files.CopyShowdown([.. S.Sav.PartyData]).Forget(), "clipboard-copy"),
    ], "ghost small", "Party options");

    private IEnumerable<Control> DataMenu() =>
    [
        Ui.Item("Copy box as Showdown sets", () => Files.CopyShowdown(S.Sav.GetBoxData(CurrentBox)).Forget(), "clipboard-copy"),
        Ui.Item("Copy every box as Showdown sets", () => Files.CopyShowdown([.. S.Sav.BoxData]).Forget(), "clipboard-copy"),
        Ui.Sep(),
        Ui.Item("Import a folder of Pokémon…", () => Files.LoadBoxes().Forget(), "folder-open"),
        Ui.Item("Export Pokémon as files…", () => BoxExportSheet.Show(CurrentBox).Forget(), "folder"),
        Ui.Sep(),
        Ui.Item("Save this box as data…", () => Files.SaveBoxData(false).Forget(), "file-down"),
        Ui.Item("Save every box as data…", () => Files.SaveBoxData(true).Forget(), "hard-drive-download"),
    ];

    private IEnumerable<Control> OrganizeMenu()
    {
        string[] icons = ["trash-2", "arrow-down-up", "arrow-up-narrow-wide", "pencil"];
        for (int i = 0; i < BoxManipUtil.ManipCategories.Length; i++)
        {
            var usable = BoxManipUtil.ManipCategories[i].Where(m => m.Usable(S.Sav)).ToList();
            if (usable.Count == 0)
                continue;
            var name = BoxManipUtil.ManipCategoryNames[i];
            yield return Ui.Sub(Loc.Raw($"Main.mnu_{name}") ?? Loc.Words(name), icons[Math.Min(i, 3)], usable.Select(m =>
            {
                var label = Loc.Raw($"Main.mnu_{m.Type}") ?? Loc.Words(m.Type.ToString());
                return (Control)Ui.Sub(label, null, Ui.Item("This box", () => Organize(m, label, false).Forget()), Ui.Item("Every box", () => Organize(m, label, true).Forget()));
            }));
        }
        if (S.Sav is IBoxDetailName)
        {
            yield return Ui.Sep();
            yield return Ui.Item("Names and wallpapers…", () => Files.GoTo("tool:box-layout"), "image");
        }
    }

    internal async Task Organize(IBoxManip manip, string label, bool all)
    {
        var sav = S.Sav;
        var (first, last) = all ? (0, sav.BoxCount - 1) : (CurrentBox, CurrentBox);
        var where = all ? "every box" : S.BoxName(CurrentBox);
        if (BoxTools.IsDelete(manip) && !await Dialogs.Confirm($"{label}: {where}?", manip.GetPrompt(all), "Delete", danger: true))
            return;
        if (sav.IsAnySlotLockedInBox(first, last))
        {
            await Dialogs.Alert("Some slots are locked", manip.GetFail(all));
            return;
        }
        int count = 0;
        var changed = S.Edit($"{label} ({where})", () => count = BoxTools.Run(manip, sav, first, last));
        Dialogs.Toast(changed ? $"{label}: {count:N0} Pokémon in {where}" : "Nothing needed to change.", changed ? "check" : "info", changed ? "Undo" : null, S.History.UndoCurrent());
    }
}
