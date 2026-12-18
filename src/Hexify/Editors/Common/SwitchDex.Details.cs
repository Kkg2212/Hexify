using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Editors.Common;

/// <summary>What each Switch game records for one Pokédex entry.</summary>
public sealed partial class SwitchDex
{
    // Pokédex language flags are stored by language number, skipping the unused 6.
    private static readonly int[] DexLanguages = [1, 2, 3, 4, 5, 7, 8, 9, 10];

    protected override Control Detail(Form f, DexRow r) => Sav switch
    {
        SAV8SWSH sw => Swsh(f, r, sw),
        SAV8BS bd => Bdsp(f, r, bd),
        SAV8LA la => Hisui(f, r, la),
        SAV9SV { SaveRevision: 0 } sv => Paldea(f, r, sv),
        SAV9SV sv => Kitakami(f, r, sv),
        SAV9ZA za => Lumiose(f, r, za),
        _ => Ui.Txt(r.Name, "h2"),
    };

    private IReadOnlyList<(byte Form, string Name)> AllForms(ushort species) => FormNames(species, Math.Max(1, (int)Sav.Personal[species].FormCount));

    private Control LanguagePills(Form f, Func<int, bool> get, Action<int, bool> set) => Languages(f, LanguageNames9, i => get(DexLanguages[i]), (i, v) => set(DexLanguages[i], v));

    private static Control Display(params Control?[] rows) => Ui.Section("Shown in the Pokédex", rows);

    private Control Swsh(Form f, DexRow r, SAV8SWSH sw)
    {
        var z = sw.Zukan;
        var sp = r.Species;
        var forms = AllForms(sp).ToList();
        if (Gigantamax.CanToggle(sp, 0, sp, 0))
            forms.Add((63, "Gigantamax"));
        (string, bool, Func<byte, bool>, Action<byte, bool>) Seen(string title, int region, bool shiny) => (title, shiny, form => z.GetSeenRegion(sp, form, region), (form, v) => z.SetSeenRegion(sp, form, region, v));
        var genders = Sav.Personal[sp];
        var displayForms = AllForms(sp).Select(x => new ComboItem(x.Name, x.Form)).ToList();
        return Ui.V(14,
            Title(f, r, () => z.SetDexEntryAll(sp, Shinies), () => z.ClearDexEntryAll(sp), f.Label(() => z.GetCaught(sp) ? "Caught" : z.GetSeen(sp) ? "Seen" : "Not seen", "muted")),
            Forms(f, sp, forms, Seen("Seen ♂", 0, false), Seen("Seen ♀", 1, false), Seen("Seen shiny ♂", 2, true), Seen("Seen shiny ♀", 3, true)),
            Ui.Section("Caught",
                f.Row("Caught", f.Toggle(null, () => z.GetCaught(sp), v => z.SetCaught(sp, v))),
                f.Row("Gigantamax caught", f.Toggle(null, () => z.GetCaughtGigantamaxed(sp), v => z.SetCaughtGigantamax(sp, v))),
                sp == (ushort)Species.Urshifu ? f.Row("Rapid Strike Gigantamax", f.Toggle(null, () => z.GetCaughtGigantamax1(sp), v => z.SetCaughtGigantamax1(sp, v))) : null,
                f.Row("Times battled", f.Num(() => (decimal)z.GetBattledCount(sp), v => z.SetBattledCount(sp, (uint)v), 0, uint.MaxValue, 120))),
            Display(
                displayForms.Count > 1 ? f.Row("Form", f.Pick(displayForms, () => (int)z.GetFormDisplayed(sp), v => z.SetFormDisplayed(sp, (uint)v), width: 220)) : null,
                genders.IsDualGender ? f.Row("Gender", f.Pick(["Male", "Female"], () => (int)Math.Min(1, z.GetGenderDisplayed(sp)), v => z.SetGenderDisplayed(sp, (uint)v), 160)) : null,
                f.Row("Shiny", f.Toggle(null, () => z.GetDisplayShiny(sp), v => z.SetDisplayShiny(sp, v))),
                f.Row("Dynamax", f.Toggle(null, () => z.GetDisplayDynamaxInstead(sp), v => z.SetDisplayDynamaxInstead(sp, v)), tip: "Show the Dynamax picture instead")),
            LanguagePills(f, l => z.GetIsLanguageObtained(sp, l), (l, v) => z.SetIsLanguageObtained(sp, l, v)));
    }

    private Control Bdsp(Form f, DexRow r, SAV8BS bd)
    {
        var z = bd.Zukan;
        var sp = r.Species;
        var states = Enum.GetValues<ZukanState8b>().Select(s => new ComboItem(s switch { ZukanState8b.HeardOf => "Heard of", ZukanState8b.None => "Unknown", _ => s.ToString() }, (int)s)).ToList();
        bool G(int which) { z.GetGenderFlags(sp, out var m, out var fe, out var ms, out var fs); return which switch { 0 => m, 1 => fe, 2 => ms, _ => fs }; }
        void SetG(int which, bool v)
        {
            z.GetGenderFlags(sp, out var m, out var fe, out var ms, out var fs);
            switch (which) { case 0: m = v; break; case 1: fe = v; break; case 2: ms = v; break; default: fs = v; break; }
            z.SetGenderFlags(sp, m, fe, ms, fs);
        }
        int formCount = Zukan8b.GetFormCount(sp);
        var forms = formCount == 0 ? null : FormNames(sp, formCount);
        return Ui.V(14,
            Title(f, r, () => z.SetDexEntryAll(sp, Shinies), () => z.ClearDexEntryAll(sp)),
            Ui.Section("Entry", f.Row("State", f.Pick(states, () => (int)z.GetState(sp), v => z.SetState(sp, (ZukanState8b)v), width: 180)),
                f.Row("Seen", Ui.Wrap(12, f.Check("Male", () => G(0), v => SetG(0, v)), f.Check("Female", () => G(1), v => SetG(1, v)), f.Check("Shiny male", () => G(2), v => SetG(2, v)), f.Check("Shiny female", () => G(3), v => SetG(3, v))))),
            forms is null ? null : Forms(f, sp, forms, ("Seen", false, form => z.GetHasFormFlag(sp, form, false), (form, v) => z.SetHasFormFlag(sp, form, false, v)), ("Seen shiny", true, form => z.GetHasFormFlag(sp, form, true), (form, v) => z.SetHasFormFlag(sp, form, true, v))),
            LanguagePills(f, l => z.GetLanguageFlag(sp, l), (l, v) => z.SetLanguageFlag(sp, l, v)));
    }

    protected override Control? Header() => Sav switch
    {
        SAV8BS bd => Ui.Wrap(16, F.Toggle("Sinnoh Pokédex", () => bd.Zukan.HasRegionalDex, v => bd.Zukan.HasRegionalDex = v), F.Toggle("National Pokédex", () => bd.Zukan.HasNationalDex, v => bd.Zukan.HasNationalDex = v)),
        _ => null,
    };

    private static readonly string[] Wild8a = ["Male", "Female", "Alpha male", "Alpha female", "Shiny male", "Shiny female", "Shiny alpha male", "Shiny alpha female"];

    private Control Hisui(Form f, DexRow r, SAV8LA la)
    {
        var d = la.PokedexSave;
        var sp = r.Species;
        int index = PokedexSave8a.GetDexIndex(PokedexType8a.Hisui, sp);
        var tasks = index == 0 ? [] : PokedexConstants8a.ResearchTasks[index - 1];
        var forms = AllForms(sp).Where(x => d.HasFormStorage(sp, x.Form) && !d.IsBlacklisted(sp, x.Form)).ToList();
        Control FormFlags((byte Form, string Name) x)
        {
            var g = Ui.G("*,Auto,Auto,Auto", string.Join(',', Enumerable.Repeat("Auto", 9)), Ui.Txt("Seen in the wild", "muted small strong").At(0, 1), Ui.Txt("Obtained", "muted small strong").At(0, 2), Ui.Txt("Caught in the wild", "muted small strong").At(0, 3));
            g.ColumnSpacing = 18; g.RowSpacing = 4;
            for (int b = 0; b < Wild8a.Length; b++)
            {
                int bit = b;
                g.Children.Add(Ui.Txt(Wild8a[b]).At(b + 1));
                g.Children.Add(f.Check(null, () => (d.GetPokeSeenInWildFlags(sp, x.Form) & (1 << bit)) != 0, v => d.SetPokeSeenInWildFlags(sp, x.Form, Flip(d.GetPokeSeenInWildFlags(sp, x.Form), bit, v))).Named($"{x.Name} {Wild8a[bit]} seen").Center().At(b + 1, 1));
                g.Children.Add(f.Check(null, () => (d.GetPokeObtainFlags(sp, x.Form) & (1 << bit)) != 0, v => d.SetPokeObtainFlags(sp, x.Form, Flip(d.GetPokeObtainFlags(sp, x.Form), bit, v))).Named($"{x.Name} {Wild8a[bit]} obtained").Center().At(b + 1, 2));
                g.Children.Add(f.Check(null, () => (d.GetPokeCaughtInWildFlags(sp, x.Form) & (1 << bit)) != 0, v => d.SetPokeCaughtInWildFlags(sp, x.Form, Flip(d.GetPokeCaughtInWildFlags(sp, x.Form), bit, v))).Named($"{x.Name} {Wild8a[bit]} caught").Center().At(b + 1, 3));
            }
            return Ui.Section(forms.Count > 1 ? $"Seen and caught: {x.Name}" : "Seen and caught", g);
        }
        static byte Flip(byte value, int bit, bool on) => (byte)(on ? value | (1 << bit) : value & ~(1 << bit));
        Control Task(int i)
        {
            var t = tasks[i];
            string about = t.Task switch
            {
                PokedexResearchTaskType8a.UseMove => $"Use {GameInfo.Strings.Move[t.Move]}",
                PokedexResearchTaskType8a.DefeatWithMoveType => $"Defeat with {GameInfo.Strings.Types[(int)t.Type]} moves",
                _ => Loc.Words(t.Task.ToString()),
            };
            int Current() { d.GetResearchTaskLevel(sp, i, out _, out var cur, out _); return cur; }
            string Levels() { d.GetResearchTaskLevel(sp, i, out var reported, out _, out var unreported); return $"Level {reported} of {t.TaskThresholds.Length}" + (unreported > reported ? $", {unreported - reported} more to report" : ""); }
            bool editable = t.Task is not (PokedexResearchTaskType8a.ObtainForms or PokedexResearchTaskType8a.PartOfArceus or PokedexResearchTaskType8a.SpeciesQuest);
            return Ui.Row("*,Auto,130", 10, Ui.V(0, Ui.Txt(about), f.Label(Levels, "faint caption")),
                Ui.Txt(t.RequiredForCompletion ? "Needed" : "", "faint small").Mid(),
                editable ? f.Num(Current, v => d.SetResearchTaskProgressByForce(sp, t, v), 0, 60_000).Cls("compact").Named($"{about} progress")
                    // These count other things in the save rather than a number of their own.
                    : Ui.Txt(t.Task switch
                    {
                        PokedexResearchTaskType8a.ObtainForms => "Counts the forms caught below",
                        PokedexResearchTaskType8a.PartOfArceus => "Set by the story",
                        _ => "Done by finishing the request",
                    }, "faint small wrap").Mid());
        }
        var displayForms = AllForms(sp).Select(x => new ComboItem(x.Name, x.Form)).ToList();
        void SetDisplay(int? form = null, bool? gender = null, bool? shiny = null, bool? alpha = null)
            => d.SetSelectedGenderForm(sp, (byte)(form ?? d.GetSelectedForm(sp)), gender ?? d.GetSelectedGender1(sp), shiny ?? d.GetSelectedShiny(sp), alpha ?? d.GetSelectedAlpha(sp));
        return Ui.V(14,
            Title(f, r, () => CompleteResearch(la, [sp]), () => { foreach (var x in forms) { d.SetPokeSeenInWildFlags(sp, x.Form, 0); d.SetPokeObtainFlags(sp, x.Form, 0); d.SetPokeCaughtInWildFlags(sp, x.Form, 0); } }),
            Ui.Section("Research",
                f.Label(() => $"Research level {Math.Min(10, d.GetPokeResearchRate(sp) / 10)} of 10 ({d.GetPokeResearchRate(sp)} points)" + (d.IsPerfect(sp) ? ", perfect" : d.IsComplete(sp) ? ", complete" : ""), "strong"),
                f.Row("Path of Solitude", f.Toggle(null, () => d.GetSolitudeComplete(sp), v => d.SetSolitudeComplete(sp, v))),
                tasks.Length == 0 ? null : Ui.V(8, Enumerable.Range(0, tasks.Length).Select(Task)),
                tasks.Length == 0 ? null : Ui.Btn("Report research", () => f.Set(() => d.UpdateSpecificReportPoke(sp)), "book-open", "small").Left().Tip("Count progress the way reporting to Professor Laventon does")),
            Ui.V(14, forms.Select(FormFlags)),
            Display(
                displayForms.Count > 1 ? f.Row("Form", f.Pick(displayForms, () => d.GetSelectedForm(sp), v => SetDisplay(form: v), width: 220)) : null,
                PokedexSave8a.HasMultipleGenders(sp) ? f.Row("Female", f.Toggle(null, () => d.GetSelectedGender1(sp), v => SetDisplay(gender: v))) : null,
                f.Row("Shiny", f.Toggle(null, () => d.GetSelectedShiny(sp), v => SetDisplay(shiny: v))),
                f.Row("Alpha", f.Toggle(null, () => d.GetSelectedAlpha(sp), v => SetDisplay(alpha: v)))));
    }

    private Control Paldea(Form f, DexRow r, SAV9SV sv)
    {
        var z = sv.Zukan.DexPaldea;
        var sp = r.Species;
        string[] states = ["Unknown", "Heard of", "Seen", "Caught"];
        var forms = AllForms(sp);
        var displayForms = forms.Select(x => new ComboItem(x.Name, x.Form)).ToList();
        return Ui.V(14,
            Title(f, r, () => sv.Zukan.SetDexEntryAll(sp, Shinies), () => sv.Zukan.ClearDexEntryAll(sp)),
            Ui.Section("Entry", f.Row("State", f.Pick(states, () => (int)Math.Min(3, z.Get(sp).GetState()), v => z.Get(sp).SetState((uint)v), 180)),
                f.Row("Seen", Ui.Wrap(12, f.Check("Male", () => z.Get(sp).GetIsGenderSeen(0), v => z.Get(sp).SetIsGenderSeen(0, v)), f.Check("Female", () => z.Get(sp).GetIsGenderSeen(1), v => z.Get(sp).SetIsGenderSeen(1, v)),
                    f.Check("Genderless", () => z.Get(sp).GetIsGenderSeen(2), v => z.Get(sp).SetIsGenderSeen(2, v)), f.Check("Shiny", () => z.Get(sp).GetSeenIsShiny(), v => z.Get(sp).SetSeenIsShiny(v)))),
                f.Row("New", f.Toggle(null, () => z.Get(sp).GetDisplayIsNew(), v => z.Get(sp).SetDisplayIsNew(v)))),
            forms.Count > 1 ? Forms(f, sp, forms, ("Seen", false, form => z.Get(sp).GetIsFormSeen(form), (form, v) => z.Get(sp).SetIsFormSeen(form, v))) : null,
            Display(
                displayForms.Count > 1 ? f.Row("Form", f.Pick(displayForms, () => (int)z.Get(sp).GetDisplayForm(), v => z.Get(sp).SetDisplayForm((uint)v), width: 220)) : null,
                f.Row("Gender", f.Pick(["Male", "Female", "Genderless"], () => (int)Math.Min(2, z.Get(sp).GetDisplayGender()), v => z.Get(sp).SetDisplayGender(v), 160)),
                f.Row("Shiny", f.Toggle(null, () => z.Get(sp).GetDisplayIsShiny(), v => z.Get(sp).SetDisplayIsShiny(v))),
                f.Row("Female differs", f.Toggle(null, () => z.Get(sp).GetDisplayGenderIsDifferent(), v => z.Get(sp).SetDisplayGenderIsDifferent(v)), tip: "Whether the Pokédex can switch between a male and a female picture")),
            LanguagePills(f, l => z.Get(sp).GetLanguageFlag(l), (l, v) => z.Get(sp).SetLanguageFlag(l, v)));
    }

    private Control Kitakami(Form f, DexRow r, SAV9SV sv)
    {
        var z = sv.Zukan.DexKitakami;
        var sp = r.Species;
        var forms = AllForms(sp);
        var displayForms = forms.Select(x => new ComboItem(x.Name, x.Form)).ToList();
        string[] genders = ["Male", "Female", "Genderless"];
        Control DisplayRow(string dex, int which)
        {
            byte Get(int part) { var e = z.Get(sp); return which switch { 0 => part switch { 0 => e.DisplayedPaldeaForm, 1 => e.DisplayedPaldeaGender, _ => e.DisplayedPaldeaShiny }, 1 => part switch { 0 => e.DisplayedKitakamiForm, 1 => e.DisplayedKitakamiGender, _ => e.DisplayedKitakamiShiny }, _ => part switch { 0 => e.DisplayedBlueberryForm, 1 => e.DisplayedBlueberryGender, _ => e.DisplayedBlueberryShiny } }; }
            void Set(int part, byte v)
            {
                var e = z.Get(sp);
                switch (which * 3 + part)
                {
                    case 0: e.DisplayedPaldeaForm = v; break;
                    case 1: e.DisplayedPaldeaGender = v; break;
                    case 2: e.DisplayedPaldeaShiny = v; break;
                    case 3: e.DisplayedKitakamiForm = v; break;
                    case 4: e.DisplayedKitakamiGender = v; break;
                    case 5: e.DisplayedKitakamiShiny = v; break;
                    case 6: e.DisplayedBlueberryForm = v; break;
                    case 7: e.DisplayedBlueberryGender = v; break;
                    default: e.DisplayedBlueberryShiny = v; break;
                }
            }
            return f.Row(dex, Ui.Hz(10,
                displayForms.Count > 1 ? f.Pick(displayForms, () => Get(0), v => Set(0, (byte)v), width: 180).Named($"{dex} form") : null,
                f.Pick(genders, () => Math.Min(2, (int)Get(1)), v => Set(1, (byte)v), 130).Named($"{dex} gender"),
                f.Check("Shiny", () => Get(2) != 0, v => Set(2, v ? (byte)1 : (byte)0)).Named($"{dex} shiny")), labelWidth: 110);
        }
        bool Shiny(int bit) => (z.Get(sp).FlagsShinySeen & (1 << bit)) != 0;
        void SetShiny(int bit, bool v) { var e = z.Get(sp); ref byte b = ref e.FlagsShinySeen; b = (byte)(v ? b | (1 << bit) : b & ~(1 << bit)); }
        return Ui.V(14,
            Title(f, r, () => sv.Zukan.SetDexEntryAll(sp, Shinies), () => sv.Zukan.ClearDexEntryAll(sp)),
            Forms(f, sp, forms,
                ("Seen", false, form => z.Get(sp).GetSeenForm(form), (form, v) => z.Get(sp).SetSeenForm(form, v)),
                ("Caught", false, form => z.Get(sp).GetObtainedForm(form), (form, v) => z.Get(sp).SetObtainedForm(form, v)),
                ("Heard of", false, form => z.Get(sp).GetHeardForm(form), (form, v) => z.Get(sp).SetHeardForm(form, v)),
                ("Viewed", false, form => z.Get(sp).GetCheckedForm(form), (form, v) => z.Get(sp).SetCheckedForm(form, v))),
            Ui.Section("Seen", Ui.Wrap(12, f.Check("Male", () => z.Get(sp).GetIsGenderSeen(0), v => z.Get(sp).SetIsGenderSeen(0, v)), f.Check("Female", () => z.Get(sp).GetIsGenderSeen(1), v => z.Get(sp).SetIsGenderSeen(1, v)),
                f.Check("Genderless", () => z.Get(sp).GetIsGenderSeen(2), v => z.Get(sp).SetIsGenderSeen(2, v)), f.Check("Normal colours", () => Shiny(0), v => SetShiny(0, v)), f.Check("Shiny", () => Shiny(1), v => SetShiny(1, v)))),
            Display(DisplayRow("Paldea", 0), DisplayRow("Kitakami", 1), DisplayRow("Blueberry", 2)),
            LanguagePills(f, l => z.Get(sp).GetLanguageFlag(l), (l, v) => z.Get(sp).SetLanguageFlag(l, v)));
    }

    private Control Lumiose(Form f, DexRow r, SAV9ZA za)
    {
        var z = za.Zukan;
        var sp = r.Species;
        var forms = AllForms(sp);
        var displayForms = forms.Select(x => new ComboItem(x.Name, x.Form)).ToList();
        return Ui.V(14,
            Title(f, r, () => z.SetDexEntryAll(sp, Shinies), () => z.ClearDexEntryAll(sp)),
            Forms(f, sp, forms,
                ("Seen", false, form => z.GetEntry(sp).GetIsFormSeen(form), (form, v) => z.GetEntry(sp).SetIsFormSeen(form, v)),
                ("Caught", false, form => z.GetEntry(sp).GetIsFormCaught(form), (form, v) => z.GetEntry(sp).SetIsFormCaught(form, v)),
                ("Seen shiny", true, form => z.GetEntry(sp).GetIsShinySeen(form), (form, v) => z.GetEntry(sp).SetIsShinySeen(form, v))),
            Ui.Section("Seen", Ui.Wrap(12, f.Check("Male", () => z.GetEntry(sp).GetIsGenderSeen(0), v => z.GetEntry(sp).SetIsGenderSeen(0, v)), f.Check("Female", () => z.GetEntry(sp).GetIsGenderSeen(1), v => z.GetEntry(sp).SetIsGenderSeen(1, v)),
                f.Check("Genderless", () => z.GetEntry(sp).GetIsGenderSeen(2), v => z.GetEntry(sp).SetIsGenderSeen(2, v))),
                f.Row("New", f.Toggle(null, () => z.GetEntry(sp).GetDisplayIsNew(), v => z.GetEntry(sp).SetDisplayIsNew(v)))),
            Display(
                displayForms.Count > 1 ? f.Row("Form", f.Pick(displayForms, () => z.GetEntry(sp).DisplayForm, v => { var e = z.GetEntry(sp); e.DisplayForm = (byte)v; }, width: 220)) : null,
                f.Row("Gender", f.PickEnum(() => z.GetEntry(sp).DisplayGender, v => { var e = z.GetEntry(sp); e.DisplayGender = v; }, 220))),
            LanguagePills(f, l => z.GetEntry(sp).GetLanguageFlag(l), (l, v) => z.GetEntry(sp).SetLanguageFlag(l, v)));
    }
}
