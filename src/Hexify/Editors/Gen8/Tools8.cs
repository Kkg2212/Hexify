using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Editors.Gen8;

/// <summary>Max Raid dens in the Wild Area, the Isle of Armor and the Crown Tundra (Sword and Shield).</summary>
public sealed class Raids8 : SaveEditor<SAV8SWSH>
{
    private static int _origin, _den;

    public override Control Build()
    {
        var origins = new List<(string Name, Func<RaidSpawnList8> List)> { ("Wild Area", () => Data.RaidGalar) };
        if (Data.SaveRevision >= 1) origins.Add(("Isle of Armor", () => Data.RaidArmor));
        if (Data.SaveRevision >= 2) origins.Add(("Crown Tundra", () => Data.RaidCrown));
        _origin = Math.Clamp(_origin, 0, origins.Count - 1);
        var pages = origins.Select(o => Den(o.Name, o.List)).ToArray();
        if (pages.Length == 1)
            return pages[0];
        var tabs = new TabStrip { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        foreach (var o in origins) tabs.Items.Add(new TabStripItem { Content = o.Name, MinWidth = 120 });
        var host = new Panel();
        foreach (var p in pages) host.Children.Add(p);
        void Show() { _origin = Math.Max(0, tabs.SelectedIndex); for (int i = 0; i < pages.Length; i++) pages[i].IsVisible = i == _origin; }
        tabs.SelectedIndex = _origin;
        tabs.SelectionChanged += (_, _) => Show();
        Show();
        return Ui.G("*", "Auto,*", tabs.Pad(20, 4, 20, 6).At(0), host.At(1));
    }

    private Control Den(string name, Func<RaidSpawnList8> list)
    {
        var dens = Enumerable.Range(0, list().CountUsed).ToList();
        void Tell(string text, Action a) { Do(a); Dialogs.Toast(text, "swords"); }
        var actions = Ui.Wrap(6,
            Ui.Btn("Light up every den", () => Tell("Every den has a raid", () => list().ActivateAllRaids(false, false)), "sparkles", "small").Id($"raids-on-{name}"),
            Ui.Btn("With rare beams", () => Tell("Every den has a rare raid", () => list().ActivateAllRaids(true, false)), null, "small"),
            Ui.Btn("With event raids", () => Tell("Every den has an event raid", () => list().ActivateAllRaids(false, true)), null, "small"),
            Ui.Btn("Clear every den", () => Tell("Cleared every den", () => list().DectivateAllRaids()), "x", "small"));
        string Label(int i) { var r = list().GetRaid(i); return r.IsActive ? $"{r.Stars + 1}★ {Loc.Words(r.DenType.ToString())}" : "Empty"; }
        return SaveEditor.Page(Ui.Section($"{name} dens", Ui.Txt("A den's raid comes from its seed. Change the seed to change the Pokémon.", "muted wrap"), actions,
            Lists.MasterDetail(F, () => dens, (f, i) => Ui.V(0, Ui.Txt($"Den {i + 1}"), f.Label(() => Label(i), "faint caption")),
                (f, i) => PropertyPanel.Build(f, () => list().GetRaid(i), null, 0, "", 150), 220, 560, null, _den, i => _den = i)));
    }
}

/// <summary>Story flags, system flags and values (Brilliant Diamond and Shining Pearl).</summary>
public sealed class Events8b : SaveEditor<SAV8BS>
{
    private sealed record Value(int Index, string Name, IReadOnlyList<ComboItem> Options);
    private static int _tab;

    public override Control Build()
    {
        var w = Data.FlagWork;
        var labels = new EventLabelCollectionSystem("bdsp", w.CountFlag - 1, w.CountSystem - 1, w.CountWork - 1);
        Control FlagList(IReadOnlyList<NamedEventValue> named, int count, Func<int, bool> get, Action<int, bool> set)
        {
            var items = named.Select(n => new FlagItem(n.Index, n.Name, null, Mark.None, n.Index.ToString())).ToList();
            var names = items.ToDictionary(i => i.Index);
            var all = Enumerable.Range(0, count).Select(i => names.TryGetValue(i, out var n) ? n : new FlagItem(i, $"Flag {i}", null, Mark.None, i.ToString())).ToList();
            bool everything = items.Count == 0;
            var more = new Switch { Content = "Include unnamed", IsChecked = everything };
            more.IsCheckedChanged += (_, _) => { everything = more.IsChecked == true; F.Refresh(); };
            return Lists.Flags(F, () => everything ? all : items, get, set, double.NaN, more);
        }
        var values = labels.Work.Select(v => new Value(v.Index, v.Name, [.. v.PredefinedValues.Where(o => !o.IsCustom).Select(o => new ComboItem(o.Name, o.Value))])).ToList();
        var known = values.Select(v => v.Index).ToHashSet();
        var allValues = values.Concat(Enumerable.Range(0, w.CountWork).Where(i => !known.Contains(i)).Select(i => new Value(i, $"Value {i}", []))).ToList();
        bool unnamed = false;
        var search = new TextBox { PlaceholderText = "Filter values" };
        IReadOnlyList<Value> shown = values;
        void Filter() { var q = Picker.Fold(search.Text ?? ""); shown = [.. (unnamed ? allValues : values).Where(v => q.Length == 0 || Picker.Fold(v.Name).Contains(q) || v.Index.ToString() == q)]; F.Refresh(); }
        search.TextChanged += (_, _) => Filter();
        var more = new Switch { Content = "Include unnamed" };
        more.IsCheckedChanged += (_, _) => { unnamed = more.IsChecked == true; Filter(); };
        var table = Lists.Table<Value>(F, () => shown, double.NaN,
            new("No.", "60", (_, v) => Ui.Txt(v.Index.ToString(), "faint num")),
            new("Name", "*", (_, v) => Ui.Txt(v.Name).Also(t => t.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis)),
            new("Meaning", "240", (rf, v) => v.Options.Count == 0 ? Ui.Txt("", "faint") : rf.Pick(v.Options, () => v.Options.Any(o => o.Value == Data.FlagWork.GetWork(v.Index)) ? Data.FlagWork.GetWork(v.Index) : int.MinValue, n => { if (n != int.MinValue) Data.FlagWork.SetWork(v.Index, n); })),
            new("Value", "110", (rf, v) => rf.Num(() => Data.FlagWork.GetWork(v.Index), n => Data.FlagWork.SetWork(v.Index, n), int.MinValue, int.MaxValue).Cls("compact").Named(v.Name)));
        var pages = new Control[]
        {
            FlagList(labels.Flag, w.CountFlag, i => Data.FlagWork.GetFlag(i), (i, v) => Data.FlagWork.SetFlag(i, v)),
            FlagList(labels.System, w.CountSystem, i => Data.FlagWork.GetSystemFlag(i), (i, v) => Data.FlagWork.SetSystemFlag(i, v)),
            Ui.G("*", "Auto,*", Ui.Row("*,Auto", 8, search, more).Pad(0, 0, 0, 10).At(0), table.At(1)),
        };
        var tabs = new TabStrip { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        foreach (var t in new[] { "Flags", "System flags", "Values" }) tabs.Items.Add(new TabStripItem { Content = t, MinWidth = 110 });
        var host = new Panel();
        foreach (var p in pages) host.Children.Add(p);
        void Show() { _tab = Math.Max(0, tabs.SelectedIndex); for (int i = 0; i < pages.Length; i++) pages[i].IsVisible = i == _tab; }
        tabs.SelectedIndex = Math.Clamp(_tab, 0, pages.Length - 1);
        tabs.SelectionChanged += (_, _) => Show();
        Show();
        return Ui.G("*", "Auto,*", tabs.Pad(20, 4, 20, 14).At(0), host.Pad(20, 0, 20, 20).At(1));
    }
}

/// <summary>Legendary encounters, roamers, trainers to rebattle and other unlocks (Brilliant Diamond and Shining Pearl).</summary>
public sealed class Unlocks8b : SaveEditor<SAV8BS>
{
    public override Control Build()
    {
        EventUnlocker8b U() => new(Data);
        Control Row(string title, string about, Func<bool> ready, Action run) => Ui.Row("*,Auto", 12, Ui.V(2, Ui.Txt(title, "strong"), Ui.Txt(about, "muted small wrap")),
            F.EnabledWhen(Ui.Btn("Unlock", () => { Do(run); Dialogs.Toast($"{title}: done", "check"); }, "lock-open", "small").Named(title), ready));
        return Page(Parts.TrainerCards(
            [Ui.Section("Legendary Pokémon",
                Row("Dialga or Palkia", "Lets you battle Spear Pillar's legendary again", () => U().UnlockReadyBoxLegend, () => U().UnlockBoxLegend()),
                Row("Darkrai", "Newmoon Island, without the Member Card event", () => U().UnlockReadyDarkrai, () => U().UnlockDarkrai()),
                Row("Shaymin", "Flower Paradise, without the Oak's Letter event", () => U().UnlockReadyShaymin, () => U().UnlockShaymin()),
                Row("Arceus", "Hall of Origin, without the Azure Flute event", () => U().UnlockReadyArceus, () => U().UnlockArceus()),
                Row("Spiritomb", "Talk to enough people in the Underground", () => U().UnlockReadySpiritomb, () => U().UnlockSpiritomb()),
                Row("Mesprit and Cresselia", "Make the roaming Pokémon roam again", () => U().ResetReadyRoamerMesprit || U().ResetReadyRoamerCresselia, () => U().RespawnRoamer()))],
            [Ui.Section("Other",
                Row("Every area", "Open every town and route", () => true, () => U().UnlockZones()),
                Row("Every outfit", "Own every outfit in the Pokémon Center", () => true, () => U().UnlockFashion()),
                Row("Rebattle trainers", "Trainers you beat with the Vs. Seeker can be fought again", () => Data.BattleTrainer.AnyDefeated, Data.BattleTrainer.RebattleAll),
                Row("Beat every trainer", "Mark every trainer as defeated", () => Data.BattleTrainer.AnyUndefeated, Data.BattleTrainer.DefeatAll))]));
    }
}

/// <summary>Goods, statues, spheres and treasures from the Grand Underground (Brilliant Diamond and Shining Pearl).</summary>
public sealed class Underground8b : SaveEditor<SAV8BS>
{
    private IReadOnlyList<UndergroundItem8b>? _items;

    // The list is read whole and written whole.
    private IReadOnlyList<UndergroundItem8b> Items => _items ??= Data.Underground.ReadItems();
    private void Change(Action<IReadOnlyList<UndergroundItem8b>> change) { var all = Data.Underground.ReadItems(); change(all); Data.Underground.WriteItems(all); _items = null; }

    public override Control Build()
    {
        F.OnRefresh(() => _items = null);
        var names = Util.GetStringList("ug_item", GameInfo.CurrentLanguage);
        var rows = Items.Where(i => i.Type != UgItemType.None && i.Index < names.Length).Select(i => i.Index).ToList();
        var search = new TextBox { PlaceholderText = "Filter items" };
        IReadOnlyList<int> shown = rows;
        search.TextChanged += (_, _) => { var q = Picker.Fold(search.Text ?? ""); shown = q.Length == 0 ? rows : [.. rows.Where(i => Picker.Fold(names[i]).Contains(q))]; F.Refresh(); };
        return Page(Ui.SectionWith("Underground items", Ui.Hz(6,
                Ui.Btn("Fill every item", () => Do(() => Change(all => { foreach (var i in rows) all[i].Count = all[i].MaxValue; })), "sparkles", "small").Id("ug8b-all"),
                Ui.Btn("None", () => Do(() => Change(all => { foreach (var i in rows) { all[i].Count = 0; all[i].HideNewFlag = true; all[i].IsFavoriteFlag = false; } })), "x", "small")),
            search,
            Lists.Table<int>(F, () => shown, 560,
                new("Item", "*", (_, i) => Ui.V(0, Ui.Txt(names[i]), Ui.Txt(Loc.Words(Items[i].Type.ToString()), "faint caption"))),
                new("Count", "110", (rf, i) => rf.Num(() => Items[i].Count, v => Change(all => all[i].Count = v), 0, Items[i].MaxValue).Cls("compact").Named(names[i])),
                new("New", "60", (rf, i) => rf.Check(null, () => !Items[i].HideNewFlag, v => Change(all => all[i].HideNewFlag = !v)).Center()),
                new("Favourite", "80", (rf, i) => rf.Check(null, () => Items[i].IsFavoriteFlag, v => Change(all => all[i].IsFavoriteFlag = v)).Center()))));
    }
}

/// <summary>Ball Capsule stickers (Brilliant Diamond and Shining Pearl).</summary>
public sealed class Stickers8b : SaveEditor<SAV8BS>
{
    private IReadOnlyList<SealSticker8b>? _items;
    private IReadOnlyList<SealSticker8b> Items => _items ??= Data.SealList.ReadItems();
    private void Change(Action<IReadOnlyList<SealSticker8b>> change) { var all = Data.SealList.ReadItems(); change(all); Data.SealList.WriteItems(all); _items = null; }

    public override Control Build()
    {
        F.OnRefresh(() => _items = null);
        var names = Util.GetStringList("stickers", GameInfo.CurrentLanguage);
        var rows = Items.Where(i => i.Index < names.Length && names[i.Index].Length != 0).Select(i => i.Index).ToList();
        void All() => Change(all =>
        {
            foreach (var i in rows)
            {
                var s = all[i];
                s.Count += SealSticker8b.MaxValue - s.TotalCount;
                s.TotalCount = SealSticker8b.MaxValue;
                s.IsGet = true;
            }
        });
        return Page(Ui.SectionWith("Stickers", Ui.Hz(6, Ui.Btn("Fill every sticker", () => Do(All), "sticker", "small").Id("stickers-all"),
                Ui.Btn("None", () => Do(() => Change(all => { foreach (var i in rows) { all[i].Count = 0; all[i].TotalCount = 0; all[i].IsGet = false; } })), "x", "small")),
            Lists.Table<int>(F, () => rows, 600,
                new("Sticker", "*", (_, i) => Ui.Txt(names[i])),
                new("Have", "100", (rf, i) => rf.Num(() => Items[i].Count, v => Change(all => all[i].Count = v), 0, SealSticker8b.MaxValue).Cls("compact").Named($"{names[i]} count")),
                new("Ever had", "100", (rf, i) => rf.Num(() => Items[i].TotalCount, v => Change(all => all[i].TotalCount = v), 0, SealSticker8b.MaxValue).Cls("compact").Named($"{names[i]} total")),
                new("Got", "60", (rf, i) => rf.Check(null, () => Items[i].IsGet, v => Change(all => all[i].IsGet = v)).Center()))));
    }
}

/// <summary>Poffins in the Poffin Case (Brilliant Diamond and Shining Pearl).</summary>
public sealed class Poffins8b : SaveEditor<SAV8BS>
{
    private static int _open;

    public override Control Build()
    {
        var p = Data.Poffins;
        var names = Util.GetStringList("poffin8b", GameInfo.CurrentLanguage);
        var kinds = names.Select((n, i) => new ComboItem(n.Length == 0 ? $"Poffin {i}" : n, i)).Prepend(new ComboItem("Empty", 0xFF)).ToList();
        string Name(byte id) => id == 0xFF ? "Empty" : id < names.Length ? names[id] : $"Poffin {id}";
        void Change(int i, Action<Poffin8b> change) { var x = Data.Poffins.GetPoffin(i); change(x); Data.Poffins.SetPoffin(i, x); }
        var slots = Enumerable.Range(0, PoffinSaveData8b.COUNT_POFFIN).ToList();
        Control Detail(Form f, int i)
        {
            Poffin8b P() => Data.Poffins.GetPoffin(i);
            Control Flavor(string label, Func<Poffin8b, byte> get, Action<Poffin8b, byte> set) => f.Row(label, f.Num(() => get(P()), v => Change(i, x => set(x, (byte)v)), 0, 255, 90));
            return Ui.Section($"Poffin {i + 1}",
                f.Row("Kind", f.Pick(kinds, () => P().MstID, v => Change(i, x => x.MstID = (byte)v), width: 240)),
                f.EnabledWhen(Ui.V(10,
                    f.Row("Level", f.Num(() => P().Level, v => Change(i, x => x.Level = (byte)v), 0, 255, 90)),
                    f.Row("Smoothness", f.Num(() => P().Taste, v => Change(i, x => x.Taste = (byte)v), 0, 255, 90)),
                    Flavor("Spicy", x => x.FlavorSpicy, (x, v) => x.FlavorSpicy = v), Flavor("Dry", x => x.FlavorDry, (x, v) => x.FlavorDry = v), Flavor("Sweet", x => x.FlavorSweet, (x, v) => x.FlavorSweet = v),
                    Flavor("Bitter", x => x.FlavorBitter, (x, v) => x.FlavorBitter = v), Flavor("Sour", x => x.FlavorSour, (x, v) => x.FlavorSour = v),
                    f.Row("New", f.Toggle(null, () => P().IsNew, v => Change(i, x => x.IsNew = v)))), () => !P().IsNull),
                Ui.Btn("Remove", () => f.Set(() => Change(i, x => { x.Clear(); x.ToNull(); })), "trash-2", "small").Left());
        }
        return Page(Parts.TrainerCards([Ui.Section("Poffin Case", F.Row("Poffins cooked", F.Num(() => Data.Poffins.CookingCount, v => Data.Poffins.CookingCount = v, 0, int.MaxValue, 120)),
                F.Label(() => $"{Data.Poffins.GetPoffins().Count(x => !x.IsNull)} of {PoffinSaveData8b.COUNT_POFFIN} slots used", "muted small"))], []),
            Ui.Section("Poffins", Lists.MasterDetail(F, () => slots, (f, i) => Ui.Hz(8, Ui.Txt($"{i + 1:000}", "faint num"), f.Label(() => Name(Data.Poffins.GetPoffin(i).MstID))), Detail, 240, 560, null, _open, i => _open = i)));
    }
}
