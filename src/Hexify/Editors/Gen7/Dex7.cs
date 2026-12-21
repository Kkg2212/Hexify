using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Editors.Common;
using PKHeX.Core;

namespace Hexify.Editors.Gen7;

/// <summary>Sun/Moon, Ultra Sun/Ultra Moon and Let's Go. Forms have their own line; caught and language flags belong to the species.</summary>
public sealed class Dex7 : DexEditor
{
    private Zukan7 Dex => Sav switch { SAV7b gg => gg.Blocks.Zukan, SAV7 s7 => s7.Zukan, _ => throw new InvalidOperationException() };
    private Zukan7b? Sizes => Dex as Zukan7b;
    private bool IsSpecies(int index) => index < Sav.MaxSpeciesID;

    protected override IReadOnlyList<DexRow> Rows()
    {
        var rows = National(Sav.MaxSpeciesID).Select(r => r with { Index = r.Species - 1 }).ToList();
        for (ushort s = 1; s <= Sav.MaxSpeciesID; s++)
        {
            var fc = Sav.Personal[s].FormCount;
            var names = fc > 1 ? FormNames(s, fc) : [];
            for (int f = 1; f < fc; f++)
            {
                if (Dex.GetDexFormIndex(s, fc, f) is >= 0 and var i)
                    rows.Add(new DexRow(i, s, (byte)f, s.ToString("000"), $"{NameOf(s)} ({names[f].Name})"));
            }
        }
        if (Sizes is not null) // Let's Go only has the original 151, Meltan and Melmetal
            rows.RemoveAll(r => r.Species is > 151 and not (808 or 809));
        return rows;
    }

    private ushort Id(DexRow r) => (ushort)(r.Index + 1);
    protected override bool Seen(DexRow r) => IsSpecies(r.Index) ? Dex.GetSeen(r.Species) : Enumerable.Range(0, 4).Any(i => Dex.GetSeen(Id(r), i));
    protected override bool Caught(DexRow r) => Dex.GetCaught(r.Species);

    private (bool Male, bool Female) Genders(int index)
    {
        var g = Dex.GetBaseSpeciesGenderValue(index);
        return (g != PersonalInfo.RatioMagicFemale, g is not (PersonalInfo.RatioMagicMale or PersonalInfo.RatioMagicGenderless));
    }

    protected override Control Detail(Form f, DexRow r)
    {
        var id = Id(r);
        var (male, female) = Genders(r.Index);
        bool species = IsSpecies(r.Index);
        return Ui.V(14, Title(f, r, () => Complete(r.Index, true, true), () => Clear(r.Index, true)),
            species ? Ui.Section("Progress", f.Row("Caught", f.Toggle(null, () => Dex.GetCaught(id), v => Dex.SetCaught(id, v)))) : null,
            GenderGrid(f, i => Dex.GetSeen(id, i), (i, v) => Dex.SetSeen(id, i, v), i => Dex.GetDisplayed(r.Index, i), (i, v) => Dex.SetDisplayed(r.Index, i, v), male, female),
            species ? Languages(f, LanguageNames9, i => Dex.GetLanguageFlag(r.Index, i), (i, v) => Dex.SetLanguageFlag(r.Index, i, v)) : null,
            SizeRecords(f, r));
    }

    private Control? SizeRecords(Form f, DexRow r)
    {
        if (Sizes is not { } dex || !Zukan7b.TryGetSizeEntryIndex(r.Species, r.Form, out var index))
            return null;
        (DexSizeType Type, string Name)[] kinds = [(DexSizeType.MinHeight, "Shortest"), (DexSizeType.MaxHeight, "Tallest"), (DexSizeType.MinWeight, "Lightest"), (DexSizeType.MaxWeight, "Heaviest")];
        var rows = kinds.Select(k =>
        {
            (byte H, byte W, bool Flag, bool Used) Get() { var used = dex.GetSizeData(k.Type, index, out var h, out var w, out var flag); return (h, w, flag, used); }
            void Set(byte h, byte w, bool flag) => dex.SetSizeData(k.Type, index, h, w, flag);
            return (Control)Ui.Row("90,Auto,70,90,70,90,Auto", 10, Ui.Txt(k.Name),
                f.Check(null, () => Get().Used, v => { if (v) Set((byte)((int)k.Type % 2 == 0 ? 0 : 255), (byte)((int)k.Type % 2 == 0 ? 0 : 255), false); else Set(Zukan7b.DefaultEntryValueH, Zukan7b.DefaultEntryValueW, false); }).Named($"{k.Name} recorded"),
                Ui.Txt("Height", "muted"), f.EnabledWhen(f.Num(() => Get().H, v => { var g = Get(); Set((byte)v, g.W, g.Flag); }, 0, 255, 80), () => Get().Used).Named($"{k.Name} height"),
                Ui.Txt("Weight", "muted"), f.EnabledWhen(f.Num(() => Get().W, v => { var g = Get(); Set(g.H, (byte)v, g.Flag); }, 0, 255, 80), () => Get().Used).Named($"{k.Name} weight"),
                f.EnabledWhen(f.Check("New", () => Get().Flag, v => { var g = Get(); Set(g.H, g.W, v); }), () => Get().Used));
        });
        return Ui.Section("Size records", rows);
    }

    /// <summary>Marks one line as seen and, for a species, caught.</summary>
    private void Complete(int index, bool caught, bool languages)
    {
        var id = (ushort)(index + 1);
        var (male, female) = Genders(index);
        for (int i = 0; i < 4; i++)
            if (i % 2 == 0 ? male : female) Dex.SetSeen(id, i, true);
        if (IsSpecies(index) && !Enumerable.Range(0, 4).Any(i => Dex.GetDisplayed(index, i)))
            Dex.SetDisplayed(index, male ? 0 : 1, true);
        if (!caught || !IsSpecies(index))
            return;
        Dex.SetCaught(id);
        var mine = Sav.Language > 5 ? Sav.Language - 2 : Sav.Language - 1;
        for (int i = 0; i < 9; i++)
            if (languages || i == mine) Dex.SetLanguageFlag(index, i, true);
    }

    private void Clear(int index, bool seen)
    {
        var id = (ushort)(index + 1);
        if (IsSpecies(index))
        {
            Dex.SetCaught(id, false);
            for (int i = 0; i < 9; i++) Dex.SetLanguageFlag(index, i, false);
        }
        if (!seen)
            return;
        for (int i = 0; i < 4; i++) { Dex.SetSeen(id, i, false); Dex.SetDisplayed(index, i, false); }
        if (Sizes is { } dex && IsSpecies(index) && Zukan7b.TryGetSizeEntryIndex(id, 0, out var entry))
            foreach (var t in Enum.GetValues<DexSizeType>()) dex.SetSizeData(t, entry, Zukan7b.DefaultEntryValueH, Zukan7b.DefaultEntryValueW);
    }

    private void Each(bool caught, bool languages)
    {
        foreach (var s in Rows().Where(r => IsSpecies(r.Index)))
        {
            Complete(s.Index, caught, languages);
            if (Sizes is { } dex)
            {
                if (caught && Zukan7b.TryGetSizeEntryIndex(s.Species, 0, out var entry))
                {
                    foreach (var t in Enum.GetValues<DexSizeType>())
                        if (!dex.GetSizeData(t, entry, out _, out _, out _)) dex.SetSizeData(t, entry, (byte)((int)t % 2 == 0 ? 0 : 255), (byte)((int)t % 2 == 0 ? 0 : 255));
                }
                if (s.Species is (int)Species.Pikachu or (int)Species.Eevee)
                    continue; // the partner forms are never recorded by the game
            }
            foreach (var form in Dex.GetAllFormEntries(s.Species).Where(i => i >= Sav.MaxSpeciesID).Distinct())
                Complete(form, caught, languages);
        }
    }

    internal override void CompleteAll()
    {
        Each(true, true);
        if (Sav is SAV7b letsGo)
            letsGo.EventWork.SetFlag(EventVarType.System, 20); // FSYS_ZUKAN_COMPLETE
        else
            Dex.NationalDex = true;
    }

    protected override IEnumerable<Control> Bulk() =>
    [
        Mark("Complete everything", CompleteAll, "list-checks"), Mark("Everyone caught", () => Each(true, EveryLanguage), "circle-check"), Mark("Everyone seen", () => Each(false, false), "eye"), Ui.Sep(),
        Mark("Nobody caught", () => { foreach (var r in Rows()) Clear(r.Index, false); }, "circle-x"), Mark("Nobody seen", () => { foreach (var r in Rows()) Clear(r.Index, true); }, "eye-off"), Ui.Sep(), LanguageOption,
    ];
}
