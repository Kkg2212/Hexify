using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Views.Entity;
using PKHeX.Core;

namespace Hexify.Editors.Gen4;

/// <summary>Pokémon Battle Revolution.</summary>
public sealed class Trainer4BR : SaveEditor<SAV4BR>
{
    private SAV4BR A => Data;

    public override Control Build()
    {
        var (country, region) = OtTab.Places(F, () => A.Country, v => A.Country = v, () => A.Region, v => A.Region = v, "gen4_");
        var names = GameInfo.LanguageDataSource(3, EntityContext.Gen4);
        Control Big(string label, Func<uint> get, Action<uint> set) => F.Row(label, F.Num(() => (decimal)get(), v => set((uint)v), 0, uint.MaxValue, 130));
        (string Name, Func<byte> Clears, Action<byte> SetClears, Func<bool> Open, Action<bool> SetOpen)[] arenas =
        [
            ("Gateway", () => A.RecordGatewayColosseumClears, v => A.RecordGatewayColosseumClears = v, () => A.UnlockedGatewayColosseum, v => A.UnlockedGatewayColosseum = v),
            ("Main Street", () => A.RecordMainStreetColosseumClears, v => A.RecordMainStreetColosseumClears = v, () => A.UnlockedMainStreetColosseum, v => A.UnlockedMainStreetColosseum = v),
            ("Waterfall", () => A.RecordWaterfallColosseumClears, v => A.RecordWaterfallColosseumClears = v, () => A.UnlockedWaterfallColosseum, v => A.UnlockedWaterfallColosseum = v),
            ("Neon", () => A.RecordNeonColosseumClears, v => A.RecordNeonColosseumClears = v, () => A.UnlockedNeonColosseum, v => A.UnlockedNeonColosseum = v),
            ("Crystal", () => A.RecordCrystalColosseumClears, v => A.RecordCrystalColosseumClears = v, () => A.UnlockedCrystalColosseum, v => A.UnlockedCrystalColosseum = v),
            ("Sunny Park", () => A.RecordSunnyParkColosseumClears, v => A.RecordSunnyParkColosseumClears = v, () => A.UnlockedSunnyParkColosseum, v => A.UnlockedSunnyParkColosseum = v),
            ("Magma", () => A.RecordMagmaColosseumClears, v => A.RecordMagmaColosseumClears = v, () => A.UnlockedMagmaColosseum, v => A.UnlockedMagmaColosseum = v),
            ("Courtyard", () => A.RecordCourtyardColosseumClears, v => A.RecordCourtyardColosseumClears = v, () => A.UnlockedCourtyardColosseum, v => A.UnlockedCourtyardColosseum = v),
            ("Sunset", () => A.RecordSunsetColosseumClears, v => A.RecordSunsetColosseumClears = v, () => A.UnlockedSunsetColosseum, v => A.UnlockedSunsetColosseum = v),
            ("Stargazer", () => A.RecordStargazerColosseumClears, v => A.RecordStargazerColosseumClears = v, () => A.UnlockedStargazerColosseum, v => A.UnlockedStargazerColosseum = v),
        ];
        return Page(Slots(), Parts.TrainerCards(
        [
            Ui.Section("Trainer", F.Row("Name", F.Text(() => A.CurrentOT, v => A.CurrentOT = v, A.MaxStringLengthTrainer, 190)), F.Row("ID", OtTab.IdRow(F, () => A, 4), Privacy.Shown), F.Row("Player ID", F.Hex(() => A.PlayerID, v => A.PlayerID = v, 16, 170), Privacy.Shown),
                F.Row("Birthday", Ui.Hz(6, F.Text(() => A.BirthMonth, v => A.BirthMonth = v, 2, 50).Named("Month"), Ui.Txt("/", "faint"), F.Text(() => A.BirthDay, v => A.BirthDay = v, 2, 50).Named("Day")), tip: "Month, then day"),
                F.Row("Country", country), F.Row("Region", region), F.Row("Language", F.Pick(names, () => A.Language, v => A.Language = v)), F.Row("Poké Coupons", Parts.Money(F, A)), F.Row("Play time", Parts.PlayTime(F, A))),
            Ui.Section("Introduction", Intro()),
            Ui.Section("Battles", Big("Total", () => A.RecordTotalBattles, v => A.RecordTotalBattles = v), Big("Colosseum", () => A.RecordColosseumBattles, v => A.RecordColosseumBattles = v), Big("Free", () => A.RecordFreeBattles, v => A.RecordFreeBattles = v), Big("Online", () => A.RecordWiFiBattles, v => A.RecordWiFiBattles = v)),
        ],
        [
            Ui.Section("Colosseums", Ui.Btn("Unlock all", () => Do(() => { foreach (var a in arenas) a.SetOpen(true); A.UnlockedPostGame = true; }), "lock-open", "small"),
                Ui.V(8, arenas.Select(a => F.Row(a.Name, Ui.Hz(14, F.Check("Open", a.Open, a.SetOpen), Ui.Txt("Clears", "muted"), F.Num(() => a.Clears(), v => a.SetClears((byte)v), 0, 255, 70).Named($"{a.Name} clears"))))), F.Row("After the story", F.Toggle(null, () => A.UnlockedPostGame, v => A.UnlockedPostGame = v))),
        ]));
    }

    /// <summary>
    /// A Battle Revolution file keeps several players. Choosing one shows and edits that player's data everywhere.
    /// Undo can't reach across players, so the history starts again.
    /// </summary>
    private Control Slots()
    {
        var items = A.SaveNames.Select((n, i) => new ComboItem(n.Length == 0 ? $"Player {i + 1} (empty)" : $"Player {i + 1}: {n}", i)).ToList();
        var pick = new Picker { Items = items, Value = A.CurrentSlot, Width = 280 }.Cls("view"); // chooses what is shown; not saved
        pick.Edited += v =>
        {
            pick.Value = v;
            if (v == A.CurrentSlot)
                return;
            S.FlushPage?.Invoke();
            A.CurrentSlot = v;
            S.History.Clear();
            S.ReloadAll();
            Dialogs.Toast($"Showing {items[v].Text}. Undo starts again from here.", "users");
        };
        return Ui.Section("Player", Ui.Txt("This file keeps up to four players. Choose whose trainer card, boxes and passes to edit.", "muted wrap"), F.Row("Editing", pick));
    }

    /// <summary>Two lines joined by the game's own line break character.</summary>
    private Control Intro()
    {
        var box = F.Text(() => A.SelfIntroduction.TrimStart(StringConverter4GC.Proportional).Replace(StringConverter4GC.LineBreak.ToString(), "\n"),
            v => A.SelfIntroduction = (A.Japanese ? "" : StringConverter4GC.Proportional.ToString()) + string.Join(StringConverter4GC.LineBreak, v.ReplaceLineEndings("\n").Split('\n')), A.Language == (int)LanguageID.Japanese ? 53 : 51, double.NaN);
        box.AcceptsReturn = true;
        box.MinHeight = 64;
        return box;
    }
}
