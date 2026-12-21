using System.Reflection;
using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Editors.Gen9;

/// <summary>Scarlet and Violet.</summary>
public sealed class Trainer9 : SaveEditor<SAV9SV>
{
    private SAV9SV A => Data;
    private static readonly uint[] FlyFlags =
    [
        .. typeof(SaveBlockAccessor9SV).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral && f.Name.StartsWith("FSYS_YMAP_", StringComparison.Ordinal)
            && (f.Name[10..].StartsWith("FLY_", StringComparison.Ordinal) || f.Name[10..].StartsWith("POKECEN_", StringComparison.Ordinal) || f.Name[10..] is "MAGATAMA" or "MOKKAN" or "TSURUGI" or "UTSUWA" or "SU1MAP_CHANGE" or "S2_MAPCHANGE_ENABLE")).Select(f => (uint)f.GetRawConstantValue()!),
    ];

    public override Control Build() => Page(Parts.TrainerCards(
        [
            Parts.Identity(F, A, null, Parts.GameRow(F, A, GameVersion.SL, GameVersion.VL), Parts.LanguageRow(F, A), F.Row("Money", Parts.Money(F, A)), F.Row("League Points", Parts.MaxNum(F, () => A.LeaguePoints, v => A.LeaguePoints = (uint)v, A.MaxMoney)), F.Row("Play time", Parts.PlayTime(F, A))),
            Ui.Section("Dates", F.Row("Enrolled on", Parts.When(F, () => A.EnrollmentDate.Timestamp, v => A.EnrollmentDate.Timestamp = v)), F.Row("Last saved", Parts.When(F, () => A.LastSaved.Timestamp, v => A.LastSaved.Timestamp = v))),
            A.SaveRevision < 2 ? null : Blueberry(),
        ],
        [
            Ui.Section("Unlock", Ui.Wrap(8,
                Give("All fly points", "Unlocked every fly point", "map-pin", () => { foreach (var k in FlyFlags) if (A.Accessor.TryGetBlock(k, out var b)) b.ChangeBooleanType(SCTypeCode.Bool2); }),
                Give("Ride upgrades", "Unlocked every ride ability", "bike", Ride), Give("All TM recipes", "Unlocked every TM recipe", "circle-dot", A.UnlockAllTMRecipes), Give("All stakes", "Collected every stake", "pin", A.CollectAllStakes),
                Give("Clothing", "Unlocked the clothing", "shirt", () => PlayerFashionUnlock9.UnlockBase(A.Accessor, A.Gender)),
                A.SaveRevision < 2 ? null : Give("Snacksworth's legendaries", "Activated every legendary", "lock-open", A.ActivateSnacksworthLegendaries),
                A.SaveRevision < 2 ? null : Give("Every coach", "Invited every coach", "users", A.UnlockAllCoaches), A.SaveRevision < 2 ? null : Give("Throwing styles", "Unlocked every style", "target", A.UnlockAllThrowStyles))),
            Ui.Section("Position", F.Row("X", Parts.Coordinate(F, () => A.X, v => A.SetCoordinates(v, A.Y, A.Z))), F.Row("Y", Parts.Coordinate(F, () => A.Y, v => A.SetCoordinates(A.X, v, A.Z))), F.Row("Z", Parts.Coordinate(F, () => A.Z, v => A.SetCoordinates(A.X, A.Y, v))),
                F.Row("Facing", Parts.Facing(F, () => (A.RZ, A.RW), (z, w) => A.SetPlayerRotation(0, z, 0, w)))),
        ]), Pictures());

    private void Ride()
    {
        foreach (var name in (string[])["FSYS_RIDE_DASH_ENABLE", "FSYS_RIDE_SWIM_ENABLE", "FSYS_RIDE_HIJUMP_ENABLE", "FSYS_RIDE_GLIDE_ENABLE", "FSYS_RIDE_CLIMB_ENABLE", "FSYS_RIDE_FLIGHT_ENABLE"])
            if (A.Accessor.TryGetBlock(name, out var b)) b.ChangeBooleanType(SCTypeCode.Bool2); // flight only exists after the second expansion
    }

    private Button Give(string text, string done, string icon, Action a) => Ui.Btn(text, () => { Do(a); Dialogs.Toast(done, "check"); }, icon, "small");

    private Control Blueberry()
    {
        var q = A.BlueberryQuestRecord;
        return Ui.Section("Blueberry Academy", F.Row("Blueberry Points", Parts.MaxNum(F, () => A.BlueberryPoints, v => A.BlueberryPoints = (uint)v, A.MaxMoney)), F.Row("Solo quests done", F.Num(() => (decimal)q.QuestsDoneSolo, v => q.QuestsDoneSolo = (uint)v, 0, uint.MaxValue, 130)),
            F.Row("Group quests done", F.Num(() => (decimal)q.QuestsDoneGroup, v => q.QuestsDoneGroup = (uint)v, 0, uint.MaxValue, 130)), F.Row("Throwing style", F.PickEnum(() => A.ThrowStyle, v => A.ThrowStyle = v, 190)));
    }

    private Control? Pictures()
    {
        Control? One(string title, uint data, uint w, uint h, string file) => SavePicture.From(A.Blocks, title, data, w, h, file);
        var all = new[] { One("Profile picture", SaveBlockAccessor9SV.KPictureProfileCurrent, SaveBlockAccessor9SV.KPictureProfileCurrentWidth, SaveBlockAccessor9SV.KPictureProfileCurrentHeight, "current_photo"),
            One("Icon", SaveBlockAccessor9SV.KPictureIconCurrent, SaveBlockAccessor9SV.KPictureIconCurrentWidth, SaveBlockAccessor9SV.KPictureIconCurrentHeight, "current_icon"), One("First icon", SaveBlockAccessor9SV.KPictureIconInitial, SaveBlockAccessor9SV.KPictureIconInitialWidth, SaveBlockAccessor9SV.KPictureIconInitialHeight, "initial_icon") };
        return all.All(p => p is null) ? null : Ui.Section("Pictures", Ui.Wrap(24, all));
    }
}

public static class SavePicture
{
    /// <summary>Decodes a DXT1 picture block. Null when the save has no picture there.</summary>
    public static Control? From(SCBlockAccessor blocks, string title, uint data, uint widthKey, uint heightKey, string file)
    {
        if (!blocks.TryGetBlock(data, out var block) || !blocks.TryGetBlock(widthKey, out _) || !blocks.TryGetBlock(heightKey, out _))
            return null;
        int width = (int)blocks.GetBlockValue<uint>(widthKey), height = (int)blocks.GetBlockValue<uint>(heightKey);
        if (width <= 0 || height <= 0 || block.Data.Length < width * height / 2)
            return null;
        return Parts.Picture(title, DXT1.Decompress(block.Data, width, height), width, height, file);
    }
}

/// <summary>Legends: Z-A.</summary>
public sealed class Trainer9a : SaveEditor<SAV9ZA>
{
    private SAV9ZA A => Data;

    public override Control Build()
    {
        var c = A.Coordinates;
        var screw = GameInfo.Strings.Item[ColorfulScrew9a.ColorfulScrewItemIndex];
        Control? One(string title, uint d, uint w, uint h, string file) => SavePicture.From(A.Blocks, title, d, w, h, file);
        Control?[] pictures = [One("Picture", SaveBlockAccessor9ZA.KPictureCurrentData, SaveBlockAccessor9ZA.KPictureCurrentWidth, SaveBlockAccessor9ZA.KPictureCurrentHeight, "current"),
            One("Profile picture", SaveBlockAccessor9ZA.KPictureSBCData, SaveBlockAccessor9ZA.KPictureSBCWidth, SaveBlockAccessor9ZA.KPictureSBCHeight, "profile"), One("First picture", SaveBlockAccessor9ZA.KPictureInitialData, SaveBlockAccessor9ZA.KPictureInitialWidth, SaveBlockAccessor9ZA.KPictureInitialHeight, "initial")];
        return Page(Parts.TrainerCards(
        [
            Parts.Identity(F, A, v => { if (A.Gender != v) { A.Gender = v; A.PlayerFashion.Reset(); } }, Parts.LanguageRow(F, A), F.Row("Money", Parts.Money(F, A)), F.Row("Play time", Parts.PlayTime(F, A)), F.Row("Last saved", Parts.When(F, () => A.LastSaved.Timestamp, v => A.LastSaved.Timestamp = v))),
            A.SaveRevision == 0 ? null : Ui.Section("Mega Dimension", F.Row("Survey points", Parts.MaxNum(F, () => A.GetValue<uint>(SaveBlockAccessor9ZA.KHyperspaceSurveyPoints), v => A.SetValue(SaveBlockAccessor9ZA.KHyperspaceSurveyPoints, (uint)v), 100_000)),
                F.Row("Street name", F.Text(() => A.GetString(A.Blocks.GetBlock(SaveBlockAccessor9ZA.KStreetName).Data), v => A.SetString(A.Blocks.GetBlock(SaveBlockAccessor9ZA.KStreetName).Data, v, 18, StringConverterOption.ClearZero), 18, 220))),
        ],
        [
            Ui.Section("Z-A Royale", F.Row("Ticket points", Parts.MaxNum(F, () => A.TicketPointsRoyale, v => A.TicketPointsRoyale = (uint)v, 310_000)), F.Row("Infinite points", Parts.MaxNum(F, () => A.TicketPointsRoyaleInfinite, v => A.TicketPointsRoyaleInfinite = (uint)v, 50_000))),
            Ui.Section("Collect", Ui.Wrap(8,
                Ui.Btn("All TMs", () => { int n = 0; Do(() => n = TechnicalMachine9a.SetAllTechnicalMachines(A, true)); Dialogs.Toast(n == 0 ? "You already have every TM" : $"Collected {n} TMs", "check"); }, "circle-dot", "small"),
                Ui.Btn($"All of {screw}", () => { int n = 0; Do(() => n = ColorfulScrew9a.CollectScrews(A)); Dialogs.Toast(n == 0 ? "You already have all of them" : $"Collected {n}", "check"); }, "bolt", "small"),
                Ui.Btn("Copy the missing locations", () => Files.Copy(string.Join('\n', ColorfulScrew9a.GetScrewLocations(A.Blocks.FieldItems).Select(s => $"{s.FieldItem} at ({s.Point.X}, {s.Point.Y}, {s.Point.Z})")), $"Copied where the remaining {screw} are").Forget(), "map-pin", "small"))),
            Ui.Section("Position", F.Row("Map", F.Text(() => c.Map, v => c.Map = v, 32, 240)), F.Row("X", Parts.Coordinate(F, () => c.X, v => c.SetCoordinates(v, c.Y, c.Z))), F.Row("Y", Parts.Coordinate(F, () => c.Y, v => c.SetCoordinates(c.X, v, c.Z))), F.Row("Z", Parts.Coordinate(F, () => c.Z, v => c.SetCoordinates(c.X, c.Y, v))), F.Row("Facing", F.Dec(() => (float)c.Rotation, v => c.SetPlayerRotation(v), -360, 360, 2, 150))),
        ]), pictures.All(p => p is null) ? null : Ui.Section("Pictures", Ui.Wrap(24, pictures)));
    }
}
