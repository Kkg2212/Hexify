using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Tests;

[Trait("Suite", "BoxProtection")]
public class BoxProtectionTests
{
    [Theory]
    [InlineData(GameVersion.SW, false)]
    [InlineData(GameVersion.SL, true)]
    [InlineData(GameVersion.ZA, false)]
    public Task BoxImportNeverPartiallyReplacesABattleTeam(GameVersion game, bool locked) => Ux.Run(async () =>
    {
        var sav = SampleSaves.Make(game);
        var teams = sav switch
        {
            SAV8SWSH sw => sw.TeamIndexes,
            SAV9SV sv => sv.TeamIndexes,
            SAV9ZA za => za.TeamIndexes,
            _ => throw new InvalidOperationException(),
        };
        sav.CurrentBox = 1;
        teams.ClearBattleTeams();
        teams.TeamSlots[0] = sav.BoxSlotCount + 2;
        teams.SetIsTeamLocked(0, locked);
        var pk = sav.GetPartySlotAtIndex(0);
        sav.SetBoxSlotAtIndex(pk, 1, 2, EntityImportSettings.Verbatim);
        sav.SetBoxSlotAtIndex(pk, 0, 0, EntityImportSettings.Verbatim);
        var data = sav.GetBoxBinary(0);
        var shell = await ScreenTests.Launch(sav);
        var prompts = new List<string>();
        try
        {
            Dialogs.AutoAnswer = (title, _) => { prompts.Add(title); return 0; };
            var before = SaveSnapshot.Take(sav);
            Assert.True(await Files.OpenData(data, "boxdata.bin"));
            Assert.False(before.Differs(sav));
            Assert.False(Session.Current.History.CanUndo);
            Assert.Contains("Some slots are protected", prompts);
            var all = sav.GetPCBinary();
            Assert.True(await Files.OpenData(all, "pcdata.bin"));
            Assert.Equal(2, prompts.Count(p => p == "Some slots are protected"));
            Assert.False(before.Differs(sav));
            Assert.False(Session.Current.History.CanUndo);
            teams.ClearBattleTeams();
            Assert.True(await Files.OpenData(data, "boxdata.bin"));
            Assert.Equal(pk.Species, sav.GetBoxSlotAtIndex(1, 0).Species);
            Assert.True(Session.Current.History.CanUndo);
            Session.Current.History.Undo();
            Assert.False(before.Differs(sav));
        }
        finally
        {
            Dialogs.AutoAnswer = (_, _) => 1;
            shell.Close();
            Dialogs.AutoAnswer = null;
        }
    });

    [Theory]
    [InlineData(GameVersion.Stadium)]
    [InlineData(GameVersion.Stadium2)]
    public Task StadiumPacksTheFileWithoutMovingLiveSlots(GameVersion game) => Ux.Run(async () =>
    {
        var sample = SampleSaves.Make(game);
        var sav = JourneyTests.Load(sample.GetType(), sample.Write().ToArray(), sample);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            var pk = sav.BlankPKM;
            pk.Species = 25;
            var slot = new SlotInfoBox(0, 2, sav);
            Assert.True(Session.Current.Write(slot, pk, EntityImportSettings.Verbatim));
            var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "stadium.sav");
            Assert.True(await Files.Write(path));
            var reopened = JourneyTests.Load(sav.GetType(), File.ReadAllBytes(path), sav);
            Assert.True(reopened.ChecksumsValid);
            Assert.Equal(25, reopened.GetBoxSlotAtIndex(0).Species);
            Assert.Equal(25, slot.Read(sav).Species);
            Session.Current.History.Undo();
            Assert.Equal(0, sav.GetBoxSlotAtIndex(0).Species);
            Assert.Equal(0, slot.Read(sav).Species);
        }
        finally
        {
            Dialogs.AutoAnswer = (_, _) => 1;
            shell.Close();
            Dialogs.AutoAnswer = null;
        }
    });
}
