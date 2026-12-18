using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;
using SkiaSharp;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Hexify.Editors.Gen5;

/// <summary>Places you can fly to, the Key System and the roaming legendaries (Black, White, Black 2 and White 2).</summary>
public sealed class Progress5 : SaveEditor<SAV5>
{
    private static readonly (string Name, int Bit)[] FlyBW =
    [
        ("Nuvema Town", 0), ("Accumula Town", 1), ("Striaton City", 2), ("Nacrene City", 3), ("Castelia City", 4), ("Nimbasa City", 5), ("Driftveil City", 6), ("Mistralton City", 7),
        ("Icirrus City", 8), ("Opelucid City", 9), ("Victory Road", 15), ("Pokémon League", 11), ("Lacunosa Town", 10), ("Undella Town", 13), ("Black City or White Forest", 12), ("Unity Tower", 14),
    ];
    private static readonly (string Name, int Bit)[] FlyB2W2 =
    [
        ("Aspertia City", 24), ("Floccesy Town", 27), ("Virbank City", 25), ("Nuvema Town", 8), ("Accumula Town", 9), ("Striaton City", 10), ("Nacrene City", 11), ("Castelia City", 12),
        ("Nimbasa City", 13), ("Driftveil City", 14), ("Mistralton City", 15), ("Icirrus City", 16), ("Opelucid City", 17), ("Lacunosa Town", 18), ("Undella Town", 21), ("Black City or White Forest", 20),
        ("Lentimas Town", 28), ("Humilau City", 26), ("Victory Road", 66), ("Pokémon League", 19), ("Pokéstar Studios", 5), ("Join Avenue", 6), ("Pokémon World Tournament", 7), ("Unity Tower", 22),
    ];

    public override Control Build()
    {
        var s = Data;
        bool bw = s is SAV5BW;
        int fly = bw ? 0x204B2 : 0x20392;
        var dest = bw ? FlyBW : FlyB2W2;
        bool Get(int bit) => (s.Data[fly + (bit >> 3)] & (1 << (bit & 7))) != 0;
        void Set(int bit, bool v) { ref var b = ref s.Data[fly + (bit >> 3)]; b = (byte)(v ? b | (1 << (bit & 7)) : b & ~(1 << (bit & 7))); }
        var travel = Ui.Section("Fly destinations", Ui.Txt("Towns you can fly to.", "muted wrap"), Lists.Flags(F, [.. dest.Select(d => new FlagItem(d.Bit, d.Name))], Get, Set, 380));
        return Page(Parts.TrainerCards([travel], [Keys(), Roamers()]));
    }

    private Control? Keys()
    {
        if (Data is not SAV5B2W2 b2)
            return null;
        var k = b2.Keys;
        var kinds = Enum.GetValues<KeyType5>();
        string Name(KeyType5 t) => t switch { KeyType5.Easy => "Easy Key", KeyType5.Challenge => "Challenge Key", KeyType5.City => "City Key", KeyType5.Iron => "Iron Key", _ => "Iceberg Key" };
        string Unlocks(KeyType5 t) => t switch { KeyType5.Easy => "Easy Mode", KeyType5.Challenge => "Challenge Mode", KeyType5.City => "the other city", KeyType5.Iron => "the Iron Chamber", _ => "the Iceberg Chamber" };
        return Ui.SectionWith("Key System", Ui.Btn("Everything", () => Do(() => { foreach (var t in kinds) { b2.Keys.SetIsKeyObtained(t, true); b2.Keys.SetIsKeyUnlocked(t, true); } }), "key-round", "small").Id("keys5-all"),
            Ui.Txt("Keys unlock difficulty modes, the other version's city and the legendary chambers.", "muted wrap"),
            Ui.V(8, kinds.Select(t => F.Row(Name(t), Ui.Hz(14, F.Check("Have it", () => b2.Keys.GetIsKeyObtained(t), v => b2.Keys.SetIsKeyObtained(t, v)), F.Check($"Unlocked {Unlocks(t)}", () => b2.Keys.GetIsKeyUnlocked(t), v => b2.Keys.SetIsKeyUnlocked(t, v))), labelWidth: 120))),
            F.Row("Difficulty", F.PickEnum(() => b2.Keys.ActiveDifficulty, v => b2.Keys.ActiveDifficulty = v, 200)),
            F.Row("City", F.PickEnum(() => b2.Keys.ActiveCity, v => b2.Keys.ActiveCity = v, 200)),
            F.Row("Chamber", F.PickEnum(() => b2.Keys.ActiveChamber, v => b2.Keys.ActiveChamber = v, 200)));
    }

    private Control? Roamers()
    {
        if (Data is not SAV5BW bw)
            return null;
        ComboItem[] states = [new("Not roaming yet", 0), new("Roaming", 1), new("Defeated", 2), new("Caught", 3)];
        ComboItem[] story = [new("Not happened", 0), new("Go to the house on Route 7", 1), new("Finished", 3)];
        void SetState(int i, int v)
        {
            var e = bw.Encount;
            int was = e.GetRoamerState(i);
            if (was == v) return;
            e.SetRoamerState(i, (byte)v);
            if (was != 1) return;
            (i == 0 ? e.Roamer1 : e.Roamer2).Clear(); // it stops roaming
            e.SetRoamerState2C(i, 0);
        }
        string[] names = [GameInfo.Strings.Species[642], GameInfo.Strings.Species[641]];
        var cache = new Dictionary<int, IReadOnlyList<ComboItem>>();
        IReadOnlyList<ComboItem> Choices(int now) => cache.TryGetValue(now, out var list) ? list : cache[now] =
            [.. states.Where(v => v.Value >= 2 || v.Value == now), .. now > 3 ? [new ComboItem($"Unknown ({now})", now)] : Array.Empty<ComboItem>()];
        return Ui.Section("Roaming legendaries",
            // Only defeated and caught can be chosen; roaming needs data the game makes when the event happens.
            Ui.V(8, Enumerable.Range(0, 2).Select(i => F.Row(names[i], F.Pick(() => Choices(bw.Encount.GetRoamerState(i)), () => bw.Encount.GetRoamerState(i), v => SetState(i, v), null, false, 230), labelWidth: 120))),
            F.Row("Story event", F.Pick(story, () => bw.EventWork.GetWorkRoamer(), v => bw.EventWork.SetWorkRoamer((ushort)v), null, false, 230), tip: "To catch the roaming Pokémon again, set this to the house on Route 7 and visit the old couple", labelWidth: 120),
            F.Row("Liberty Pass", F.Toggle(null, () => bw.Misc.IsLibertyTicketActivated, v => { if (v != bw.Misc.IsLibertyTicketActivated) bw.Misc.IsLibertyTicketActivated = v; }), tip: "Lets you visit Liberty Garden for Victini", labelWidth: 120));
    }
}

/// <summary>Battle Subway streaks (Generation 5).</summary>
public sealed class Subway5 : SaveEditor<SAV5>
{
    public override Control Build()
    {
        var sw = Data.BattleSubway;
        var play = Data.BattleSubwayPlay;
        return Page(Parts.TrainerCards(
            [Ui.Section("Battle Subway", F.Row("Battle Points", Parts.MaxNum(F, () => sw.BP, v => sw.BP = (int)v, 9999)),
                F.Row("Current line", F.Num(() => play.CurrentType, v => play.CurrentType = v, 0, 255, 80)), F.Row("Current battle", F.Num(() => play.CurrentBattle, v => play.CurrentBattle = v, 0, 255, 80)))],
            [Ui.Section("Streaks and flags", Ui.Txt("Past streaks count battles in the trip in progress; records are the best ever.", "muted wrap"), PropertyPanel.Build(F, () => Data.BattleSubway, null, 0, "", 200))]));
    }
}

/// <summary>The Entralink, Pass Powers and Funfest Missions (Generation 5).</summary>
public sealed class Entralink5Editor : SaveEditor<SAV5>
{
    private static int _mission;

    public override Control Build()
    {
        var e = Data.Entralink;
        var levels = Ui.Section("Entralink", F.Row("White Forest level", F.Num(() => e.WhiteForestLevel, v => e.WhiteForestLevel = (ushort)v, 0, 999, 90)), F.Row("Black City level", F.Num(() => e.BlackCityLevel, v => e.BlackCityLevel = (ushort)v, 0, 999, 90)),
            e is Entralink5BW bw ? F.Row("Missions done", F.Num(() => bw.MissionsComplete, v => bw.MissionsComplete = (byte)v, 0, 255, 90)) : null);
        if (Data is not SAV5B2W2 b2 || e is not Entralink5B2W2 e2)
            return Page(levels);
        var powers = Enum.GetValues<PassPower5>().Select(p => new ComboItem(Loc.Enum(p), (int)p)).ToList();
        var pass = Ui.Section("Pass Powers", F.Row("First", F.Pick(powers, () => e2.PassPower1, v => e2.PassPower1 = (byte)v, width: 240)), F.Row("Second", F.Pick(powers, () => e2.PassPower2, v => e2.PassPower2 = (byte)v, width: 240)), F.Row("Third", F.Pick(powers, () => e2.PassPower3, v => e2.PassPower3 = (byte)v, width: 240)));
        var festa = b2.Festa;
        var stats = Ui.Section("Funfest", F.Row("Hosted", F.Num(() => festa.Hosted, v => festa.Hosted = (ushort)v, 0, FestaBlock5.MaxScore, 90)), F.Row("Joined", F.Num(() => festa.Participated, v => festa.Participated = (ushort)v, 0, FestaBlock5.MaxScore, 90)),
            F.Row("Completed", F.Num(() => festa.Completed, v => festa.Completed = (ushort)v, 0, FestaBlock5.MaxScore, 90)), F.Row("Top scores", F.Num(() => festa.TopScores, v => festa.TopScores = (ushort)v, 0, FestaBlock5.MaxScore, 90)),
            F.Row("Most players", F.Num(() => festa.Participants, v => festa.Participants = (byte)v, 0, 255, 90)),
            F.Row("White Forest points", F.Num(() => festa.WhiteEXP, v => festa.WhiteEXP = (byte)v, 0, 255, 90), tip: "Experience towards the next White Forest level"),
            F.Row("Black City points", F.Num(() => festa.BlackEXP, v => festa.BlackEXP = (byte)v, 0, 255, 90), tip: "Experience towards the next Black City level"));
        var missions = Enum.GetValues<Funfest5Mission>().Where(m => (int)m <= FestaBlock5.MaxMissionIndex).ToList();
        ComboItem[] ranks = [new("Lv. 1", 0), new("Lv. 2", 1), new("Lv. 3", 2), new("Lv. 3, best", 3), new("Not played", 7)];
        Control Mission(Form f, Funfest5Mission m)
        {
            int i = (int)m;
            Funfest5Score Score() => b2.Festa.GetMissionRecord(i);
            void Set(Func<Funfest5Score, Funfest5Score> change) => b2.Festa.SetMissionRecord(i, change(Score()));
            return Ui.V(10, Ui.Txt(Loc.Enum(m), "h3"), f.Label(() => b2.Festa.IsFunfestMissionUnlocked(i) ? "Unlocked" : "Locked", "muted"),
                f.Row("Best score", f.Num(() => Score().Score, v => Set(s => new Funfest5Score(s.Total, v, s.Level, s.IsNew)), 0, FestaBlock5.MaxScore, 100)),
                f.Row("Best total", f.Num(() => Score().Total, v => Set(s => new Funfest5Score(v, s.Score, s.Level, s.IsNew)), 0, FestaBlock5.MaxScore, 100)),
                f.Row("Level", f.Pick(ranks, () => Score().Level, v => Set(s => new Funfest5Score(s.Total, s.Score, v, s.IsNew)), width: 160)),
                f.Row("New", f.Toggle(null, () => Score().IsNew, v => Set(s => new Funfest5Score(s.Total, s.Score, s.Level, v)))));
        }
        var list = Ui.SectionWith("Funfest Missions", Ui.Btn("Unlock every mission", () => Do(b2.Festa.UnlockAllFunfestMissions), "lock-open", "small").Id("festa-all"),
            Lists.MasterDetail(F, () => missions, (f, m) => Ui.Txt(Loc.Enum(m)), Mission, 260, 420, null, _mission, m => _mission = (int)m));
        return Page(Parts.TrainerCards([levels, pass], [stats]), list);
    }
}

/// <summary>Pokémon in the Entree Forest from the Dream World (Generation 5).</summary>
public sealed class Forest5 : SaveEditor<SAV5>
{
    private static int _open;
    private EntreeForest? _copy;

    // The forest is encrypted. Read from a decrypted copy; change the save by decrypting, editing and encrypting again.
    private EntreeForest View()
    {
        if (_copy is null) { _copy = new EntreeForest(Data, Data.EntreeForest.Data.ToArray()); _copy.StartAccess(); }
        return _copy;
    }
    private void Change(Action<EntreeForest> change) { var f = Data.EntreeForest; f.StartAccess(); change(f); f.EndAccess(); _copy = null; }

    public override Control Build()
    {
        F.OnRefresh(() => _copy = null);
        var slots = Enumerable.Range(0, View().Slots.Length).ToList();
        EntreeSlot Slot(int i) => View().Slots[i];
        string Area(int i) => Loc.Words(Slot(i).Area.ToString().Replace(", ", " "));
        string Label(int i) => Slot(i).Species is var sp && sp != 0 && sp < GameInfo.Strings.Species.Count ? GameInfo.Strings.Species[sp] : "Empty";
        var animations = Enum.GetValues<EntreeForestAnimation>().Distinct().Select(a => new ComboItem(Loc.Words(a.ToString()), (int)a)).ToList();
        Control Detail(Form f, int i) => Ui.Section($"Slot {i + 1}", Ui.Txt(Area(i), "muted"),
            Ui.Row("Auto,*", 16, Parts.Live(f, () => (Slot(i).Species, Slot(i).Form, Slot(i).Gender, false), EntityContext.Gen5, 96, 80).Top(), Ui.V(10,
                f.Row("Pokémon", Parts.Species(f, () => Slot(i).Species, v => Change(x => { var s = x.Slots[i]; s.Species = (ushort)v; s.Form = 0; var pi = PersonalTable.B2W2[v]; s.Gender = pi.Genderless ? (byte)2 : pi.OnlyFemale ? (byte)1 : (byte)0; }), EntityContext.Gen5)),
                Parts.FormRow(f, () => Slot(i).Species, () => Slot(i).Form, v => Change(x => x.Slots[i].Form = v), EntityContext.Gen5),
                f.Row("Gender", Views.Entity.MainTab.GenderPicker(f, () => Slot(i).Gender, v => Change(x => x.Slots[i].Gender = v), () => PersonalTable.B2W2[Slot(i).Species])),
                f.Row("Move", Parts.Move(f, () => Slot(i).Move, v => Change(x => x.Slots[i].Move = (ushort)v), EntityContext.Gen5)),
                f.Row("Animation", f.Pick(animations, () => (int)Slot(i).Animation, v => Change(x => x.Slots[i].Animation = (EntreeForestAnimation)v), width: 200)),
                Ui.Btn("Remove", () => f.Set(() => Change(x => x.Slots[i].Delete())), "trash-2", "small").Left())));
        var actions = Ui.Wrap(8,
            Ui.Btn("Fill with random Dream World Pokémon", () => { Do(Randomize); Dialogs.Toast("Filled the forest", "trees"); }, "shuffle", "small").Id("forest5-random"),
            Ui.Btn("Unlock every area", () => Do(() => Change(x => x.UnlockAllAreas())), "lock-open", "small"),
            Ui.Btn("Empty the forest", () => Do(() => Change(x => x.DeleteAll())), "trash-2", "small"));
        var unlocks = Ui.Section("Areas", F.Row("Areas open", F.Num(() => View().Unlock38Areas + 2, v => Change(x => x.Unlock38Areas = v - 2), 2, 8, 80), tip: "The first two are always open"),
            F.Row("Ninth area", F.Toggle(null, () => View().Unlock9thArea, v => Change(x => x.Unlock9thArea = v))));
        Control? city = Data is not SAV5BW bw ? null : Ui.Section("Black City or White Forest", Ui.Txt("The town at the end of Route 14 can be exported and shared with another game.", "muted wrap"),
            Parts.Transfer(F, "Forest City", "fc5", () => bw.Forest.ForestCity.ToArray(), d => { if (d.Length != WhiteBlack5BW.ForestCitySize) return false; bw.SetData(bw.Forest.ForestCity.Span, d); return true; }));
        return Page(Parts.TrainerCards([unlocks], [Ui.Section("Quick actions", actions), city]),
            Ui.Section("Entree Forest", Lists.MasterDetail(F, () => slots, (f, i) => Ui.V(0, f.Label(() => Label(i)), Ui.Txt(Area(i), "faint caption")), Detail, 260, 560, null, _open, i => _open = i)));
    }

    private void Randomize()
    {
        var source = Encounters5Dream.GetAll(Data is SAV5BW);
        var rnd = Util.Rand;
        Change(forest =>
        {
            foreach (var s in forest.Slots)
            {
                if (source.Count == 0) source = Encounters5Dream.GetAll(Data is SAV5BW);
                var pick = source[rnd.Next(source.Count)];
                source.Remove(pick);
                s.Species = pick.Species;
                s.Form = pick.Form;
                s.Gender = !((IFixedGender)pick).IsFixedGender ? PersonalTable.B2W2[pick.Species].RandomGender() : pick.Gender;
                ReadOnlySpan<ushort> moves = pick.Moves;
                var count = moves.Length - moves.Count<ushort>(0);
                s.Move = count == 0 ? (ushort)0 : moves[rnd.Next(count)];
            }
            forest.UnlockAllAreas();
        });
    }
}

/// <summary>Musical props and the downloaded musical (Generation 5).</summary>
public sealed class Musical5Editor : SaveEditor<SAV5>
{
    public override Control Build()
    {
        var m = Data.Musical;
        var names = Util.GetStringList("props", GameInfo.CurrentLanguage);
        var props = names.Select((n, i) => new FlagItem(i, n.Length == 0 ? $"Prop {i}" : n)).ToList();
        return Page(Parts.TrainerCards(
            [Ui.SectionWith("Props", Ui.Btn("Every prop", () => Do(m.UnlockAllMusicalProps), "sparkles", "small").Id("musical-all"), Lists.Flags(F, props, m.GetHasProp, (i, v) => m.SetHasProp(i, v), 460))],
            [Ui.Section("Downloaded musical", F.Row("Name", F.Text(() => m.MusicalName, v => m.MusicalName = v, Musical5.MusicalNameMaxLength, 220)),
                F.Row("Available", F.Toggle(null, () => m.IsAvailableMusicalDLC, v => m.IsAvailableMusicalDLC = v)),
                Parts.Transfer(F, "musical", MusicalShow5.Extension, () => Data.MusicalDownloadData.ToArray(), d =>
                {
                    var size = Data is SAV5B2W2 ? MusicalShow5.SIZE_B2W2 : MusicalShow5.SIZE_BW;
                    if (d.Length != size && d.Length != 0x17D78) return false;
                    if (d.Length != size) Array.Resize(ref d, size);
                    Data.SetMusical(d);
                    return true;
                }))]));
    }
}

/// <summary>Every counter the game keeps (Generation 5).</summary>
public sealed class Records5 : SaveEditor<SAV5>
{
    // The records are encrypted; read a copy, and encrypt again after a change.
    private Record5 Copy() => new(Data, Data.Records.Data.ToArray());
    private void Write(Action<Record5> change) { var r = Data.Records; change(r); r.EndAccess(); }

    public override Control Build()
    {
        var rows = Enumerable.Range(0, Record5.Record32 + Record5.Record16).ToList();
        string Name(int i) => i < Record5.Record32 ? $"Record {i}" : $"Record {i - Record5.Record32} (small)";
        var table = Lists.Table<int>(F, () => rows, 560,
            new("Record", "*", (_, i) => Ui.Txt(Name(i))),
            new("Value", "150", (rf, i) => i < Record5.Record32
                ? rf.Num(() => (decimal)Copy().GetRecord32(i), v => Write(r => r.SetRecord32(i, (uint)v)), 0, Record5.Max32).Cls("compact").Named(Name(i))
                : rf.Num(() => Copy().GetRecord16(i - Record5.Record32), v => Write(r => r.SetRecord16(i - Record5.Record32, (ushort)v)), 0, Record5.Max16).Cls("compact").Named(Name(i))));
        return Page(Ui.Section("Records", Ui.Txt("Counters such as steps, battles and trades. They are numbered as in the game's data.", "muted wrap"), table));
    }
}

/// <summary>Downloaded extras: C-Gear and Pokédex skins, battle videos, musicals, the PWT and Pokéstar Studios (Generation 5).</summary>
public sealed class Downloads5 : SaveEditor<SAV5>
{
    public override Control Build()
    {
        var s = Data;
        var cgear = Ui.Section("C-Gear skin",
            F.Track(new ContentControl(), c => c.Content = CGearPicture()),
            Ui.Wrap(6, Ui.Btn("Import picture…", () => ImportCGearPng().Forget(), "image", "small"), F.EnabledWhen(Ui.Btn("Export picture…", () => ExportCGearPng().Forget(), "file-down", "small"), () => Data.CGearSkinData.Span.ContainsAnyExcept<byte>(0)),
                Parts.Transfer(F, "C-Gear skin", s is SAV5BW ? CGearBackgroundBW.Extension : CGearBackgroundB2W2.Extension, () => s.CGearSkinData.ToArray(), ImportCGearFile)),
            Ui.Txt($"Pictures must be {CGearBackground.Width} by {CGearBackground.Height} pixels and use few enough colours to fit the skin's tiles.", "faint small wrap"));
        var dex = Ui.Section("Pokédex skin", F.Row("In use", F.Label(() => s.IsAvailablePokedexSkin ? "Yes" : "No")),
            Parts.Transfer(F, "Pokédex skin", PokeDexSkin5.Extension, () => s.PokedexSkinData.ToArray(), d =>
            {
                if (d.Length != s.PokedexSkinData.Length && d.Length != 0x6200) return false;
                if (d.Length != s.PokedexSkinData.Length) Array.Resize(ref d, s.PokedexSkinData.Length);
                s.SetPokeDexSkin(d);
                return true;
            }));
        string[] videoNames = ["Your video", "Downloaded video 1", "Downloaded video 2", "Downloaded video 3"];
        var videos = Ui.Section("Battle videos", Ui.V(10, Enumerable.Range(0, 4).Select(i => (Control)F.Row(videoNames[i], Ui.V(6,
            F.Label(() => new BattleVideo5(s.GetBattleVideo(i).ToArray()) is var v && !v.IsUninitialized ? v.GetTrainerNames() : "Empty", "muted"),
            Parts.Transfer(F, $"battle video {i + 1}", BattleVideo5.Extension, () => s.GetBattleVideo(i).ToArray(), d =>
            {
                if (d.Length != BattleVideo5.SIZE) return false;
                var video = new BattleVideo5(d) { IsDecrypted = BattleVideo5.GetIsDecrypted(d) };
                video.Encrypt();
                if (!video.IsUninitialized) video.RefreshChecksums();
                s.SetBattleVideo(i, d);
                return true;
            })), labelWidth: 150))));
        var links = Ui.Section("Memory Link", Ui.Txt("Memories carried over from Black or White into Black 2 or White 2.", "muted wrap"),
            F.Row("First", Parts.Transfer(F, "Memory Link 1", "ml5", () => s.Link1Data.ToArray(), d => { if (d.Length != s.Link1Data.Length) return false; s.SetLink1Data(d); return true; })),
            F.Row("Second", Parts.Transfer(F, "Memory Link 2", "ml5", () => s.Link2Data.ToArray(), d => { if (d.Length != s.Link2Data.Length) return false; s.SetLink2Data(d); return true; })),
            F.Row("Battle test", Parts.Transfer(F, "battle test", BattleTest5.Extension, () => s.BattleTest.ToArray(), d =>
            {
                if (d.Length != BattleTest5.SIZE) return false;
                var test = new BattleTest5(d);
                if (!test.IsUninitialized) { test.Magic = BattleTest5.Sentinel; test.RefreshChecksums(); }
                s.SetBattleTest(d);
                return true;
            })));
        Control? extra = null;
        if (s is SAV5B2W2 b2)
        {
            var pwt = Ui.Section("Pokémon World Tournament downloads", Ui.V(10, Enumerable.Range(0, SAV5B2W2.PWTCount).Select(i => (Control)F.Row($"Tournament {i + 1}", Ui.V(6,
                F.Label(() => new WorldTournament5(b2.GetPWT(i).ToArray()) is var w && w.Name is { Length: > 0 } n ? n : "Empty", "muted"),
                Parts.Transfer(F, $"PWT {i + 1}", WorldTournament5.Extension, () => b2.GetPWT(i).ToArray(), d =>
                {
                    if (d.Length != WorldTournament5.SIZE && d.Length != 0x1314) return false;
                    if (d.Length != WorldTournament5.SIZE) Array.Resize(ref d, WorldTournament5.SIZE);
                    b2.SetPWT(i, d);
                    return true;
                })), labelWidth: 120))));
            var movies = Ui.Section("Pokéstar Studios movies", Ui.V(10, Enumerable.Range(0, SAV5B2W2.PokestarCount).Select(i => (Control)F.Row($"Movie {i + 1}", Ui.V(6,
                F.Label(() => new PokestarMovie5(b2.GetPokestarMovie(i).ToArray()).Name is { Length: > 0 } n ? n : "Empty", "muted"),
                Parts.Transfer(F, $"movie {i + 1}", PokestarMovie5.Extension, () => b2.GetPokestarMovie(i).ToArray(), d => { if (d.Length != PokestarMovie5.SIZE) return false; b2.SetPokestarMovie(i, d); return true; })), labelWidth: 100))));
            extra = AdaptiveGrid.Create(520, 2, [pwt, movies], balance: true);
        }
        return Page(Parts.TrainerCards([cgear, dex], [videos, links]), extra);
    }

    private CGearBackground Background(Memory<byte> data) => Data is SAV5BW ? new CGearBackgroundBW(data) : new CGearBackgroundB2W2(data);

    private Control CGearPicture()
    {
        var bg = Background(Data.CGearSkinData.ToArray());
        if (!Data.CGearSkinData.Span.ContainsAnyExcept<byte>(0))
            return Ui.Txt("No skin yet.", "muted");
        byte[] pixels;
        try { pixels = bg.GetImageData(); }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException)
        {
            return Ui.Txt("This skin is damaged and can't be shown. Importing a picture replaces it.", "warn wrap");
        }
        var bmp = SpriteStore.FromBgra(pixels, CGearBackground.Width, CGearBackground.Height);
        return new Border { Child = Ui.Img(bmp, CGearBackground.Width, CGearBackground.Height) }.Cls("inset").Left();
    }

    private bool ImportCGearFile(byte[] data)
    {
        if (data.Length != CGearBackground.SIZE)
            return false;
        var temp = Background(data);
        Data.SetCGearSkin(temp.Data);
        return true;
    }

    private async Task ExportCGearPng()
    {
        byte[] pixels;
        try { pixels = Background(Data.CGearSkinData.ToArray()).GetImageData(); }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException)
        {
            await Dialogs.Error("This skin is damaged", "It can't be turned into a picture. Export… saves its raw data instead.");
            return;
        }
        var bmp = SpriteStore.FromBgra(pixels, CGearBackground.Width, CGearBackground.Height);
        using var ms = new MemoryStream();
        bmp.Save(ms, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        await Files.SaveBytes("Export C-Gear skin", "C-Gear skin.png", "png", ms.ToArray());
    }

    private async Task ImportCGearPng()
    {
        if (await Files.PickFile("Import C-Gear picture") is not { } path)
            return;
        using var decoded = SKBitmap.Decode(path);
        if (decoded is null || decoded.Width != CGearBackground.Width || decoded.Height != CGearBackground.Height)
        {
            await Dialogs.Error("That picture doesn't fit", $"C-Gear skins are {CGearBackground.Width} by {CGearBackground.Height} pixels.");
            return;
        }
        using var bgra = decoded.Copy(SKColorType.Bgra8888) ?? decoded;
        var pixels = bgra.Bytes;
        var bg = Background(new byte[CGearBackground.SIZE]);
        TiledImageStat? result = null;
        string? problem = null;
        try { result = bg.SetImageData(pixels); }
        catch (ArgumentException ex) { problem = ex.Message; }
        if (problem is not null)
        {
            await Dialogs.Error("That picture can't be used as a skin", problem);
            return;
        }
        Do(() => Data.SetCGearSkin(bg.Data));
        Dialogs.Toast(result is { } r ? $"Imported the skin ({r})" : "Imported the skin", "image");
    }
}

/// <summary>The Pokémon Global Link: what was sent to the Dream World and what came back (Generation 5).</summary>
public sealed class GlobalLink5Editor : SaveEditor<SAV5>
{
    public override Control Build()
    {
        var g = Data.GlobalLink;
        var items = Enumerable.Range(0, 20).ToList();
        var itemNames = GameInfo.FilteredSources.Items;
        Control itemsCard = Ui.Section("Items brought back", Lists.Table<int>(F, () => items, 420,
            new("", "34", (_, i) => Ui.Txt($"{i + 1}", "faint num")),
            new("Item", "*", (rf, i) => Parts.Item(rf, () => g.GetItem(i), v => g.SetItem(i, (ushort)v), EntityContext.Gen5).Named($"Item {i + 1}")),
            new("Count", "90", (rf, i) => rf.Num(() => g.GetItemQuantity(i), v => g.SetItemQuantity(i, (byte)v), 0, 255).Cls("compact").Named($"Item {i + 1} count"))));
        return Page(Parts.TrainerCards(
            [Ui.Section("Global Link", PropertyPanel.Build(F, () => Data.GlobalLink, null, 0, "", 210))],
            [itemsCard]));
    }
}

/// <summary>The Unity Tower floors and the globe of places you met players from (Generation 5).</summary>
public sealed class UnityTower5Editor : SaveEditor<SAV5>
{
    private sealed record Place(byte Country, byte Region, string Name, bool First);
    private static readonly ComboItem[] Points = [new("Never", 0), new("Blue", 1), new("Yellow", 2), new("Red (your home)", 3)];

    public override Control Build()
    {
        var tower = Data.UnityTower;
        var lang = GameInfo.CurrentLanguage;
        var countries = Util.GetCountryRegionList("gen5_countries", lang);
        var defaults = Util.GetCountryRegionList("gen5_sr_default", lang);
        var places = new List<Place>();
        for (int i = 1; i < countries.Count; i++)
        {
            var country = (byte)countries[i].Value;
            if (country == 0) continue;
            var count = UnityTower5.GetSubregionCount(country);
            if (count == 0)
            {
                places.Add(new Place(country, (byte)defaults[0].Value, countries[i].Text, true));
                continue;
            }
            var regions = Util.GetCountryRegionList($"gen5_sr_{country:000}", lang);
            for (int r = 1; r <= count && r < regions.Count; r++)
                places.Add(new Place(country, (byte)regions[r].Value, $"{countries[i].Text} · {regions[r].Text}", r == 1));
        }
        var search = new TextBox { PlaceholderText = "Filter places" };
        IReadOnlyList<Place> shown = places;
        search.TextChanged += (_, _) => { var q = Picker.Fold(search.Text ?? ""); shown = q.Length == 0 ? places : [.. places.Where(p => Picker.Fold(p.Name).Contains(q))]; F.Refresh(); };
        void Tell(string text, Action a) { Do(a); Dialogs.Toast(text, "globe"); }
        return Page(Ui.SectionWith("Unity Tower and globe", Ui.Hz(6,
                Ui.Btn("Every place", () => Tell("Marked every place", tower.SetAll), "globe", "small").Id("unity-all"),
                Ui.Btn("Places with real players", () => Tell("Marked every place that had players", tower.SetAllLegal), null, "small"),
                Ui.Btn("Clear", () => Tell("Cleared the globe", tower.ClearAll), "x", "small")),
            Ui.Txt("Trading with players from a country opens its floor in the Unity Tower; each region lights up on the globe.", "muted wrap"),
            Ui.Cols(2, 10, F.Row("Globe shown", F.Toggle(null, () => tower.GlobalFlag, v => tower.GlobalFlag = v)), F.Row("Tower open", F.Toggle(null, () => tower.UnityTowerFlag, v => tower.UnityTowerFlag = v))),
            search,
            Lists.Table<Place>(F, () => shown, 520, new("Place", "*", (_, p) => Ui.Txt(p.Name).Also(t => t.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis)),
                new("Floor", "80", (rf, p) => p.First ? rf.Check(null, () => tower.GetUnityTowerFloor(p.Country), v => tower.SetUnityTowerFloor(p.Country, v)).Named($"{p.Name} floor").Center() : new Panel()),
                new("Point", "190", (rf, p) => rf.Pick(Points, () => (int)tower.GetCountrySubregion(p.Country, p.Region), v => tower.SetCountrySubregion(p.Country, p.Region, (GeonetPoint)v)).Named(p.Name)))));
    }
}

/// <summary>Join Avenue: your shops, visitors, fans and assistants (Black 2 and White 2).</summary>
public sealed class JoinAvenue5Editor : SaveEditor<SAV5B2W2>
{
    private static int _open;
    private sealed record Who(string Kind, int Index);

    public override Control Build()
    {
        var a = Data.JoinAvenue;
        var people = new List<Who> { new("You", 0) };
        people.AddRange(Enumerable.Range(0, JoinAvenue5.OccupantCount).Select(i => new Who("Shop owner", i)));
        people.AddRange(Enumerable.Range(0, JoinAvenue5.AssistantCount).Select(i => new Who("Assistant", i)));
        people.AddRange(Enumerable.Range(0, JoinAvenue5.VisitorCount).Select(i => new Who("Visitor", i)));
        people.AddRange(Enumerable.Range(0, JoinAvenue5.FanCount).Select(i => new Who("Fan", i)));
        object Entity(Who w) => w.Kind switch
        {
            "You" => Data.JoinAvenue.Self, "Shop owner" => Data.JoinAvenue.GetOccupant(w.Index), "Assistant" => Data.JoinAvenue.GetAssistant(w.Index),
            "Visitor" => Data.JoinAvenue.GetVisitor(w.Index), _ => Data.JoinAvenue.GetFan(w.Index),
        };
        string Name(Who w) => Entity(w) is IJoinAvenueEntity5 e && e.Name is { Length: > 0 } n ? n : "Nobody";
        return Page(Ui.Section("Avenue", PropertyPanel.Build(F, () => Data.JoinAvenue.Settings, null, 0, "", 210)),
            Ui.Section("People", Lists.MasterDetail(F, () => people, (f, w) => Ui.V(0, f.Label(() => Name(w)), Ui.Txt(w.Kind == "You" ? "You" : $"{w.Kind} {w.Index + 1}", "faint caption")),
                (f, w) => PropertyPanel.Build(f, () => Entity(w), null, 0, "", 200), 240, 620, null, _open, w => _open = people.IndexOf(w))));
    }
}

/// <summary>The Medal Rally (Black 2 and White 2).</summary>
public sealed class Medals5Editor : SaveEditor<SAV5B2W2>
{
    public override Control Build()
    {
        var list = Data.Medals;
        var names = Util.GetStringList("medals", GameInfo.CurrentLanguage);
        int count = Math.Min(names.Length, MedalList5.LengthAllMedals / Medal5.SIZE);
        var rows = Enumerable.Range(0, count).ToList();
        var states = Enum.GetValues<MedalState5>().Select(s => new ComboItem(Loc.Words(s.ToString()), (int)s)).ToList();
        Medal5 M(int i) => Data.Medals[i];
        var search = new TextBox { PlaceholderText = "Filter medals" };
        IReadOnlyList<int> shown = rows;
        search.TextChanged += (_, _) => { var q = Picker.Fold(search.Text ?? ""); shown = q.Length == 0 ? rows : [.. rows.Where(i => Picker.Fold(names[i]).Contains(q))]; F.Refresh(); };
        var today = DateOnly.FromDateTime(DateTime.Today);
        var pinned = names.Take(count).Select((n, i) => new ComboItem(n, i)).Prepend(new ComboItem("None", MedalList5.PinnedMedalNone)).ToList();
        return Page(Parts.TrainerCards(
            [Ui.Section("Medal Rally", F.Label(() => $"{Data.Medals.GetCountObtained()} medals obtained", "strong"),
                F.Row("Rank", F.PickEnum(() => Data.Medals.Rank, v => Data.Medals.Rank = v, 200)),
                F.Row("Pinned medal", F.Pick(pinned, () => Data.Medals.PinnedMedal, v => Data.Medals.PinnedMedal = (byte)v, width: 260)),
                F.Row("Tutorial done", F.Toggle(null, () => Data.Medals.IsTutorialComplete, v => Data.Medals.IsTutorialComplete = v)),
                Ui.Wrap(6, Ui.Btn("Obtain every medal", () => Do(() => Data.Medals.ObtainAll(today)), "medal", "small").Id("medals-all"),
                    Ui.Btn("Make every medal ready to collect", () => Do(() => Data.Medals.GiveAll(today)), null, "small"),
                    Ui.Btn("Fix the rank", () => Do(() => Data.Medals.Rank = Data.Medals.CalculateRank()), null, "small").Tip("Set the rank from the number of medals")))],
            []),
            Ui.Section("Medals", search, Lists.Table<int>(F, () => shown, 560,
                new("Medal", "*", (_, i) => Ui.Txt(names[i]).Also(t => t.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis)),
                new("State", "190", (rf, i) => rf.Pick(states, () => (int)M(i).State, v => { var m = M(i); m.State = (MedalState5)v; if (!m.CanHaveDate) m.RawDate = 0; else if (!m.HasDate) m.Date = today; })),
                new("New", "60", (rf, i) => rf.Check(null, () => M(i).IsUnread, v => { var m = M(i); m.IsUnread = v; }).Center()),
                new("Date", "170", (rf, i) => rf.EnabledWhen(rf.Date(() => Parts.TryRead<DateTime>(() => M(i).HasDate ? M(i).Date.ToDateTime(TimeOnly.MinValue) : null), v => { var m = M(i); if (v is { } d) m.Date = DateOnly.FromDateTime(d); }, new DateTime(2000, 1, 1)), () => M(i).CanHaveDate)))));
    }
}
