using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Editors.Common;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Editors.Gen6;

/// <summary>Generations 5 and 6 share one Pokédex layout: flags by gender and shininess, forms and languages.</summary>
public sealed class RegionDex : DexEditor
{
    private Zukan5? Five => (Sav as SAV5)?.Zukan;
    private Zukan6? Six => Sav switch { SAV6XY xy => xy.Zukan, SAV6AO ao => ao.Zukan, _ => null };
    private Zukan6XY? XY => Six as Zukan6XY;
    private Zukan6AO? AO => Six as Zukan6AO;
    private int LastLanguageSpecies => Five is not null ? (int)Species.Arceus : Sav.MaxSpeciesID; // Gen 5 only translates up to Arceus

    protected override IReadOnlyList<DexRow> Rows() => National(Sav.MaxSpeciesID);
    protected override bool Seen(DexRow r) => Five?.GetSeen(r.Species) ?? Six!.GetSeen(r.Species);
    protected override bool Caught(DexRow r) => Five?.GetCaught(r.Species) ?? Six!.GetCaught(r.Species);

    private bool GetSeen(ushort s, int i) => Five?.GetSeen(s, i) ?? Six!.GetSeen(s, i);
    private void SetSeen(ushort s, int i, bool v) { Five?.SetSeen(s, i, v); Six?.SetSeen(s, i, v); }
    private bool GetShown(ushort s, int i) => Five?.GetDisplayed(s, i) ?? Six!.GetDisplayed(s, i);
    private void SetShown(ushort s, int i, bool v) { Five?.SetDisplayed(s, i, v); Six?.SetDisplayed(s, i, v); }
    private void SetCaught(ushort s, bool v) { Five?.SetCaught(s, v); Six?.SetCaught(s, v); }
    private bool GetForm(int i, int region) => Five?.GetFormFlag(i, region) ?? Six!.GetFormFlag(i, region);
    private void SetForm(int i, int region, bool v) { Five?.SetFormFlag(i, region, v); Six?.SetFormFlag(i, region, v); }

    protected override Control Header() => Ui.Wrap(18,
        F.Toggle("National Pokédex unlocked", () => Five?.IsNationalDexUnlocked ?? Six!.IsNationalDexUnlocked, v =>
        {
            if (Five is { } a) a.IsNationalDexUnlocked = a.IsNationalDexMode = v;
            if (Six is { } b) b.IsNationalDexUnlocked = b.IsNationalDexMode = v;
        }),
        F.Toggle("National Pokédex open", () => Five?.IsNationalDexMode ?? Six!.IsNationalDexMode, v => { if (Five is { } a) a.IsNationalDexMode = v; if (Six is { } b) b.IsNationalDexMode = v; }),
        Ui.Hz(8, Ui.Txt("Opens on", "muted"), Parts.Species(F, () => Five?.InitialSpecies ?? Six!.InitialSpecies, v => { if (Five is { } a) a.InitialSpecies = (ushort)v; if (Six is { } b) b.InitialSpecies = (ushort)v; }, Sav.Context, 190).Named("Opens on")));

    protected override Control Detail(Form f, DexRow r)
    {
        var s = r.Species;
        var pi = Sav.Personal[s];
        var (index, count) = Five is { } five ? ((int)five.GetFormIndex(s).Index, (int)five.GetFormIndex(s).Count) : ((int)Six!.GetFormIndex(s).Index, (int)Six.GetFormIndex(s).Count);
        bool foreign = XY is not null && s <= (int)Species.Genesect;
        return Ui.V(14, Title(f, r, () => Complete(s), () => ClearOne(s)),
            Ui.Section("Progress",
                f.Row("Caught", f.Toggle(null, () => Caught(r), v => SetCaught(s, v))),
                foreign ? f.Row("From another game", f.Toggle(null, () => XY!.GetForeignFlag(s), v => XY!.SetForeignFlag(s, v)), tip: "Obtained in a game before X and Y") : null,
                AO is { } ao ? f.Row("Times seen", f.Num(() => ao.GetCountSeen(s), v => ao.SetCountSeen(s, (ushort)v), 0, ushort.MaxValue, 100), tip: "Used by the DexNav") : null,
                AO is { } ao2 ? f.Row("Times obtained", f.Num(() => ao2.GetCountObtained(s), v => ao2.SetCountObtained(s, (ushort)v), 0, ushort.MaxValue, 100)) : null,
                s == (int)Species.Spinda ? f.Row("Spinda pattern", f.Hex(() => Five?.Spinda ?? Six!.Spinda, v => { if (Five is { } a) a.Spinda = (uint)v; if (Six is { } b) b.Spinda = (uint)v; }, 8, 110)) : null),
            GenderGrid(f, i => GetSeen(s, i), (i, v) => SetSeen(s, i, v), i => GetShown(s, i), (i, v) => SetShown(s, i, v), !pi.OnlyFemale, !(pi.OnlyMale || pi.Genderless)),
            s > LastLanguageSpecies ? null : Languages(f, LanguageNames7, i => Five?.GetLanguageFlag(s, i) ?? Six!.GetLanguageFlag(s, i), (i, v) => { Five?.SetLanguageFlag(s, i, v); Six?.SetLanguageFlag(s, i, v); }),
            count == 0 ? null : Forms(f, s, FormNames(s, count), Column("Seen", 0), Column("Seen shiny", 1), Column("Shown", 2), Column("Shown shiny", 3)));

        (string, bool, Func<byte, bool>, Action<byte, bool>) Column(string title, int region) => (title, region % 2 == 1, form => GetForm(index + form, region), (form, v) =>
        {
            if (region >= 2 && v) // only one form is shown, and it has to be one that was seen
            {
                for (int i = 0; i < count; i++) { SetForm(index + i, 2, false); SetForm(index + i, 3, false); }
                SetForm(index + form, region - 2, true);
            }
            SetForm(index + form, region, v);
        });
    }

    private void Complete(ushort s)
    {
        Five?.GiveAll(s, true, Shinies, Language, EveryLanguage);
        Six?.GiveAll(s, true, Shinies, Language, EveryLanguage);
        if (AO is { } ao && ao.GetCountSeen(s) == 0) ao.SetCountSeen(s, 1);
    }

    private void ClearOne(ushort s)
    {
        SetCaught(s, false);
        for (int i = 0; i < 4; i++) { SetSeen(s, i, false); SetShown(s, i, false); }
        Five?.ClearSeen(s); Six?.ClearSeen(s);
        Five?.SetAllLanguage(s, false); Six?.SetAllLanguage(s, false);
        var (index, count) = Five is { } a ? ((int)a.GetFormIndex(s).Index, (int)a.GetFormIndex(s).Count) : ((int)Six!.GetFormIndex(s).Index, (int)Six.GetFormIndex(s).Count);
        for (int i = 0; i < count; i++)
            for (int region = 0; region < 4; region++)
                SetForm(index + i, region, false);
    }

    internal override void CompleteAll()
    {
        if (Five is { } a) a.IsNationalDexUnlocked = a.IsNationalDexMode = true;
        if (Six is { } b) b.IsNationalDexUnlocked = b.IsNationalDexMode = true;
        if (Sav is SAV6 six)
            six.EventWork.SetEventFlag(XY is not null ? 2642 : 2722, true); // Pokédex obtained
        for (ushort id = 1; id <= Sav.MaxSpeciesID; id++)
        {
            Five?.GiveAll(id, true, true, Language, true);
            Six?.GiveAll(id, true, true, Language, true);
            if (AO is { } ao && ao.GetCountObtained(id) == 0) ao.SetCountObtained(id, 1);
        }
    }

    protected override IEnumerable<Control> Bulk()
    {
        void SeenAll() { Five?.SeenAll(Shinies); Six?.SeenAll(Shinies); }
        void CaughtAll() { Five?.CaughtAll(Language, EveryLanguage); Six?.CaughtAll(Language, EveryLanguage); }
        void CaughtNone() { Five?.CaughtNone(); Six?.CaughtNone(); }
        void SeenNone()
        {
            Five?.SeenNone(); Six?.SeenNone();
            for (ushort s = 1; s <= Sav.MaxSpeciesID; s++) { Five?.ClearDisplayed(s); Six?.ClearDisplayed(s); }
        }
        yield return Mark("Complete everything", CompleteAll, "list-checks");
        yield return Mark("Everyone caught", () => { SeenAll(); CaughtAll(); }, "circle-check");
        yield return Mark("Everyone seen", SeenAll, "eye");
        yield return Ui.Sep();
        yield return Mark("Nobody caught", CaughtNone, "circle-x");
        yield return Mark("Nobody seen", () => { CaughtNone(); SeenNone(); }, "eye-off");
        yield return Ui.Sep();
        yield return Mark("Every form seen", () => { Five?.SetFormsSeen(Shinies); Six?.SetFormsSeen(Shinies); }, "layers");
        yield return Mark("First form only", () => { Five?.ClearFormSeen(); Six?.ClearFormSeen(); Five?.SetFormsSeen1(Shinies); Six?.SetFormsSeen1(Shinies); }, "layers");
        yield return Mark("No forms seen", () => { Five?.ClearFormSeen(); Six?.ClearFormSeen(); }, "layers");
        if (AO is { } ao)
        {
            yield return Ui.Sep();
            yield return Mark("DexNav: 999 encounters each", () => { for (ushort i = 1; i <= Sav.MaxSpeciesID; i++) ao.SetCountSeen(i, 999); }, "radio");
            yield return Mark("DexNav: reset encounters", () => { for (ushort i = 1; i <= Sav.MaxSpeciesID; i++) ao.SetCountSeen(i, 0); }, "rotate-ccw");
        }
        yield return Ui.Sep();
        yield return ShinyOption;
        yield return LanguageOption;
    }
}
