using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views.Entity;

/// <summary>Species, name, level, nature, ability, item and the other basics.</summary>
public static class MainTab
{
    private static Session S => Session.Current;

    public static Control Build(EntityEditor ed)
    {
        var f = ed.F;
        var format = ed.Pk.Format;
        var ctx = ed.Pk.Context;
        var src = GameInfo.FilteredSources;

        // Species and form
        var species = f.Pick(() => GameInfo.FilteredSources.Species, () => ed.Pk.Species == 0 ? int.MinValue : ed.Pk.Species, v => ChangeSpecies(ed, (ushort)v), v => v <= 0 ? null : SpriteArt.Of((ushort)v, context: ctx, scale: 2)?.Image, true).Id("species").Also(p => p.Chooser = SpeciesChooser.Show);
        species.Placeholder = "Choose a species…";
        var form = f.Pick(() => FormItems(ed.Pk), () => ed.Pk.Form, v => ChangeForm(ed, (byte)v)).Id("form");
        bool HasForms() => FormItems(ed.Pk).Count > 1;

        // Name
        var nick = f.Text(() => ed.Pk.Nickname, v => Rename(ed, v), ed.Pk.MaxStringLengthNickname).Id("nickname");
        var isNick = f.Toggle(null, () => ed.Pk.IsNicknamed, v => SetNicknamed(ed, v)).Tip("On when the name is a nickname rather than the species name");
        var special = Ui.IconBtn("type", "Special characters and raw bytes", () => TextBytesSheet.Show(ed, TextBytesSheet.Target.Nickname).Forget(), "ghost small");
        var nickRow = Ui.Row("*,Auto,Auto", 6, nick, special, isNick);
        var glyphs = f.Track(Ui.Txt("", "warn small wrap"), t =>
        {
            var warn = GlyphWarning(ed);
            t.Text = warn;
            t.IsVisible = warn is not null;
        });

        // Level and experience
        var level = f.Num(() => ed.Pk.CurrentLevel, v => ed.Pk.CurrentLevel = (byte)v, 1, 100, 64).Id("level");
        var exp = f.Num(() => (decimal)ed.Pk.EXP, v => SetExp(ed.Pk, (uint)v), 0, Session.HaX ? uint.MaxValue : 1_640_000).Id("exp");
        var bar = new ProgressBar { Minimum = 0, Maximum = 1, Height = 4, MinHeight = 4, MinWidth = 40 };
        f.Track(bar, b => b.Value = ed.Pk.CurrentLevel >= 100 ? 1 : Experience.GetEXPToLevelUpPercentage(ed.Pk.CurrentLevel, ed.Pk.EXP, ed.Pk.PersonalInfo.EXPGrowth));
        var levelRow = Ui.Row("Auto,Auto,*", 8, level, Ui.Txt("Exp", "muted"), exp);

        // Nature
        var natures = src.Natures;
        var nature = f.Pick(natures, () => (int)ed.Pk.Nature, v => SetNature(ed.Pk, (Nature)v)).Id("nature");
        var align = f.Pick(natures, () => (int)ed.Pk.StatAlignment, v => ed.Pk.StatAlignment = (Nature)v);
        var natureHint = f.Label(() => DescribeNature(ed.Pk.StatAlignment), "faint small");

        // Ability
        var ability = f.Pick(() => AbilityItems(ed.Pk), () => GetAbilityIndex(ed.Pk), v => SetAbilityIndex(ed.Pk, v)).Id("ability");
        var anyAbility = f.Pick(src.Abilities, () => ed.Pk.Ability, v => ed.Pk.Ability = v);
        var abilityNumber = f.Num(() => ed.Pk.AbilityNumber, v => ed.Pk.AbilityNumber = v, 0, 7, 52).Tip("Ability slot: 1, 2 or 4 (hidden)");
        Control abilityField = (format > 3 && Session.HaX) || ed.Pk is PA9
            ? format >= 6 ? Ui.Row("*,Auto", 6, anyAbility, abilityNumber) : anyAbility
            : ability;

        // Item, friendship
        var item = f.Pick(() => GameInfo.FilteredSources.Items, () => ed.Pk.HeldItem, v => ed.Pk.HeldItem = v, v => Sprite.Item(v, ctx)).Id("item");
        var friendship = f.Num(() => ed.Pk.OriginalTrainerFriendship, v => ed.Pk.OriginalTrainerFriendship = (byte)v, 0, 255, 64);
        var friendMax = Ui.Btn("Best", () => ed.Change(pk => pk.OriginalTrainerFriendship = pk.IsEgg ? (byte)EggStateLegality.GetMinimumEggHatchCycles(pk) : byte.MaxValue), null, "small");
        var friendBase = Ui.Btn("Default", () => ed.Change(pk => pk.OriginalTrainerFriendship = pk.IsEgg ? (byte)EggStateLegality.GetMaximumEggHatchCycles(pk) : pk.PersonalInfo.BaseFriendship), null, "small");
        var friendLabel = f.Label(() => ed.Pk.IsEgg ? Loc.T("Main.Label_HatchCounter", "Hatch counter") : Loc.T("Main.Label_Friendship", "Friendship"), "muted").W(Form.LabelWidth);

        // Gender
        var gender = GenderPicker(f, () => ed.Pk.Gender, v => SetGender(ed.Pk, v), () => ed.Pk.PersonalInfo);

        var language = f.Pick(() => GameInfo.FilteredSources.Languages, () => DetectLanguage(ed.Pk), v => SetLanguage(ed, v));
        var egg = f.Toggle(Loc.T("Main.CHK_IsEgg", "Is an egg"), () => ed.Pk.IsEgg, v => EggLogic.SetEgg(ed, v));

        // PID
        var pid = f.Hex(() => ed.Pk.PID, v => { ed.Pk.PID = (uint)v; SyncTransferredConstant(ed.Pk); }, 8, 104).Id("pid");
        var reroll = Ui.IconBtn("shuffle", "New PID with the same gender and nature", () => ed.Change(pk => { if (CanRollPid(pk)) { pk.SetPIDGender(pk.Gender); SyncTransferredConstant(pk); } }), "small");
        var shinyBtn = Ui.MenuBtn("Options", "chevron-down", () => ShinyMenu(ed), "small").Id("make-shiny");
        var shiny = f.Toggle(null, () => ed.Pk.IsShiny, value => SetShiny(ed.Pk, value)).Named("Shiny").Id("shiny-toggle");
        var finish = f.Label(() => !ed.Pk.IsShiny ? "Normal" : format < 8 ? "Shiny"
            : ShinyExtensions.GetType(ed.Pk) == Shiny.AlwaysSquare ? "Square shiny" : "Star shiny", "strong");
        var sparkle = f.Track(Ui.Ico("sparkles", 18), i => i.Res(Icon.ForegroundProperty, ed.Pk.IsShiny ? "Warn" : "Faint"));
        var shinyRow = Ui.Row("Auto,Auto,*,Auto", 8, shiny, sparkle, finish, shinyBtn);

        var details = Ui.V(9,
            ed.Row("Label_Form", "Form", form, HasForms),
            FormArgumentRow(ed),
            ed.Row("CHK_Nicknamed", "Nickname", nickRow),
            glyphs,
            f.Row("Shiny", Ui.V(4, shinyRow,
                Ui.Txt(format <= 2 ? "Changing this also adjusts IVs." : "Switching changes the PID. Options can keep it.", "muted small wrap")), tip: format <= 2 ? "Shininess is determined by IVs." : "The switch updates the PID. Options can change the secret ID instead."),
            format >= 3 ? ed.Row("Label_PID", "PID", Ui.Hz(6, pid, reroll), () => !S.Settings.Privacy.HideSecretDetails, "Personality ID") : null,
            format >= 2 || S.Settings.EntityEditor.ShowGenderGen1 ? f.Row("Gender", gender) : null,
            ed.Row("Label_CurLevel", "Level", S.Settings.EntityEditor.ShowExperienceBar ? Ui.V(5, levelRow, bar) : levelRow),
            Ui.Line().Pad(0, 4),
            Ui.Txt("Attributes", "h3"),
            format >= 3 ? ed.Row("Label_Nature", "Nature", format >= 8 ? nature : Ui.V(3, nature, natureHint)) : null,
            format >= 8 ? ed.Row("L_StatAlignment", "Stat alignment", Ui.V(3, align, natureHint), tip: "The nature used for stats (changed by Mints)") : null,
            format >= 3 ? ed.Row("Label_Ability", "Ability", abilityField) : null,
            format >= 2 && (Session.HaX || S.Sav is not (SAV7b or SAV8LA)) ? ed.Row("Label_HeldItem", "Held item", item) : null,
            format == 1 ? CatchRateRow(ed) : null,
            format >= 2 ? Ui.Row("Auto,Auto,Auto,Auto", 10, friendLabel, friendship.Named("Friendship"), friendBase, friendMax) : null,
            ed.Row("Label_Language", "Language", language),
            format >= 2 ? f.Row("", egg) : null,
            Ui.Line().Pad(0, 4),
            Ui.Txt("Condition", "h3"),
            format >= 2 ? PokerusRow(ed) : null,
            S.Settings.EntityEditor.ShowStatusCondition ? StatusRow(ed) : null,
            ed.Pk is PK5 ? f.Row(Loc.T("Main.L_NSparkle", "N's Sparkle"), f.Toggle(null, () => ((PK5)ed.Pk).NSparkle, v => ((PK5)ed.Pk).NSparkle = v)) : null,
            ed.Pk is IShadowCapture ? ShadowRows(ed) : null);

        var prompt = Ui.Card(Ui.Hz(8, Ui.Ico("plus", 18), Ui.Txt("Create a Pokémon", "h3")),
            Ui.Txt("Choose a species above and edit its details. Add places it in the selected slot. Save writes your changes to the file.", "muted wrap"),
            Ui.Txt("Already copied a Pokémon? Use Paste below or drop a Pokémon file onto the slot.", "muted small wrap"),
            Ui.Btn("Import Showdown set", () => Files.ImportShowdown().Forget(), "clipboard-paste").Left());
        return Ui.V(10, ed.Row("Label_Species", "Species", species),
            f.When(prompt, () => ed.Pk.Species == 0), f.When(details, () => ed.Pk.Species != 0));
    }

    // Species
    public static IReadOnlyList<ComboItem> FormItems(PKM pk)
    {
        if (!FormInfo.HasFormSelection(S.Sav.Personal[pk.Species], pk.Species, pk.Format) && !(Session.HaX && pk.Format >= 4))
            return [];
        var s = GameInfo.Strings;
        var forms = FormConverter.GetFormList(pk.Species, s.types, s.forms, GameInfo.GenderSymbolUnicode, pk.Context);
        return [.. forms.Select((n, i) => new ComboItem(n.Length == 0 ? $"Form {i}" : n, i))];
    }

    private static void ChangeSpecies(EntityEditor ed, ushort species)
    {
        var pk = ed.Pk;
        bool creating = pk.Species == 0 && species != 0;
        var level = pk.CurrentLevel;
        var ability = pk.Format >= 3 ? GetAbilityIndex(pk) : 0;
        pk.Species = species;
        pk.Form = 0;
        pk.EXP = Experience.GetEXP(level, pk.PersonalInfo.EXPGrowth);
        if (pk is IFormArgument fa)
            fa.FormArgument = 0;
        if (creating)
        {
            pk.PID = Util.Rand32();
            if (pk.Format >= 6) pk.EncryptionConstant = Util.Rand32();
            pk.OriginalTrainerFriendship = pk.PersonalInfo.BaseFriendship;
            pk.MetLevel = level;
            pk.SetRandomIVs();
            pk.SetMoveset();
            pk.HealPP();
        }
        if (pk.Format >= 3 && !Session.HaX)
            ReapplyAbility(pk, creating && pk.PIDAbility is 0 or 1 ? pk.PIDAbility : ability);
        pk.Gender = pk.GetSaneGender();
        ResetNickname(ed, false);
        if (pk is IScaledSizeValue size) { size.ResetHeight(); size.ResetWeight(); }
        if (pk is ICombatPower cp) cp.ResetCP();
    }

    private static void ChangeForm(EntityEditor ed, byte form)
    {
        var pk = ed.Pk;
        var level = pk.CurrentLevel;
        var ability = pk.Format >= 3 ? GetAbilityIndex(pk) : 0;
        if (pk.Species == (int)Species.Unown && pk.Format == 3)
        {
            if (form >= 28) return;
            pk.SetPIDUnown3(form);
        }
        else if (pk.Species == (int)Species.Unown && pk is GBPKM gb)
        {
            if (form >= 26 || form == gb.Form) return;
            // Unown's letter is the middle two bits of each DV concatenated, divided by ten.
            // Choose a value in that letter's range without rerolling unrelated bits.
            int value = Util.Rand.Next(form * 10, Math.Min(256, form * 10 + 10));
            gb.DV16 = (ushort)((gb.DV16 & 0x9999) | ((value & 192) << 7) | ((value & 48) << 5) |
                ((value & 12) << 3) | ((value & 3) << 1));
        }
        else
            pk.Form = form;
        pk.EXP = Experience.GetEXP(level, pk.PersonalInfo.EXPGrowth);
        if (pk.Format >= 3 && !Session.HaX)
            ReapplyAbility(pk, ability);

        // Two-form species whose forms are the genders (e.g. Meowstic)
        var names = FormItems(pk);
        if (names.Count == 2 && form < names.Count && EntityGender.GetFromString(names[form].Text) < 2)
            pk.Gender = form;
        else
            pk.Gender = pk.GetSaneGender();
        if (pk is IScaledSizeValue size) { size.ResetHeight(); size.ResetWeight(); }
        if (pk is ICombatPower cp) cp.ResetCP();
    }

    private static void SetExp(PKM pk, uint exp)
    {
        var growth = pk.PersonalInfo.EXPGrowth;
        if (!Session.HaX && Experience.GetLevel(exp, growth) >= Experience.MaxLevel)
            exp = Experience.GetEXP(Experience.MaxLevel, growth);
        pk.EXP = exp;
    }

    // Names
    private static bool IsPossibleNotNicknamed(PKM pk, ReadOnlySpan<char> current)
    {
        var species = pk.IsEgg ? (ushort)0 : pk.Species;
        if (!SpeciesName.IsNicknamedAnyLanguage(species, current, pk.Context))
            return true;
        // Generation 5 can hold all-caps names carried over from Generations 3 and 4.
        if (pk.IsEgg || pk.Context != EntityContext.Gen5 || species > 493 || pk.Gen5)
            return false;
        return !SpeciesName.IsNicknamedAnyLanguage(species, current, EntityContext.Gen4);
    }

    private static void Rename(EntityEditor ed, string name)
    {
        var pk = ed.Pk;
        pk.Nickname = name;
        if (!pk.IsNicknamed && pk.Species != 0 && !IsPossibleNotNicknamed(pk, name))
            pk.IsNicknamed = true;
    }

    private static void SetNicknamed(EntityEditor ed, bool value)
    {
        ed.Pk.IsNicknamed = value;
        if (!value)
            ResetNickname(ed, true);
    }

    /// <summary>Puts the species (or egg) name back when the Pokémon isn't nicknamed.</summary>
    public static void ResetNickname(EntityEditor ed, bool force)
    {
        var pk = ed.Pk;
        if (pk.IsNicknamed && !force || pk.Species == 0)
            return;
        var language = DetectLanguage(pk);
        pk.Nickname = pk.IsEgg ? SpeciesName.GetEggName(language, pk.Format) : SpeciesName.GetSpeciesNameGeneration(pk.Species, language, pk.Format);
        if (pk is GBPKM gb)
            gb.SetNotNicknamed(language);
    }

    public static int DetectLanguage(PKM pk)
    {
        if (pk is not GBPKM gb)
            return pk.Language;
        var language = S.Sav.Language;
        return gb.IsSpeciesNameMatch(language) ? language : gb.GuessedLanguage(language);
    }

    private static void SetLanguage(EntityEditor ed, int language)
    {
        if (ed.Pk is GBPKM gb)
        {
            if (!gb.IsNicknamed)
                gb.SetNotNicknamed(language);
            return;
        }
        ed.Pk.Language = language;
        ResetNickname(ed, false);
    }

    private static string? GlyphWarning(EntityEditor ed)
    {
        var pk = ed.Pk;
        if (pk.Species == 0 || (pk.Generation < 5 && pk is not (CK3 or XK3)))
            return null;
        var (a, b) = ((LanguageID)pk.Language, (LanguageID)S.Sav.Language);
        if (pk is PK7 && SpeciesName.GetSpeciesNameLanguage(pk.Species, pk.Language, pk.Nickname, EntityContext.Gen7) is (int)LanguageID.ChineseS or (int)LanguageID.ChineseT)
            return null; // remapped by the game
        if (StringFontUtil.HasUndefinedCharacters(pk.Nickname, pk.Context, a, b))
            return $"The game can't show every character here. It will appear as “{StringFontUtil.ReplaceUndefinedCharacters(pk.Nickname, pk.Context, a, b)}”.";
        return null;
    }

    // Nature, ability, gender
    public static void SetNature(PKM pk, Nature nature)
    {
        if (pk.Format <= 4)
        {
            if (!CanRollPid(pk, nature: nature)) return;
            pk.SetPIDNature(nature);
        }
        else
        {
            pk.Nature = nature;
            if (pk.Format >= 8 && pk.StatAlignment == Nature.Random)
                pk.StatAlignment = nature;
        }
    }

    public static string DescribeNature(Nature nature)
    {
        var (up, dn) = nature.GetNatureModification();
        if (nature.IsNeutralOrInvalid(up, dn))
            return "No effect on stats";
        string[] names = ["Attack", "Defense", "Speed", "Sp. Atk", "Sp. Def"];
        return $"+ {names[up]}   − {names[dn]}";
    }

    public static IReadOnlyList<ComboItem> AbilityItems(PKM pk)
    {
        if (pk.Species == 0)
            return [];
        var list = GameInfo.FilteredSources.GetAbilityList(pk.PersonalInfo).Select((a, i) => new ComboItem(a.Text, i)).ToList();
        if (pk is { Context: EntityContext.Gen5, Species: (ushort)Species.Basculin, Form: 1 })
            list.Add(new ComboItem(FilteredGameDataSource.GetAbilityItem(GameInfo.Strings.abilitylist, (int)Ability.Reckless, '*').Text, 3));
        return list;
    }

    public static int GetAbilityIndex(PKM pk)
    {
        if (pk is G3PKM g3)
            return g3.AbilityBit && AbilityItems(pk).Count > 1 ? 1 : 0;
        if (pk.Format >= 6)
            return AbilityVerifier.IsValidAbilityBits(pk.AbilityNumber) ? pk.AbilityNumber >> 1 : 0;
        if (pk is PK5 { HiddenAbility: true })
            return 2;
        var pi = pk.PersonalInfo;
        var index = pi.GetIndexOfAbility(pk.Ability);
        if (index >= 2)
            return 2;
        if (index < 0)
            return pk is { Ability: (int)Ability.Reckless, Context: EntityContext.Gen5, Species: (ushort)Species.Basculin, Form: 1 } ? 3 : 0;
        return pi is IPersonalAbility12 { IsAbility12Same: true } ? pk.PIDAbility : index;
    }

    private static void SetAbilityIndex(PKM pk, int index)
    {
        if (pk is PK5 five && index == 3)
        {
            five.HiddenAbility = false;
            five.Ability = (int)Ability.Reckless;
            return;
        }
        if (pk.Format <= 5 && index < 2 && pk.PIDAbility > -1 && pk.PIDAbility != index && !CanRollPid(pk))
            return;
        if (pk is G3PKM g3)
        {
            if (pk.PIDAbility != index && pk.PIDAbility > -1)
                pk.SetAbilityIndex(index);
            g3.AbilityBit = index != 0;
            return;
        }
        if (pk.Format <= 5 && index < 2 && pk.PIDAbility > -1 && pk.PIDAbility != index)
            pk.SetAbilityIndex(index);
        else
            pk.RefreshAbility(index);
    }

    /// <summary>After a species change keep the same ability slot, without touching the PID.</summary>
    private static void ReapplyAbility(PKM pk, int index)
    {
        var count = AbilityItems(pk).Count;
        if (index >= count)
            index = Math.Max(0, count - 1);
        pk.RefreshAbility(index);
    }

    public static void SetGender(PKM pk, byte gender)
    {
        if (pk.Format <= 2)
        {
            // A fixed-gender species can never satisfy a different gender, even in HaX mode.
            if (!pk.PersonalInfo.IsDualGender || gender > 1) return;
            pk.SetAttackIVFromGender(gender);
        }
        else if (pk.Format <= 4)
        {
            if (!CanRollPid(pk, gender)) return;
            pk.SetPIDGender(gender);
        }
        pk.Gender = gender;
        var forms = FormItems(pk);
        if (forms.Count == 2 && gender < 2 && EntityGender.GetFromString(forms[pk.Form < 2 ? pk.Form : 0].Text) < 2)
            pk.Form = gender;
    }

    public static Control GenderPicker(Form f, Func<byte> get, Action<byte> set, Func<IGenderDetail>? info = null)
    {
        Button Make(byte g, string icon, string name, string color)
        {
            var b = new Button { Content = Ui.Ico(icon, 15).Res(Icon.ForegroundProperty, color) }.Cls("small icon").Named(name).Tip(name);
            b.Click += (_, _) => f.Set(() => set(g));
            return f.Track(b, x =>
            {
                x.Classes.Set("on", get() == g);
                if (info?.Invoke() is { } pi)
                    x.IsEnabled = Session.HaX || (pi.IsDualGender ? g < 2 : g == pi.FixedGender());
            });
        }
        return Ui.Hz(5, Make(0, "mars", "Male", "Male"), Make(1, "venus", "Female", "Female"), info is null ? null : Make(2, "minus", "Genderless", "Faint"));
    }

    // The legacy PID generator retries until every constraint matches. Impossible values
    // can arrive via HaX or a damaged Pokémon, including one transferred to a later game.
    private static bool CanRollPid(PKM pk, byte? gender = null, Nature? nature = null)
    {
        if (pk.Format <= 2 || pk.Version is 0 or >= GameVersion.X) return true;
        if ((gender ?? pk.Gender) > 1 && PersonalTable.B2W2[pk.Species].IsDualGender)
            Dialogs.Toast("Choose male or female before generating a PID.", "triangle-alert", bad: true);
        else if ((pk.Version.IsGen3() || pk.Version.IsGen4()) && (byte)(nature ?? pk.Nature) >= 25)
            Dialogs.Toast("Choose a valid nature before generating a PID.", "triangle-alert", bad: true);
        else if (pk.Version is GameVersion.FR or GameVersion.LG && pk.Species == (int)Species.Unown && pk.Form >= 28)
            Dialogs.Toast("Choose a valid Unown form before generating a PID.", "triangle-alert", bad: true);
        else return true;
        return false;
    }

    // PID and shininess
    public static void SyncTransferredConstant(PKM pk)
    {
        if (pk.Format >= 6 && (pk.Gen3 || pk.Gen4 || pk.Gen5))
            pk.EncryptionConstant = pk.PID;
    }

    private static void SetShiny(PKM pk, bool value)
    {
        if (!CanRollPid(pk)) return;
        if (value) MakeShiny(pk, Shiny.Random);
        else pk.SetUnshiny();
    }

    internal static void MakeShiny(PKM pk, Shiny type)
    {
        if (pk.IsShiny && type.IsValid(pk)) return;
        if (pk.Format <= 2)
        {
            pk.SetShiny();
            return;
        }
        // Events and GO keep any shiny pattern. Never call SetShiny here: it throws when nothing matches.
        bool any = type == Shiny.Random || pk.FatefulEncounter || pk.Version == GameVersion.GO;
        if (!pk.TrySetShinyPID(any ? Shiny.Random : type))
            Dialogs.Toast(any ? "No shiny PID keeps this Pokémon's nature, gender, ability and form." : "No matching shiny PID. Try Make shiny without specifying a pattern.", "triangle-alert", bad: true);
    }

    private static IEnumerable<Control> ShinyMenu(EntityEditor ed)
    {
        void Make(Shiny type) => ed.Change(pk => { if (CanRollPid(pk)) MakeShiny(pk, type); });
        if (ed.Pk.Format <= 2)
        {
            yield return Ui.Item("Make shiny (sets IVs)", () => Make(Shiny.Random), "sparkles");
            yield break;
        }
        yield return Ui.Item("Make shiny", () => Make(Shiny.Random), "sparkles");
        if (ed.Pk.Format >= 8)
        {
            yield return Ui.Item("Star shiny", () => Make(Shiny.AlwaysStar), "star");
            yield return Ui.Item("Square shiny", () => Make(Shiny.AlwaysSquare), "square");
        }
        yield return Ui.Item("Keep PID, change secret ID instead", () => ed.Change(pk => pk.SetShinySID()), "key-round");
        yield return Ui.Item("Remove shininess", () => ed.Change(pk => SetShiny(pk, false)), "rotate-ccw", enabled: ed.Pk.IsShiny);
    }

    // Less common rows
    private static Control? FormArgumentRow(EntityEditor ed)
    {
        if (ed.Pk is not IFormArgument)
            return null;
        var f = ed.F;
        IFormArgument A() => (IFormArgument)ed.Pk;
        FormArgumentType Mode() => FormArgumentUtil.GetType(ed.Pk.Species, ed.Pk.Form, ed.Pk.Context);
        var named = f.Pick(() => Mode() == FormArgumentType.Named ? [.. FormConverter.GetFormArgumentStrings(ed.Pk.Species).Select((n, i) => new ComboItem(n, i))] : [], () => (int)A().FormArgument, v => A().FormArgument = (uint)v);
        var raw = f.Num(() => A().FormArgument, v => A().FormArgument = (uint)v, 0, uint.MaxValue);
        f.Track(raw, r => r.Max = Math.Max(1, FormArgumentUtil.GetFormArgumentMaxEdge(ed.Pk.Species, ed.Pk.Form, ed.Pk.Context)));
        var max = f.Num(() => A().FormArgumentMaximum, v => A().FormArgumentMaximum = (byte)v, 0, 255, 56).Tip("Maximum");
        var remain = f.Num(() => A().FormArgumentRemain, v => A().FormArgumentRemain = (byte)v, 0, 255, 56).Tip("Days remaining");
        var elapsed = f.Num(() => A().FormArgumentElapsed, v =>
        {
            var streak = Mode() == FormArgumentType.TripleParty && ed.Pk.Species != (int)Species.Furfrou ? (byte)0 : (byte)v;
            A().FormArgumentElapsed = streak;
            if (Mode() == FormArgumentType.TripleParty)
                A().FormArgumentMaximum = streak;
        }, 0, 255, 56).Tip("Days elapsed");
        var triple = Ui.Hz(6, f.When(max, () => Mode() == FormArgumentType.Triple), elapsed, Ui.Txt("days, left", "faint small"), remain);
        return ed.Row("L_FormArgument", "Form detail", Ui.V(0,
            f.When(named, () => Mode() == FormArgumentType.Named), f.When(raw, () => Mode() == FormArgumentType.Raw), f.When(triple, () => Mode() is FormArgumentType.Triple or FormArgumentType.TripleParty)), () => Mode() != FormArgumentType.None);
    }

    private static Control CatchRateRow(EntityEditor ed)
    {
        var rate = ed.F.Num(() => ((PK1)ed.Pk).CatchRate, v => ((PK1)ed.Pk).CatchRate = (byte)v, 0, 255, 64);
        return ed.Row("L_CatchRate", "Catch rate", Ui.Hz(6, rate,
            Ui.Btn("Suggest", () => ed.Change(pk => ((PK1)pk).CatchRate = (byte)CatchRateApplicator.GetSuggestedCatchRate((PK1)pk, S.Sav)), null, "small"),
            Ui.Btn("Clear", () => ed.Change(pk => ((PK1)pk).CatchRate = 0), null, "small")));
    }

    private static Control PokerusRow(EntityEditor ed)
    {
        var f = ed.F;
        var state = f.Pick(["Never had it", "Infected", "Cured"], () => ed.Pk.IsPokerusCured ? 2 : ed.Pk.IsPokerusInfected ? 1 : 0, v =>
        {
            var pk = ed.Pk;
            var strain = pk.PokerusStrain == 0 ? 1 : pk.PokerusStrain;
            (pk.PokerusStrain, pk.PokerusDays) = v switch { 0 => (0, 0), 1 => (strain, Math.Max(1, pk.PokerusDays)), _ => (strain, 0) };
        });
        var strains = f.Pick([.. Enumerable.Range(1, 15).Select(i => new ComboItem($"Strain {i}", i))], () => ed.Pk.PokerusStrain, v =>
        {
            ed.Pk.PokerusStrain = v;
            ed.Pk.PokerusDays = Math.Min(ed.Pk.PokerusDays, Pokerus.GetMaxDuration(v));
        });
        var days = f.Pick(() => [.. Enumerable.Range(1, Pokerus.GetMaxDuration(ed.Pk.PokerusStrain)).Select(i => new ComboItem(i == 1 ? "1 day" : $"{i} days", i))], () => ed.Pk.PokerusDays, v => ed.Pk.PokerusDays = v);
        bool Has() => ed.Pk.IsPokerusInfected || ed.Pk.IsPokerusCured;
        var more = f.When(Ui.Row("*,*", 6, strains, f.When(days, () => Has() && !ed.Pk.IsPokerusCured)), Has);
        return f.Row("Pokérus", Ui.V(6, state, more));
    }

    private static Control? StatusRow(EntityEditor ed)
    {
        var format = ed.Pk.Format;
        var options = new List<ComboItem> { new("Healthy", 0) };
        if (format <= 4)
            options.AddRange(Enumerable.Range(1, 7).Select(i => new ComboItem(i == 1 ? "Asleep, 1 turn" : $"Asleep, {i} turns", i)));
        else
            options.Add(new("Asleep", (int)StatusType.Sleep));
        if (format <= 4)
            options.AddRange([new("Poisoned", (int)StatusCondition.Poison), new("Burned", (int)StatusCondition.Burn), new("Frozen", (int)StatusCondition.Freeze), new("Paralyzed", (int)StatusCondition.Paralysis)]);
        else
            options.AddRange([new("Poisoned", (int)StatusType.Poison), new("Burned", (int)StatusType.Burn), new("Frozen", (int)StatusType.Freeze), new("Paralyzed", (int)StatusType.Paralysis)]);
        if (format is 3 or 4)
            options.Add(new("Badly poisoned", (int)StatusCondition.PoisonBad));
        StatusCondition IconOf(int v) => format <= 4 ? (StatusCondition)v : (StatusType)v switch
        {
            StatusType.Burn => StatusCondition.Burn, StatusType.Freeze => StatusCondition.Freeze,
            StatusType.Paralysis => StatusCondition.Paralysis, StatusType.Sleep => StatusCondition.Sleep1,
            StatusType.Poison => StatusCondition.Poison, _ => StatusCondition.None,
        };
        var pick = ed.F.Pick(options, () => ed.Pk.Status_Condition, v => ed.Pk.Status_Condition = v, v => Sprite.Status(IconOf(v))).Id("status");
        var heal = Ui.Btn("Heal", () => ed.Change(p => { p.Status_Condition = 0; p.Stat_HPCurrent = p.Stat_HPMax; }), "heart", "small").Tip("Restore HP and clear the status condition");
        var hp = ed.F.Label(() =>
        {
            var p = ed.Pk;
            var state = p.Stat_HPCurrent == 0 ? "Fainted" : p.Stat_HPCurrent < p.Stat_HPMax ? $"{p.Stat_HPMax - p.Stat_HPCurrent} HP missing" : "Full HP";
            return $"HP   {p.Stat_HPCurrent} / {p.Stat_HPMax}   ·   {state}";
        }, "strong num wrap");
        var bar = ed.F.Track(new ProgressBar { Height = 5, MinHeight = 5 }, b =>
        {
            b.Maximum = Math.Max(1, ed.Pk.Stat_HPMax);
            b.Value = ed.Pk.Stat_HPCurrent;
            b.Res(ProgressBar.ForegroundProperty, b.Value * 3 < b.Maximum ? "Warn" : "Ok");
        });
        var note = ed.F.When(Ui.Txt("HP and status are stored with party data.", "small muted wrap"), () => ed.Target is SlotInfoBox && ed.Pk.SIZE_STORED < ed.Pk.SIZE_PARTY);
        return ed.F.Row("Status", Ui.V(6, Ui.Row("*,Auto", 8, pick, heal), hp, bar, note), () => ed.Pk.PartyStatsPresent || format <= 2);
    }

    private static Control ShadowRows(EntityEditor ed)
    {
        var f = ed.F;
        IShadowCapture C() => (IShadowCapture)ed.Pk;
        var id = f.Num(() => C().ShadowID, v => C().ShadowID = (ushort)v, 0, 127, 64);
        var gauge = f.Num(() => C().Purification, v => C().Purification = v, ed.Pk is CK3 ? CK3.Purified : 0, 20000, 90);
        var shadow = f.Toggle(Loc.T("Main.CHK_Shadow", "Shadow"), () => C().IsShadow, v => C().Purification = v ? 1 : ed.Pk is CK3 && C().ShadowID != 0 ? CK3.Purified : 0);
        return Ui.V(8, ed.Row("L_ShadowID", "Shadow ID", id), f.When(ed.Row("L_HeartGauge", "Heart gauge", Ui.Hz(10, gauge, shadow)), () => C().ShadowID > 0));
    }
}

/// <summary>Turning a Pokémon into an egg, or hatching it, touches many fields at once.</summary>
public static class EggLogic
{
    public static void SetEgg(EntityEditor ed, bool egg)
    {
        var pk = ed.Pk;
        var sav = Session.Current.Sav;
        pk.IsEgg = egg;
        if (egg)
        {
            pk.OriginalTrainerFriendship = (byte)EggStateLegality.GetMinimumEggHatchCycles(pk);
            if (pk.Format >= 4)
            {
                SetMetAsEgg(ed, true);
                // Eggs have no met location until they hatch; traded eggs say so.
                bool traded = sav.OT != pk.OriginalTrainerName || sav.TID16 != pk.TID16 || sav.SID16 != pk.SID16;
                pk.MetLocation = traded ? Locations.TradedEggLocation(sav.Generation, sav.Version) : LocationEdits.GetNoneLocation(pk);
                pk.MetDate = traded ? new DateOnly(2000, 1, 1) : null;
            }
            pk.IsNicknamed = EggStateLegality.IsNicknameFlagSet(pk);
            pk.Nickname = SpeciesName.GetEggName(pk.Language, pk.Format);
            if (pk.Format >= 6)
                pk.ClearMemories();
            if (pk is PK9)
                pk.Version = 0; // set when it hatches
            return;
        }
        if (pk is PK9 && pk.Version == 0)
            pk.Version = sav.Version;
        pk.OriginalTrainerFriendship = pk.PersonalInfo.BaseFriendship;
        if (pk.Format >= 4)
        {
            if (pk.EggLocation == LocationEdits.GetNoneLocation(pk))
            {
                pk.MetDate = DateOnly.FromDateTime(DateTime.Now);
                SetMetAsEgg(ed, false);
            }
            else
            {
                pk.MetDate = pk.EggMetDate;
                pk.MetLocation = EncounterSuggestion.GetSuggestedEggMetLocation(pk);
            }
        }
        if (pk.Nickname == SpeciesName.GetEggName(pk.Language, pk.Format))
            pk.IsNicknamed = false;
        MainTab.ResetNickname(ed, false);
    }

    public static void SetMetAsEgg(EntityEditor ed, bool value)
    {
        var pk = ed.Pk;
        if (value)
        {
            if (EncounterStateUtil.IsMetAsEgg(pk))
                return;
            pk.EggMetDate = DateOnly.FromDateTime(DateTime.Now);
            bool traded = pk.IsEgg && pk.Version != Session.Current.Sav.Version;
            pk.EggLocation = EncounterSuggestion.GetSuggestedEncounterEggLocationEgg(pk, traded);
            return;
        }
        if (pk.IsEgg)
            SetEgg(ed, false);
        pk.EggMetDate = null;
        pk.EggLocation = LocationEdits.GetNoneLocation(pk);
    }
}
