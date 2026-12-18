using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Editors.Gen6;

public sealed class OPowers : SaveEditor<SAV6>
{
    private OPower6 P => ((ISaveBlock6Main)Data).OPower;

    public override Control Build()
    {
        var field = Enum.GetValues<OPower6FieldType>().Where(t => t != OPower6FieldType.Count).ToArray();
        var battle = Enum.GetValues<OPower6BattleType>().Where(t => t != OPower6BattleType.Count).ToArray();
        static Grid Table(string title, IEnumerable<(string Name, Control A, Control B)> rows)
        {
            var list = rows.ToList();
            var g = Ui.G("*,80,80", string.Join(',', Enumerable.Repeat("Auto", list.Count + 1)), Ui.Txt(title, "muted small").At(0), Ui.Txt("Level 1", "muted small").At(0, 1), Ui.Txt("Level 2", "muted small").At(0, 2));
            g.ColumnSpacing = 10; g.RowSpacing = 6;
            for (int i = 0; i < list.Count; i++) { g.Children.Add(Ui.Txt(list[i].Name).At(i + 1)); g.Children.Add(list[i].A.At(i + 1, 1)); g.Children.Add(list[i].B.At(i + 1, 2)); }
            return g;
        }
        string[] states = ["Locked", "Unlocked", "Unlocked (new)"];
        var flags = Enum.GetValues<OPower6Index>().Where(i => (int)i < OPower6.OffsetPoints).Distinct().ToList();
        return Page(
            Ui.Section("O-Powers", F.Row("Energy", F.Num(() => P.Points, v => P.Points = (byte)v, 0, 255, 70), tip: "The game refills this up to 10"),
                Ui.Hz(8, Ui.Btn("Unlock everything", () => Tell("Unlocked every O-Power", P.UnlockAll), "lock-open", "small").Id("opower-all"), Ui.Btn("Clear", () => Tell("Cleared the O-Powers", P.ClearAll), "x", "small"))),
            Parts.Two([Ui.Section("Outside battle", Table("O-Power", field.Select(t => (Loc.Enum(t), (Control)F.Num(() => P.GetLevel1(t), v => P.SetLevel1(t, (byte)v), 0, 3).Named($"{t} level 1"), (Control)F.Num(() => P.GetLevel2(t), v => P.SetLevel2(t, (byte)v), 0, 3).Named($"{t} level 2")))))],
                [Ui.Section("In battle", Table("O-Power", battle.Select(t => (Loc.Enum(t), (Control)F.Num(() => P.GetLevel1(t), v => P.SetLevel1(t, (byte)v), 0, 3).Named($"{t} level 1"), (Control)F.Num(() => P.GetLevel2(t), v => P.SetLevel2(t, (byte)v), 0, 3).Named($"{t} level 2")))))]),
            Ui.Section("Unlocked powers", Lists.Table<OPower6Index>(F, () => flags, 420, new("O-Power", "*", (_, i) => Ui.Txt(Loc.Enum(i))), new("State", "190", (f, i) => f.PickEnum(() => P.GetState(i), v => P.SetState(i, v))))));
    }

    private void Tell(string text, Action a) { Do(a); Dialogs.Toast(text, "check"); }
}

public sealed class Puffs : SaveEditor<SAV6>
{
    private Puff6 P => ((ISaveBlock6Main)Data).Puff;

    public override Control Build()
    {
        var names = GameInfo.Strings.puffs;
        var items = names.Select((n, i) => new ComboItem(n.Length == 0 ? "None" : n, i)).ToArray();
        var slots = Enumerable.Range(0, P.GetPuffs().Length).ToList();
        return Page(Ui.Section("Poké Puffs", Ui.Wrap(8,
                Ui.Btn("Fill with everything", () => Tell(() => P.MaxCheat()), "sparkles", "small").Id("puff-all"), Ui.Btn("Fill with the best", () => Tell(() => P.MaxCheat(true)), "star", "small"), Ui.Btn("Sort", () => Tell(() => P.Sort()), "arrow-down-up", "small"),
                Ui.Btn("Sort reversed", () => Tell(() => P.Sort(true)), "arrow-down-up", "small"), Ui.Btn("Reset", () => Tell(P.Reset), "rotate-ccw", "small")),
            F.Row("Total made", F.Num(() => P.PuffCount, v => P.PuffCount = v, 0, int.MaxValue, 130), tip: "Counted for the in-game rank"),
            Lists.Table<int>(F, () => slots, 520, new("Slot", "50", (_, i) => Ui.Txt($"{i + 1}", "faint num")), new("Puff", "*", (f, i) => f.Pick(items, () => Math.Min((int)P.GetPuffs()[i], items.Length - 1), v => { var all = P.GetPuffs().ToArray(); all[i] = (byte)v; P.SetPuffs(all); }).Named($"Puff {i + 1}")))));
    }

    private void Tell(Action a) { Do(a); Dialogs.Toast("Updated the Poké Puffs", "check"); }
}

/// <summary>X and Y berry plots. The layout isn't fully understood, so PKHeX only shows these numbers; here they can be changed too.</summary>
public sealed class BerryField : SaveEditor<SAV6XY>
{
    public override Control Build()
    {
        var plots = Enumerable.Range(0, BerryField6XY.Count).ToList();
        ushort Get(int plot, int i) => BitConverter.ToUInt16(Data.BerryField.GetPlot(plot)[(i * 2)..]);
        void Set(int plot, int i, int v) => BitConverter.TryWriteBytes(Data.BerryField.GetPlot(plot)[(i * 2)..], (ushort)v);
        Col<int> Field(string name, int i) => new(name, "84", (f, p) => f.Num(() => Get(p, i), v => Set(p, i, v), 0, ushort.MaxValue).Cls("compact").Named($"{name} {p + 1}"));
        return Page(Ui.Section("Berry field plots", Ui.Txt("Raw values for each plot. The game's exact meaning for most of them is still unknown.", "muted wrap"),
            Lists.Table<int>(F, () => plots, 560, new("Plot", "60", (_, i) => Ui.Txt($"{i + 1}", "num")),
                new("Berry", "*", (f, p) => f.Label(() => Get(p, 0) is > 0 and var b && b < GameInfo.Strings.Item.Count ? GameInfo.Strings.Item[b] : "Empty")), Field("Berry ID", 0), Field("Value 2", 1), Field("Value 3", 2), Field("Value 4", 3), Field("Value 5", 4), Field("Value 6", 5), Field("Value 7", 6))));
    }
}

public sealed class Roamer : SaveEditor<SAV6XY>
{
    public override Control Build()
    {
        var r = Data.Encount.Roamer;
        // The bird depends on the starter, which the game keeps in event value 48.
        var expected = (ushort)(Data.EventWork.GetWork(48) switch { 0 => 144, 1 => 145, _ => 146 });
        ComboItem[] birds = [.. new[] { 144, 145, 146 }.Select(i => new ComboItem(GameInfo.Strings.Species[i], i))];
        return Page(Ui.Section("Roaming legendary bird", Ui.Row("Auto,*", 20, Parts.Live(F, () => (r.Species == 0 ? expected : r.Species, 0, 2, false), EntityContext.Gen6), Ui.V(12,
            F.Row("Pokémon", F.Pick(birds, () => r.Species == 0 ? expected : r.Species, v => r.Species = (ushort)v, null, true, 190)),
            F.Row("Status", F.PickEnum(() => r.RoamStatus, v => { if (r.Species == 0) r.Species = expected; r.RoamStatus = v; }, 190)),
            F.Row("Times met", F.Num(() => (decimal)r.TimesEncountered, v => r.TimesEncountered = (uint)v, 0, 11, 70), tip: "After the eleventh meeting it settles in Sea Spirit's Den"),
            Ui.Txt($"Your starter makes {GameInfo.Strings.Species[expected]} roam.", "faint small wrap")))));
    }
}

/// <summary>Pokémon Link gift waiting to be collected.</summary>
public sealed class Link6 : SaveEditor<SAV6>
{
    private LinkBlock6 Block => ((ISaveBlock6Main)Data).Link;

    public override Control Build()
    {
        PL6 G() => Block.Gifts;
        Control Field(string label, Func<int> get, Action<int> set, int max = ushort.MaxValue) => F.Row(label, F.Num(get, v => { set(v); Block.RefreshChecksum(); }, 0, max, 90));
        (Func<ushort> Item, Action<ushort> SetItem, Func<ushort> Count, Action<ushort> SetCount)[] items =
        [
            (() => G().Item1, v => G().Item1 = v, () => G().Quantity1, v => G().Quantity1 = v), (() => G().Item2, v => G().Item2 = v, () => G().Quantity2, v => G().Quantity2 = v), (() => G().Item3, v => G().Item3 = v, () => G().Quantity3, v => G().Quantity3 = v),
            (() => G().Item4, v => G().Item4 = v, () => G().Quantity4, v => G().Quantity4 = v), (() => G().Item5, v => G().Item5 = v, () => G().Quantity5, v => G().Quantity5 = v), (() => G().Item6, v => G().Item6 = v, () => G().Quantity6, v => G().Quantity6 = v),
        ];
        Func<LinkEntity6>[] mons = [() => G().Entity1, () => G().Entity2, () => G().Entity3, () => G().Entity4, () => G().Entity5, () => G().Entity6];
        return Page(Parts.Two(
        [
            Ui.SectionWith("Pokémon Link", Parts.Transfer(F, "Pokémon Link data", "pl6", () => Block.PL6.ToArray(), d => { if (d.Length != PL6.Size) return false; d.CopyTo(Block.PL6); Block.RefreshChecksum(); return true; }),
                F.Row("Waiting", F.Toggle(null, () => G().Enabled, v => { G().Enabled = v; Block.RefreshChecksum(); })),
                F.Row("From", F.Text(() => G().Origin, v => { G().Origin = v; Block.RefreshChecksum(); }, 54, 300)), Field("Battle Points", () => G().BattlePoints, v => G().BattlePoints = (ushort)v), Field("Poké Miles", () => G().Pokemiles, v => G().Pokemiles = (ushort)v)),
            Ui.Section("Items", items.Select((x, i) => F.Row($"Item {i + 1}", Ui.Row("*,Auto", 8, Parts.Item(F, () => x.Item(), v => { x.SetItem((ushort)v); Block.RefreshChecksum(); }, EntityContext.Gen6), F.Num(() => x.Count(), v => { x.SetCount((ushort)v); Block.RefreshChecksum(); }, 0, ushort.MaxValue, 70).Named($"Quantity {i + 1}"))))),
        ],
        [
            Ui.Section("Pokémon", mons.Select(m => (Control)Ui.Row("Auto,*,Auto", 12, Parts.Live(F, () => (m().Species, m().Form, 0, m().IsShiny), EntityContext.Gen6, 48, 40),
                F.Label(() => m().Species == 0 ? "Empty" : $"{(m().Species < GameInfo.Strings.Species.Count ? GameInfo.Strings.Species[m().Species] : $"#{m().Species}")}, level {m().Level}"), F.When(Ui.Btn("Open", () => Files.OpenPokemon(m().ConvertToPKM(Data)).Forget(), "pencil", "small"), () => m().Species != 0)))),
        ]));
    }
}

public sealed class Pokeblocks : SaveEditor<SAV6AO>
{
    public override Control Build()
    {
        var names = GameInfo.Strings.pokeblocks;
        Control Field(int i) => F.Row(names[94 + i], F.Num(() => (decimal)Data.Contest.GetBlockCount(i), v => Data.Contest.SetBlockCount(i, (uint)v), 0, Contest6.MaxBlock, 80), labelWidth: 190);
        void All(uint v) => Do(() => { for (int i = 0; i < Contest6.CountBlock; i++) Data.Contest.SetBlockCount(i, v); });
        return Page(Ui.SectionWith("Pokéblocks", Ui.Hz(6, Ui.Btn("999 of each", () => All(999), "sparkles", "small").Id("block-all"), Ui.Btn("None", () => All(0), "x", "small")), Ui.Cols(2, 10, Enumerable.Range(0, Contest6.CountBlock).Select(Field))),
            Ui.Section("Berry plots", Ui.Txt("Plants a random berry in every plot and makes it ready to pick.", "muted wrap"), Ui.Btn("Plant random berries", async () =>
            {
                if (!await Dialogs.Confirm("Replace every berry plot?", "Berries already growing will be lost.", "Plant")) return;
                Do(() => Data.BerryField.ResetAndRandomize(Util.Rand, ItemStorage6XY.Berry));
                Dialogs.Toast("Planted random berries", "sprout");
            }, "sprout", "small").Left()));
    }
}

public sealed class SuperTraining : SaveEditor<SAV6>
{
    private SuperTrainBlock Training => ((ISaveBlock6Main)Data).SuperTrain;

    public override Control Build()
    {
        var stages = GameInfo.Strings.trainingstage.Select((n, i) => (n, i)).Where(s => s.n.Length != 0 && s.i < 32).Select(s => s.i).ToList();
        var bags = GameInfo.Strings.trainingbags.Select((n, i) => new ComboItem(n.Length == 0 ? "Empty" : n, i)).ToArray();
        var names = GameInfo.Strings.trainingstage;
        return Page(
            Ui.Section("Regimens", Ui.Wrap(8, Ui.Btn("Unlock every regimen", () => { Do(() => Training.UnlockAllStages(false)); Dialogs.Toast("Unlocked every regimen", "check"); }, "lock-open", "small"),
                    Ui.Btn("Also unlock distribution regimens", () => { Do(() => Training.UnlockAllStages(true)); Dialogs.Toast("Unlocked everything", "check"); }, "lock-open", "small"), Ui.Btn("Clear all progress", () => Clear().Forget(), "trash-2", "small danger")),
                Lists.MasterDetail(F, () => stages, (f, i) => Ui.Row("*,Auto", 8, Ui.Txt(names[i]), f.When(Ui.Ico("check", 14).Res(Icon.ForegroundProperty, "Ok"), () => Training.GetIsRegimenUnlocked(i))), Stage, 270, 430)),
            Ui.Section("Training bags", Ui.Cols(3, 10, Enumerable.Range(0, 12).Select(i => F.Row($"Bag {i + 1}", F.Pick(bags, () => Math.Min(Training.GetBag(i), (byte)(bags.Length - 1)), v => Training.SetBag(i, (byte)v)), labelWidth: 56)))));
    }

    private async Task Clear() { if (await Dialogs.Confirm("Clear Super Training?", "Every record, regimen and bag will be removed.", "Clear", danger: true)) Do(Training.ClearBlock); }

    private Control Stage(Form f, int i)
    {
        Control Holder(string title, Func<float> time, Action<float> setTime, Func<SuperTrainingSpeciesRecord> who, Action clear) => Ui.SectionWith(title, Ui.Btn("Clear", () => f.Set(clear), null, "small"), Ui.Row("Auto,*", 16, Parts.Live(f, () => (who().Species, who().Form, who().Gender, false), EntityContext.Gen6, 72, 60).Top(), Ui.V(10,
            f.Row("Pokémon", Parts.Species(f, () => who().Species, v => { var w = who(); w.Species = (ushort)v; w.Form = 0; var pi = Data.Personal[v]; if (!pi.IsDualGender) w.Gender = pi.FixedGender(); }, EntityContext.Gen6)),
            Parts.FormRow(f, () => who().Species, () => who().Form, v => who().Form = v, EntityContext.Gen6), f.Row("Gender", Views.Entity.MainTab.GenderPicker(f, () => who().Gender, v => who().Gender = v, () => Data.Personal[who().Species])),
            f.Row("Seconds", f.Dec(time, setTime, 0, 100_000, 3, 110)))));
        return Ui.V(14, Ui.Txt(names(i), "h3"), f.Toggle("Unlocked", () => Training.GetIsRegimenUnlocked(i), v => Training.SetIsRegimenUnlocked(i, v)),
            Holder("Best time", () => Training.GetTime1(i), v => Training.SetTime1(i, v), () => Training.GetHolder1(i), () => Training.ClearRecord1(i)), Holder("Previous best", () => Training.GetTime2(i), v => Training.SetTime2(i, v), () => Training.GetHolder2(i), () => Training.ClearRecord2(i)));
        static string names(int i) => GameInfo.Strings.trainingstage[i];
    }
}

/// <summary>People met through the Player Search System, plus the picture saved from the 3DS camera.</summary>
public sealed class Passerby : SaveEditor<SAV6>
{
    public override Control Build()
    {
        string text;
        try { text = Data.PSS < 0 ? "" : string.Join('\n', PSS6.GetPSSParse(Data)); }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException)
        {
            text = "Some entries can't be read: this part of the save holds values the game wouldn't write.";
        }
        var jpeg = Data.GetJPEGData().ToArray();
        Control? picture = null;
        if (jpeg.Length > 2 && jpeg[0] == 0xFF)
        {
            try
            {
                using var ms = new MemoryStream(jpeg);
                var bmp = new Avalonia.Media.Imaging.Bitmap(ms);
                picture = Ui.Section($"Picture: {Data.JPEGTitle}", Ui.Img(bmp, Math.Min(480, bmp.Size.Width), double.NaN).Left(), Ui.Btn("Save JPEG", () => Files.SaveBytes("Save picture", PathUtil.CleanFileName(Data.JPEGTitle) + ".jpeg", "jpeg", jpeg).Forget(), "file-down", "small").Left());
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException) { picture = null; } // not a complete picture
        }
        return Page(picture, text.Split('\n').Length <= 10 ? Ui.Section("Player Search System", Ui.Txt("This save hasn't met anyone online or nearby.", "muted"))
            : Ui.Section("Player Search System", Ui.Btn("Copy", () => Files.Copy(text, "Copied the list").Forget(), "clipboard-copy", "small"), new SelectableTextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap, LineHeight = 20 }));
    }
}

public sealed class FriendSafari : SaveEditor<SAV6XY>
{
    public override Control Build() => Page(Ui.Section("Friend Safari", Ui.Txt("Each registered friend's Safari normally starts with two Pokémon species and gains a third when both of you have been online together. This gives every friend all three.", "muted wrap"),
        Ui.Btn("Unlock the third slot for everyone", () => { Do(Data.UnlockAllFriendSafariSlots); Dialogs.Toast("Unlocked every Friend Safari slot", "check"); }, "lock-open", "primary").Left().Id("safari-unlock")));
}
