using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Hexify.Editors.Gen4;

/// <summary>Coins, points, places you can fly to and other progress (Diamond, Pearl, Platinum, HeartGold and SoulSilver).</summary>
public sealed class Progress4 : SaveEditor<SAV4>
{
    private const int FlyFlagStart = 2480;
    private static readonly byte[] FlySinnoh = [000, 001, 002, 003, 004, 005, 006, 007, 008, 009, 010, 011, 012, 013, 014, 015, 016, 017, 067, 068];
    private static readonly byte[] PlacesSinnoh = [001, 002, 003, 004, 005, 082, 083, 006, 007, 008, 009, 010, 011, 012, 013, 014, 054, 081, 055, 015];
    private static readonly byte[] FlyJohto = [000, 001, 002, 003, 004, 005, 006, 007, 008, 009, 010, 011, 012, 013, 014, 015, 016, 017, 018, 019, 020, 021, 022, 027, 030, 033, 035];
    private static readonly byte[] PlacesJohto = [138, 139, 140, 141, 142, 143, 144, 145, 146, 147, 148, 126, 127, 128, 129, 130, 131, 132, 133, 134, 135, 136, 137, 229, 227, 221, 225];

    public override Control Build()
    {
        var s = Data;
        bool sinnoh = s is SAV4Sinnoh;
        var flags = sinnoh ? FlySinnoh : FlyJohto;
        var places = sinnoh ? PlacesSinnoh : PlacesJohto;
        var names = GameInfo.Strings.Gen4.Met0;
        var fly = Enumerable.Range(0, flags.Length).Select(i => new FlagItem(FlyFlagStart + flags[i], places[i] < names.Length ? names[places[i]] : $"Place {i + 1}")).ToList();
        var points = Ui.Section("Coins and points",
            F.Row("Game Corner coins", Parts.MaxNum(F, () => s.Coin, v => s.Coin = (uint)v, s.MaxCoins)),
            F.Row("Battle Points", Parts.MaxNum(F, () => s.BP, v => s.BP = (ushort)v, 9999)),
            s is SAV4HGSS hg ? F.Row("Pokéathlon points", Parts.MaxNum(F, () => hg.Pokeathlon.Points, v => { var p = hg.Pokeathlon; p.Points = (uint)v; }, Pokeathlon4.MaxPoints)) : null,
            s is SAV4Sinnoh sn ? F.Row("Underground flags", Parts.MaxNum(F, () => sn.UG_FlagsCaptured, v => sn.UG_FlagsCaptured = (uint)v, SAV4Sinnoh.UG_MAX), tip: "Flags captured from other players' bases") : null);
        Control? map = s is not SAV4HGSS j ? null : Ui.Section("Pokégear map",
            F.Row("Map", F.Pick(["Johto", "Johto, upgraded", "Johto and Kanto"], () => (int)(j.MapUnlockState >= MapUnlockState4.Invalid ? MapUnlockState4.JohtoKanto : j.MapUnlockState), v => j.MapUnlockState = (MapUnlockState4)v, 200)));
        var travel = Ui.Section("Fly destinations", Ui.Txt("Towns you can fly to.", "muted wrap"), Lists.Flags(F, fly, s.GetEventFlag, s.SetEventFlag, 360));
        return Page(Parts.TrainerCards([points, map], [travel]));
    }
}

/// <summary>Every counter the game keeps, such as steps taken and Pokémon caught.</summary>
public sealed class Records4 : SaveEditor<SAV4>
{
    // Platinum and HeartGold encrypt the records, and reading decrypts them in place. Read a copy; write through the save, then encrypt again.
    private Record4 Copy() => new(Data, Data.Records.Data.ToArray());
    private void Write(Action<Record4> change) { var r = Data.Records; change(r); r.EndAccess(); }

    public override Control Build()
    {
        var sample = Copy();
        int big = sample.Record32;
        var rows = Enumerable.Range(0, big + Record4.Record16).ToList();
        var score = sample.ScoreIndex;
        string Name(int i) => i < big ? i == score ? "Score" : $"Record {i}" : $"Record {i - big} (small)";
        var search = new TextBox { PlaceholderText = "Record number" };
        IReadOnlyList<int> shown = rows;
        search.TextChanged += (_, _) => { var q = (search.Text ?? "").Trim(); shown = q.Length == 0 ? rows : [.. rows.Where(i => Name(i).Contains(q, StringComparison.OrdinalIgnoreCase))]; F.Refresh(); };
        var table = Lists.Table<int>(F, () => shown, 520,
            new("Record", "*", (_, i) => Ui.Txt(Name(i), i == score ? "strong" : "")),
            new("Largest", "130", (_, i) => Ui.Txt(i < big ? sample.GetMax32(i).ToString("N0") : sample.GetMax16(i - big).ToString("N0"), "faint num")),
            new("Value", "150", (rf, i) => i < big
                ? rf.Num(() => (decimal)Copy().GetRecord32(i), v => Write(r => r.SetRecord32(i, (uint)v)), 0, sample.GetMax32(i)).Cls("compact").Named(Name(i))
                : rf.Num(() => Copy().GetRecord16(i - big), v => Write(r => r.SetRecord16(i - big, (ushort)v)), 0, sample.GetMax16(i - big)).Cls("compact").Named(Name(i))));
        return Page(Ui.Section("Records", Ui.Txt("The game keeps two lists of counters. Nobody has named them all yet, so they are numbered as in the game's data.", "muted wrap"), search, table));
    }
}

/// <summary>The Pokétch and its apps (Diamond, Pearl and Platinum).</summary>
public sealed class Poketch4 : SaveEditor<SAV4Sinnoh>
{
    private const int Width = 24, Height = 20;
    private static readonly Color[] Shades = [Color.FromRgb(248, 248, 248), Color.FromRgb(168, 168, 168), Color.FromRgb(88, 88, 88), Color.FromRgb(8, 8, 8)];

    public override Control Build()
    {
        var s = Data;
        var apps = GameInfo.Strings.poketchapps;
        int count = (int)PoketchApp.Alarm_Clock + 1;
        var list = Enumerable.Range(0, count).Select(i => new FlagItem(i, i < apps.Length ? apps[i] : $"App {i + 1}")).ToList();
        void SetApp(int i, bool v)
        {
            s.SetPoketchAppUnlocked((PoketchApp)i, v);
            s.PoketchUnlockedCount = (byte)Enumerable.Range(0, count).Count(a => s.GetPoketchAppUnlocked((PoketchApp)a));
        }
        var appsCard = Ui.Section("Apps",
            F.Row("Pokétch", F.Toggle(null, () => s.PoketchEnabled, v => s.PoketchEnabled = v), tip: "Whether you have the Pokétch yet"),
            F.Row("Showing", F.Pick([.. list.Select(a => new ComboItem(a.Name, a.Index))], () => s.CurrentPoketchApp, v => s.CurrentPoketchApp = (sbyte)v, width: 220)),
            F.Row("Step counter", F.Num(() => (decimal)s.PoketchStepCounter, v => s.PoketchStepCounter = (uint)v, 0, 9999, 100)),
            Lists.Flags(F, list, i => s.GetPoketchAppUnlocked((PoketchApp)i), SetApp, 330));
        return Page(Parts.TrainerCards([appsCard], [Ui.Section("Dot Artist", Ui.Txt("Click a dot to change its shade.", "muted wrap"), DotArtist(s),
            Ui.Hz(8, Ui.Btn("Clear", () => Do(() => s.SetPoketchDotArtistData(new byte[Width * Height / 4])), "x", "small")))]));
    }

    /// <summary>The 24 by 20 picture, two bits per dot.</summary>
    private Control DotArtist(SAV4Sinnoh s)
    {
        const double size = 14;
        var grid = new Grid();
        for (int x = 0; x < Width; x++) grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(size)));
        for (int y = 0; y < Height; y++) grid.RowDefinitions.Add(new RowDefinition(new GridLength(size)));
        int Get(int i) => (s.GetPoketchDotArtistData()[i >> 2] >> ((i % 4) << 1)) & 3;
        void Cycle(int i)
        {
            var data = s.GetPoketchDotArtistData();
            int c = (Get(i) + 1) & 3;
            data[i >> 2] = (byte)((data[i >> 2] & ~(3 << ((i % 4) << 1))) | (c << ((i % 4) << 1)));
            s.SetPoketchDotArtistData(data);
        }
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int i = x + (y * Width);
                var dot = new Border { Cursor = new Cursor(StandardCursorType.Hand) }.At(y, x);
                F.Track(dot, d => d.Background = new SolidColorBrush(Shades[Get(i)]));
                dot.PointerPressed += (_, e) => { Do(() => Cycle(i)); e.Handled = true; };
                grid.Children.Add(dot);
            }
        }
        return new Border { Child = grid, BorderThickness = new Thickness(1), Padding = new Thickness(0) }.Cls("inset").Left();
    }
}

/// <summary>Streaks, prints and ranks at the Battle Tower and Battle Frontier (Generation 4).</summary>
public sealed class Frontier4 : SaveEditor<SAV4>
{
    // Where each facility keeps its numbers: which values exist, which list of modes, the first value, the size of one mode, and the "in progress" flags.
    private sealed record Facility(string Name, int Kind, int Modes, int Start, int Stride, int Going);
    private static readonly string[][] ModeNames = [["Singles", "Doubles", "Multi"], ["Singles", "Doubles", "Multi (trainer)", "Multi (friend)", "Wi-Fi"]];
    private static readonly string[] Types17 = ["Normal", "Fire", "Water", "Electric", "Grass", "Ice", "Fighting", "Poison", "Ground", "Flying", "Psychic", "Bug", "Rock", "Ghost", "Dragon", "Dark", "Steel"];
    private static int _hallMode, _hallSpecies = 25;

    private Facility[] Facilities => Data switch
    {
        SAV4DP => [new("Battle Tower", 0, 1, 0x5FCA, 0x04, 0x6601)],
        SAV4Pt => [new("Battle Tower", 0, 1, 0x68E0, 0x04, 0x723D), new("Battle Factory", 1, 0, 0x68F4, 0x10, 0x7EF8), new("Battle Hall", 0, 0, 0x6924, 0x18, 0x7EFC), new("Battle Castle", 2, 0, 0x696C, 0x10, 0x7F00), new("Battle Arcade", 0, 0, 0x699C, 0x04, 0x7F04)],
        _ => [new("Battle Tower", 0, 1, 0x5264, 0x04, 0x5BC1), new("Battle Factory", 1, 0, 0x5278, 0x10, 0x687C), new("Battle Hall", 0, 0, 0x52A8, 0x18, 0x6880), new("Battle Castle", 2, 0, 0x52F0, 0x10, 0x6884), new("Battle Arcade", 0, 0, 0x5320, 0x04, 0x6888)],
    };
    private int PrintStart => Data is SAV4Pt ? 79 : 77;

    public override Control Build()
    {
        var facilities = Facilities;
        var cards = facilities.Select((f, i) => Card(i, f)).ToList();
        var bp = F.Row("Battle Points", Parts.MaxNum(F, () => Data.BP, v => Data.BP = (ushort)v, 9999));
        Control? prints = Data is SAV4DP ? null : Ui.Section("Battle Points and prints", bp, Ui.Txt("Commemorative prints from each Frontier Brain.", "muted wrap"),
            Ui.V(8, facilities.Select((f, i) => F.Row(f.Name, F.Pick(["None", "Silver ready", "Silver received", "Gold ready", "Gold received"], () => Math.Clamp((int)Data.GetWork(PrintStart + i), 0, 4), v => Data.SetWork(PrintStart + i, (ushort)v), 170), labelWidth: 130))),
            Ui.Btn("All gold", () => Do(() => { for (int i = 0; i < facilities.Length; i++) Data.SetWork(PrintStart + i, (ushort)BattleFrontierPrintStatus4.SecondReceived); }), "medal", "small").Left().Id("bf4-gold"));
        cards.Insert(0, prints ?? Ui.Section("Battle Points", bp));
        return Page(AdaptiveGrid.Create(560, 2, cards, balance: true), facilities.Length > 2 ? Hall(facilities[2]) : null, facilities.Length > 3 ? Castle(facilities[3]) : null);
    }

    private ushort U16(int ofs) => ReadUInt16LittleEndian(Data.General[ofs..]);
    private void SetU16(int ofs, ushort v) => WriteUInt16LittleEndian(Data.General[ofs..], v);

    private Control Card(int index, Facility f)
    {
        // Values in the order they are stored. -1 is a value nobody edits (Castle points already spent).
        (string Name, int Slot)[] values = f.Kind switch
        {
            1 => [("Best", 0), ("Current", 1), ("Best trades", 2), ("Trades", 3)],
            2 => [("Best", 0), ("Current", 1), ("Castle Points", 2), ("Best points", 4)],
            _ => [("Best", 0), ("Current", 1)],
        };
        bool levels = index == 1; // only the Factory splits Level 50 and Open Level
        int towerCounter = Data is SAV4DP ? 3 : 1;
        var modes = ModeNames[f.Modes];
        var cols = "120," + string.Join(',', values.Select(_ => "*")) + (index == 0 ? ",*" : "") + ",Auto";
        var rows = new List<Control> { Ui.Row(cols, 8, [Ui.Txt(""), .. values.Select(v => Ui.Txt(v.Name, "muted small strong")), index == 0 ? Ui.Txt("Rounds won", "muted small strong").Tip("Each round is seven battles") : null, Ui.Txt("Going", "muted small strong").Tip("A challenge is in progress")]) };
        for (int m = 0; m < modes.Length; m++)
        {
            foreach (int level in levels ? new[] { 0, 1 } : [0])
            {
                int start = f.Start + (f.Stride * m) + (level << 3);
                byte mask = (byte)(1 << (m + (level << 2)));
                int mode = m;
                var label = modes[m] + (levels ? level == 0 ? ", Lv. 50" : ", Open" : "");
                var cells = new List<Control?> { Ui.Txt(label) };
                foreach (var (name, slot) in values)
                {
                    int ofs = start + (slot << 1);
                    cells.Add(F.Num(() => Math.Min((ushort)9999, U16(ofs)), v =>
                    {
                        SetU16(ofs, (ushort)v);
                        if (index == 0 && slot == 1) SetU16(f.Going + towerCounter + (mode << 1), (ushort)(v / 7)); // rounds follow the streak
                    }, 0, 9999).Cls("compact").Named($"{f.Name} {label} {name}"));
                }
                if (index == 0)
                {
                    int counter = f.Going + towerCounter + (mode << 1);
                    cells.Add(F.Num(() => U16(counter), v => SetU16(counter, (ushort)v), 0, ushort.MaxValue).Cls("compact").Named($"{f.Name} {label} rounds"));
                }
                cells.Add(F.Check(null, () => (Data.General[f.Going] & mask) != 0, v =>
                {
                    if (v) { Data.General[f.Going] |= mask; if (index == 3) Data.General[f.Going + 1] |= 0x01; }
                    else Data.General[f.Going] &= (byte)~mask;
                }).Named($"{f.Name} {label} going").Center());
                rows.Add(Ui.Row(cols, 8, cells));
            }
        }
        return Ui.Section(f.Name, Ui.V(6, rows));
    }

    /// <summary>The Battle Hall counts wins by type for the Pokémon you are using, and keeps a streak for every species.</summary>
    private Control Hall(Facility f)
    {
        var hall = Data.GetHall();
        var modes = ModeNames[f.Modes];
        int Current() => f.Start + (f.Stride * _hallMode);
        ushort InUse() => U16(Current() + 4);
        bool Same() => InUse() == _hallSpecies;
        int Rank(int t) => Same() ? Math.Min(10, (Data.General[Current() + 6 + ((t >> 1) << 1)] >> ((t & 1) << 2)) & 0x0F) : 0;
        void SetRank(int t, int v)
        {
            int ofs = Current() + 6 + ((t >> 1) << 1);
            Data.General[ofs] = (byte)((Data.General[ofs] & ~(0xF << ((t & 1) << 2))) | (v << ((t & 1) << 2)));
        }
        var species = GameInfo.FilteredSources.Species.Where(s => s.Value > 0).ToList();
        var grid = Ui.Cols(3, 8, Enumerable.Range(0, Types17.Length).Select(t => F.Row(Types17[t], F.Num(() => Rank(t), v => SetRank(t, v), 0, 10, 70).Named($"Hall {Types17[t]}"), labelWidth: 70)));
        return Ui.Section("Battle Hall",
            Ui.Txt("Choose a mode and a Pokémon. The type ranks can only be set for the Pokémon currently taking on the Hall.", "muted wrap"),
            Ui.Row("Auto,*,Auto,*", 10, Ui.Txt("Mode", "muted"), View(modes.Select((m, i) => new ComboItem(m, i)).ToList(), _hallMode, v => _hallMode = v, null),
                Ui.Txt("Pokémon", "muted"), View(species, _hallSpecies, v => _hallSpecies = v, v => v <= 0 ? null : Sprites.SpriteArt.Of((ushort)v, context: EntityContext.Gen4, scale: 2)?.Image)),
            F.Row("Taking it on", F.Toggle(null, Same, v => SetU16(Current() + 4, (ushort)(v ? _hallSpecies : 0))), tip: "Whether this Pokémon is the one being used in this mode"),
            F.Label(() => InUse() is > 0 and var u && u < GameInfo.Strings.Species.Count ? $"In use now: {GameInfo.Strings.Species[u]}" : "Nobody is taking on the Hall in this mode.", "faint small"),
            F.EnabledWhen(grid, Same), F.Label(() => $"Total rank: {Enumerable.Range(0, Types17.Length).Sum(Rank)}", "muted small"),
            hall is null ? null : F.Row("Streak with this Pokémon", F.Num(() => hall.GetCount(_hallMode, (ushort)_hallSpecies), v => { hall.SetCount(_hallMode, (ushort)_hallSpecies, (ushort)v); hall.RefreshChecksum(); }, 0, 9999, 100), labelWidth: 190));
    }

    /// <summary>Chooses what the section shows. It isn't an edit, so it doesn't mark the save as changed.</summary>
    private Picker View(IReadOnlyList<ComboItem> items, int value, Action<int> chose, Func<int, IImage?>? icon)
    {
        var p = new Picker { Items = items, Value = value, IconOf = icon, ShowNumbers = icon is not null };
        p.Edited += v => { p.Value = v; chose(v); F.Refresh(); };
        return p;
    }

    private Control Castle(Facility f)
    {
        var modes = ModeNames[f.Modes];
        string[] ranks = ["Recovery", "Item", "Information"];
        int[] max = [3, 3, 2];
        int Ofs(int m, int r) => f.Start + (f.Stride * m) + 0x0A + (r << 1);
        var rows = Enumerable.Range(0, modes.Length).Select(m => F.Row(modes[m], Ui.Hz(10, ranks.Select((r, i) =>
            (Control)Ui.Hz(6, Ui.Txt(r, "muted small"), F.Num(() => Math.Clamp((short)U16(Ofs(m, i)), (short)0, (short)max[i]), v => SetU16(Ofs(m, i), (ushort)v), 0, max[i], 56).Named($"Castle {modes[m]} {r}")))), labelWidth: 90));
        return Ui.Section("Battle Castle ranks", Ui.Txt("Ranks raised with Castle Points.", "muted wrap"), Ui.V(8, rows));
    }
}

/// <summary>The Pokéwalker (HeartGold and SoulSilver).</summary>
public sealed class Walker4 : SaveEditor<SAV4HGSS>
{
    public override Control Build()
    {
        var s = Data;
        var names = GameInfo.Strings.walkercourses;
        var courses = Enumerable.Range(0, Math.Min(names.Length, SAV4HGSS.PokewalkerCourseFlagCount)).Select(i => new FlagItem(i, names[i])).ToList();
        bool Get(int i) { Span<bool> all = stackalloc bool[SAV4HGSS.PokewalkerCourseFlagCount]; s.GetPokewalkerCoursesUnlocked(all); return all[i]; }
        void Set(int i, bool v) { Span<bool> all = stackalloc bool[SAV4HGSS.PokewalkerCourseFlagCount]; s.GetPokewalkerCoursesUnlocked(all); all[i] = v; s.SetPokewalkerCoursesUnlocked(all); }
        return Page(Parts.TrainerCards(
            [Ui.Section("Pokéwalker", F.Row("Watts", Parts.MaxNum(F, () => s.PokewalkerWatts, v => s.PokewalkerWatts = (uint)v, 9999)), F.Row("Steps", F.Num(() => (decimal)s.PokewalkerSteps, v => s.PokewalkerSteps = (uint)v, 0, uint.MaxValue, 140)))],
            [Ui.SectionWith("Routes", Ui.Btn("Unlock every route", () => { Do(s.PokewalkerCoursesUnlockAll); Dialogs.Toast("Unlocked every route", "footprints"); }, "lock-open", "small").Id("walker-all"), Lists.Flags(F, courses, Get, Set, 380))]));
    }
}

/// <summary>Ball Capsule seals (Generation 4).</summary>
public sealed class Seals4 : SaveEditor<SAV4>
{
    public override Control Build()
    {
        var names = GameInfo.Strings.seals;
        var rows = Enumerable.Range(0, (int)Seal4.MAX).ToList();
        void All(int count, bool unreleased) => Do(() => { for (int i = 0; i < (int)Seal4.MAX; i++) Data.SetSealCount((Seal4)i, (byte)(i <= (int)(unreleased ? Seal4.MAX - 1 : Seal4.MAXLEGAL) ? count : 0)); });
        return Page(Ui.SectionWith("Seals", Ui.Hz(6, Ui.Btn("99 of each", () => All(SAV4.SealMaxCount, false), "sparkles", "small").Id("seals-all"), Ui.Btn("Include unreleased", () => All(SAV4.SealMaxCount, true), null, "small"), Ui.Btn("None", () => All(0, true), "x", "small")),
            Ui.Txt("Stickers for decorating Poké Ball capsules.", "muted wrap"),
            Lists.Table<int>(F, () => rows, 560, new("Seal", "*", (_, i) => Ui.Txt(i < names.Length ? names[i] : $"Seal {i + 1}", i > (int)Seal4.MAXLEGAL ? "faint" : "")),
                new("Count", "110", (rf, i) => rf.Num(() => Data.GetSealCount((Seal4)i), v => Data.SetSealCount((Seal4)i, (byte)v), 0, SAV4.SealMaxCount).Cls("compact").Named(i < names.Length ? names[i] : $"Seal {i}")))));
    }
}

/// <summary>Accessories and backdrops for Contests and the Pokémon Supercontest dress-up (Generation 4).</summary>
public sealed class Accessories4 : SaveEditor<SAV4>
{
    public override Control Build()
    {
        var names = GameInfo.Strings.accessories;
        var backdrops = GameInfo.Strings.backdrops;
        var items = Enumerable.Range(0, AccessoryInfo.Count).ToList();
        int Max(int i) => i <= AccessoryInfo.MaxMulti ? AccessoryInfo.AccessoryMaxCount : 1;
        void AllAccessories(bool unreleased) => Do(() => { for (int i = 0; i < AccessoryInfo.Count; i++) Data.SetAccessoryOwnedCount((Accessory4)i, (byte)(i <= (unreleased ? AccessoryInfo.Count - 1 : AccessoryInfo.MaxLegal) ? Max(i) : 0)); });
        var accessories = Ui.SectionWith("Accessories", Ui.Hz(6, Ui.Btn("All", () => AllAccessories(false), "sparkles", "small").Id("acc-all"), Ui.Btn("Include unreleased", () => AllAccessories(true), null, "small"), Ui.Btn("None", () => Do(() => { for (int i = 0; i < AccessoryInfo.Count; i++) Data.SetAccessoryOwnedCount((Accessory4)i, 0); }), "x", "small")),
            Lists.Table<int>(F, () => items, 520, new("Accessory", "*", (_, i) => Ui.Txt(i < names.Length ? names[i] : $"Accessory {i + 1}", i > AccessoryInfo.MaxLegal ? "faint" : "")),
                new("Owned", "100", (rf, i) => rf.Num(() => Data.GetAccessoryOwnedCount((Accessory4)i), v => Data.SetAccessoryOwnedCount((Accessory4)i, (byte)v), 0, Max(i)).Cls("compact").Named(i < names.Length ? names[i] : $"Accessory {i}"))));

        // The game lists owned backdrops in the order they were received; each backdrop stores its place in that list.
        var all = Enumerable.Range(0, BackdropInfo.Count).ToList();
        List<Backdrop4> Owned() => [.. all.Select(i => (Backdrop4)i).Where(Data.GetBackdropUnlocked).OrderBy(Data.GetBackdropPosition)];
        void Store(IReadOnlyList<Backdrop4> order)
        {
            foreach (var b in all) Data.RemoveBackdrop((Backdrop4)b);
            for (int i = 0; i < order.Count; i++) Data.SetBackdropPosition(order[i], (byte)i);
        }
        void Own(int b, bool v)
        {
            var list = Owned();
            if (v && !list.Contains((Backdrop4)b)) list.Add((Backdrop4)b);
            if (!v) list.Remove((Backdrop4)b);
            Store(list);
        }
        var flags = all.Select(i => new FlagItem(i, i < backdrops.Length ? backdrops[i] : $"Backdrop {i + 1}")).ToList();
        var backdropCard = Ui.SectionWith("Backdrops", Ui.Hz(6, Ui.Btn("All", () => Do(() => Store([.. all.Where(i => i <= (int)BackdropInfo.MaxLegal).Select(i => (Backdrop4)i)])), "sparkles", "small"), Ui.Btn("Include unreleased", () => Do(() => Store([.. all.Select(i => (Backdrop4)i)])), null, "small")),
            Ui.Txt("New backdrops go to the end of the list, the way the game adds them.", "muted wrap"),
            Lists.Flags(F, flags, i => Data.GetBackdropUnlocked((Backdrop4)i), Own, 420));
        return Page(Parts.TrainerCards([accessories], [backdropCard]));
    }
}

/// <summary>Poffins in the Poffin Case (Diamond, Pearl and Platinum).</summary>
public sealed class Poffins4 : SaveEditor<SAV4Sinnoh>
{
    private static int _open;

    public override Control Build()
    {
        var names = Util.GetStringList("poffin4", GameInfo.CurrentLanguage);
        // The case is read into a list; change it, then write the whole case back.
        void Change(Action<PoffinCase4> change) { var c = new PoffinCase4(Data); change(c); c.Save(); }
        Poffin4 P(int i) => new PoffinCase4(Data).Poffins[i];
        string Name(PoffinFlavor4 t) => (int)t < names.Length ? names[(int)t] : t.ToString();
        var flavours = Enum.GetValues<PoffinFlavor4>().Distinct().Select(t => new ComboItem(Name(t), (int)t)).ToList();
        var slots = Enumerable.Range(0, new PoffinCase4(Data).Poffins.Length).ToList();
        Control Detail(Form f, int i)
        {
            Control Stat(string label, int stat) => f.Row(label, f.Num(() => P(i).GetStat(stat), v => Change(c => c.Poffins[i].SetStat(stat, (byte)v)), 0, 255, 90));
            return Ui.Section($"Poffin {i + 1}",
                f.Row("Kind", f.Pick(flavours, () => (int)P(i).Type, v => Change(c => c.Poffins[i].Type = (PoffinFlavor4)v), width: 220)),
                Stat("Spicy", 0), Stat("Dry", 1), Stat("Sweet", 2), Stat("Bitter", 3), Stat("Sour", 4),
                f.Row("Smoothness", f.Num(() => P(i).Smoothness, v => Change(c => c.Poffins[i].Smoothness = (byte)v), 0, 255, 90)),
                f.Row("Level", f.Label(() => P(i).Level.ToString(), "num")),
                Ui.Hz(8, Ui.Btn("Make the best", () => f.Set(() => Change(c => c.Poffins[i].SetAll())), "star", "small"), Ui.Btn("Remove", () => f.Set(() => Change(c => c.Poffins[i].Delete())), "trash-2", "small")));
        }
        return Page(Ui.SectionWith("Poffin Case", Ui.Hz(6,
                Ui.Btn("Fill with the best", () => { Do(() => Change(c => c.FillCase())); Dialogs.Toast("Filled the case", "star"); }, "star", "small").Id("poffin-all"),
                Ui.Btn("Empty the case", () => Do(() => Change(c => c.DeleteAll())), "trash-2", "small")),
            Lists.MasterDetail(F, () => slots, (f, i) => Ui.Hz(8, Ui.Txt($"{i + 1:000}", "faint num"), f.Label(() => Name(P(i).Type))), Detail, 240, 560, null, _open, i => _open = i)));
    }
}

/// <summary>Phone numbers saved in the Pokégear (HeartGold and SoulSilver).</summary>
public sealed class PokeGear4 : SaveEditor<SAV4HGSS>
{
    public override Control Build()
    {
        var s = Data;
        var callers = Enum.GetValues<PokegearNumber>().Distinct().Select(n => new ComboItem(n == PokegearNumber.None ? "Empty" : Loc.Words(n.ToString()), (int)n)).ToList();
        var slots = Enumerable.Range(0, s.GetPokeGearRoloDex().Length).ToList();
        void Tell(string text, Action a) { Do(a); Dialogs.Toast(text, "phone"); }
        return Page(Ui.SectionWith("Phone numbers", Ui.Hz(6,
                Ui.Btn("Everyone", () => Tell("Added every number", s.PokeGearUnlockAllCallers), "users", "small").Id("gear-all"),
                Ui.Btn("Everyone except trainers", () => Tell("Added every number except trainers", s.PokeGearUnlockAllCallersNoTrainers), null, "small"),
                Ui.Btn("Clear", () => Tell("Cleared the phone", () => s.PokeGearClearAllCallers()), "x", "small")),
            Lists.Table<int>(F, () => slots, 560, new("", "44", (_, i) => Ui.Txt($"{i + 1}", "faint num")),
                new("Caller", "*", (rf, i) => rf.Pick(callers, () => (int)s.GetCallerAtIndex(i), v => s.SetCallerAtIndex(i, (PokegearNumber)v)).Named($"Number {i + 1}")))));
    }
}
