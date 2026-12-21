using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Editors.Common;
using PKHeX.Core;

namespace Hexify.Editors.Gen4;

public sealed class Dex4 : DexEditor
{
    private static readonly string[] Languages4 = ["JPN", "ENG", "FRE", "GER", "ITA", "SPA"];
    private SAV4 S4 => (SAV4)Sav;
    private Zukan4 Dex => S4.Dex;

    protected override IReadOnlyList<DexRow> Rows() => National(Sav.MaxSpeciesID);
    protected override bool Seen(DexRow r) => Dex.GetSeen(r.Species);
    protected override bool Caught(DexRow r) => Dex.GetCaught(r.Species);

    protected override Control Header()
    {
        string[] modes = Sav is SAV4HGSS ? ["Not received", "Simple", "National", "Other languages"] : ["Not received", "Simple", "Detects forms", "National", "Other languages"];
        return F.Row("Pokédex version", F.Pick(modes, () => Math.Min(S4.DexUpgraded, modes.Length - 1), v => S4.DexUpgraded = v, 190));
    }

    /// <summary>
    /// Forms in the order they were first seen. Two-form species use one bit per slot, where "both bits 1" means only the second form,
    /// the same scheme the game uses for genders.
    /// </summary>
    private List<byte> GetForms(ushort species)
    {
        if (!Dex.GetSeen(species))
            return [];
        var raw = Dex.GetForms(species);
        if (raw.Length == 2 && raw.All(z => z == Zukan4.FORM_NONE))
            return [1];
        var count = Zukan4.GetFormNames4Dex(species).Length;
        return [.. raw.Where(z => z < count).Distinct()];
    }

    private void SetForms(ushort species, IReadOnlyList<byte> forms)
    {
        var slots = Dex.GetForms(species).Length;
        if (slots == 0)
            return;
        if (species == (int)Species.Unown)
            Dex.SetForms(species, forms.ToArray());
        else if (slots == 2)
            Dex.SetForms(species, forms.Count == 0 ? [] : [forms[0], forms[^1]]);
        else
            Dex.SetForms(species, [.. forms, .. Enumerable.Repeat(Zukan4.FORM_NONE, Math.Max(0, slots - forms.Count))]);
    }

    private int GetGenders(ushort s) => (Dex.GetSeenGenderFirst(s), Dex.GetSeenGenderSecond(s)) switch { (0, 0) => 0, (1, 1) => 1, (0, 1) => 2, _ => 3 };
    private void SetGenders(ushort s, int mode)
    {
        Dex.SetSeenGenderFirst(s, mode is 1 or 3 ? 1 : 0);
        Dex.SetSeenGenderSecond(s, mode is 1 or 2 ? 1 : 0);
    }

    private void SetSeen(ushort s, bool value)
    {
        if (value) Dex.ModifyAll(s, Zukan4.SetDexArgs.SeenAll | Zukan4.SetDexArgs.SetAllForms);
        else Dex.ClearSeen(s);
    }

    protected override Control Detail(Form f, DexRow r)
    {
        var s = r.Species;
        bool dual = Sav.Personal[s].IsDualGender;
        var names = Zukan4.GetFormNames4Dex(s);
        var hasForms = Dex.GetForms(s).Length != 0;
        return Ui.V(14, Title(f, r, () => Dex.SetDexEntryAll(s), () => Dex.ClearDexEntryAll(s)),
            Ui.Section("Progress",
                f.Row("Seen", f.Toggle(null, () => Dex.GetSeen(s), v => SetSeen(s, v))),
                f.Row("Caught", f.Toggle(null, () => Dex.GetCaught(s), v => { if (v && !Dex.GetSeen(s)) SetSeen(s, true); Dex.SetCaught(s, v); })),
                dual ? f.Row("Genders seen", f.EnabledWhen(f.Pick(["Male only", "Female only", "Male first, then female", "Female first, then male"], () => GetGenders(s), v => SetGenders(s, v), 230), () => Dex.GetSeen(s))) : null),
            Dex.HasLanguage(s) ? Languages(f, Languages4, i => Dex.GetLanguageBitIndex(s, i), (i, v) => Dex.SetLanguageBitIndex(s, i, v)) : null,
            hasForms ? FormOrder(f, s, names) : null);
    }

    private Control FormOrder(Form f, ushort s, string[] names)
    {
        var rows = Enumerable.Range(0, names.Length).Select(i =>
        {
            var form = (byte)i;
            var sprite = s == (int)Species.Pichu ? (byte)(i == 2 ? 1 : 0) : form;
            void Toggle(bool v)
            {
                if (v && !Dex.GetSeen(s)) Dex.SetSeen(s);
                var list = GetForms(s);
                list.Remove(form);
                if (v) list.Add(form);
                SetForms(s, list);
            }
            return (Control)Ui.Row("Auto,36,*,60,Auto", 10, f.Check(null, () => GetForms(s).Contains(form), Toggle).Named(names[i]),
                Parts.Mini(s, sprite, Sav.Context), Ui.Txt(names[i]),
                f.Label(() => GetForms(s).IndexOf(form) is >= 0 and var n ? n == 0 ? "First" : $"{n + 1}" : "", "faint small num"),
                f.When(Ui.Btn("Make first", () => f.Set(() => { var l = GetForms(s); l.Remove(form); l.Insert(0, form); SetForms(s, l); }), null, "small ghost"), () => GetForms(s).IndexOf(form) > 0));
        });
        return Ui.Section("Forms, in the order they were seen", rows);
    }

    internal override void CompleteAll()
    {
        Dex.CompleteDex();
        S4.NationalDex = true;
        S4.DexUpgraded = Sav is SAV4HGSS ? 3 : 4;
        if (S4 is SAV4HGSS) S4.SetEventFlag(107, true); // Pokédex obtained
    }

    protected override IEnumerable<Control> Bulk()
    {
        void Each(Zukan4.SetDexArgs args) { for (ushort i = 1; i <= Sav.MaxSpeciesID; i++) Dex.ModifyAll(i, args, Zukan4.GetGen4LanguageBitIndex(Sav.Language)); }
        var lang = () => EveryLanguage ? Zukan4.SetDexArgs.SetAllLanguages : Zukan4.SetDexArgs.SetSingleLanguage;
        return
        [
            Mark("Complete everything", CompleteAll, "list-checks"),
            Mark("Everyone caught", () => Each(Zukan4.SetDexArgs.SeenAll | Zukan4.SetDexArgs.CaughtAll | lang()), "circle-check"),
            Mark("Everyone seen", () => Each(Zukan4.SetDexArgs.SeenAll), "eye"), Ui.Sep(),
            Mark("Nobody caught", () => Each(Zukan4.SetDexArgs.CaughtNone), "circle-x"), Mark("Nobody seen", () => Each(Zukan4.SetDexArgs.None), "eye-off"), Ui.Sep(), LanguageOption,
        ];
    }
}
