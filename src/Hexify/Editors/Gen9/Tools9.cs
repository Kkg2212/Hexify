using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Hexify.Editors.Gen9;

/// <summary>Pages shown as tabs inside one tool.</summary>
internal static class Tabs
{
    public static Control Create(IReadOnlyList<(string Title, Control Page)> pages, Func<int> get, Action<int> set)
    {
        if (pages.Count == 1)
            return pages[0].Page;
        var tabs = new TabStrip { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        foreach (var p in pages) tabs.Items.Add(new TabStripItem { Content = p.Title, MinWidth = 100 });
        var host = new Panel();
        foreach (var p in pages) host.Children.Add(p.Page);
        void Show() { set(Math.Max(0, tabs.SelectedIndex)); for (int i = 0; i < pages.Count; i++) pages[i].Page.IsVisible = i == get(); }
        tabs.SelectedIndex = Math.Clamp(get(), 0, pages.Count - 1);
        tabs.SelectionChanged += (_, _) => Show();
        Show();
        return Ui.G("*", "Auto,*", tabs.Pad(20, 4, 20, 6).At(0), host.At(1));
    }
}

/// <summary>Tera Raid dens in Paldea, Kitakami and Blueberry Academy, and the seven-star raids (Scarlet and Violet).</summary>
public sealed class Raids9 : SaveEditor<SAV9SV>
{
    private static int _tab, _raid, _seven;

    public override Control Build()
    {
        var pages = new List<(string, Control)> { ("Paldea", Area("Paldea", () => Data.RaidPaldea)) };
        if (Data.SaveRevision >= 1) pages.Add(("Kitakami", Area("Kitakami", () => Data.RaidKitakami)));
        if (Data.SaveRevision >= 2) pages.Add(("Blueberry Academy", Area("Blueberry Academy", () => Data.RaidBlueberry)));
        pages.Add(("Seven-star raids", SevenStar()));
        return Tabs.Create(pages, () => _tab, v => _tab = v);
    }

    private Control Area(string name, Func<RaidSpawnList9> list)
    {
        var raids = Enumerable.Range(0, list().CountUsed).ToList();
        Control? seeds = !list().HasSeeds ? null : Ui.Section("Seeds", Ui.Txt("Today's and tomorrow's raids come from these numbers.", "muted wrap"),
            F.Row("Today", F.Hex(() => list().CurrentSeed, v => { var l = list(); l.CurrentSeed = v; }, 16, 200)),
            F.Row("Tomorrow", F.Hex(() => list().TomorrowSeed, v => { var l = list(); l.TomorrowSeed = v; }, 16, 200)));
        string Label(int i) { var r = list().GetRaid(i); return r.IsEnabled ? $"{Loc.Words(r.Content.ToString())} · area {r.AreaID}" : "Off"; }
        Control Detail(Form f, int i) => Ui.V(12, PropertyPanel.Build(f, () => list().GetRaid(i), null, 0, "", 170),
            Ui.Wrap(6, Ui.Btn("Copy to every raid", () => f.Set(() => list().Propagate(i, false)), "copy", "small"), Ui.Btn("Copy with its seed", () => f.Set(() => list().Propagate(i, true)), null, "small")));
        return Page(seeds, Ui.Section($"{name} raids", Lists.MasterDetail(F, () => raids, (f, i) => Ui.V(0, Ui.Txt($"Raid {i + 1}"), f.Label(() => Label(i), "faint caption")), Detail, 240, 560, null, _raid, i => _raid = i)));
    }

    private Control SevenStar()
    {
        var all = Enumerable.Range(0, Data.RaidSevenStar.CountAll).ToList();
        string Label(int i) { var r = Data.RaidSevenStar.GetRaid(i); return r.Identifier == 0 ? "Empty" : $"{(r.Captured ? "Caught" : r.Defeated ? "Defeated" : "Not done")}"; }
        return Page(Ui.Section("Seven-star raids", Ui.Txt("Event raids you have caught or defeated. Each counts once per save.", "muted wrap"),
            Lists.MasterDetail(F, () => all, (f, i) => Ui.V(0, Ui.Txt($"Raid {i + 1}"), f.Label(() => Label(i), "faint caption")),
                (f, i) => PropertyPanel.Build(f, () => Data.RaidSevenStar.GetRaid(i), null, 0, "", 170), 220, 520, null, _seven, i => _seven = i)));
    }
}

/// <summary>Clothes, and in Z-A also hairstyles and make-up, that you own (Scarlet, Violet and Legends: Z-A).</summary>
public sealed class Fashion9 : SaveEditor
{
    private static int _tab;
    // Each entry is the item number (65535 for an empty space) and a set of flags.
    private const uint None = ushort.MaxValue;

    public override Control Build()
    {
        var pages = new List<(string, Control)>();
        switch (Sav)
        {
            case SAV9SV sv:
                foreach (var (name, key) in Keys(typeof(SaveBlockAccessor9SV), "KFashionUnlocked"))
                    pages.Add((Loc.Words(name), Block(sv.Blocks, key, ["New"])));
                break;
            case SAV9ZA za:
                foreach (var (name, key) in Keys(typeof(SaveBlockAccessor9ZA), "KFashion"))
                    pages.Add((Loc.Words(name), Block(za.Blocks, key, ["New", "New in shop", "New in group", "Wearing", "Owned"])));
                foreach (var (name, key) in Keys(typeof(SaveBlockAccessor9ZA), "KHairMake"))
                    pages.Add((Loc.Words(name.TrimStart('0', '1', '2', '3', '4', '5', '6', '7', '8', '9')), Block(za.Blocks, key, ["New"])));
                break;
        }
        return Tabs.Create(pages, () => _tab, v => _tab = v);
    }

    private static IEnumerable<(string Name, uint Key)> Keys(Type accessor, string prefix) => accessor.GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(uint) && f.Name.StartsWith(prefix, StringComparison.Ordinal))
        .Select(f => (f.Name[prefix.Length..], (uint)f.GetRawConstantValue()!));

    private Control Block(SCBlockAccessor blocks, uint key, string[] flagNames)
    {
        if (!blocks.TryGetBlock(key, out var block))
            return Ui.Txt("This save doesn't have this list.", "muted").Pad(20);
        int count = block.Data.Length / 8;
        uint Value(int i) => ReadUInt32LittleEndian(block.Data[(i * 8)..]);
        uint Flags(int i) => ReadUInt32LittleEndian(block.Data[((i * 8) + 4)..]);
        void SetValue(int i, uint v) => WriteUInt32LittleEndian(block.Data[(i * 8)..], v);
        void SetFlags(int i, uint v) => WriteUInt32LittleEndian(block.Data[((i * 8) + 4)..], v);
        var rows = Enumerable.Range(0, count).ToList();
        bool onlyUsed = true;
        IReadOnlyList<int> shown = [];
        IReadOnlyList<int> Shown()
        {
            var now = onlyUsed ? rows.Where(i => Value(i) != None).ToList() : rows;
            return shown = shown.SequenceEqual(now) ? shown : now;
        }
        var used = new Switch { Content = "Only items you have", IsChecked = true };
        used.IsCheckedChanged += (_, _) => { onlyUsed = used.IsChecked == true; F.Refresh(); };
        bool owned = flagNames.Contains("Owned");
        var cols = new List<Col<int>>
        {
            new("Space", "70", (_, i) => Ui.Txt($"{i + 1}", "faint num")),
            new("Item number", "*", (rf, i) => rf.Num(() => Value(i) == None ? -1 : Value(i), v => SetValue(i, v < 0 ? None : (uint)v), -1, uint.MaxValue - 1).Cls("compact").Named($"Item {i + 1}").Tip("-1 means the space is empty")),
        };
        for (int b = 0; b < flagNames.Length; b++)
        {
            int bit = b;
            cols.Add(new(flagNames[b], "90", (rf, i) => rf.Check(null, () => (Flags(i) & (1u << bit)) != 0, v => SetFlags(i, v ? Flags(i) | (1u << bit) : Flags(i) & ~(1u << bit))).Named($"Item {i + 1} {flagNames[bit]}").Center()));
        }
        var actions = Ui.Wrap(6, used,
            owned ? Ui.Btn("Own every item", () => Do(() => { for (int i = 0; i < count; i++) if (Value(i) != None) SetFlags(i, Flags(i) | 0x10); }), "shirt", "small") : null,
            Ui.Btn("Clear the new marks", () => Do(() => { for (int i = 0; i < count; i++) SetFlags(i, Flags(i) & ~0x7u); }), null, "small"));
        return Page(Ui.Section("Items", Ui.Txt("Each space holds the number of a clothing item. The game adds items as you get them.", "muted wrap"), actions, F.Label(() => $"{rows.Count(i => Value(i) != None)} of {count} spaces used", "muted small"),
            Lists.Table(F, Shown, 560, [.. cols])));
    }
}

/// <summary>Story flags and counters, stored under hashed names (Legends: Z-A).</summary>
public sealed class Events9a : SaveEditor<SAV9ZA>
{
    private static int _tab;

    public override Control Build()
    {
        var b = Data.Blocks;
        var pages = new List<(string, Control)>
        {
            ("Flags", FlagPage(b.Flags)), ("Events", FlagPage(b.Event)), ("Field items", FlagPage(b.FieldItems)),
            ("Values", ValuePage(b.Work)), ("Quests", ValuePage(b.Quest)), ("Spawns", ValuePage(b.WorkSpawn)), ("Infinite Royale", ValuePage(b.InfiniteRank)),
            ("Mable's research", ValuePage(b.WorkMable)), ("Research counts", ValuePage(b.CountMable)), ("Titles", ValuePage(b.CountTitle)),
        };
        return Tabs.Create(pages, () => _tab, v => _tab = v);
    }

    private static string Name(ulong hash) => hash.ToString("X16");

    private Control FlagPage(EventWorkFlagStorage s)
    {
        IReadOnlyList<int> Rows() => [.. Enumerable.Range(0, s.CountUsed)];
        IReadOnlyList<int> shown = [];
        IReadOnlyList<int> Shown() { var now = Rows(); return shown = shown.SequenceEqual(now) ? shown : now; }
        var add = new TextBox { PlaceholderText = "Flag name or hexadecimal key", Width = 300 }.Id("za-add-name");
        // The engine's add by key only makes room for it, so the value is set on the new entry.
        void Add() => AddKey(add, s.CountUsed, s.Count, key => s.TryGetValue(key, out _), key => { s.SetValue(key, true); s.SetValue(s.GetIndex(key), true); }, "flag");
        add.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { Add(); e.Handled = true; } };
        return Page(Ui.Section("Flags", Ui.Txt("Flags are stored by a hash of their name. Unknown names are shown as numbers.", "muted wrap"),
            Ui.Row("Auto,Auto,*", 8, add, Ui.Btn("Add and turn on", Add, "plus", "small").Id("za-add"), F.Label(() => $"{s.CountUsed} of {s.Count} spaces used", "muted small").Mid()),
            Lists.Table<int>(F, Shown, 520,
                new("Key", "*", (_, i) => Ui.Txt(Name(s.GetKey(i)), "mono")),
                new("On", "70", (rf, i) => rf.Check(null, () => s.GetValue(i), v => s.SetValue(i, v)).Named($"Flag {i + 1}").Center()),
                new("", "40", (rf, i) => Ui.IconBtn("trash-2", "Remove", () => rf.Set(() => { s.Clear(i); s.Compress(); }))))));
    }

    private Control ValuePage(EventWorkValueStorage s)
    {
        IReadOnlyList<int> shown = [];
        IReadOnlyList<int> Shown() { var now = Enumerable.Range(0, s.CountUsed).ToList(); return shown = shown.SequenceEqual(now) ? shown : now; }
        var add = new TextBox { PlaceholderText = "Value name or hexadecimal key", Width = 300 }.Id("za-add-name");
        void Add() => AddKey(add, s.CountUsed, s.Count, key => s.TryGetValue(key, out _), key => { s.SetValue(key, 0UL); s.SetValue(s.GetIndex(key), 0UL); }, "value");
        add.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { Add(); e.Handled = true; } };
        return Page(Ui.Section("Values", Ui.Txt("Values are stored by a hash of their name. Unknown names are shown as numbers.", "muted wrap"),
            Ui.Row("Auto,Auto,*", 8, add, Ui.Btn("Add", Add, "plus", "small").Id("za-add"), F.Label(() => $"{s.CountUsed} of {s.Count} spaces used", "muted small").Mid()),
            Lists.Table<int>(F, Shown, 520,
                new("Key", "*", (_, i) => Ui.Txt(Name(s.GetKey(i)), "mono")),
                new("Value", "190", (rf, i) => rf.Num(() => (decimal)s.GetValue(i), v => s.SetValue(i, (ulong)v), 0, ulong.MaxValue).Cls("compact").Named($"Value {i + 1}")),
                new("", "40", (rf, i) => Ui.IconBtn("trash-2", "Remove", () => rf.Set(() => { s.Clear(i); s.Compress(); }))))));
    }

    /// <summary>Adds the typed name or key, if there's room; Enter in the box does the same.</summary>
    private void AddKey(TextBox box, int used, int count, Func<ulong, bool> has, Action<ulong> set, string what)
    {
        var key = Key(box.Text);
        if (key == 0)
            return;
        if (has(key))
        {
            Dialogs.Toast($"That {what} is already in the list ({Name(key)})", "info");
            return;
        }
        if (used >= count)
        {
            Dialogs.Error("There's no space left", $"All {count:N0} spaces are in use. Remove one you don't need first.").Forget();
            return;
        }
        Do(() => set(key));
        box.Text = "";
        Dialogs.Toast($"Added {Name(key)}", "plus");
    }

    /// <summary>A hexadecimal key as typed, or the hash of a name.</summary>
    private static ulong Key(string? text)
    {
        text = text?.Trim() ?? "";
        if (text.Length == 0)
            return 0;
        return text.Length == 16 && ulong.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out var key) ? key : FnvHash.HashFnv1a_64(text);
    }
}

/// <summary>Donuts made at Hotel Z (Legends: Z-A after the update).</summary>
public sealed class Donuts9a : SaveEditor<SAV9ZA>
{
    private static int _open;

    public override Control Build()
    {
        var pocket = Data.Donuts;
        var rows = Enumerable.Range(0, DonutPocket9a.MaxCount).ToList();
        static bool Empty(Donut9a d) => !d.Data.ContainsAnyExcept<byte>(0);
        List<(ulong Hash, string Name)> flavors = [(0UL, "None"), .. DonutInfo.Flavors];
        var flavorItems = flavors.Select((f, i) => new ComboItem(f.Name, i)).ToList();
        var berries = DonutInfo.Berries.Select(b => b.Item).Distinct().Select(i => new ComboItem(i < GameInfo.Strings.Item.Count ? GameInfo.Strings.Item[i] : $"Item {i}", i)).Prepend(new ComboItem("None", 0)).ToList();
        Donut9a D(int i) => Data.Donuts.GetDonut(i);
        string Label(int i) { var d = D(i); return Empty(d) ? "Empty" : $"{d.Stars}★ · {DonutInfo.TryGetFlavorName(d.Flavor0, out var n) switch { true => n, _ => "No flavour" }}"; }
        Control Detail(Form f, int i)
        {
            Control Berry(int n) => f.Pick(berries, () => n switch { 0 => D(i).Berry1, 1 => D(i).Berry2, 2 => D(i).Berry3, 3 => D(i).Berry4, 4 => D(i).Berry5, 5 => D(i).Berry6, 6 => D(i).Berry7, _ => D(i).Berry8 },
                v => { var d = D(i); switch (n) { case 0: d.Berry1 = (ushort)v; break; case 1: d.Berry2 = (ushort)v; break; case 2: d.Berry3 = (ushort)v; break; case 3: d.Berry4 = (ushort)v; break; case 4: d.Berry5 = (ushort)v; break; case 5: d.Berry6 = (ushort)v; break; case 6: d.Berry7 = (ushort)v; break; default: d.Berry8 = (ushort)v; break; } }).Named($"Berry {n + 1}");
            Control Flavor(int n) => f.Pick(flavorItems, () => Math.Max(0, flavors.FindIndex(x => x.Hash == (n switch { 0 => D(i).Flavor0, 1 => D(i).Flavor1, _ => D(i).Flavor2 }))),
                v => { var d = D(i); var h = flavors[v].Hash; switch (n) { case 0: d.Flavor0 = h; break; case 1: d.Flavor1 = h; break; default: d.Flavor2 = h; break; } }).Named($"Flavour {n + 1}");
            return Ui.V(12, Ui.Section($"Donut {i + 1}",
                f.Row("Stars", f.Num(() => D(i).Stars, v => { var d = D(i); d.Stars = (byte)v; }, 0, 5, 80)),
                f.Row("Level boost", f.Num(() => D(i).LevelBoost, v => { var d = D(i); d.LevelBoost = (byte)v; }, 0, 255, 80)),
                f.Row("Calories", f.Num(() => D(i).Calories, v => { var d = D(i); d.Calories = (ushort)v; }, 0, ushort.MaxValue, 100)),
                f.Row("Made on", Parts.When(f, () => D(i).MillisecondsSince1970 == 0 ? Donut9a.Epoch : Donut9a.Epoch.AddMilliseconds(D(i).MillisecondsSince1970), v => { var d = D(i); d.MillisecondsSince1970 = (ulong)Math.Max(0, (v - Donut9a.Epoch).TotalMilliseconds); d.UpdateDateTime(); }, true, new DateTime(1970, 1, 1))),
                Ui.Txt("Flavours", "muted"), Ui.V(6, Enumerable.Range(0, 3).Select(Flavor)),
                Ui.Txt("Berries", "muted"), Ui.Cols(2, 6, Enumerable.Range(0, 8).Select(Berry)),
                Ui.Wrap(6, Ui.Btn("Work out the stats from the berries", () => f.Set(() => D(i).RecalculateDonutStats()), "calculator", "small"),
                    Ui.Btn("Copy to every donut", () => f.Set(() => Data.Donuts.CloneAllFromIndex(i)), "copy", "small"),
                    Ui.Btn("Remove", () => f.Set(() => { D(i).Data.Clear(); Data.Donuts.Compress(); }), "trash-2", "small"))));
        }
        void Tell(string text, Action a) { Do(a); Dialogs.Toast(text, "donut"); }
        return Page(Ui.SectionWith("Donuts", Ui.Hz(6,
                Ui.Btn("Fill with shiny-power donuts", () => Tell("Filled with shiny-power donuts", pocket.SetAllAsShinyTemplate), "sparkles", "small").Id("donuts-shiny"),
                Ui.Btn("Fill with random level 3 donuts", () => Tell("Filled with random donuts", pocket.SetAllRandomLv3), "shuffle", "small")),
            F.Label(() => $"{rows.Count(i => !Empty(D(i)))} of {DonutPocket9a.MaxCount} spaces used", "muted small"),
            Lists.MasterDetail(F, () => rows, (f, i) => Ui.V(0, Ui.Txt($"Donut {i + 1}"), f.Label(() => Label(i), "faint caption")), Detail, 240, 620, null, _open, i => _open = i)));
    }
}
