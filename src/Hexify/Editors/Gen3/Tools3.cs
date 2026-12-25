using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Editors.Gen3;

/// <summary>Coins, Battle Points and every counter the game keeps (Ruby, Sapphire, Emerald, FireRed and LeafGreen).</summary>
public sealed class Records3 : SaveEditor<SAV3>
{
    private const int FameRecord = 1; // first Hall of Fame play time, stored as hours, minutes and seconds

    /// <summary>The record names come from the game's source code; make them read like words.</summary>
    private static string Words(string name) => name.Replace("Pokemon", "Pokémon").Replace("Pokeblock", "Pokéblock").Replace("Pokecenter", "Pokémon Center")
        .Replace("Hof", "Hall of Fame").Replace("Tv", "TV").Replace("Pc", "PC").Replace("Bp", "BP");

    public override Control Build()
    {
        var s = Data;
        var e = s as SAV3E;
        var records = Record3.GetItems(s).Where(r => r.Value != FameRecord).Select(r => new ComboItem(Words(r.Text), r.Value)).ToList();
        var search = new TextBox { PlaceholderText = "Filter records" };
        IReadOnlyList<ComboItem> shown = records;
        search.TextChanged += (_, _) =>
        {
            var q = Picker.Fold(search.Text ?? "");
            shown = q.Length == 0 ? records : [.. records.Where(r => Picker.Fold(r.Text).Contains(q))];
            F.Refresh();
        };
        uint Fame() => s.GetRecord(FameRecord);
        void SetFame(uint h, uint m, uint sec) => s.SetRecord(FameRecord, (Math.Min(9999, h) << 16) | (Math.Min(59, m) << 8) | Math.Min(59, sec));
        var table = Lists.Table<ComboItem>(F, () => shown, 480,
            new("Record", "*", (_, r) => Ui.Txt(r.Text).Also(t => t.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis)),
            new("Value", "150", (rf, r) => rf.Num(() => (decimal)s.GetRecord(r.Value), v => s.SetRecord(r.Value, (uint)v), 0, uint.MaxValue).Cls("compact").Named(r.Text)));
        var points = Ui.Section("Coins and points",
            F.Row("Game Corner coins", Parts.MaxNum(F, () => s.Coin, v => s.Coin = (uint)v, s.MaxCoins)),
            e is null ? null : F.Row("Battle Points", Parts.MaxNum(F, () => e.SmallBlock.BP, v => e.SmallBlock.BP = (ushort)v, 9999)),
            e is null ? null : F.Row("Points earned", F.Num(() => e.SmallBlock.BPEarned, v => e.SmallBlock.BPEarned = (ushort)v, 0, ushort.MaxValue, 110), tip: "Every Battle Point won so far"));
        var fame = Ui.Section("First Hall of Fame entry", Ui.Txt("Play time when you first entered the Hall of Fame", "muted wrap"), Ui.Hz(6,
            F.Num(() => Fame() >> 16, v => SetFame((uint)v, (Fame() >> 8) & 0xFF, Fame() & 0xFF), 0, 9999, 80).Named("Hours"), Ui.Txt("h", "faint"),
            F.Num(() => (Fame() >> 8) & 0xFF, v => SetFame(Fame() >> 16, (uint)v, Fame() & 0xFF), 0, 59, 60).Named("Minutes"), Ui.Txt("m", "faint"),
            F.Num(() => Fame() & 0xFF, v => SetFame(Fame() >> 16, (Fame() >> 8) & 0xFF, (uint)v), 0, 59, 60).Named("Seconds"), Ui.Txt("s", "faint")));
        return Page(Parts.TrainerCards([points], [fame]), Ui.Section("Records", search, table));
    }
}

/// <summary>Pokémon Jump and Dodrio Berry Picking (Emerald, FireRed and LeafGreen).</summary>
public sealed class Joyful3 : SaveEditor<SAV3>
{
    public override Control Build()
    {
        var j = (ISaveBlock3SmallExpansion)Data.SmallBlock;
        Control N(string label, Func<decimal> get, Action<decimal> set, decimal max) => F.Row(label, Parts.MaxNum(F, get, set, max, 120));
        return Page(Parts.TrainerCards(
            [Ui.Section("Pokémon Jump",
                N("Jumps in a row", () => j.JoyfulJumpInRow, v => j.JoyfulJumpInRow = (ushort)v, 9999),
                N("High score", () => j.JoyfulJumpScore, v => j.JoyfulJumpScore = (uint)v, 99990),
                N("Five in a row", () => j.JoyfulJump5InRow, v => j.JoyfulJump5InRow = (ushort)v, 9999),
                N("Games with five", () => j.JoyfulJumpGamesMaxPlayers, v => j.JoyfulJumpGamesMaxPlayers = (ushort)v, 9999))],
            [Ui.Section("Dodrio Berry Picking",
                N("Berries in a row", () => j.JoyfulBerriesInRow, v => j.JoyfulBerriesInRow = (ushort)v, 9999),
                N("High score", () => j.JoyfulBerriesScore, v => j.JoyfulBerriesScore = (uint)v, 99990),
                N("Five in a row", () => j.JoyfulBerries5InRow, v => j.JoyfulBerries5InRow = (ushort)v, 9999)),
             Ui.Section("Berry Powder", Ui.Txt("Earned at the Berry Crush and traded for items in Fortree or on Two Island", "muted wrap"),
                N("Powder", () => j.BerryPowder, v => j.BerryPowder = (uint)v, 99999))]));
    }
}

/// <summary>Emerald's Battle Frontier: symbols, the Frontier Pass and every streak.</summary>
public sealed class Frontier3 : SaveEditor<SAV3E>
{
    private static readonly string[] Symbols = ["None", "Silver", "Gold"];
    private static readonly string[] Letters = ["Ability", "Tactics", "Spirits", "Guts", "Knowledge", "Luck", "Brave"];

    public override Control Build()
    {
        var s = Data;
        var facilities = Enum.GetValues<BattleFrontierFacility3>();
        int Symbol(BattleFrontierFacility3 f) => s.GetEventFlag(BattleFrontier3.GetSymbolSilverFlagIndex(f)) ? s.GetEventFlag(BattleFrontier3.GetSymbolGoldFlagIndex(f)) ? 2 : 1 : 0;
        void SetSymbol(BattleFrontierFacility3 f, int v)
        {
            s.SetEventFlag(BattleFrontier3.GetSymbolSilverFlagIndex(f), v >= 1);
            s.SetEventFlag(BattleFrontier3.GetSymbolGoldFlagIndex(f), v == 2);
        }
        var symbols = Ui.Section("Frontier Pass",
            F.Row("Pass activated", F.Toggle(null, () => s.GetEventFlag(BattleFrontier3.FrontierPassFlagIndex), v => s.SetEventFlag(BattleFrontier3.FrontierPassFlagIndex, v))),
            Ui.Txt("Symbols", "muted"),
            Ui.V(8, facilities.Select(f => F.Row(Name(f), Ui.Hz(10, F.Pick(Symbols, () => Symbol(f), v => SetSymbol(f, v), 120), Ui.Txt($"{Letters[(int)f]} Symbol", "faint small")), labelWidth: 130))),
            Ui.Hz(8, Ui.Btn("All gold", () => Do(() => { foreach (var f in facilities) SetSymbol(f, 2); }), "medal", "small").Id("bf3-gold"), Ui.Btn("None", () => Do(() => { foreach (var f in facilities) SetSymbol(f, 0); }), "x", "small")));
        return Page(Parts.TrainerCards([symbols, Ui.Section("Battle Points", F.Row("Battle Points", Parts.MaxNum(F, () => s.SmallBlock.BP, v => s.SmallBlock.BP = (ushort)v, 9999)))], []),
            AdaptiveGrid.Create(560, 2, facilities.Select(Facility), balance: true));
    }

    private static string Name(BattleFrontierFacility3 f) => f switch
    {
        BattleFrontierFacility3.Tower => "Battle Tower", BattleFrontierFacility3.Dome => "Battle Dome", BattleFrontierFacility3.Palace => "Battle Palace",
        BattleFrontierFacility3.Arena => "Battle Arena", BattleFrontierFacility3.Factory => "Battle Factory", BattleFrontierFacility3.Pike => "Battle Pike", _ => "Battle Pyramid",
    };

    private static string StatName(BattleFrontierStatType3 t) => t switch
    {
        BattleFrontierStatType3.CurrentStreak => "Current", BattleFrontierStatType3.RecordStreak => "Best",
        BattleFrontierStatType3.Championships => "Titles", BattleFrontierStatType3.RecordCleared => "Cleared",
        BattleFrontierStatType3.CurrentSwapped => "Swaps", BattleFrontierStatType3.RecordSwapped => "Best swaps", _ => t.ToString(),
    };

    private Control Facility(BattleFrontierFacility3 f)
    {
        var stats = BattleFrontier3.GetValidStats(f);
        int modes = BattleFrontier3.GetModeCount(f);
        var cols = "120," + string.Join(',', stats.Select(_ => "*")) + ",Auto";
        var rows = new List<Control> { Ui.Row(cols, 8, [Ui.Txt("", "muted small"), .. stats.Select(t => Ui.Txt(StatName(t), "muted small strong")), Ui.Txt("Going", "muted small strong").Tip("A challenge is in progress")]) };
        for (int m = 0; m < modes; m++)
        {
            foreach (var record in Enum.GetValues<BattleFrontierRecordType3>())
            {
                var mode = (BattleFrontierBattleMode3)m;
                var label = (modes == 1 ? "" : Loc.Words(mode.ToString()) + ", ") + (record == BattleFrontierRecordType3.Level50 ? "Lv. 50" : "Open");
                rows.Add(Ui.Row(cols, 8, [Ui.Txt(label),
                    .. stats.Select(t => (Control)F.Num(() => Data.SmallBlock.BattleFrontier.GetStat(f, mode, record, t), v => { var bf = Data.SmallBlock.BattleFrontier; bf.SetStat(f, mode, record, t, (ushort)v); }, 0, 9999).Cls("compact").Named($"{Name(f)} {label} {StatName(t)}")),
                    F.Check(null, () => Data.SmallBlock.BattleFrontier.GetContinueFlag(f, mode, record), v => { var bf = Data.SmallBlock.BattleFrontier; bf.SetContinueFlag(f, mode, record, v); }).Named($"{Name(f)} {label} going").Center()]));
            }
        }
        return Ui.Section(Name(f), Ui.V(6, rows));
    }
}

/// <summary>Ferry tickets and the islands they lead to (Emerald), and Mirage Island (Ruby, Sapphire and Emerald).</summary>
public sealed class Islands3 : SaveEditor<SAV3>
{
    private const ushort OldSeaMap = 0x178;
    private static readonly ushort[] Tickets = [0x109, 0x113, 0x172, 0x173, OldSeaMap];

    public override Control Build()
    {
        var s = Data;
        Control Flag(string text, int flag) => F.Row(text, F.Toggle(null, () => s.GetEventFlag(flag), v => s.SetEventFlag(flag, v)), labelWidth: 170);
        Control? ferry = s is not SAV3E ? null : Ui.Section("Ferry",
            Flag("Can ride the ferry", 0x864),
            Ui.Txt("Places the ferry can reach", "muted"),
            Flag("Southern Island", 0x8B3), Flag("Birth Island", 0x8D5), Flag("Faraway Island", 0x8D6), Flag("Navel Rock", 0x8E0), Flag("Battle Frontier", 0x1D0),
            Ui.Txt("Island events still waiting", "muted"),
            Flag("Southern Island", 0x1AE), Flag("Birth Island", 0x1AF), Flag("Faraway Island", 0x1B0), Flag("Navel Rock", 0x1DB),
            Ui.Btn("Get the event tickets", () => GiveTickets().Forget(), "ticket", "small").Left().Id("g3-tickets"));
        Control? mirage = s.SmallBlock is not ISaveBlock3SmallHoenn ? null : Ui.Section("Mirage Island",
            Ui.Txt("The island appears on Route 130 on days when its number matches a Pokémon in your party. This matches it to the first Pokémon in your party for today.", "muted wrap"),
            s.PartyCount == 0 ? Ui.Txt("Put a Pokémon in your party first.", "warn wrap")
                : Ui.Btn("Make Mirage Island appear", () => { Do(() => s.SetWork(0x24, System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(s.LargeBlock.PartyBuffer))); Dialogs.Toast("Mirage Island will appear today", "map-pin"); }, "map-pin", "small").Left().Id("g3-mirage"));
        return Page(Parts.TrainerCards([ferry], [mirage]));
    }

    private async Task GiveTickets()
    {
        var s = Data;
        var names = GameInfo.Strings.GetItemStrings(s.Context, s.Version);
        var bag = s.Inventory;
        var keys = bag.Pouches.First(p => p.Type == InventoryType.KeyItems);
        var wanted = Tickets.ToList();
        if (!keys.HasItem(OldSeaMap) && !s.Japanese && !await Dialogs.Confirm($"Include the {names[OldSeaMap]}?", "It was only given out in Japan, so other copies of the game never received it.", "Include", "Leave it out"))
            wanted.Remove(OldSeaMap);
        var missing = wanted.Where(t => !keys.HasItem(t)).ToList();
        if (missing.Count == 0)
        {
            await Dialogs.Alert("You already have every ticket");
            return;
        }
        int end = keys.FindIndexFirstEmptySlot();
        if (end < 0 || end + missing.Count > keys.Items.Length)
        {
            await Dialogs.Error("There's no room in the Key Items pocket", "Make room in the Bag first.");
            return;
        }
        Do(() =>
        {
            for (int i = 0; i < missing.Count; i++)
            {
                var item = keys.Items[end + i];
                item.Index = missing[i];
                item.Count = 1;
            }
            bag.CopyTo(s);
        });
        Dialogs.Toast($"Added {string.Join(", ", missing.Select(m => names[m]))}", "ticket");
    }
}

/// <summary>Pokéblocks in the Pokéblock Case (Ruby, Sapphire and Emerald).</summary>
public sealed class Pokeblocks3 : SaveEditor<SAV3>
{
    private static int _open;

    public override Control Build()
    {
        var h = (ISaveBlock3LargeHoenn)Data.LargeBlock;
        var names = Util.GetStringList("pokeblock3", GameInfo.CurrentLanguage);
        var colours = Enum.GetValues<PokeBlock3Color>().Select(c => new ComboItem((int)c < names.Length ? names[(int)c] : c.ToString(), (int)c)).ToList();
        string Name(PokeBlock3Color c) => (int)c < names.Length ? names[(int)c] : c.ToString();
        // The case is a copy: change it, then write it back.
        void Change(Action<PokeBlock3Case> change) { var c = h.PokeBlocks; change(c); h.PokeBlocks = c; }
        PokeBlock3 Block(int i) => h.PokeBlocks.Blocks[i];
        var slots = Enumerable.Range(0, PokeBlock3Case.SIZE / PokeBlock3.SIZE).ToList();
        Control Detail(Form f, int i)
        {
            Control Flavor(string label, Func<PokeBlock3, byte> get, Action<PokeBlock3, byte> set) => f.Row(label, f.Num(() => get(Block(i)), v => Change(c => set(c.Blocks[i], (byte)v)), 0, 255, 90));
            return Ui.V(14, Ui.Section($"Pokéblock {i + 1}",
                f.Row("Colour", f.Pick(colours, () => (int)Block(i).Color, v => Change(c => c.Blocks[i].Color = (PokeBlock3Color)v), width: 200)),
                Flavor("Spicy", b => b.Spicy, (b, v) => b.Spicy = v), Flavor("Dry", b => b.Dry, (b, v) => b.Dry = v), Flavor("Sweet", b => b.Sweet, (b, v) => b.Sweet = v),
                Flavor("Bitter", b => b.Bitter, (b, v) => b.Bitter = v), Flavor("Sour", b => b.Sour, (b, v) => b.Sour = v),
                Flavor("Feel", b => b.Feel, (b, v) => b.Feel = v),
                f.Row("Level", f.Label(() => Block(i).Level.ToString(), "num")),
                Ui.Hz(8, Ui.Btn("Make the best", () => f.Set(() => Change(c => c.Blocks[i].Maximize(true))), "star", "small"), Ui.Btn("Remove", () => f.Set(() => Change(c => c.Blocks[i].Delete())), "trash-2", "small"))));
        }
        return Page(Ui.SectionWith("Pokéblock Case", Ui.Hz(6,
                Ui.Btn("Fill with the best", () => { Do(() => Change(c => c.MaximizeAll(true))); Dialogs.Toast("Filled the case", "star"); }, "star", "small").Id("pb3-all"),
                Ui.Btn("Empty the case", () => Do(() => Change(c => c.DeleteAll())), "trash-2", "small")),
            Lists.MasterDetail(F, () => slots, (f, i) => Ui.Hz(8, Ui.Txt($"{i + 1:00}", "faint num"), f.Label(() => Name(Block(i).Color))), Detail, 240, 560, null, _open, i => _open = i)));
    }
}

/// <summary>Furniture and decorations for your Secret Base (Ruby, Sapphire and Emerald).</summary>
public sealed class Decorations3 : SaveEditor<SAV3>
{
    private static readonly string[] Categories = ["Desks", "Chairs", "Plants", "Ornaments", "Mats", "Posters", "Dolls", "Cushions"];

    public override Control Build()
    {
        var h = (ISaveBlock3LargeHoenn)Data.LargeBlock;
        var names = Util.GetStringList("decoration3", GameInfo.CurrentLanguage);
        var all = names.Select((n, i) => new ComboItem(i == 0 ? "Empty" : n, i)).Where(c => c.Value < 256).ToList();
        var byCategory = Enumerable.Range(0, Categories.Length).Select(cat => (IReadOnlyList<ComboItem>)[.. all.Where(c => c.Value == (int)Decoration3.NONE || (int)((Decoration3)c.Value).GetCategory() == cat)]).ToArray();
        Span<Decoration3> List(int cat)
        {
            var d = h.Decorations;
            return cat switch { 0 => d.Desk, 1 => d.Chair, 2 => d.Plant, 3 => d.Ornament, 4 => d.Mat, 5 => d.Poster, 6 => d.Doll, _ => d.Cushion };
        }
        // The game keeps the owned decorations together at the start of each list.
        void Set(int cat, int slot, Decoration3 value)
        {
            var list = List(cat);
            list[slot] = value;
            var kept = list.ToArray().Where(d => d != Decoration3.NONE).ToArray();
            for (int i = 0; i < list.Length; i++)
                list[i] = i < kept.Length ? kept[i] : Decoration3.NONE;
        }
        void FillAll(int cat)
        {
            var list = List(cat);
            var options = byCategory[cat].Where(c => c.Value != 0).Select(c => (Decoration3)c.Value).ToArray();
            for (int i = 0; i < list.Length; i++)
                list[i] = i < options.Length ? options[i] : Decoration3.NONE;
        }
        Control Category(int cat)
        {
            int count = List(cat).Length;
            var slots = Enumerable.Range(0, count).ToList();
            return Ui.SectionWith(Categories[cat], Ui.Hz(6, Ui.Btn("One of each", () => Do(() => FillAll(cat)), null, "small"), Ui.Btn("Clear", () => Do(() => List(cat).Fill(Decoration3.NONE)), "x", "small")),
                F.Label(() => $"{List(cat).ToArray().Count(d => d != Decoration3.NONE)} of {count} spaces used", "muted small"),
                Lists.Table<int>(F, () => slots, Math.Min(380, 40 + (count * 38)), new("", "36", (_, i) => Ui.Txt($"{i + 1}", "faint num")),
                    new("Decoration", "*", (f, i) => f.Pick(byCategory[cat], () => (int)List(cat)[i], v => Set(cat, i, (Decoration3)v)).Named($"{Categories[cat]} {i + 1}"))));
        }
        return Page(Ui.Txt("Owned decorations always sit together at the start of each list, the way the game keeps them.", "muted wrap"), AdaptiveGrid.Create(420, 3, Enumerable.Range(0, Categories.Length).Select(Category), balance: true));
    }
}

/// <summary>Portraits in the Lilycove Museum from winning Master Rank contests (Ruby, Sapphire and Emerald).</summary>
public sealed class Paintings3Editor : SaveEditor<SAV3>
{
    private static readonly string[] Contests = ["Cool", "Beauty", "Cute", "Smart", "Tough"];
    private static int _open;

    public override Control Build()
    {
        var h = (ISaveBlock3LargeHoenn)Data.LargeBlock;
        Paintings3 P(int i) => h.GetPainting(i, Data.Japanese);
        void Change(int i, Action<Paintings3> change) { var p = P(i); change(p); h.SetPainting(i, p); }
        bool Shown(int i) => Data.GetEventFlag(Paintings3.GetFlagIndexContestStat(i));
        void Show(int i, bool v)
        {
            Data.SetEventFlag(Paintings3.GetFlagIndexContestStat(i), v);
            if (!v) Change(i, p => p.Clear());
        }
        Control Detail(Form f, int i) => Ui.V(14, Ui.Section($"{Contests[i]} contest",
            f.Row("On display", f.Toggle(null, () => Shown(i), v => Show(i, v))),
            f.When(Ui.V(10,
                Ui.Row("Auto,*", 16, Parts.Live(f, () => (P(i).Species, P(i).Species == (ushort)Species.Unown ? EntityPID.GetUnownForm3(P(i).PID) : (byte)0, EntityGender.GetFromPIDAndRatio(P(i).PID, PersonalTable.E[P(i).Species].Gender), P(i).IsShiny), EntityContext.Gen3, 96, 80).Top(),
                    Ui.V(10, f.Row("Pokémon", Parts.Species(f, () => P(i).Species, v => Change(i, p => p.Species = (ushort)v), EntityContext.Gen3)),
                        f.Row("Nickname", f.Text(() => P(i).Nickname, v => Change(i, p => p.Nickname = v), 10, 200)),
                        f.Row("Caption", f.Pick(["First", "Second", "Third"], () => P(i).GetCaptionRelative(i), v => Change(i, p => p.SetCaptionRelative(i, v)), 160), tip: "Which of the three captions is shown under the portrait"))),
                f.Row("Trainer", f.Text(() => P(i).OT, v => Change(i, p => p.OT = v), 7, 200)),
                f.Row("Trainer ID", f.Num(() => P(i).TID, v => Change(i, p => p.TID = (ushort)v), 0, ushort.MaxValue, 100, 5), Privacy.Shown),
                f.Row("Secret ID", f.Num(() => P(i).SID, v => Change(i, p => p.SID = (ushort)v), 0, ushort.MaxValue, 100, 5), Privacy.Shown),
                f.Row("Personality", f.Hex(() => P(i).PID, v => Change(i, p => p.PID = (uint)v), 8, 130), Privacy.Shown, tip: "Decides gender, nature and whether it's shiny"),
                f.Row("Shiny", f.Label(() => P(i).IsShiny ? "Yes" : "No", "muted"))), () => Shown(i))));
        var list = Enumerable.Range(0, Contests.Length).ToList();
        return Page(Ui.Section("Museum paintings", Ui.Txt("Win a Master Rank contest and agree to have your Pokémon painted to hang a portrait in the Lilycove Museum.", "muted wrap"),
            Lists.MasterDetail(F, () => list, (f, i) => Ui.V(0, Ui.Txt($"{Contests[i]}"), f.Label(() => Shown(i) && P(i).Species is > 0 and var sp && sp < GameInfo.Strings.Species.Count ? GameInfo.Strings.Species[sp] : "Empty", "faint caption")), Detail, 200, 520, null, _open, i => _open = i)));
    }
}

/// <summary>The roaming legendary: Latios or Latias in Hoenn, a legendary beast in Kanto.</summary>
public sealed class Roamer3Editor : SaveEditor<SAV3>
{
    public override Control Build()
    {
        Roamer3 R() => new(Data.LargeBlock);
        var stats = new[] { "HP", "Attack", "Defense", "Speed", "Sp. Atk", "Sp. Def" };
        Control Iv(int n) => F.Num(() => R().IVs[n], v => { var r = R(); var ivs = r.IVs; ivs[n] = v; r.SetIVs(ivs); }, 0, 31, 64).Named($"{stats[n]} IV");
        var r0 = R();
        return Page(Ui.Section("Roaming Pokémon", Ui.Row("Auto,*", 20, Parts.Live(F, () => (R().Species, 0, 0, Roamer3.IsShiny(R().PID, Data)), EntityContext.Gen3, 120, 100).Top(), Ui.V(10,
            F.Row("Roaming", F.Toggle(null, () => R().IsActive, v => { var r = R(); r.IsActive = v; })),
            F.Row("Pokémon", Parts.Species(F, () => R().Species, v => { var r = R(); r.Species = (ushort)v; }, EntityContext.Gen3, 240)),
            F.Row("Level", F.Num(() => R().CurrentLevel, v => { var r = R(); r.CurrentLevel = (byte)v; }, 1, 100, 80)),
            F.Row("HP", F.Num(() => R().HP_Current, v => { var r = R(); r.HP_Current = (ushort)v; }, 0, 999, 80), tip: "What's left of its HP after earlier battles"),
            F.Row("Personality", F.Hex(() => R().PID, v => { var r = R(); r.PID = (uint)v; }, 8, 130), Privacy.Shown, tip: "Decides gender, nature and whether it's shiny"),
            F.Row("Shiny", F.Label(() => Roamer3.IsShiny(R().PID, Data) ? "Yes" : "No", "muted")),
            F.Row("IVs", Ui.Wrap(8, Enumerable.Range(0, 6).Select(n => Ui.V(2, Ui.Txt(stats[n], "faint caption"), Iv(n))))),
            r0.IsGlitched ? Ui.Txt("In Ruby, Sapphire, FireRed and LeafGreen the game only keeps the first byte of the IVs, so most of them read as 0 once it's met.", "faint small wrap") : null))));
    }
}

/// <summary>The clock that drives berries, tides and daily events (Ruby, Sapphire and Emerald).</summary>
public sealed class Clock3 : SaveEditor<SAV3>
{
    private const int BerryFixDays = (2 * 366) + 2;

    public override Control Build()
    {
        var small = (ISaveBlock3SmallHoenn)Data.SmallBlock;
        Control Time(string title, string about, Func<RTC3> get, Action<RTC3> set)
        {
            Control N(string label, Func<RTC3, int> read, Action<RTC3, int> write, int max, double width) => F.Num(() => read(get()), v => { var c = get(); write(c, v); set(c); }, 0, max, width).Named($"{title} {label}");
            return Ui.Section(title, Ui.Txt(about, "muted wrap"), Ui.Hz(6,
                N("days", c => c.Day, (c, v) => c.Day = v, ushort.MaxValue, 90), Ui.Txt("days", "faint"),
                N("hours", c => c.Hour, (c, v) => c.Hour = v, 23, 56), Ui.Txt("h", "faint"),
                N("minutes", c => c.Minute, (c, v) => c.Minute = v, 59, 56), Ui.Txt("m", "faint"),
                N("seconds", c => c.Second, (c, v) => c.Second = v, 59, 56), Ui.Txt("s", "faint")));
        }
        return Page(Parts.TrainerCards(
            [Time("Clock offset", "How far the game's clock is set from the cartridge's own clock.", () => small.ClockInitial, v => small.ClockInitial = v),
             Time("Last berry update", "When berries and other timed events last caught up with the clock.", () => small.ClockElapsed, v => small.ClockElapsed = v)],
            [Ui.Section("Fixes",
                Ui.Txt("Ruby and Sapphire cartridges stop growing berries a year after they are first played. Moving the last update past that date fixes it, as the game's own patch does.", "muted wrap"),
                Ui.Btn("Fix berries that stopped growing", () => { Do(() => { var c = small.ClockElapsed; c.Day = Math.Max(BerryFixDays, c.Day); small.ClockElapsed = c; }); Dialogs.Toast("Berries will grow again", "sprout"); }, "sprout", "small").Left().Id("g3-berryfix"),
                Ui.Btn("Reset both clocks", () => Do(() => { small.ClockInitial = new RTC3(new byte[RTC3.Size]); small.ClockElapsed = new RTC3(new byte[RTC3.Size]); }), "rotate-ccw", "small").Left())]));
    }
}

/// <summary>Secret Bases you have registered or met (Ruby, Sapphire and Emerald).</summary>
public sealed class SecretBases3 : SaveEditor<SAV3>
{
    private static int _open;

    public override Control Build()
    {
        var manager = ((ISaveBlock3LargeHoenn)Data.LargeBlock).SecretBases;
        var bases = manager.Bases;
        if (bases.Count == 0)
            return Ui.Empty("tent", "No Secret Bases yet", "Bases you make or receive from friends appear here.");
        var list = Enumerable.Range(0, bases.Count).ToList();
        return Page(Ui.Section("Secret Bases", Lists.MasterDetail(F, () => list,
            // The first base is the player's own; a base with no location isn't set up.
            (f, i) => Ui.V(0, f.Label(() => bases[i].SecretBaseLocation == 0 ? "Empty" : bases[i].OriginalTrainerName is { Length: > 0 } n && !string.IsNullOrWhiteSpace(n) ? n : "No name"),
                f.Label(() => (i == 0 ? "Your base" : $"Friend's base {i}") + (bases[i].SecretBaseLocation == 0 ? "" : $" · {bases[i].OriginalTrainerClassName}"), "faint caption")),
            (f, i) => Detail(f, bases[i]), 220, 680, null, _open, i => _open = i)));
    }

    private static Control Detail(Form f, SecretBase3 b)
    {
        var trainer = Ui.Section("Owner",
            f.Row("Name", f.Text(() => b.OriginalTrainerName, v => b.OriginalTrainerName = v, 7, 200)),
            f.Row("Gender", Views.Entity.MainTab.GenderPicker(f, () => b.OriginalTrainerGender, v => b.OriginalTrainerGender = v)),
            f.Row("Trainer ID", f.Num(() => b.TID16, v => b.TID16 = (ushort)v, 0, ushort.MaxValue, 100, 5), Privacy.Shown),
            f.Row("Secret ID", f.Num(() => b.SID16, v => b.SID16 = (ushort)v, 0, ushort.MaxValue, 100, 5), Privacy.Shown),
            f.Row("Class", Ui.Txt(b.OriginalTrainerClassName, "muted")),
            f.Row("Times visited", f.Num(() => b.TimesEntered, v => b.TimesEntered = (byte)v, 0, 255, 80)),
            f.Row("Battled today", f.Toggle(null, () => b.BattledToday, v => b.BattledToday = v)),
            f.Row("Registered", f.Toggle(null, () => b.RegistryStatus == 1, v => b.RegistryStatus = v ? 1 : 0), tip: "Registered bases are kept when new ones arrive"));
        var team = Enumerable.Range(0, 6).ToList();
        SecretBase3PKM Mon(int i) => b.Team.Team[i];
        void Change(int i, Action<SecretBase3PKM> change) { var t = b.Team; change(t.Team[i]); b.Team = t; }
        Control Member(Form mf, int i) => Ui.Row("Auto,*", 14,
            Parts.Live(mf, () => (Mon(i).Species, Mon(i).Form, Mon(i).Species == 0 ? (byte)0 : Mon(i).Gender, false), EntityContext.Gen3, 72, 60).Top(),
            Ui.V(8,
                mf.Row("Pokémon", Parts.Species(mf, () => Mon(i).Species, v => Change(i, p => { p.Species = (ushort)v; if (v == 0) (p.Level, p.HeldItem, p.Move1, p.Move2, p.Move3, p.Move4, p.EVAll, p.PID) = (0, 0, 0, 0, 0, 0, 0, 0); else if (p.Level < 2) p.Level = 5; }), EntityContext.Gen3)),
                mf.EnabledWhen(Ui.V(8,
                    mf.Row("Level", mf.Num(() => Mon(i).Level, v => Change(i, p => p.Level = (byte)v), 0, 100, 80)),
                    mf.Row("Item", Parts.Item(mf, () => Mon(i).SpriteItem, v => Change(i, p => p.SpriteItem = (ushort)v), EntityContext.Gen3)),
                    mf.Row("Moves", Parts.Four(mf, EntityContext.Gen3, (() => Mon(i).Move1, v => Change(i, p => p.Move1 = v)), (() => Mon(i).Move2, v => Change(i, p => p.Move2 = v)), (() => Mon(i).Move3, v => Change(i, p => p.Move3 = v)), (() => Mon(i).Move4, v => Change(i, p => p.Move4 = v)))),
                    mf.Row("EVs", mf.Num(() => Mon(i).EVAll, v => Change(i, p => p.EVAll = (byte)v), 0, 255, 80), tip: "The same number is used for every stat"),
                    mf.Row("Personality", mf.Hex(() => Mon(i).PID, v => Change(i, p => p.PID = (uint)v), 8, 130), Privacy.Shown, tip: "Decides gender, nature and Unown's letter")), () => Mon(i).Species != 0)));
        return Ui.V(14, trainer, Ui.Section("Team", Lists.MasterDetail(f, () => team,
            (lf, i) => Ui.Hz(8, Ui.Txt($"{i + 1}", "faint num"), lf.Label(() => Mon(i).Species is > 0 and var s && s < GameInfo.Strings.Species.Count ? GameInfo.Strings.Species[s] : "Empty")), Member, 150, 420)));
    }
}

/// <summary>Ruby and Sapphire Box: the custom wallpaper drawn in the game.</summary>
public sealed class Wallpaper3Box : SaveEditor<SAV3RSBox>
{
    public override Control Build()
    {
        var cmpr = Data.MyWallpaper;
        if (!Data.MyWallpaperEnabled && !cmpr.ContainsAnyExcept<byte>(0))
            return Ui.Empty("image", "No wallpaper yet", "Draw your own wallpaper in Pokémon Box to see it here.");
        var pixels = CMPR.Decompress(cmpr, SAV3RSBox.WP_WIDTH, SAV3RSBox.WP_HEIGHT);
        return Page(Ui.Section("My wallpaper", Parts.Picture("Your own wallpaper from Pokémon Box", pixels, SAV3RSBox.WP_WIDTH, SAV3RSBox.WP_HEIGHT, "My Wallpaper")));
    }
}
