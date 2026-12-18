using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Hexify.Editors.Gen7;

/// <summary>Poké Beans for Poké Pelago (Sun, Moon, Ultra Sun and Ultra Moon).</summary>
public sealed class PokeBeans7 : SaveEditor<SAV7>
{
    public override Control Build()
    {
        var resort = Data.ResortSave;
        var names = ResortSave7.GetBeanIndexNames();
        var rows = Enumerable.Range(0, ResortSave7.BEANS_MAX).ToList();
        return Page(Ui.SectionWith("Poké Beans", Ui.Hz(6, Ui.Btn("255 of each", () => Do(() => Data.ResortSave.FillBeans()), "bean", "small").Id("beans-all"), Ui.Btn("None", () => Do(() => Data.ResortSave.ClearBeans()), "x", "small")),
            Ui.Txt("Beans grow Poké Pelago and make Pokémon there friendlier.", "muted wrap"),
            Lists.Table<int>(F, () => rows, double.NaN, new("Bean", "*", (_, i) => Ui.Txt(i < names.Length ? names[i] : $"Bean {i + 1}")),
                new("Count", "110", (rf, i) => rf.Num(() => Data.ResortSave.GetBeans()[i], v => Data.ResortSave.GetBeans()[i] = (byte)v, 0, 255).Cls("compact").Named(i < names.Length ? names[i] : $"Bean {i + 1}")))));
    }
}

/// <summary>Zygarde Cells and Cores found around Alola (Sun, Moon, Ultra Sun and Ultra Moon).</summary>
public sealed class ZygardeCells7 : SaveEditor<SAV7>
{
    private const int CellRecord = 72;
    private static readonly string[] States = ["Not placed", "Waiting to be found", "Collected"];

    public override Control Build()
    {
        var ew = Data.EventWork;
        var places = Data is SAV7SM ? LocationsSM : LocationsUSUM;
        var rows = Enumerable.Range(0, ew.TotalZygardeCellCount).ToList();
        void SetCount(ushort v) { Data.EventWork.ZygardeCellCount = v; if (Data is SAV7USUM) Data.SetRecord(CellRecord, v); }
        void CollectAll()
        {
            var e = Data.EventWork;
            int added = 0;
            for (int i = 0; i < e.TotalZygardeCellCount; i++)
            {
                if (e.GetZygardeCell(i) != 2) added++;
                e.SetZygardeCell(i, 2);
            }
            SetCount((ushort)(e.ZygardeCellCount + added));
            if (Data is not SAV7USUM) e.ZygardeCellTotal = (ushort)(e.ZygardeCellTotal + added);
        }
        return Page(Parts.TrainerCards(
            [Ui.Section("Cells", F.Row("Collected", F.Num(() => Data.EventWork.ZygardeCellCount, v => SetCount((ushort)v), 0, ushort.MaxValue, 100), tip: "Cells and Cores you are carrying"),
                F.Row("Ever found", F.Num(() => Data.EventWork.ZygardeCellTotal, v => Data.EventWork.ZygardeCellTotal = (ushort)v, 0, ushort.MaxValue, 100)),
                Ui.Btn("Collect every cell", () => { Do(CollectAll); Dialogs.Toast("Collected every cell", "sparkles"); }, "sparkles", "small").Left().Id("cells-all"))], []),
            Ui.Section("Where they are", Lists.Table<int>(F, () => rows, 560, new("", "40", (_, i) => Ui.Txt($"{i + 1}", "faint num")),
                new("Place", "*", (_, i) => Ui.Txt(i < places.Length ? places[i] : $"Cell {i + 1}")),
                new("State", "220", (rf, i) => rf.Pick(States, () => Math.Min(2, (int)Data.EventWork.GetZygardeCell(i)), v => Data.EventWork.SetZygardeCell(i, (ushort)v)).Named($"Cell {i + 1}")))));
    }

    private static readonly string[] LocationsSM =
    [
        "Verdant Cave - Trial Site", "Ruins of Conflict - Outside", "Route 1 (Day)", "Route 3",
        "Route 3 (Day)", "Kala'e Bay", "Hau'oli Cemetery", "Route 2",
        "Route 1 - Trainer School (Night)", "Hau'oli City - Shopping District", "Route 1 - Outskirts", "Hau'oli City - Shopping District (Night)",
        "Route 1", "Iki Town (Night)", "Route 4", "Paniola Ranch (Night)",
        "Paniola Ranch (Day)", "Wela Volcano Park - Top", "Lush Jungle - Cave", "Route 7",
        "Akala Outskirts", "Royal Avenue (Day)", "Royal Avenue (Night)", "Konikoni City (Night)",
        "Heahea City (Night)", "Route 8", "Route 8 (Day)", "Route 5",
        "Hano Beach (Day)", "Heahea City", "Diglett's Tunnel", "Hano Beach",
        "Malie Garden", "Malie City - Community Center (Night)", "Malie City (Day)", "Malie City - Outer Cape (Day)",
        "Route 11 (Night)", "Route 12 (Day)", "Route 12", "Secluded Shore (Night)",
        "Blush Mountain", "Route 13", "Haina Desert", "Ruins of Abundance - Outside",
        "Route 14", "Route 14 (Night)", "Tapu Village", "Route 15",
        "Aether House (Day)", "Ula'ula Meadow - Boardwalk", "Route 16 (Day)", "Ula'ula Meadow - Grass",
        "Route 17 - Building", "Route 17 - Ledge", "Po Town (Night)", "Route 10 (Day)",
        "Hokulani Observatory (Night)", "Mount Lanakila - Mountainside", "Mount Lanakila - High Mountainside", "Secluded Shore (Day)",
        "Route 13 (Night)", "Po Town (Day)", "Seafolk Village - Blue Food Boat", "Seafolk Village - Unbuilt House",
        "Poni Wilds (Day)", "Poni Wilds (Night)", "Poni Wilds", "Ancient Poni Path - Near Well (Day)",
        "Ancient Poni Path (Night)", "Poni Breaker Coast (Day)", "Ruins of Hope", "Poni Grove - Mountain Corner",
        "Poni Grove - Near a Bush", "Poni Plains (Day)", "Poni Plains (Night)", "Poni Plains",
        "Poni Meadow", "Poni Coast (Night)", "Poni Coast", "Poni Gauntlet - On Bridge",
        "Poni Gauntlet - Island w/ Trainer", "Resolution Cave - 1F (Day)", "Resolution Cave - B1F (Night)", "Vast Poni Canyon - 3F",
        "Vast Poni Canyon - 2F", "Vast Poni Canyon - Top", "Vast Poni Canyon - Inside", "Ancient Poni Path - Brickwall (Day)",
        "Poni Breaker Coast (Night)", "Resolution Cave - B1F", "Aether Foundation B2F - Right Hallway", "Aether Foundation 1F - Outside - Right Side",
        "Aether Foundation 1F - Outside (Day)", "Aether Foundation 1F - Entrance (Night)", "Aether Foundation 1F - Main Building",
    ];
    private static readonly string[] LocationsUSUM =
    [
        "Hau'oli City (Shopping) - Salon (Outside)", "Hau'oli City (Shopping) - Malasada Shop (Outside)", "Hau'oli City (Shopping) - Ilima's House (2F)", "Malie City - Library (1F)",
        "Hau'oli City (Marina) - Pier", "Route 2 - Southeast House", "Hau'oli City (Shopping) - Ilima's House (Outside)", "Hau'oli City (Shopping) - City Hall",
        "Heahea City - Hotel (3F)", "Route 2 - Berry Fields House", "Route 2 - Berry Fields House (Outside)", "Royal Avenue - Northeast",
        "Hau'oli City (Shopping) - Pokemon Center (Outside)", "Royal Avenue - South", "Hokulani Observatory - Room", "Hokulani Observatory - Reception",
        "Hau'oli City (Shopping) - City Hall (Outside)", "Konikoni City - Olivia's Jewelry Shop (2F)", "Heahea City - Surfboard (Outside)", "Po Town - Southwest",
        "Hano Resort Lobby - Southwest Water", "Hau'oli City (Shopping) - Northwest of Police Station", "Hau'oli City (Marina) - Ferry Terminal (Outside)", "Route 2 - Southeast House (Outside)",
        "Route 2 - Pokemon Center (Outside)", "Heahea City - West", "Heahea City - Hotel West (Outside)", "Heahea City - Hotel East (Outside)",
        "Heahea City - Research Lab East (Outside)", "Heahea City - Research Lab South (Outside)", "Heahea City - Game Freak", "Hokulani Observatory - Dead End",
        "Heahea City - Game Freak Building (3F)", "Heahea City - Research Lab", "Heahea City - Hotel (1F)", "Battle Royal Dome - 2F",
        "Paniola Town - West", "Paniola Town - Kiawe's House (1F)", "Paniola Town - Kiawe's House (2F)", "Paniola Ranch - Northwest",
        "Paniola Ranch - Southeast", "Hano Beach", "Hano Resort - South", "Hano Resort - North",
        "Konikoni City Lighthouse (Through Diglett's Tunnel)", "Battle Royal Dome - 1F", "Route 8 - Aether Base (Outside)", "Route 8 - Fossil Restoration Center (Outside)",
        "Konikoni City - West", "Konikoni City - Restaurant (1F)", "Iki Town - Southwest", "Hau'oli City (Shopping) - Ilima's House Pool",
        "Wela Volcano Park - Rocks Behind Sign", "Route 5 - South of Pokemon Center", "Hano Beach - Below Sandygast", "Malie City (Outer Cape) - Recycling Plant (Outside)",
        "Malie City - Ferry Terminal (Outside)", "Malie City - Apparel Shop (Outside)", "Malie City - Salon (Outside)", "Route 16 - Aether Base (Outside)",
        "Blush Mountain - Power Plant (Outside)", "Malie City - Library (2F)", "Malie Garden - Northeast", "Malie City - CommunityCenter",
        "Hokulani Observatory - Outside", "Mount Hokulani", "Blush Mountain - Power Plant", "Route 13",
        "Route 14 - Front of Abandoned Megamart", "Route 14 - North", "Route 15 - Islet Surfboard (Outside)", "Route 17 - Police Station (Outside)",
        "Route 17 - Police Station", "Po Town - Pokemon Center (Outside)", "Exeggutor Island - Under Rock", "Po Town - Shady House East (Outside)",
        "Po Town - Pokemon Center", "Po Town - Shady House (1F)", "Route 13 - Motel (Outside)", "Po Town - Shady House 2F (Outside)",
        "Route 17 - South of Po Town", "Ula'ula Meadow", "Po Town - Shady House West Rocks (Outside) 1", "Po Town - Shady House West Rocks (Outside) 2",
        "Po Town - Shady House West Rocks (Outside) 3", "Seafolk Village - Southeast Whiscash (Mina's Ship) (Outside)", "Seafolk Village - Southwest Huntail", "Seafolk Village - Southwest Huntail (Outside)",
        "Seafolk Village - Southeast Whiscash (Mina's Ship)", "Seafolk Village - West Wailord (Restaurant)", "Seafolk Village - East Steelix", "Poni Wilds - Southeast",
        "Ancient Poni Path - Hapu's House (Kitchen)", "Seafolk Village - Northeast", "Ancient Poni Path - Hapu's House (Bedroom)", "Ancient Poni Path - Southwest",
        "Ancient Poni Path - Hapu's House (Courtyard)", "Ancient Poni Path - Hapu's House (Outside Behind Well)", "Ancient Poni Path - Northeast", "Battle Tree - Entrance",
    ];
}

/// <summary>Festival Plaza: coins, rank, phrases, prizes, facilities and the Battle Agency (Sun, Moon, Ultra Sun and Ultra Moon).</summary>
public sealed class FestivalPlaza7 : SaveEditor<SAV7>
{
    private const int CoinsUsedRecord = 38;
    private const int RankPhrase = 106;
    private static readonly string[] Prizes = ["Rank 4: missions", "Rank 8: a new facility", "Rank 10: fashion", "Rank 20: rename the plaza", "Rank 30: special menu", "Rank 40: music", "Rank 50: Glitz theme", "Rank 60: Fairy theme", "Rank 70: Tone theme", "Rank 100: a phrase", "Prize for the current rank"];
    private static readonly string[] PrizeStates = ["Not yet", "Ready to collect", "Collected"];
    private static readonly string[] MessageKinds = ["Meeting someone", "Saying goodbye", "Being moved", "Being disappointed"];
    private static int _facility;

    private static readonly string[] Phrases =
    [
        "There's nothing funny about Nuggets.", "The Power of science is awesome.", "1, 2, and... Ta-da!",
        "How's the future Champ today?", "Why, you!", "There! All happy and healthy!",
        "Your Pokémon seems to be very happy!", "No thanks!", "Would you like to use Cut?",
        "Saving...", "Well, I better get going!", "Bonjour!",
        "Smell ya later!", "Sorry! Bad call!", "You better have Burn Heal!",
        "Hoo hah!", "Pokémon are for battling!", "Slowbro took a snooze...",
        "Shades of your journey await!", "You're 10,000 light-years from facing Brock!", "Hey! Wait! Don't go out!",
        "Hiya! I'm a Pokémon...", "What do you want?", "WHAT! This can't be!",
        "Mew!", "Be gone... Intruders...", "Dragonite, Hymer Beam.",
        "Spread the fun around.", "I bought an adorable doll with your money.", "What are you staring at?",
        "I just don't understand.", "Everyone is into Pokémon.", "I'm going to train 24 hours a day!",
        "I'm the real deal!", "With a jolt of electricity...", "For 10 years I chased Suicune.",
        "I am just so deeply moved!", "We have finally made it!", "...But selling Slowpoke Tails?",
        "Shaoooh!", "Gyaaas!", "you've taken your first step!",
        "I'm just the strongest there is right now.", "And confoundedly elegant!", "You guys need some imagination.",
        "You made a much bigger splash!", "You ended up giving me a thrill!", "So what am I talking about...",
        "I'm not buying any Dolls.", "Take your time and rest up!", "Have a blast, Pokémon Trainers!",
        "I got ashes in my eyelashes!", "You're sharp!", "Number of collisions: 5 times!",
        "Please! Help me out!", "I can't see Mirage Island today...", "Hyahhn!",
        "Shwahhn!", "Your will is overwhelming me!", "This is it! My trump card!",
        "Trying to monopolize Pokémon just isn't...", "See? Just as analyzed.", "Gagyagyaah!",
        "Gugyugubah!", "It's a ₽10 million fine if you're late!", "I'm going to get tougher...",
        "You'll never be able to stem the flow of time!", "Please come!", "Your team! I sense your strong aura!",
        "What do you think you're doing?!", "The ring is my rolling sea. ♪", "I was just thinking out loud.",
        "My code name, it is Looker.", "It's not possible that I lose!", "Knock it off!",
        "Bravo! Excellent!!", "I'll defeat the Champion.", "You're about to feel my rage!",
        "Nimbasa's Pokémon can dance a nimble bossa!", "Use Bug-type Pokémon!", "Stop!",
        "People call me Mr. Medal!", "Trainer, do your best, too!", "See who's stronger!",
        "Plasbad, for short!", "I won't allow anyone to stop me!", "I was expecting exactly that kind of move!",
        "Bazzazzazzash!", "Preeeeaah!", "Haaahraaan!",
        "We'll become friends. ♪", "I'll see you all later!", "These people have a few screws loose...",
        "I want to know what a \"Trainer\" is.", "When I lose, I go out in style!", "Let's give it all we've got!",
        "Fantastic! Just fantastic!", "Outstanding!", "Try as hard as possible!",
        "Stop right there!", "That really hit me right here...", "But this is adieu to you all.",
        "You're just too much, you know?", "Fool! You silly, unseeing child!", "Xsaaaaaah!",
        "Yvaaaaaar!", "I reached Festival Plaza Rank 100!",
    ];

    public override Control Build()
    {
        var festa = Data.Festa;
        var plaza = Ui.Section("Plaza",
            F.Row("Name", F.Text(() => Data.Festa.FestivalPlazaName, v => Data.Festa.FestivalPlazaName = v, 20, 240)),
            F.Row("Rank", F.Num(() => Data.Festa.FestaRank, v => Data.Festa.FestaRank = (ushort)v, 1, 999, 90)),
            F.Row("Festival Coins", Parts.MaxNum(F, () => Data.Festa.FestaCoins, v => Data.Festa.FestaCoins = (int)v, 9_999_999)),
            F.Row("Coins spent", F.Num(() => Data.GetRecord(CoinsUsedRecord), v => Data.SetRecord(CoinsUsedRecord, v), 0, 9_999_999, 120)),
            F.Label(() => $"{(long)Data.Festa.FestaCoins + Data.GetRecord(CoinsUsedRecord):N0} coins collected in all", "muted small"),
            F.Row("Started", Parts.When(F, () => Data.Festa.FestaDate ?? new DateTime(2000, 1, 1), v => Data.Festa.FestaDate = v)));
        var messages = Ui.Section("Your messages", Ui.Txt("Phrases you say to visitors, as message numbers.", "muted wrap"),
            Ui.V(8, MessageKinds.Select((k, i) => F.Row(k, F.Num(() => Data.Festa.GetFestaMessage(i), v => Data.Festa.SetFestaMessage(i, (ushort)v), 0, ushort.MaxValue, 100), labelWidth: 150))));
        var prizes = Ui.SectionWith("Rank prizes", Ui.Hz(6, Ui.Btn("All collected", () => Do(() => { for (int i = 0; i < Prizes.Length; i++) Data.Festa.SetFestaPrizeReceived(i, 2); }), null, "small"), Ui.Btn("All ready", () => Do(() => { for (int i = 0; i < Prizes.Length; i++) Data.Festa.SetFestaPrizeReceived(i, 1); }), null, "small")),
            Ui.V(8, Prizes.Select((p, i) => F.Row(p, F.Pick(PrizeStates, () => Math.Min(2, (int)Data.Festa.GetFestPrizeReceived(i)), v => Data.Festa.SetFestaPrizeReceived(i, (byte)v), 180), labelWidth: 200))));
        int Phrase(int row) => row == 0 ? RankPhrase : row - 1;
        var phraseItems = Enumerable.Range(0, Phrases.Length).Select(r => new FlagItem(r, r == 0 ? Phrases[^1] : Phrases[r - 1])).ToList();
        var phrases = Ui.Section("Phrases", Lists.Flags(F, phraseItems, r => Data.Festa.GetFestaPhraseUnlocked(Phrase(r)), (r, v) => Data.Festa.SetFestaPhraseUnlocked(Phrase(r), v), 380));
        var facilities = Enumerable.Range(0, (int)JoinFesta7.FestaFacilityCount).ToList();
        var facilityCard = Ui.Section("Facilities", Ui.Txt("The shops in your plaza and the person running each one.", "muted wrap"),
            Lists.MasterDetail(F, () => facilities, (f, i) => Ui.V(0, Ui.Txt($"Facility {i + 1}"), f.Label(() => Data.Festa.GetFestaFacility(i).OriginalTrainerName is { Length: > 0 } n ? n : "Nobody", "faint caption")),
                (f, i) => Ui.V(12, PropertyPanel.Build(f, () => Data.Festa.GetFestaFacility(i), null, 0, "", 170),
                    Ui.V(8, MessageKinds.Select((k, m) => f.Row(k, f.Num(() => Data.Festa.GetFestaFacility(i).GetMessage(m), v => Data.Festa.GetFestaFacility(i).SetMessage(m, (ushort)v), 0, ushort.MaxValue, 100), labelWidth: 170)))),
                180, 520, null, _facility, i => _facility = i));
        return Page(Parts.TrainerCards([plaza, messages], [prizes]), phrases, facilityCard, Data is SAV7USUM ? Agency() : null);
    }

    /// <summary>The Battle Agency in Ultra Sun and Ultra Moon.</summary>
    private Control Agency()
    {
        const int Grade = 0x6C55C, Defeated = 0x6C558, Chosen = 0x6C55E, Trainers = 0x6C56C;
        ushort U16(int at) => ReadUInt16LittleEndian(Data.Data[at..]);
        void SetU16(int at, int v) => WriteUInt16LittleEndian(Data.Data[at..], (ushort)v);
        PKM[] Team() => [Data.GetStoredSlot(Data.Data[0x6C200..]), Data.GetPartySlot(Data.Data[0x6C2E8..]), Data.GetPartySlot(Data.Data[0x6C420..])];
        var team = Ui.V(8, Enumerable.Range(0, 3).Select(n => (Control)Ui.Row("*,Auto", 8,
            F.Track(new ContentControl(), c => { var pk = Team()[n]; c.Content = pk.Species == 0 ? Ui.Txt("Empty", "faint") : Parts.Mon(pk.Species, pk.Form, pk.IsShiny, EntityContext.Gen7, pk.Nickname, $"Level {pk.CurrentLevel}"); }),
            F.When(Ui.Btn("Open", () => Files.OpenPokemon(Team()[n].Clone()).Forget(), "pencil", "small").Named($"Open agency Pokémon {n + 1}"), () => Team()[n].Species != 0))));
        return Ui.Section("Battle Agency",
            F.Row("Grade", F.Num(() => (U16(Grade) >> 6) & 0x3F, v => SetU16(Grade, (U16(Grade) & ~(0x3F << 6)) | ((v & 0x3F) << 6)), 0, 63, 80)),
            F.Row("Wins in a row", F.Num(() => (U16(Grade) >> 12) & 0xF, v => SetU16(Grade, (U16(Grade) & 0x0FFF) | ((v & 0xF) << 12)), 0, 15, 80)),
            F.Row("Pokémon defeated", F.Num(() => U16(Defeated), v => SetU16(Defeated, v), 0, ushort.MaxValue, 100)),
            F.Row("Rental chosen", F.Toggle(null, () => Data.GetFlag(Chosen, 1), v => Data.SetFlag(Chosen, 1, v))),
            Ui.Cols(3, 8, Enumerable.Range(0, 3).Select(i => F.Row($"Trainer {i + 1}", F.Num(() => U16(Trainers + (0x14 * i)), v => SetU16(Trainers + (0x14 * i), v), 0, ushort.MaxValue, 90), labelWidth: 70))),
            Ui.Txt("Pokémon on the current team", "muted"), team);
    }
}

/// <summary>How many of each Pokémon you caught and sent to the Professor (Let's Go Pikachu and Eevee).</summary>
public sealed class Captures7b : SaveEditor<SAV7b>
{
    public override Control Build()
    {
        var species = GameInfo.FilteredSources.Species.Where(s => s.Value is >= 1 and (<= 151 or 808 or 809)).OrderBy(s => s.Value).ToList();
        CaptureRecords C() => Data.Blocks.Captured;
        var totals = Ui.Section("Totals",
            F.Row("Caught", F.Num(() => (decimal)C().TotalCaptured, v => { var c = C(); c.TotalCaptured = (uint)v; }, 0, uint.MaxValue, 140)),
            F.Row("Sent to the Professor", F.Num(() => (decimal)C().TotalTransferred, v => { var c = C(); c.TotalTransferred = (uint)v; }, 0, uint.MaxValue, 140)),
            Ui.Wrap(6, Ui.Btn("Add up the totals", () => Do(() => { var c = C(); c.TotalCaptured = c.CalculateTotalCaptured(); c.TotalTransferred = c.CalculateTotalTransferred(); }), "calculator", "small"),
                Ui.Btn("Set every Pokémon you've seen to 999", () => Do(() => { var c = C(); c.SetAllCaptured(999, Data.Blocks.Zukan); c.SetAllTransferred(999, Data.Blocks.Zukan); c.TotalCaptured = c.CalculateTotalCaptured(); c.TotalTransferred = c.CalculateTotalTransferred(); }), "sparkles", "small").Id("captures-all")));
        var search = new TextBox { PlaceholderText = "Filter Pokémon" };
        IReadOnlyList<ComboItem> shown = species;
        search.TextChanged += (_, _) => { var q = Picker.Fold(search.Text ?? ""); shown = q.Length == 0 ? species : [.. species.Where(s => Picker.Fold(s.Text).Contains(q))]; F.Refresh(); };
        return Page(Parts.TrainerCards([totals], []), Ui.Section("Each Pokémon", search, Lists.Table<ComboItem>(F, () => shown, 560,
            new("Pokémon", "*", (_, s) => Parts.Mon((ushort)s.Value, 0, false, EntityContext.Gen7b, s.Text)),
            new("Caught", "130", (rf, s) => rf.Num(() => (decimal)C().GetCapturedCount((ushort)s.Value), v => { var c = C(); c.SetCapturedCount((ushort)s.Value, (uint)v); }, 0, 9999).Cls("compact").Named($"{s.Text} caught")),
            new("Sent", "130", (rf, s) => rf.Num(() => (decimal)C().GetTransferredCount((ushort)s.Value), v => { var c = C(); c.SetTransferredCount((ushort)s.Value, (uint)v); }, 0, 9999).Cls("compact").Named($"{s.Text} sent")))));
    }
}

/// <summary>Story flags and values grouped the way Let's Go keeps them.</summary>
public sealed class Events7b : SaveEditor<SAV7b>
{
    private sealed record Item(int Raw, string Name, EventVarType Type, IReadOnlyList<ComboItem> Options);

    public override Control Build()
    {
        var block = Data.Blocks.EventWork;
        var work = GameLanguage.GetStrings("gg", GameInfo.CurrentLanguage, "const");
        var flag = GameLanguage.GetStrings("gg", GameInfo.CurrentLanguage, "flags");
        var editor = new SplitEventEditor<int>(block, work, flag);
        var flags = editor.Flag.SelectMany(g => g.Vars).Select(v => new Item(v.RawIndex, $"{v.Name}", v.Type, [])).ToList();
        var values = editor.Work.SelectMany(g => g.Vars.OfType<EventWork<int>>()).Select(v => new Item(v.RawIndex, v.Name, v.Type,
            [.. v.Options.Where(o => !o.Custom).Select(o => new ComboItem(o.Text, o.Value))])).ToList();
        var named = flags.Select(f => f.Raw).ToHashSet();
        var flagItems = flags.Select(f => new FlagItem(f.Raw, $"{f.Name} ({Loc.Words(f.Type.ToString())})", null, Mark.None, f.Raw.ToString())).ToList();
        var allFlags = Enumerable.Range(0, block.CountFlag).Select(i => new FlagItem(i, named.Contains(i) ? flagItems.First(f => f.Index == i).Name : $"Flag {i}", null, Mark.None, i.ToString())).ToList();
        bool everything = false;
        var more = new Switch { Content = "Include unnamed" };
        more.IsCheckedChanged += (_, _) => { everything = more.IsChecked == true; F.Refresh(); };
        var flagList = Lists.Flags(F, () => everything ? allFlags : flagItems, block.GetFlag, (i, v) => block.SetFlag(i, v), double.NaN, more);
        var valueSearch = new TextBox { PlaceholderText = "Filter values" };
        IReadOnlyList<Item> shown = values;
        valueSearch.TextChanged += (_, _) => { var q = Picker.Fold(valueSearch.Text ?? ""); shown = q.Length == 0 ? values : [.. values.Where(v => Picker.Fold(v.Name).Contains(q))]; F.Refresh(); };
        var valueTable = Lists.Table<Item>(F, () => shown, double.NaN,
            new("No.", "60", (_, v) => Ui.Txt(v.Raw.ToString(), "faint num")),
            new("Name", "*", (_, v) => Ui.Txt(v.Name).Also(t => t.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis)),
            new("Meaning", "240", (rf, v) => v.Options.Count == 0 ? Ui.Txt("", "faint") : rf.Pick(v.Options, () => v.Options.Any(o => o.Value == block.GetWork(v.Raw)) ? block.GetWork(v.Raw) : int.MinValue, n => { if (n != int.MinValue) block.SetWork(v.Raw, n); })),
            new("Value", "110", (rf, v) => rf.Num(() => block.GetWork(v.Raw), n => block.SetWork(v.Raw, n), int.MinValue, int.MaxValue).Cls("compact").Named(v.Name)));
        var pages = new Control[] { flagList, Ui.G("*", "Auto,*", valueSearch.Pad(0, 0, 0, 10).At(0), valueTable.At(1)) };
        var tabs = new Avalonia.Controls.Primitives.TabStrip { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        foreach (var t in new[] { "Flags", "Values" }) tabs.Items.Add(new Avalonia.Controls.Primitives.TabStripItem { Content = t, MinWidth = 110 });
        var host = new Panel { Children = { pages[0], pages[1] } };
        void Show() { for (int i = 0; i < pages.Length; i++) pages[i].IsVisible = i == Math.Max(0, tabs.SelectedIndex); }
        tabs.SelectedIndex = 0;
        tabs.SelectionChanged += (_, _) => Show();
        Show();
        return Ui.G("*", "Auto,*", tabs.Pad(20, 4, 20, 14).At(0), host.Pad(20, 0, 20, 20).At(1));
    }
}
