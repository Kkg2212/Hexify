using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Editors.Gen6;

public sealed class Trainer6 : SaveEditor<SAV6>
{
    private const int RecordMiles = 63, RecordMilesTotal = 64;
    private static readonly string[] Kalos = ["Bug", "Cliff", "Rumble", "Plant", "Voltage", "Fairy", "Psychic", "Iceberg"];
    private static readonly string[] Hoenn = ["Stone", "Knuckle", "Dynamo", "Heat", "Balance", "Feather", "Mind", "Rain"];
    private SAV6 A => Data;
    private SAV6XY? XY => Sav as SAV6XY;
    private SAV6AO? AO => Sav as SAV6AO;
    private ISaveBlock6Main? Main => Sav as ISaveBlock6Main;

    public override Control Build() => Page(
        Parts.Two([Identity(), Sayings(), Dates(), XY is null ? null : Kalos6()], [Progress(), Picture(), Maison(), Position()]),
        Look(), Parts.Records(F, A, RecordLists.RecordList_6, 460, RecordNote));

    private Control Identity() => Parts.Identity(F, A, v => { A.Gender = v; A.Overworld.ResetPlayerModel(); },
        XY is null ? null : F.Row("Nickname", F.Text(() => XY.Blocks.Status.Nickname, v => XY.Blocks.Status.Nickname = v, 12, 190), tip: "What Shauna and the others call you"),
        Sav is SAV6AODemo ? null : Parts.GameRow(F, A, XY is not null ? [GameVersion.X, GameVersion.Y] : [GameVersion.OR, GameVersion.AS]),
        Parts.LanguageRow(F, A), Parts.Region3DS(F, A),
        F.Row("Money", Parts.Money(F, A)),
        F.Row("Battle Points", Parts.MaxNum(F, () => A.BP, v => A.BP = (int)v, 9999)),
        F.Row("Poké Miles", Parts.MaxNum(F, () => A.GetRecord(RecordMiles), v => { A.SetRecord(RecordMiles, (int)v); A.SetRecord(RecordMilesTotal, (int)v); }, 9_999_999)),
        F.Row("Play time", Parts.PlayTime(F, A)));

    private Control Sayings()
    {
        (Func<string> Get, Action<string> Set)[] all =
        [
            (() => A.Status.Saying1, v => A.Status.Saying1 = v), (() => A.Status.Saying2, v => A.Status.Saying2 = v), (() => A.Status.Saying3, v => A.Status.Saying3 = v),
            (() => A.Status.Saying4, v => A.Status.Saying4 = v), (() => A.Status.Saying5, v => A.Status.Saying5 = v),
        ];
        string[] names = ["Greeting 1", "Greeting 2", "Greeting 3", "Greeting 4", "Greeting 5"];
        return Ui.Section("PSS messages", all.Select((s, i) => F.Row(names[i], F.Text(s.Get, s.Set, 16, 260))));
    }

    private Control Dates() => Ui.Section("Dates",
        F.Row("Adventure started", Parts.Since2000(F, () => A.SecondsToStart, v => A.SecondsToStart = v)),
        F.Row("Hall of Fame", Parts.Since2000(F, () => A.SecondsToFame, v => A.SecondsToFame = v)),
        A.Played.LastSavedDate is null ? null : F.Row("Last saved", Parts.When(F, () => A.Played.LastSavedDate ?? new DateTime(2000, 1, 1), v => A.Played.LastSavedDate = v, false)));

    private Control Progress()
    {
        var vivillon = FormConverter.GetFormList((int)Species.Vivillon, GameInfo.Strings.types, GameInfo.Strings.forms, GameInfo.GenderSymbolUnicode, A.Context);
        return Ui.Section("Progress", Ui.Txt("Badges", "muted"), Parts.Badges(F, () => A.Badges, v => A.Badges = v, XY is not null || Sav is SAV6AODemo ? Kalos : Hoenn),
            F.Row("Mega Evolution", F.Toggle(null, () => A.Status.IsMegaEvolutionUnlocked, v => A.Status.IsMegaEvolutionUnlocked = v)),
            AO is null ? null : F.Row("Mega Rayquaza", F.Toggle(null, () => A.Status.IsMegaRayquazaUnlocked, v => A.Status.IsMegaRayquazaUnlocked = v)),
            F.Row("Vivillon pattern", F.Pick([.. vivillon.Select((n, i) => new ComboItem(n, i))], () => A.Vivillon, v => A.Vivillon = v, v => SpriteArt.Of((int)Species.Vivillon, (byte)v, context: A.Context, scale: 2)?.Image)),
            Main is null ? null : F.When(F.Row("Battle Box", Ui.Btn("Unlock", () => Do(() => Main.BattleBox.Locked = false), "lock-open", "small"), tip: "A locked Battle Box can't be edited"), () => Main.BattleBox.Locked));
    }

    private Control? Picture()
    {
        if (Sav is not IMultiplayerSprite ms)
            return null;
        var choices = Enum.GetValues<TrainerSprite6>().Where(s => AO is not null || s <= TrainerSprite6.Trevor).Select(s => new ComboItem(Loc.Words(s.ToString()).Replace(" XY", " (X/Y)").Replace(" AO", " (OR/AS)"), (int)s)).ToArray();
        return Ui.Section("Trainer picture", Ui.Row("Auto,*", 18, F.Pic(() => Sprite.Trainer(Sav), 96, 96),
            Ui.V(8, Ui.Txt("Shown to other players online.", "muted wrap"), F.Pick(choices, () => ms.MultiplayerSpriteID, v => ms.MultiplayerSpriteID = v, v => Sprite.Misc($"tr_{v:00}", 2), false, 240)).Mid()));
    }

    private Control? Maison()
    {
        if (Main is null)
            return null;
        string[] styles = ["Single", "Double", "Triple", "Rotation", "Multi"];
        string[] cols = ["Current", "Super current", "Best", "Super best"];
        var g = Ui.G("80,*,*,*,*", "Auto,Auto,Auto,Auto,Auto,Auto", cols.Select((c, i) => (Control?)Ui.Txt(c, "muted small").At(0, i + 1)));
        g.ColumnSpacing = 8; g.RowSpacing = 8;
        for (int r = 0; r < styles.Length; r++)
        {
            g.Children.Add(Ui.Txt(styles[r], "muted").At(r + 1));
            for (int c = 0; c < 4; c++)
            {
                var index = (r * 4) + c;
                g.Children.Add(F.Num(() => Main.Maison.GetMaisonStat(index), v => Main.Maison.SetMaisonStat(index, (ushort)v), 0, ushort.MaxValue).Named($"{styles[r]} {cols[c]}").Id($"maison-{index}").At(r + 1, c + 1));
            }
        }
        return Ui.Section("Battle Maison streaks", g);
    }

    private Control Position() => Ui.Section("Position", // stored in units of 1/18 tile
        F.Row("Map", F.Num(() => A.Situation.M, v => A.Situation.M = v, 0, ushort.MaxValue, 110)),
        F.Row("X", F.Dec(() => A.Situation.X / 18, v => A.Situation.X = v * 18, -100_000, 100_000, 3, 110)),
        F.Row("Y", F.Dec(() => A.Situation.Y / 18, v => A.Situation.Y = v * 18, -100_000, 100_000, 3, 110)),
        F.Row("Height", F.Dec(() => A.Situation.Z / 18, v => A.Situation.Z = v * 18, -100_000, 100_000, 3, 110)),
        F.Row("Facing", F.Num(() => A.Situation.R, v => A.Situation.R = v, int.MinValue, int.MaxValue, 110)),
        XY is null ? null : F.Row("Style", F.Num(() => A.Situation.Style, v => A.Situation.Style = v, 0, 255, 110)));

    private Control Kalos6() => Ui.Section("Battle Chateau",
        F.Row("Rank", F.PickEnum(() => (BattleChateauRank6)XY!.SUBE.ChateauRank, v => XY!.SUBE.SetChateauByRank((ushort)v), 190), tip: "Choosing a rank also sets its points"),
        F.Row("Points", F.Num(() => XY!.SUBE.ChateauPoints, v => XY!.SUBE.ChateauPoints = (ushort)v, 0, SubEventLog6XY.ChateauPointsMax, 110)));

    private Control? Look()
    {
        if (XY is not { } xy)
            return null;
        // Boys and girls have different clothes, so the fields have to be rebuilt when the gender changes.
        byte shown = 255;
        var fashion = F.Track(new ContentControl { HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch }, c =>
        {
            if (shown == xy.Gender) return;
            shown = xy.Gender;
            var own = new Form();
            own.Edited += () => Do(() => { });
            c.Content = PropertyPanel.Build(own, () => xy.Blocks.Status.Fashion, o => xy.Blocks.Status.Fashion = (TrainerFashion6)o);
        });
        return Ui.Section("Outfit", Ui.Btn("Own every clothing item", () => { Do(xy.Blocks.Fashion.UnlockAllAccessories); Dialogs.Toast("Unlocked every clothing item", "shirt"); }, "shirt", "small"),
            new Expander { Header = "What you are wearing", Content = fashion.Pad(0, 8, 0, 0), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch });
    }

    private string? RecordNote(int index) => index == 2 ? DateUtil.ConvertDateValueToString(A.GetRecord(index), (int)A.SecondsToStart) : null;
}
