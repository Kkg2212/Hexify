using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Editors.Gen4;

/// <summary>Honey trees and what is waiting in them (Diamond, Pearl and Platinum).</summary>
public sealed class HoneyTrees4 : SaveEditor<SAV4Sinnoh>
{
    private static readonly string[] Trees = ["Route 205, Floaroma Town side", "Route 205, Eterna City side", "Route 206", "Route 207", "Route 208", "Route 209", "Route 210, Solaceon Town side", "Route 210, Celestic Town side",
        "Route 211", "Route 212, Hearthome City side", "Route 212, Pastoria City side", "Route 213", "Route 214", "Route 215", "Route 218", "Route 221", "Route 222", "Valley Windworks", "Eterna Forest", "Fuego Ironworks", "Floaroma Meadow"];
    private static int _open;

    public override Control Build()
    {
        var s = Data;
        Span<byte> munchlax = stackalloc byte[4];
        HoneyTreeUtil.CalculateMunchlaxTrees(s.ID32, munchlax);
        var rare = munchlax.ToArray().Distinct().ToHashSet();
        HoneyTreeValue T(int i) => s.GetHoneyTree(i);
        void Change(int i, Action<HoneyTreeValue> change) { var t = T(i); change(t); s.SetHoneyTree(t, i); }
        string SpeciesName(int i)
        {
            var t = T(i);
            if (t.Time == 0 || t.Group is < 0 or > 3 || t.Slot is < 0 or > 5)
                return "Nothing";
            var sp = s.GetHoneyTreeSpecies(t.Group, t.Slot);
            var names = GameInfo.Strings.Species;
            return sp == (ushort)Species.Silcoon ? $"{names[sp]} (Diamond) or {names[sp + 2]} (Pearl)" : sp < names.Count ? names[sp] : $"#{sp}";
        }
        var list = Enumerable.Range(0, Trees.Length).ToList();
        Control Detail(Form f, int i) => Ui.V(14, Ui.Section(Trees[i],
            rare.Contains((byte)i) ? Ui.Chip("Munchlax can appear here", "ok").Left() : null,
            f.Row("Waiting", f.Label(() => SpeciesName(i), "strong")),
            f.Row("Minutes left", Ui.Row("*,Auto", 8, f.Num(() => Math.Min(1440u, T(i).Time), v => Change(i, t => t.Time = (uint)v), 0, 1440, 110), Ui.Btn("Ready now", () => f.Set(() => Change(i, t => t.Time = 1080)), "clock", "small")), tip: "Honey lasts a day; a Pokémon can be met from 1080 minutes left down to 1"),
            f.Row("Shakes", f.Num(() => Math.Min(3, T(i).Shake), v => Change(i, t => t.Shake = v), 0, 3, 80), tip: "How much the tree shakes, from still to wildly"),
            f.Row("Group", f.Num(() => Math.Min(3, T(i).Group), v => Change(i, t => t.Group = v), 0, 3, 80), tip: "0 is no Pokémon, 1 is common, 2 is rare and 3 is Munchlax"),
            f.Row("Slot", f.Num(() => Math.Min(5, T(i).Slot), v => Change(i, t => t.Slot = v), 0, 5, 80)),
            f.When(Ui.Txt("Munchlax in a tree that isn't one of yours can't be caught legally with this save's trainer ID.", "warn wrap"), () => T(i).Group == 3 && !rare.Contains((byte)i))));
        return Page(Ui.Section("Honey trees", Ui.Txt($"Munchlax can only appear in: {string.Join(", ", rare.Select(r => Trees[r]))}.", "muted wrap"),
            Lists.MasterDetail(F, () => list, (f, i) => Ui.V(0, Ui.Txt(Trees[i]), f.Label(() => SpeciesName(i), "faint caption")), Detail, 300, 520, null, _open, i => _open = i)));
    }
}

/// <summary>The Underground: goods, spheres, traps, treasures and counters (Diamond, Pearl and Platinum).</summary>
public sealed class Underground4 : SaveEditor<SAV4Sinnoh>
{
    public override Control Build()
    {
        var s = Data;
        var str = GameInfo.Strings;
        // Items are kept together at the start of each list, the way the game keeps them.
        static void Pack(Span<byte> list)
        {
            var kept = list.ToArray().Where(b => b != 0).ToArray();
            list.Clear();
            kept.CopyTo(list);
        }
        Control Pouch(string title, string[] names, Func<Span<byte>> get)
        {
            var options = names.Select((n, i) => new ComboItem(i == 0 ? "Empty" : n, i)).Where(c => c.Value == 0 || names[c.Value].Length != 0).OrderBy(c => c.Value == 0 ? "" : c.Text, StringComparer.CurrentCulture).ToList();
            var slots = Enumerable.Range(0, SAV4Sinnoh.UG_POUCH_SIZE).ToList();
            return Ui.SectionWith(title, Ui.Btn("Clear", () => Do(() => get().Clear()), "x", "small"),
                F.Label(() => $"{get().ToArray().Count(b => b != 0)} of {SAV4Sinnoh.UG_POUCH_SIZE}", "muted small"),
                Lists.Table<int>(F, () => slots, 380, new("", "36", (_, i) => Ui.Txt($"{i + 1}", "faint num")),
                    new("Item", "*", (rf, i) => rf.Pick(options, () => get()[i] < names.Length ? get()[i] : 0, v => { var l = get(); l[i] = (byte)v; Pack(l); }).Named($"{title} {i + 1}"))));
        }
        Control Spheres()
        {
            var names = str.ugspheres;
            var options = names.Select((n, i) => new ComboItem(i == 0 ? "Empty" : n, i)).ToList();
            var slots = Enumerable.Range(0, SAV4Sinnoh.UG_POUCH_SIZE).ToList();
            Span<byte> All() => s.GetUGI_Spheres();
            void Set(int i, int kind, int size)
            {
                var all = All();
                all[i] = (byte)kind;
                all[i + SAV4Sinnoh.UG_POUCH_SIZE] = (byte)(kind == 0 ? 0 : size);
                // keep pairs together at the start
                var copy = all.ToArray();
                var pairs = Enumerable.Range(0, SAV4Sinnoh.UG_POUCH_SIZE).Select(n => (Kind: copy[n], Size: copy[n + SAV4Sinnoh.UG_POUCH_SIZE])).Where(p => p.Kind != 0).ToArray();
                all.Clear();
                for (int n = 0; n < pairs.Length; n++) (all[n], all[n + SAV4Sinnoh.UG_POUCH_SIZE]) = (pairs[n].Kind, pairs[n].Size);
            }
            return Ui.SectionWith("Spheres", Ui.Btn("Clear", () => Do(() => All().Clear()), "x", "small"),
                Lists.Table<int>(F, () => slots, 380, new("", "36", (_, i) => Ui.Txt($"{i + 1}", "faint num")),
                    new("Sphere", "*", (rf, i) => rf.Pick(options, () => All()[i] < names.Length ? All()[i] : 0, v => Set(i, v, Math.Max((int)All()[i + SAV4Sinnoh.UG_POUCH_SIZE], 1))).Named($"Sphere {i + 1}")),
                    new("Size", "90", (rf, i) => rf.EnabledWhen(rf.Num(() => All()[i + SAV4Sinnoh.UG_POUCH_SIZE], v => Set(i, All()[i], v), 1, 99).Cls("compact").Named($"Sphere size {i + 1}"), () => All()[i] != 0))));
        }
        (string Name, Func<uint> Get, Action<uint> Set)[] counters =
        [
            ("Players met", () => s.UG_PeopleMet, v => s.UG_PeopleMet = v), ("Gifts given", () => s.UG_GiftsGiven, v => s.UG_GiftsGiven = v), ("Gifts received", () => s.UG_GiftsReceived, v => s.UG_GiftsReceived = v),
            ("Spheres dug up", () => s.UG_Spheres, v => s.UG_Spheres = v), ("Fossils dug up", () => s.UG_Fossils, v => s.UG_Fossils = v), ("Players trapped", () => s.UG_TrapPlayers, v => s.UG_TrapPlayers = v),
            ("Times trapped", () => s.UG_TrapSelf, v => s.UG_TrapSelf = v), ("Base moved", () => s.UG_MyBaseMoved, v => s.UG_MyBaseMoved = v), ("Flags taken", () => s.UG_FlagsTaken, v => s.UG_FlagsTaken = v),
            ("Your flag taken", () => s.UG_FlagsFromMe, v => s.UG_FlagsFromMe = v), ("Your flag recovered", () => s.UG_FlagsRecovered, v => s.UG_FlagsRecovered = v), ("Flags captured", () => s.UG_FlagsCaptured, v => s.UG_FlagsCaptured = v),
            ("Others helped", () => s.UG_HelpedOthers, v => s.UG_HelpedOthers = v),
        ];
        var stats = Ui.Section("Counters", Ui.Cols(2, 8, counters.Select(c => F.Row(c.Name, F.Num(() => (decimal)Math.Min(SAV4Sinnoh.UG_MAX, c.Get()), v => c.Set((uint)v), 0, SAV4Sinnoh.UG_MAX, 110), labelWidth: 140))));
        return Page(stats, AdaptiveGrid.Create(380, 4, [Pouch("Goods", str.uggoods, s.GetUGI_Goods), Spheres(), Pouch("Traps", str.ugtraps, s.GetUGI_Traps), Pouch("Treasures", str.ugtreasures, s.GetUGI_Treasures)], balance: false));
    }
}

/// <summary>Places on the globe where you have traded or battled over Wi-Fi (Generation 4).</summary>
public sealed class Geonet4Editor : SaveEditor<SAV4>
{
    private sealed record Place(byte Country, byte Region, string Name);
    private static readonly ComboItem[] Points = [new("Never", 0), new("Blue", 1), new("Yellow", 2), new("Red (your home)", 3)];

    public override Control Build()
    {
        // The engine writes the globe flag back as 0 or 1 while reading it; looking must leave an odd value alone.
        var flag = Data.General[Data.Geonet];
        var geonet = new Geonet4(Data);
        Data.General[Data.Geonet] = flag;
        void Change(Action<Geonet4> change) { change(geonet); geonet.Save(); }
        var lang = GameInfo.CurrentLanguage;
        var countries = Util.GetCountryRegionList("gen4_countries", lang);
        var defaults = Util.GetCountryRegionList("gen4_sr_default", lang);
        var places = new List<Place>();
        for (int i = 1; i <= LocaleNDS4.CountryCount && i < countries.Count; i++)
        {
            var country = (byte)countries[i].Value;
            var name = countries[i].Text;
            var count = LocaleNDS4.GetSubregionCount(country);
            if (count == 0)
            {
                places.Add(new Place(country, (byte)defaults[0].Value, name));
                continue;
            }
            var regions = Util.GetCountryRegionList($"gen4_sr_{country:000}", lang);
            for (int r = 1; r <= count && r < regions.Count; r++)
                places.Add(new Place(country, (byte)regions[r].Value, $"{name} · {regions[r].Text}"));
        }
        var search = new TextBox { PlaceholderText = "Filter places" };
        IReadOnlyList<Place> shown = places;
        bool onlyVisited = false;
        void Filter()
        {
            var q = Picker.Fold(search.Text ?? "");
            shown = [.. places.Where(p => (q.Length == 0 || Picker.Fold(p.Name).Contains(q)) && (!onlyVisited || geonet.GetCountrySubregion(p.Country, p.Region) != GeonetPoint.None))];
            F.Refresh();
        }
        search.TextChanged += (_, _) => Filter();
        var visited = new Switch { Content = "Only places with a point" };
        visited.IsCheckedChanged += (_, _) => { onlyVisited = visited.IsChecked == true; Filter(); };
        void Tell(string text, Action<Geonet4> a) { Do(() => Change(a)); Dialogs.Toast(text, "globe"); }
        return Page(Ui.SectionWith("Globe", Ui.Hz(6,
                Ui.Btn("Every place", () => Tell("Marked every place", g => g.SetAll()), "globe", "small").Id("geonet-all"),
                Ui.Btn("Places with real players", () => Tell("Marked every place that had players", g => g.SetAllLegal()), null, "small"),
                Ui.Btn("Clear", () => Tell("Cleared the globe", g => g.ClearAll()), "x", "small")),
            Ui.Txt("Each place you trade or battle with over Wi-Fi lights up on the globe in the Pokémon Center.", "muted wrap"),
            F.Row("Shown on the globe", F.Toggle(null, () => geonet.GlobalFlag, v => Change(g => g.GlobalFlag = v)), tip: "Whether the globe has been opened with places outside your home"),
            Ui.Row("*,Auto", 10, search, visited),
            F.Label(() => $"{places.Count(p => geonet.GetCountrySubregion(p.Country, p.Region) != GeonetPoint.None):N0} of {places.Count:N0} places have a point", "muted small"),
            Lists.Table<Place>(F, () => shown, 520, new("Place", "*", (_, p) => Ui.Txt(p.Name).Also(t => t.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis)),
                new("Point", "190", (rf, p) => rf.Pick(Points, () => (int)geonet.GetCountrySubregion(p.Country, p.Region), v => Change(g => g.SetCountrySubregion(p.Country, p.Region, (GeonetPoint)v))).Named(p.Name)))));
    }
}

/// <summary>Apricorns in the Apricorn Box (HeartGold and SoulSilver).</summary>
public sealed class Apricorns4 : SaveEditor<SAV4HGSS>
{
    private static readonly int[] Order = [0, 2, 1, 3, 4, 5, 6]; // the box lists Yellow before Blue
    private const int FirstApricorn = 485;

    public override Control Build()
    {
        var items = GameInfo.Strings.GetItemStrings(EntityContext.Gen4);
        var rows = Enumerable.Range(0, Order.Length).ToList();
        void All(int v) => Do(() => { foreach (var i in rows) Data.SetApricornCount(i, v); });
        return Page(Ui.SectionWith("Apricorn Box", Ui.Hz(6, Ui.Btn("99 of each", () => All(99), null, "small").Id("apricorn-all"), Ui.Btn("None", () => All(0), "x", "small")),
            Ui.Txt("Kurt turns these into special Poké Balls", "muted wrap"),
            Lists.Table<int>(F, () => rows, double.NaN,
                new("Apricorn", "*", (_, i) => Ui.Hz(8, Ui.Img(Sprite.Item(FirstApricorn + Order[i], EntityContext.Gen4), 26, 26), Ui.Txt(items[FirstApricorn + Order[i]]))),
                new("Count", "110", (rf, i) => rf.Num(() => Data.GetApricornCount(i), v => Data.SetApricornCount(i, v), 0, 99).Cls("compact").Named(items[FirstApricorn + Order[i]])))));
    }
}

/// <summary>The Safari Zone's areas and decorations, and the zone linked from a friend (HeartGold and SoulSilver).</summary>
public sealed class Safari4 : SaveEditor<SAV4HGSS>
{
    private static int _slot;

    public override Control Build()
    {
        var zone = Data.Safari;
        var self = zone.Self;
        var link = zone.Link;
        var areas = Enum.GetValues<SafariZoneType4>().Where(t => (int)t < 12).Select(t => new ComboItem(Loc.Words(t.ToString()), (int)t)).ToList();
        var objectTypes = Enum.GetValues<SafariZoneObjectType4>().Distinct().Select(t => new ComboItem(Loc.Words(t.ToString()), (int)t)).ToList();
        var progress = Ui.Section("Progress",
            F.Row("Objects unlocked", F.Num(() => zone.ObjectUnlockLevel, v => zone.ObjectUnlockLevel = (byte)v, 0, 63, 80), tip: "How many kinds of objects you can place"),
            F.Row("Area switcher", F.Toggle(null, () => zone.AreaSwitcherState == 1, v => zone.AreaSwitcherState = (byte)(v ? 1 : 0)), tip: "Whether you can rearrange the areas"),
            F.Row("Days to wait", F.Num(() => zone.DayDelay, v => zone.DayDelay = (byte)v, 0, 255, 80)),
            F.Row("Minutes played", F.Num(() => zone.ElapsedPlayMinutes, v => zone.ElapsedPlayMinutes = (ushort)v, 0, ushort.MaxValue, 100)));
        Control Ages(SafariZoneAreaSet4 set, string who) => Ui.Section($"Days each area has been placed ({who})", Ui.Txt("Areas that stay in place longer attract rarer Pokémon", "muted wrap"),
            Ui.Cols(2, 8, areas.Select(a => F.Row(a.Text, F.Num(() => set.GetMapAge((SafariZoneType4)a.Value), v => { set.SetMapAge((SafariZoneType4)a.Value, (byte)v); set.FlushMapAges(); }, 0, 255, 80).Named($"{who} {a.Text} days"), labelWidth: 110))));
        Control Layout(SafariZoneAreaSet4 set, string who)
        {
            var slots = Enumerable.Range(0, SafariZoneAreaSet4.MapCountConfiguration).ToList();
            void Change(int i, Action<SafariZoneArea4> change) { change(set.Configurations[i]); set.FlushConfiguration(i, true); }
            Control Detail(Form f, int i)
            {
                // Placed objects come first; the game counts them and treats an all-zero entry as empty.
                IReadOnlyList<int> placed = [];
                IReadOnlyList<int> Placed()
                {
                    var now = Enumerable.Range(0, SafariZoneArea4.BlockCount).Where(n => !set.Configurations[i].Objects[n].IsEmpty).ToList();
                    return placed = now.SequenceEqual(placed) ? placed : now;
                }
                void Add() => Change(i, a =>
                {
                    int free = Array.FindIndex(a.Objects, o => o.IsEmpty);
                    if (free >= 0) a.Objects[free] = new SafariZoneObject4 { Type = SafariZoneObjectType4.Shrubbery, X = 1, Y = 1 };
                });
                void Remove(int n) => Change(i, a => a.Objects[n] = default);
                return Ui.V(12,
                    f.Row("Area", f.Pick(areas, () => (int)set.Configurations[i].Map, v => Change(i, a => a.Map = (SafariZoneType4)v), width: 200)),
                    Ui.Row("*,Auto,Auto", 8, f.Label(() => $"{Placed().Count} of {SafariZoneArea4.BlockCount} objects placed", "muted small"),
                        f.EnabledWhen(Ui.Btn("Add object", () => f.Set(Add), "plus", "small"), () => Placed().Count < SafariZoneArea4.BlockCount),
                        Ui.Btn("Remove all", () => f.Set(() => Change(i, a => a.ClearObjects())), "x", "small")),
                    Ui.Txt("An object at 0, 0 with height 0 counts as empty, so it is removed", "faint small wrap"),
                    Lists.Table<int>(f, Placed, 380,
                        new("Object", "*", (rf, n) => rf.Pick(objectTypes, () => (int)set.Configurations[i].Objects[n].Type, v => Change(i, a => a.Objects[n].Type = (SafariZoneObjectType4)v)).Named($"{who} area {i + 1} object {n + 1}")),
                        new("X", "64", (rf, n) => rf.Num(() => set.Configurations[i].Objects[n].X, v => Change(i, a => a.Objects[n].X = (byte)v), 0, 255).Cls("compact").Named($"{who} area {i + 1} object {n + 1} X")),
                        new("Y", "64", (rf, n) => rf.Num(() => set.Configurations[i].Objects[n].Y, v => Change(i, a => a.Objects[n].Y = (byte)v), 0, 255).Cls("compact").Named($"{who} area {i + 1} object {n + 1} Y")),
                        new("Height", "64", (rf, n) => rf.Num(() => set.Configurations[i].Objects[n].Z, v => Change(i, a => a.Objects[n].Z = (byte)v), 0, 255).Cls("compact").Named($"{who} area {i + 1} object {n + 1} height")),
                        new("", "36", (rf, n) => Ui.IconBtn("trash-2", "Remove", () => rf.Set(() => Remove(n))))));
            }
            return Ui.Section($"Layout ({who})", Ui.Txt("The zone has six spaces. Each holds one area and up to 30 objects.", "muted wrap"),
                Lists.MasterDetail(F, () => slots, (f, i) => Ui.V(0, Ui.Txt($"Space {i + 1}"), f.Label(() => Loc.Words(set.Configurations[i].Map.ToString()), "faint caption")), Detail, 180, 520, null, _slot, i => _slot = i));
        }
        var leader = zone.LinkLeader;
        var friend = Ui.Section("Linked friend", Ui.Txt("A friend's Safari Zone layout received over a link", "muted wrap"),
            F.Row("Linked", F.Toggle(null, () => leader.IsLinked, v => leader.IsLinked = v)),
            F.Row("Name", F.Text(() => leader.OriginalTrainerName, v => leader.OriginalTrainerName = v, 7, 200)),
            F.Row("Gender", Views.Entity.MainTab.GenderPicker(F, () => leader.Gender, v => leader.Gender = v)),
            F.Row("Trainer ID", F.Num(() => leader.ID32 & 0xFFFF, v => leader.ID32 = (leader.ID32 & 0xFFFF0000) | (uint)v, 0, ushort.MaxValue, 100, 5), Privacy.Shown),
            F.Row("Secret ID", F.Num(() => leader.ID32 >> 16, v => leader.ID32 = (leader.ID32 & 0xFFFF) | ((uint)v << 16), 0, ushort.MaxValue, 100, 5), Privacy.Shown),
            F.Row("Game", F.Pick([new ComboItem("None", 0), .. GameInfo.Sources.VersionDataSource.Where(v => ((GameVersion)v.Value).Context == EntityContext.Gen4)], () => (int)leader.Version, v => leader.Version = (GameVersion)v, width: 200)),
            F.Row("Language", F.Pick([new ComboItem("None", 0), .. GameInfo.LanguageDataSource(4, EntityContext.Gen4).Where(l => l.Value != 0)], () => leader.Language, v => leader.Language = (byte)v, width: 200)));
        return Page(Parts.TrainerCards([progress, friend], [Ages(self, "yours")]), Layout(self, "yours"), Ages(link, "friend's"), Layout(link, "friend's"));
    }
}

/// <summary>The Pokéathlon: points, Data Cards, medals and records (HeartGold and SoulSilver).</summary>
public sealed class Pokeathlon4Editor : SaveEditor<SAV4HGSS>
{
    private static readonly string[] Courses = ["Speed", "Power", "Skill", "Stamina", "Jump"];
    private static int _event, _course;

    public override Control Build()
    {
        var p = Data.Pokeathlon;
        var items = GameInfo.Strings.GetItemStrings(EntityContext.Gen4);
        var cards = Enumerable.Range(0, (int)DataCard4.Count).Select(i => new FlagItem(i, 505 + i < items.Length ? items[505 + i] : $"Data Card {i + 1:00}")).ToList();
        var shop = Enumerable.Range(0, 12).Select(i => new FlagItem(i, $"Shop item {i + 1}")).ToList();
        var general = Ui.Section("Points and prizes",
            F.Row("Points", Parts.MaxNum(F, () => p.Points, v => p.Points = (uint)v, Pokeathlon4.MaxPoints)),
            F.Label(() => $"Total score {p.CalculateGlobalScore():N0}, worth {Pokeathlon4.CalculateFriendshipTrophyCount(p.CalculateGlobalScore())} trophies", "muted small"),
            Ui.Txt("Data Cards", "muted"),
            Lists.Flags(F, cards, i => (p.FlagsDataCard & (1u << i)) != 0, (i, v) => p.FlagsDataCard = v ? p.FlagsDataCard | (1u << i) : p.FlagsDataCard & ~(1u << i), 260),
            Ui.Txt("Bought from today's shop", "muted"),
            Lists.Flags(F, shop, i => (p.FlagsDailyShop & (1 << i)) != 0, (i, v) => p.FlagsDailyShop = (ushort)(v ? p.FlagsDailyShop | (1 << i) : p.FlagsDailyShop & ~(1 << i)), 200));
        var counters = Ui.Section("Totals", PropertyPanel.Build(F, () => p.GlobalCounters, null, 0, "", 170));

        // Medals: five per species, one for each course.
        var species = Enumerable.Range(1, 493).ToList();
        var medalTable = Ui.SectionWith("Medals", Ui.Hz(6, Ui.Btn("Every medal", () => Do(() => { var m = p.Medals; m.SetAllMedals(); }), "medal", "small").Id("athlon-medals"), Ui.Btn("None", () => Do(() => { var m = p.Medals; m.Clear(); }), "x", "small")),
            F.Label(() => $"{p.Medals.GetTotalCount():N0} medals", "muted small"),
            Lists.Table<int>(F, () => species, 420, [new("Pokémon", "*", (_, sp) => Parts.Mon((ushort)sp, 0, false, EntityContext.Gen4)),
                .. Courses.Select((c, bit) => new Col<int>(c, "70", (rf, sp) => rf.Check(null, () => (p.Medals.GetMedal((ushort)sp) & (1 << bit)) != 0, v => { var m = p.Medals; m.SetMedal((ushort)sp, (byte)(v ? m.GetMedal((ushort)sp) | (1 << bit) : m.GetMedal((ushort)sp) & ~(1 << bit))); }).Named($"{GameInfo.Strings.Species[sp]} {c} medal")))]));

        var events = Enum.GetValues<PokeathlonEvent4>().Where(e => e < PokeathlonEvent4.Count).ToList();
        Control Event(Form f, PokeathlonEvent4 e)
        {
            var self = p.GetEventSelf(e);
            var records = Enumerable.Range(0, (int)PokeathlonEventData4.MaxRecord).ToList();
            Control Entry(Form rf, int r, int n)
            {
                ushort Get() { var rec = self.GetRecord(r); return n switch { 0 => rec.Entry0.Species, 1 => rec.Entry1.Species, _ => rec.Entry2.Species }; }
                void Set(int v)
                {
                    var rec = self.GetRecord(r);
                    var sf = n switch { 0 => rec.Entry0, 1 => rec.Entry1, _ => rec.Entry2 };
                    sf.Species = (ushort)v; sf.Form = 0;
                    if (n == 0) rec.Entry0 = sf; else if (n == 1) rec.Entry1 = sf; else rec.Entry2 = sf;
                }
                return Parts.Species(rf, () => Get(), Set, EntityContext.Gen4).Named($"{Loc.Words(e.ToString())} record {r + 1} Pokémon {n + 1}");
            }
            return Ui.V(12, Ui.Txt(Loc.Words(e.ToString()), "h3"),
                f.Row("Best score", f.Num(() => p.GetBestScore(e), v => p.SetBestScore(e, (ushort)v), 0, ushort.MaxValue, 100)),
                f.Row("Times played", f.Num(() => (decimal)self.Attempts, v => { var d = p.GetEventSelf(e); d.Attempts = (uint)v; }, 0, PokeathlonEventData4.MaxAttempts, 120)),
                Lists.Table<int>(f, () => records, 300, new("Record", "100", (rf, r) => rf.Num(() => self.GetRecord(r).Record, v => { var rec = self.GetRecord(r); rec.Record = (ushort)v; }, 0, ushort.MaxValue).Cls("compact").Named($"{Loc.Words(e.ToString())} record {r + 1}")),
                    new("Team", "*", (rf, r) => Ui.Cols(3, 6, Entry(rf, r, 0), Entry(rf, r, 1), Entry(rf, r, 2)))));
        }
        var eventCard = Ui.Section("Events", Lists.MasterDetail(F, () => events, (f, e) => Ui.Txt(Loc.Words(e.ToString())), Event, 200, 460, null, _event, e => _event = (int)e));

        var courses = Enum.GetValues<PokeathlonStat4>().Where(c => c < PokeathlonStat4.Count).ToList();
        Control Course(Form f, PokeathlonStat4 c)
        {
            var rec = p.GetCourseRecord(c);
            Control Participant(int n) => Ui.Section($"Team member {n + 1}", PropertyPanel.Build(f, () => rec.GetParticipant(n), null, 0, "", 140));
            return Ui.V(12, Ui.Txt($"{Courses[(int)c]} course", "h3"),
                Ui.Cols(4, 8, f.Row("Score 1", f.Num(() => rec.Score0, v => { var r = p.GetCourseRecord(c); r.Score0 = (ushort)v; }, 0, ushort.MaxValue, 80), labelWidth: 60),
                    f.Row("Score 2", f.Num(() => rec.Score1, v => { var r = p.GetCourseRecord(c); r.Score1 = (ushort)v; }, 0, ushort.MaxValue, 80), labelWidth: 60),
                    f.Row("Score 3", f.Num(() => rec.Score2, v => { var r = p.GetCourseRecord(c); r.Score2 = (ushort)v; }, 0, ushort.MaxValue, 80), labelWidth: 60),
                    f.Row("Best", f.Num(() => rec.ScoreMax, v => { var r = p.GetCourseRecord(c); r.ScoreMax = (ushort)v; }, 0, ushort.MaxValue, 80), labelWidth: 60)),
                Ui.Cols(3, 8, Enumerable.Range(0, PokeathlonCourseRecord4.CountParticipant).Select(Participant)));
        }
        var courseCard = Ui.Section("Course records", Lists.MasterDetail(F, () => courses, (f, c) => Ui.Txt(Courses[(int)c]), Course, 160, 520, null, _course, c => _course = (int)c));
        return Page(Parts.TrainerCards([general], [counters]), medalTable, eventCard, courseCard);
    }
}

/// <summary>Battle videos saved from the Battle Frontier and Wi-Fi (Platinum, HeartGold and SoulSilver).</summary>
public sealed class BattleVideos4 : SaveEditor<SAV4>
{
    private static int _open;

    public override Control Build()
    {
        var slots = Enumerable.Range(0, 4).ToList();
        // Reading a video decrypts it in place for a moment; read copies so the save is never touched.
        BattleVideo4? Copy(int i) => Data.GetBattleVideo(i) is { } v ? new BattleVideo4(v.Data.ToArray()) : null;
        string Title(int i) => Copy(i) is { } v ? v.GetName() : "Not available";
        Control Detail(Form f, int i)
        {
            var video = Copy(i);
            if (video is null)
                return Ui.Txt("This slot isn't in use in this save", "muted");
            var names = video.GetTrainerNames();
            var teams = video.GetTeams();
            var players = Enumerable.Range(0, BattleVideo4.TrainerCount).Where(t => teams[t].Length != 0 || t < 2).Select(t =>
                (Control)Ui.Section(names[t] is { Length: > 0 } n ? n : teams[t].FirstOrDefault()?.OriginalTrainerName is { Length: > 0 } o ? o : $"Player {t + 1}",
                    teams[t].Length == 0 ? Ui.Txt("No Pokémon", "faint") : Ui.V(6, teams[t].Select(pk => (Control)Ui.Row("*,Auto", 8, Parts.Mon(pk.Species, pk.Form, pk.IsShiny, EntityContext.Gen4, pk.Nickname, $"Level {pk.CurrentLevel}"),
                        Ui.Btn("Open", () => Files.OpenPokemon(pk.Clone()).Forget(), "pencil", "small"))))));
            return Ui.V(12,
                Ui.Hz(8, Ui.Chip(video.ChecksumValid ? "Checksum valid" : "Checksum invalid", video.ChecksumValid ? "ok" : "bad"), Ui.Txt($"Block 0x{video.BlockID:X4}", "faint small").Mid()),
                Ui.Hz(8, Ui.Btn("Import…", () => Import(i).Forget(), "file-up", "small"), Ui.Btn("Export…", () => Files.SaveBytes("Export battle video", $"{PathUtil.CleanFileName(video.GetName())}.{BattleVideo4.Extension}", BattleVideo4.Extension, Data.GetBattleVideo(i)!.Data.ToArray()).Forget(), "file-down", "small")),
                Ui.Cols(2, 10, players));
        }
        return Page(Ui.Section("Battle videos", Ui.Txt("Videos recorded at the Battle Frontier and in Wi-Fi battles", "muted wrap"),
            Lists.MasterDetail(F, () => slots, (f, i) => Ui.V(0, Ui.Txt($"Video {i + 1}"), f.Label(() => Title(i), "faint caption")), Detail, 230, 560, null, _open, i => _open = i)));
    }

    private async Task Import(int index)
    {
        var target = Data.GetBattleVideo(index);
        if (target is null || await Files.PickFile("Import battle video") is not { } path)
            return;
        var data = await File.ReadAllBytesAsync(path);
        if (!BattleVideo4.IsValid(data))
        {
            await Dialogs.Error("That isn't a battle video", $"Battle videos are {BattleVideo4.SIZE_USED:N0} bytes.");
            return;
        }
        var state = BattleVideo4.DetectEncryption(data);
        if (state == BattleVideo4DecryptionState.Invalid)
        {
            await Dialogs.Error("That battle video is damaged");
            return;
        }
        Do(() =>
        {
            // The slot keeps its own block details; only the video itself is replaced.
            var video = new BattleVideo4(data) { IsDecrypted = state == BattleVideo4DecryptionState.Decrypted, Magic = target.Magic, Revision = target.Revision, BlockSize = target.BlockSize, BlockID = target.BlockID };
            video.RefreshChecksums();
            video.Encrypt();
            video.Data.CopyTo(target.Data);
        });
        Dialogs.Toast("Imported the battle video", "file-up");
    }
}

/// <summary>Korean Diamond, Pearl and Platinum saves differ from the others in one number; this switches between them.</summary>
public sealed class Region4 : SaveEditor<SAV4>
{
    public override Control Build()
    {
        bool Korean() => Data.Magic == SAV4.MAGIC_KOREAN;
        return Page(Ui.Section("Korean or international save",
            Ui.Txt("Korean copies of the game mark their saves differently. Switch this to move a save between a Korean cartridge and a Japanese, American or European one.", "muted wrap"),
            F.Row("This save is for", F.Label(() => Korean() ? "Korean games" : "Japanese, American and European games", "strong")),
            Ui.Btn("Switch", () => Switch().Forget(), "shuffle", "small").Left().Id("g4-korean")));
    }

    private async Task Switch()
    {
        bool korean = Data.Magic == SAV4.MAGIC_KOREAN;
        if (!await Dialogs.Confirm(korean ? "Make this an international save?" : "Make this a Korean save?", "Only do this if you are moving the save to the other kind of cartridge.", "Switch"))
            return;
        Do(() => Data.Magic = korean ? SAV4.MAGIC_JAPAN_INTL : SAV4.MAGIC_KOREAN);
        Dialogs.Toast("Switched the save", "check");
    }
}
