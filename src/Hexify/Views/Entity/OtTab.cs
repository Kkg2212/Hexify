using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Views.Entity;

/// <summary>Who caught the Pokémon, who has it now, and identifiers.</summary>
public static class OtTab
{
    private static Session S => Session.Current;

    public static Control Build(EntityEditor ed)
    {
        var f = ed.F;
        var pk = ed.Pk;
        var format = pk.Format;

        var ot = f.Text(() => ed.Pk.OriginalTrainerName, v => ed.Pk.OriginalTrainerName = v, pk.MaxStringLengthTrainer).Id("ot-name");
        var otBytes = Ui.IconBtn("type", "Special characters and raw bytes", () => TextBytesSheet.Show(ed, TextBytesSheet.Target.OT).Forget(), "ghost small");
        var otGender = MainTab.GenderPicker(f, () => ed.Pk.OriginalTrainerGender, v => ed.Pk.OriginalTrainerGender = v);
        var mine = Ui.Btn("Use mine", () => ed.Change(p => ApplyTrainer(p, S.Sav)), "user", "small").Tip("Copy the trainer from this save file").Id("ot-use-mine");

        var handler = format >= 6 ? HandlerGroup(ed) : null;
        return Ui.V(8,
            EntityEditor.Group(Loc.T("Main.GB_OT", "Original trainer"), mine,
                ed.Row("Label_OT", "Name", Ui.Row("*,Auto,Auto", 6, ot, otBytes, format >= 2 ? otGender : null)),
                f.Row("ID", IdRow(f, () => ed.Pk, format), Privacy.Shown),
                pk is IRegionOrigin ? RegionRows(ed) : null),
            handler,
            format >= 6 && pk is not PB7 ? EntityEditor.Group(Loc.T("Main.BTN_History", "Memories"), Ui.Btn("Edit", () => MemorySheets.Memories(ed).Forget(), "heart", "small").Id("edit-memories"),
                f.Label(() => MemorySheets.Summary(ed.Pk), "muted small wrap")) : null,
            f.Secret(EntityEditor.Group("Identifiers",
                format >= 6 ? ed.Row("Label_EncryptionConstant", "Encryption constant", Ui.Hz(6, f.Hex(() => ed.Pk.EncryptionConstant, v => ed.Pk.EncryptionConstant = (uint)v, 8, 104), Ui.IconBtn("shuffle", "New encryption constant", () => ed.Change(p => p.SetRandomEC()), "small"))) : null,
                pk is IHomeTrack ? ed.Row("L_HomeTracker", "HOME tracker", f.Hex(() => ((IHomeTrack)ed.Pk).Tracker, v => ((IHomeTrack)ed.Pk).Tracker = v, 16)) : null,
                format >= 3 ? f.Row("Shiny value", f.Label(() => $"PSV {ed.Pk.PSV:0000}   TSV {ed.Pk.TSV:0000}   XOR {ed.Pk.ShinyXor}", "muted num small")) : null,
                pk.ExtraBytes.Length != 0 && format >= 3 ? ExtraBytes(ed) : null)));
    }

    /// <summary>Trainer ID fields in the format the games display.</summary>
    public static Control IdRow(Form f, Func<ITrainerID32> get, byte format)
    {
        // The format depends on the game a Pokémon comes from, which can change while this is open.
        bool Six() => get().TrainerIDDisplayFormat is TrainerIDFormat.SixDigit;
        NumberBox Field(Func<decimal> six, Func<decimal> sixteen, decimal maxSix, int padSix, double widthSix, Func<uint, bool> fits, Action<uint> set)
        {
            var box = new NumberBox { Min = 0 };
            box.Edited += v =>
            {
                if (!Six() || fits((uint)v)) { f.Set(() => set((uint)v)); return; }
                Dialogs.Toast("That trainer ID and secret ID can't go together. The highest pair is 967295 with secret ID 4294.", "triangle-alert", bad: true);
                f.Refresh();
            };
            return f.Track(box, x =>
            {
                (x.Max, x.PadDigits, x.Width) = Six() ? (maxSix, padSix, widthSix) : (ushort.MaxValue, 5, 74);
                x.Value = Six() ? six() : sixteen();
            });
        }
        var tid = Field(() => get().GetTrainerTID7(), () => get().TID16, 999_999, 6, 84, v => get().IsValidTrainerID7(get().GetTrainerSID7(), v), v => { if (Six()) get().SetTrainerTID7(v); else get().TID16 = (ushort)v; });
        var sid = Field(() => get().GetTrainerSID7(), () => get().SID16, 4294, 4, 64, v => get().IsValidTrainerID7(v, get().GetTrainerTID7()), v => { if (Six()) get().SetTrainerSID7(v); else get().SID16 = (ushort)v; });
        tid.Named("Trainer ID").Id("tid");
        sid.Named("Secret ID").Id("sid");
        return format >= 3 ? Ui.Hz(8, tid, Ui.Txt("Secret", "muted"), sid) : tid;
    }

    /// <summary>Same fields PKHeX fills when you click the trainer box.</summary>
    public static void ApplyTrainer(PKM pk, SaveFile sav)
    {
        if (string.IsNullOrWhiteSpace(sav.OT))
            return;
        pk.OriginalTrainerName = sav.OT;
        pk.OriginalTrainerGender = (byte)(sav.Gender & 1);
        pk.ID32 = sav.ID32;
        if (sav.Version.IsValidSavedVersion())
            pk.Version = sav.Version;
        pk.Language = sav.Language <= 0 ? (int)LanguageID.English : sav.Language;
        if (sav is IRegionOriginReadOnly o && pk is IRegionOrigin r)
            (r.ConsoleRegion, r.Country, r.Region) = (o.ConsoleRegion, o.Country, o.Region);
        if (sav is SAV1 s1 && pk is PK1 p1) s1.OriginalTrainerTrash.CopyTo(p1.OriginalTrainerTrash);
        else if (sav is SAV2 s2 && pk is PK2 p2) s2.OriginalTrainerTrash.CopyTo(p2.OriginalTrainerTrash);
        if (!pk.IsNicknamed && pk.Species != 0)
            pk.Nickname = pk.IsEgg ? SpeciesName.GetEggName(pk.Language, pk.Format) : SpeciesName.GetSpeciesNameGeneration(pk.Species, pk.Language, pk.Format);
    }

    private static Control HandlerGroup(EntityEditor ed)
    {
        var f = ed.F;
        var name = f.Text(() => ed.Pk.HandlingTrainerName, v =>
        {
            ed.Pk.HandlingTrainerName = v;
            if (string.IsNullOrWhiteSpace(v))
                (ed.Pk.CurrentHandler, ed.Pk.HandlingTrainerGender) = (0, 0); // nobody else has it
        }, ed.Pk.MaxStringLengthTrainer);
        var gender = MainTab.GenderPicker(f, () => ed.Pk.HandlingTrainerGender, v => ed.Pk.HandlingTrainerGender = v);
        var friendship = f.Num(() => ed.Pk.HandlingTrainerFriendship, v => ed.Pk.HandlingTrainerFriendship = (byte)v, 0, 255, 64);
        bool Has() => ed.Pk.HandlingTrainerName.Length != 0;
        var mine = Ui.Btn("Use mine", () => ed.Change(pk =>
        {
            var sav = S.Sav;
            if (sav.OT.Length == 0 || sav.IsOriginalHandler(pk, false))
            {
                Dialogs.Toast("You are its original trainer, so there is no other trainer to set", "info");
                return;
            }
            pk.HandlingTrainerName = sav.OT;
            pk.HandlingTrainerGender = (byte)(sav.Gender & 1);
            pk.CurrentHandler = 1;
            if (pk is IHandlerLanguage l)
                l.HandlingTrainerLanguage = (byte)sav.Language;
        }), "user", "small").Tip("Make this save's trainer the current owner");
        IReadOnlyList<ComboItem> languages = [new("None", 0), .. GameInfo.FilteredSources.Languages];
        return EntityEditor.Group(Loc.T("Main.GB_nOT", "Latest other trainer"), mine,
            ed.Row("Label_PrevOT", "Name", Ui.Row("*,Auto,Auto", 6, name, Ui.IconBtn("type", "Special characters and raw bytes", () => TextBytesSheet.Show(ed, TextBytesSheet.Target.HT).Forget(), "ghost small"), f.When(gender, Has))),
            ed.Pk is IHandlerLanguage ? f.When(ed.Row("L_LanguageHT", "Language", f.Pick(languages, () => ((IHandlerLanguage)ed.Pk).HandlingTrainerLanguage, v => ((IHandlerLanguage)ed.Pk).HandlingTrainerLanguage = (byte)v)), Has) : null,
            f.When(ed.Row("L_FriendshipHT", "Friendship", friendship.Left()), Has),
            f.When(ed.Row("L_CurrentHandler", "Held by", f.Pick(["Original trainer", "Other trainer"], () => ed.Pk.CurrentHandler & 1, v => ed.Pk.CurrentHandler = (byte)v)), Has));
    }

    private static Control RegionRows(EntityEditor ed)
    {
        var f = ed.F;
        IRegionOrigin R() => (IRegionOrigin)ed.Pk;
        var (country, region) = Places(f, () => R().Country, v => R().Country = (byte)v, () => R().Region, v => R().Region = (byte)v);
        return Ui.V(8, ed.Row("Label_Country", "Country", country), ed.Row("Label_SubRegion", "Region", region),
            ed.Row("Label_3DSRegion", "3DS region", f.Pick(GameInfo.FilteredSources.ConsoleRegions, () => R().ConsoleRegion, v => R().ConsoleRegion = (byte)v)));
    }

    /// <summary>A country picker and a picker for the regions inside it.</summary>
    /// <param name="set">Generations 4 and 5 have their own place lists: "gen4_" or "gen5_".</param>
    public static (Picker Country, Picker Region) Places(Form f, Func<int> country, Action<int> setCountry, Func<int> region, Action<int> setRegion, string set = "")
    {
        var a = f.Pick(PlaceList($"{set}countries"), country, v => { setCountry(v); setRegion(0); });
        var b = f.Pick(() =>
        {
            if (country() == 0) return NoPlace;
            var list = PlaceList($"{set}sr_{country():000}");
            return list.Count > 1 || set.Length == 0 ? list : PlaceList($"{set}sr_default");
        }, region, setRegion);
        return (a, b);
    }

    private static readonly IReadOnlyList<ComboItem> NoPlace = [new("", 0)];
    private static readonly Dictionary<(string, string), IReadOnlyList<ComboItem>> PlaceCache = [];

    private static IReadOnlyList<ComboItem> PlaceList(string file)
    {
        var key = (file, Loc.Language);
        if (!PlaceCache.TryGetValue(key, out var list))
        {
            try { list = Util.GetCountryRegionList(file, Loc.Language); }
            catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or NullReferenceException) { list = NoPlace; } // unused country numbers have no list
            PlaceCache[key] = list;
        }
        return list;
    }

    private static Control ExtraBytes(EntityEditor ed)
    {
        var f = ed.F;
        var offsets = ed.Pk.ExtraBytes.ToArray();
        int selected = offsets[0];
        var pick = f.Pick([.. offsets.Select(o => new ComboItem($"0x{o:X2}", o))], () => selected, v => selected = v, null, false, 90);
        var value = f.Num(() => ed.Pk.Data[selected], v => ed.Pk.Data[selected] = (byte)v, 0, 255, 64);
        return ed.Row("L_ExtraBytes", "Unused byte", Ui.Hz(8, pick, value), tip: "Bytes the game leaves unused");
    }
}
