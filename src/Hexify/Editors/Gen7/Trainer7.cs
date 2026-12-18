using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Editors.Gen7;

public sealed class Trainer7 : SaveEditor<SAV7>
{
    private SAV7 A => Data;
    private bool Ultra => Sav is SAV7USUM;

    public override Control Build() => Page(
        Parts.TrainerCards([Identity(), Dates(), Look(), Festival()], [Progress(), BattleTree(), Finder(), Ultra ? UltraCard() : null, Position()]),
        Parts.TrainerCards([Travel("Flying destinations", FlyNames(), FlyFlags, 41, 6)], [Travel("Map areas revealed", MaskNames(), MaskFlags, 48, 4)]),
        Throws(), Parts.Records(F, A, RecordLists.RecordList_7, 460, i => i == 2 ? DateUtil.ConvertDateValueToString(A.GetRecord(i), (int)A.SecondsToStart) : null));

    private Control Identity() => Parts.Identity(F, A, v => { A.Gender = v; A.MyStatus.DressUpSkinColor = (A.MyStatus.DressUpSkinColor & ~1) | (v & 1); },
        Parts.GameRow(F, A, Ultra ? [GameVersion.US, GameVersion.UM] : [GameVersion.SN, GameVersion.MN]), Parts.LanguageRow(F, A), Parts.Region3DS(F, A),
        F.Row("Money", Parts.Money(F, A)),
        F.Row("Battle Points", Parts.MaxNum(F, () => A.Misc.BP, v => A.Misc.BP = (uint)v, 9999)),
        F.Row("Festival Coins", Parts.MaxNum(F, () => A.Festa.FestaCoins, v => A.Festa.FestaCoins = (int)v, 9_999_999)),
        F.Row("Play time", Parts.PlayTime(F, A)));

    private Control Dates()
    {
        ComboItem[] times = [new("Same as the console (Sun)", 24 * 3600), .. Enumerable.Range(1, 23).Select(h => new ComboItem(h == 12 ? "+12 hours (Moon)" : $"+{h} hours", h * 3600))];
        return Ui.Section("Dates",
            F.Row("Adventure started", Parts.Since2000(F, () => A.SecondsToStart, v => A.SecondsToStart = v)),
            F.Row("Hall of Fame", Parts.Since2000(F, () => A.SecondsToFame, v => A.SecondsToFame = v)),
            Parts.TryRead(() => A.Played.LastSavedDate) is null ? null : F.Row("Last saved", Parts.When(F, () => A.Played.LastSavedDate ?? new DateTime(2000, 1, 1), v => A.Played.LastSavedDate = v, false)),
            A.GameTime.AlolaTime == 9_999_999 ? null : F.Row("Alola time", F.Pick(times, () => (int)A.GameTime.AlolaTime is 0 ? 24 * 3600 : (int)A.GameTime.AlolaTime, v => A.GameTime.AlolaTime = (ulong)v)));
    }

    private Control Look() => Ui.Section("Appearance",
        F.Row("Skin", F.Pick(["Pale", "Default", "Tan", "Dark"], () => A.MyStatus.DressUpSkinColor >> 1, v => A.MyStatus.DressUpSkinColor = (v << 1) | (A.Gender & 1), 160)),
        F.Row("Clothing", Ui.MenuBtn("Set clothing…", "shirt", () =>
        [
            Ui.Item("Starting clothes only", () => Clothes(0)), Ui.Item("Everything obtainable", () => Clothes(1)), Ui.Item("Everything, including unreleased", () => Clothes(2)),
        ], "small")));

    private async void Clothes(int mode)
    {
        if (!await Dialogs.Confirm("Replace the unlocked clothing?", "The current list of owned clothes will be cleared first.", "Replace"))
            return;
        var file = $"fashion_{(A.Gender == 0 ? "m" : "f")}_{(Ultra ? "uu" : "sm")}{(mode == 2 ? "_illegal" : "")}";
        Do(() =>
        {
            A.Fashion.Clear();
            if (mode == 0) A.Fashion.Reset();
            else A.Fashion.ImportPayload(SpriteStore.ReadBytes(file));
        });
        Dialogs.Toast("Updated the clothing", "shirt");
    }

    private Control Festival() => Ui.Section("Festival Plaza", F.Row("Plaza name", F.Text(() => A.Festa.FestivalPlazaName, v => A.Festa.FestivalPlazaName = v, 20, 220)), F.Row("Days since refresh", F.Num(() => A.Misc.DaysFromRefreshed, v => A.Misc.DaysFromRefreshed = (byte)v, 0, 255, 80)));

    private Control Progress()
    {
        var vivillon = FormConverter.GetFormList((int)Species.Vivillon, GameInfo.Strings.types, GameInfo.Strings.forms, GameInfo.GenderSymbolUnicode, A.Context);
        Control Flag(string label, int flag) => F.Row(label, F.Toggle(null, () => A.EventWork.GetEventFlag(flag), v => A.EventWork.SetEventFlag(flag, v)));
        return Ui.Section("Progress", Ui.Txt("Trainer Passport stamps", "muted"),
            Ui.Wrap(6, Enum.GetValues<Stamp7>().Select(s => (Control)F.Pill(Loc.Enum(s), () => (A.Misc.Stamps & (1u << (int)s)) != 0, v => A.Misc.Stamps = v ? A.Misc.Stamps | (1u << (int)s) : A.Misc.Stamps & ~(1u << (int)s)))),
            F.Row("Mega Evolution", F.Toggle(null, () => A.MyStatus.MegaUnlocked, v => A.MyStatus.MegaUnlocked = v)),
            F.Row("Z-Moves", F.Toggle(null, () => A.MyStatus.ZMoveUnlocked, v => A.MyStatus.ZMoveUnlocked = v)),
            Flag("Super Singles", 333), Flag("Super Doubles", 334), Flag("Super Multis", 335),
            F.Row("Vivillon pattern", F.Pick([.. vivillon.Select((n, i) => new ComboItem(n, i))], () => A.Misc.Vivillon, v => A.Misc.Vivillon = v, v => SpriteArt.Of((int)Species.Vivillon, (byte)v, context: A.Context, scale: 2)?.Image)),
            F.When(F.Row("Battle teams", Ui.Btn("Unlock all", () => Do(A.BoxLayout.UnlockAllTeams), "lock-open", "small")), () => A.BoxLayout.IsAnyTeamLocked()));
    }

    private Control BattleTree()
    {
        string[] types = ["Single", "Double", "Multi"], cols = ["Current", "Best", "Super current", "Super best"];
        var g = Ui.G("80,*,*,*,*", "Auto,Auto,Auto,Auto", cols.Select((c, i) => (Control?)Ui.Txt(c, "muted small").At(0, i + 1)));
        g.ColumnSpacing = 8; g.RowSpacing = 8;
        for (int r = 0; r < 3; r++)
        {
            var type = r;
            g.Children.Add(Ui.Txt(types[r], "muted").At(r + 1));
            for (int c = 0; c < 4; c++)
            {
                bool super = c >= 2, max = c % 2 == 1;
                g.Children.Add(F.Num(() => A.BattleTree.GetTreeStreak(type, super, max), v => A.BattleTree.SetTreeStreak(v, type, super, max), 0, ushort.MaxValue).Named($"{types[r]} {cols[c]}").At(r + 1, c + 1));
            }
        }
        return Ui.Section("Battle Tree streaks", g);
    }

    private Control Finder() => Ui.Section("Poké Finder",
        F.Row("Pictures taken", F.Num(() => (decimal)A.PokeFinder.SnapCount, v => A.PokeFinder.SnapCount = (uint)v, 0, uint.MaxValue, 130)),
        F.Row("Thumbs up", F.Num(() => (decimal)A.PokeFinder.ThumbsTotalValue, v => A.PokeFinder.ThumbsTotalValue = (uint)v, 0, uint.MaxValue, 130)),
        F.Row("Best picture", F.Num(() => (decimal)A.PokeFinder.ThumbsHighValue, v => A.PokeFinder.ThumbsHighValue = (uint)v, 0, uint.MaxValue, 130)),
        F.Row("Camera version", F.Num(() => A.PokeFinder.CameraVersion + 1, v => A.PokeFinder.CameraVersion = (ushort)(v - 1), 1, 5, 60)),
        F.Row("Motion control", F.Toggle(null, () => A.PokeFinder.GyroFlag, v => A.PokeFinder.GyroFlag = v)));

    private Control UltraCard()
    {
        string[] beaches = ["Big Wave Beach", "Ancient Poni Path", "Heahea Beach", "Ula'ula Beach"];
        return Ui.Section("Ultra Sun and Ultra Moon",
            F.Row("Rotom calls you", F.Text(() => A.FieldMenu.RotomOT, v => A.FieldMenu.RotomOT = v, 12, 190)),
            F.Row("Rotom affection", F.Num(() => A.FieldMenu.RotomAffection, v => A.FieldMenu.RotomAffection = (ushort)v, 0, ushort.MaxValue, 90)),
            F.Row("Roto Loto", Ui.Hz(16, F.Check("First used", () => A.FieldMenu.RotomLoto1, v => A.FieldMenu.RotomLoto1 = v), F.Check("Second used", () => A.FieldMenu.RotomLoto2, v => A.FieldMenu.RotomLoto2 = v))),
            Ui.Txt("Mantine Surf best scores", "muted"), Ui.V(8, beaches.Select((b, i) => F.Row(b, F.Num(() => A.Misc.GetSurfScore(i), v => A.Misc.SetSurfScore(i, v), 0, 9_999_999, 120)))));
    }

    private Control Position()
    {
        var s = A.Situation;
        void Then(Action a) { a(); s.UpdateOverworldCoordinates(); }
        return Ui.Section("Position", F.Row("Map", F.Num(() => s.M, v => Then(() => s.M = v), 0, ushort.MaxValue, 110)),
            F.Row("X", F.Dec(() => s.X / 60, v => Then(() => s.X = v * 60), -100_000, 100_000, 3, 110)), F.Row("Y", F.Dec(() => s.Y / 60, v => Then(() => s.Y = v * 60), -100_000, 100_000, 3, 110)), F.Row("Height", F.Dec(() => s.Z / 60, v => Then(() => s.Z = v * 60), -100_000, 100_000, 3, 110)),
            F.Row("Facing", Parts.Facing(F, () => (s.RZ, s.RW), (z, w) => Then(() => (s.RX, s.RZ, s.RY, s.RW) = (0, z, 0, w)))));
    }

    private Control Throws()
    {
        var styles = Enum.GetValues<PlayerBattleStyle7>().Where(s => Ultra || s != PlayerBattleStyle7.Nihilist).ToArray();
        const int unlocked = 292, learned = 3479;
        // The first styles are always available, so they can't be turned off.
        Control Set(string title, int start, int always) => Ui.V(6, Ui.Txt(title, "muted"), Ui.Wrap(6, styles.Select((s, i) =>
        {
            var p = F.Pill(Loc.Enum(s), () => i < always || A.EventWork.GetEventFlag(start + i), v => { if (i >= always) A.EventWork.SetEventFlag(start + i, v); });
            p.IsEnabled = i >= always;
            return (Control)p;
        })));
        return Ui.Section("Throwing style", F.Row("Current style", F.PickEnumOf(styles, () => (PlayerBattleStyle7)A.MyStatus.BallThrowType, v => A.MyStatus.BallThrowType = (byte)v, 190)),
            Ultra ? null : Set("Available", unlocked, 2), Ultra ? null : Set("Learned", learned, 1));
    }

    // Fly points and map masks are event flags counted from the end of the list.
    private int SkipFlag => Ultra ? 4160 : 3200;
    private static readonly int[] FlyFlags = [44, 43, 45, 40, 41, 49, 42, 47, 46, 48, 50, 54, 39, 57, 51, 55, 59, 52, 58, 53, 61, 60, 56, 62, 66, 67, 64, 65, 273, 270, 37, 38, 69, 74, 72, 71, 276, 73, 70, 75, 332, 334, 331, 333, 335, 336];
    private static readonly int[] MaskFlags = [5, 76, 82, 91, 79, 84, 80, 81, 77, 78, 83, 19, 10, 18, 11, 21, 12, 13, 14, 15, 20, 16, 17, 33, 34, 30, 31, 98, 92, 93, 94, 95, 96, 97, 141, 173, 144, 145, 146, 147, 148, 149, 172, 181, 409, 297, 32, 296];

    private string[] FlyNames()
    {
        int[] ids = [-1, 24, 34, 8, 20, 38, 12, 46, 40, 30, 70, 68, 78, 86, 74, 104, 82, 58, 90, 72, 76, 92, 62, 132, 136, 138, 114, 118, 144, 130, 154, 140, 172, 184, 180, 174, 176, 156, 186, 188, -2, -3, 198, 202, 110, 204];
        if (Sav.Version is GameVersion.UM or GameVersion.MN) (ids[28], ids[36]) = (142, 178);
        return Places(ids, "My house", "Photo Club (Hau'oli)", "Photo Club (Konikoni)");
    }

    private string[] MaskNames() => Places([6, 8, 24, -1, 18, -2, 20, 22, 12, 10, 14, 70, 50, 68, 52, 74, 54, 56, 58, 60, 72, 62, 64, 132, 192, 106, 108, 122, 112, 114, 126, 116, 118, 120, 154, 172, 158, 160, 162, 164, 166, 168, 170, 188, 198, 202, 110, 204], "Melemele Sea (East)", "Melemele Sea (West)");

    private static string[] Places(int[] ids, params string[] special)
    {
        var all = GameInfo.GetLocationList(GameVersion.US, EntityContext.Gen7).ToArray().GroupBy(l => l.Value).ToDictionary(g => g.Key, g => g.First().Text);
        return [.. ids.Select(i => i < 0 ? special[-i - 1] : all.GetValueOrDefault(i, $"Location {i}"))];
    }

    private Control Travel(string title, string[] names, int[] flags, int _, int ultraOnly)
    {
        var count = flags.Length - (Ultra ? 0 : ultraOnly);
        return Ui.Section(title, Lists.Flags(F, [.. Enumerable.Range(0, count).Select(i => new FlagItem(i, names[i]))], i => A.EventWork.GetEventFlag(SkipFlag + flags[i]), (i, v) => A.EventWork.SetEventFlag(SkipFlag + flags[i], v), 320));
    }
}
