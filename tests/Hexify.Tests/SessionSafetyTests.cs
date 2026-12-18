using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Tests;

[Trait("Suite", "SessionSafety")]
public class SessionSafetyTests
{
    private static Session Open(SaveFile sav)
    {
        var session = new Session();
        session.Open(sav);
        return session;
    }

    // Optional read-only X/Y fixture. The default suite also works without personal saves.
    private static SAV6XY LoadXY()
    {
        if (Environment.GetEnvironmentVariable("HEXIFY_XY_FIXTURE") is { Length: > 0 } path)
            return Assert.IsType<SAV6XY>(SaveUtil.GetSaveFile(File.ReadAllBytes(path)));

        var sav = new SAV6XY { Version = GameVersion.X, Language = (int)LanguageID.English };
        sav.SetPartySlotAtIndex(new PK6 { Species = (ushort)Species.Pikachu }, 0, EntityImportSettings.Verbatim);
        return sav;
    }

    [Fact]
    public void DroppingOnTheSameSlotPreservesPokemonAndHistory()
    {
        var sav = LoadXY();
        sav.SetBoxSlotAtIndex(sav.GetPartySlotAtIndex(0), 0, 0, EntityImportSettings.Verbatim);
        var session = Open(sav);
        var original = sav.Data.ToArray();
        var from = new SlotInfoBox(0, 0, sav);
        var to = new SlotInfoBox(0, 0, sav);
        session.Overwrite(from, to);
        Assert.True(sav.Data.SequenceEqual(original));
        session.Swap(from, to);
        session.Clone(from, to);
        Assert.False(session.History.CanUndo);
        Assert.False(sav.State.Edited);
    }

    [Fact]
    public void FailedEditRollsBackWithoutLosingRedo()
    {
        var sav = LoadXY();
        var session = Open(sav);
        session.Edit("Money", () => sav.Money ^= 1);
        session.History.Undo();
        session.MarkSaved();
        var original = sav.Data.ToArray();
        Assert.Throws<InvalidDataException>(() => session.Edit("Broken import", () =>
        {
            sav.Money ^= 2;
            sav.SetBoxSlotAtIndex(sav.GetPartySlotAtIndex(0), 0, 0, EntityImportSettings.Verbatim);
            throw new InvalidDataException();
        }));
        Assert.True(sav.Data.SequenceEqual(original));
        Assert.False(sav.State.Edited);
        Assert.True(session.History.CanRedo);
        Assert.False(session.History.CanUndo);
    }

    [Fact]
    public void MixedEditsRoundTripThroughExportAndUndo()
    {
        var sav = LoadXY();
        var session = Open(sav);
        var initial = sav.Write().ToArray();
        var party = sav.GetPartySlotAtIndex(0);
        Assert.NotEqual(0, party.Species);
        var money = sav.Money ^ 1;
        Assert.True(session.Clone(new SlotInfoParty(0), new SlotInfoBox(0, 0, sav), verbatim: true));
        Assert.True(session.Edit("Money", () => sav.Money = money));
        Assert.False(session.Edit("No change", () => sav.Money = money));
        var exported = sav.Write().ToArray();
        var reopened = sav.State.Exportable ? Assert.IsType<SAV6XY>(SaveUtil.GetSaveFile(exported)) : new SAV6XY(exported);
        Assert.True(reopened.ChecksumsValid);
        Assert.Equal(money, reopened.Money);
        Assert.Equal(party.Species, reopened.GetBoxSlotAtIndex(0, 0).Species);
        Assert.Equal(party.PID, reopened.GetPartySlotAtIndex(0).PID);
        session.History.Undo();
        session.History.Undo();
        Assert.True(sav.Write().Span.SequenceEqual(initial));
        session.History.Redo();
        session.History.Redo();
        Assert.True(sav.Write().Span.SequenceEqual(exported));
    }

    [Fact]
    public void BlankGen4TracksTrainerAndBoxEdits()
    {
        var sav = new SAV4Pt();
        var before = SaveSnapshot.Take(sav);
        Assert.False(before.Differs(sav));
        sav.Money = 100;
        Assert.True(before.Differs(sav));
        before.RestoreTo(sav);
        Assert.False(before.Differs(sav));
        sav.SetBoxName(0, "Test");
        Assert.True(before.Differs(sav));
        before.RestoreTo(sav);
        Assert.False(before.Differs(sav));
        sav.SetBoxSlotAtIndex(new PK4 { Species = 25 }, 0, 0, EntityImportSettings.Verbatim);
        Assert.True(before.Differs(sav));
    }

    [Fact]
    public void SnapshotPagesRemainIndependentAcrossBoundariesAndBranches()
    {
        var sav = LoadXY();
        var session = Open(sav);
        var original = sav.Data.ToArray();
        for (int i = 1; i <= 26; i++)
        {
            Assert.True(session.Edit("edit", () =>
            {
                sav.Data[4095] = (byte)i;
                sav.Data[4096] = (byte)i;
                sav.Data[^1] = (byte)i;
            }));
        }
        session.History.Undo();
        session.History.Undo();
        session.History.Redo();
        Assert.Equal(25, sav.Data[^1]);
        Assert.True(session.Edit("branch", () => sav.Data[4095] = 100));
        Assert.False(session.History.CanRedo);
        for (int i = 25; i >= 2; i--)
        {
            Assert.True(session.History.CanUndo);
            session.History.Undo();
            original[4095] = original[4096] = original[^1] = (byte)i;
            Assert.True(sav.Data.SequenceEqual(original));
        }
        Assert.False(session.History.CanUndo);
    }

    [Fact]
    public void BlockSnapshotsPreserveFlagsAndBytesAcrossEditsAndRollback()
    {
        var sav = (SAV9SV)SampleSaves.Make(GameVersion.SL);
        var session = Open(sav);
        var flag = sav.AllBlocks.First(b => b.Type == SCTypeCode.Bool1);
        var id = sav.ID32;
        session.Edit("flag", () => flag.ChangeBooleanType(SCTypeCode.Bool2));
        session.Edit("trainer", () => sav.ID32 ^= 1);
        Assert.Throws<InvalidDataException>(() => session.Edit("failed", () =>
        {
            flag.ChangeBooleanType(SCTypeCode.Bool1);
            sav.ID32 ^= 2;
            throw new InvalidDataException();
        }));
        Assert.Equal(SCTypeCode.Bool2, flag.Type);
        Assert.Equal(id ^ 1, sav.ID32);
        session.History.Undo();
        Assert.Equal(SCTypeCode.Bool2, flag.Type);
        Assert.Equal(id, sav.ID32);
        session.History.Undo();
        Assert.Equal(SCTypeCode.Bool1, flag.Type);
        session.History.Redo();
        session.History.Redo();
        Assert.Equal(SCTypeCode.Bool2, flag.Type);
        Assert.Equal(id ^ 1, sav.ID32);
    }
}
