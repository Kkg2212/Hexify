using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;
using static PKHeX.Core.SaveBlockAccessor8SWSH;

namespace Hexify.Editors.Gen8;

/// <summary>Sword and Shield.</summary>
public sealed class Trainer8 : SaveEditor<SAV8SWSH>
{
    private SAV8SWSH A => Data;

    public override Control Build()
    {
        var card = A.Blocks.TrainerCard;
        return Page(Parts.TrainerCards(
        [
            Parts.Identity(F, A, v => { A.Gender = A.MyStatus.GenderAppearance = v; A.MyStatus.ResetAppearance(Skin(v)); },
                Parts.GameRow(F, A, GameVersion.SW, GameVersion.SH), Parts.LanguageRow(F, A), F.Row("Money", Parts.Money(F, A)),
                F.Row("Watts", Parts.MaxNum(F, () => A.MyStatus.Watt, v => { A.MyStatus.Watt = (uint)v; if (A.GetRecord(Record8.WattTotal) < v) A.SetRecord(Record8.WattTotal, (int)v); }, MyStatus8.MaxWatt)),
                F.Row("Battle Points", Parts.MaxNum(F, () => A.Misc.BP, v => A.Misc.BP = (int)v, 9999)), F.Row("Play time", Parts.PlayTime(F, A))),
            Ui.Section("League card", F.Row("Name", F.Text(() => card.OT, v => card.OT = v, A.MaxStringLengthTrainer, 190)), F.Row("Uniform number", F.Text(() => card.Number, v => A.Blocks.MyStatus.Number = card.Number = v, 3, 70)),
                F.Row("Trainer ID shown", F.Num(() => card.TrainerID, v => card.TrainerID = v, 0, 999_999, 100, 6), Privacy.Shown), F.Row("Rotom Rally score", F.Num(() => card.RotoRallyScore, v => card.RotoRallyScore = v, 0, TrainerCard8.RotoRallyScoreMax, 100)),
                F.Row("Started on", F.Date(() => Safe(card.StartedYear, card.StartedMonth, card.StartedDay), v => { if (v is { } d) (card.StartedYear, card.StartedMonth, card.StartedDay) = ((ushort)d.Year, (byte)d.Month, (byte)d.Day); }).W(150)),
                Parts.TryRead(() => A.Played.LastSavedDate) is null ? null : F.Row("Last saved", Parts.When(F, () => A.Played.LastSavedDate ?? new DateTime(2000, 1, 1), v => A.Played.LastSavedDate = v, false))),
        ],
        [
            Ui.Section("Appearance", F.Row("Skin", F.Pick(["Pale", "Default", "Tan", "Dark"], () => (int)PlayerSkinColor8Extensions.GetSkinColorFromSkin(A.MyStatus.Skin) >> 1, v => A.MyStatus.SetSkinColor((PlayerSkinColor8)((v << 1) | (A.Gender & 1))), 160)),
                Ui.Wrap(8, Ui.Btn("Reset appearance", () => Tell("Reset to the default look", () => A.MyStatus.ResetAppearance(Skin(A.Gender))), "rotate-ccw", "small"),
                    Ui.MenuBtn("Set clothing…", "shirt", () => [Ui.Item("Starting clothes only", () => Clothes(A.Fashion.Reset)), Ui.Item("Everything obtainable", () => Clothes(A.Fashion.UnlockAllLegal)), Ui.Item("Everything, including unreleased", () => Clothes(A.Fashion.UnlockAll))], "small"))),
            Ui.Section("Battle Tower", Tower("Singles won", KBattleTowerSinglesVictory, RecordLists.G8BattleTowerSingleWin), Tower("Doubles won", KBattleTowerDoublesVictory, RecordLists.G8BattleTowerDoubleWin), Streak("Singles streak", KBattleTowerSinglesStreak), Streak("Doubles streak", KBattleTowerDoublesStreak)),
            Ui.Section("Unlock", Ui.Wrap(8, F.When(Ui.Btn("Unlock battle teams", () => Tell("Unlocked every team", A.TeamIndexes.UnlockAllTeams), "lock-open", "small"), () => A.TeamIndexes.IsAnyTeamLocked()),
                A.SaveRevision == 0 ? null : Ui.Btn("Find all Alolan Diglett", () => Tell("Found every Diglett", A.UnlockAllDiglett), "sprout", "small"))),
            Position(),
        ]), Parts.TrainerCards([Team("Pokémon on the league card", card.ViewPoke, card.SetPartyData)], [Team("Pokémon on the title screen", A.Blocks.TitleScreen.ViewPoke, A.Blocks.TitleScreen.SetPartyData)]),
            Parts.Records(F, A, RecordLists.RecordList_8));
    }

    private static DateTime Safe(int y, int m, int d) { try { return new DateTime(y, m, d); } catch (ArgumentOutOfRangeException) { return new DateTime(2019, 11, 15); } }
    /// <summary>The skin tone in use, for the given gender. A skin the engine doesn't know (or none yet) counts as the default tone.</summary>
    private PlayerSkinColor8 Skin(byte gender)
    {
        int tone = (int)PlayerSkinColor8Extensions.GetSkinColorFromSkin(A.MyStatus.Skin);
        if (tone < 0)
            tone = (int)PlayerSkinColor8.DefaultM;
        return (PlayerSkinColor8)((tone & ~1) | (gender & 1));
    }
    private void Tell(string text, Action a) { Do(a); Dialogs.Toast(text, "check"); }

    private async void Clothes(Action fill)
    {
        if (await Dialogs.Confirm("Replace the unlocked clothing?", "The current list of owned clothes will be cleared first.", "Replace"))
            Tell("Updated the clothing", () => { A.Fashion.Clear(); fill(); });
    }

    private Control Tower(string label, uint key, int record) => F.Row(label, F.Num(() => (decimal)A.GetValue<uint>(key), v => { A.SetValue(key, (uint)v); A.SetRecord(record, (int)v); }, 0, 9_999_999, 110));
    private Control Streak(string label, uint key) => F.Row(label, F.Num(() => (decimal)A.GetValue<ushort>(key), v => A.SetValue(key, (ushort)v), 0, 300, 110));

    private Control Team(string title, Func<int, object> view, Action fromParty)
        => Ui.Section(title, Ui.Btn("Use my party", () => Tell("Copied your party", fromParty), "copy", "small"), Lists.MasterDetail(F, () => Enumerable.Range(0, 6).ToList(),
            (f, i) => Ui.Hz(8, Ui.Txt($"{i + 1}", "faint num"), f.Label(() => view(i) is ISpeciesForm { Species: not 0 } s && s.Species < GameInfo.Strings.Species.Count ? GameInfo.Strings.Species[s.Species] : "Empty")),
            (f, i) => PropertyPanel.Build(f, () => view(i), null, 0, "", 120), 130, 300));

    private Control Position()
    {
        var c = A.Coordinates;
        return Ui.Section("Position", F.Row("Map", F.Hex(() => c.M, v => c.M = v, 16, 170)), F.Row("X", Parts.Coordinate(F, () => c.X, v => c.X = v)), F.Row("Y", Parts.Coordinate(F, () => c.Y, v => c.Y = v)), F.Row("Height", Parts.Coordinate(F, () => c.Z, v => c.Z = v)),
            F.Row("Scale X", Parts.Coordinate(F, () => c.SX, v => c.SX = v)), F.Row("Scale Y", Parts.Coordinate(F, () => c.SY, v => c.SY = v)), F.Row("Scale Z", Parts.Coordinate(F, () => c.SZ, v => c.SZ = v)), F.Row("Facing", Parts.Facing(F, () => (c.RZ, c.RW), (z, w) => (c.RX, c.RZ, c.RY, c.RW) = (0, z, 0, w))));
    }
}

/// <summary>Legends: Arceus.</summary>
public sealed class Trainer8a : SaveEditor<SAV8LA>
{
    private SAV8LA A => Data;

    public override Control Build()
    {
        var c = A.Coordinates;
        Control Block(string label, uint key, uint max) => F.Row(label, F.Num(() => Convert.ToDecimal(A.Blocks.GetBlockValue(key)), v => A.Blocks.SetBlockValue(key, (uint)v), 0, max, 110));
        return Page(Parts.TrainerCards(
        [
            Parts.Identity(F, A, null, Parts.LanguageRow(F, A), F.Row("Money", Parts.Money(F, A)), F.Row("Play time", Parts.PlayTime(F, A))),
            Ui.Section("Dates", F.Row("Adventure started", Parts.When(F, () => A.AdventureStart.Timestamp, v => A.AdventureStart.Timestamp = v, true, new DateTime(1970, 1, 1))), F.Row("Last saved", Parts.When(F, () => A.LastSaved.Timestamp, v => A.LastSaved.Timestamp = v, true, new DateTime(1970, 1, 1)))),
        ],
        [
            Ui.Section("Progress", Block("Merit points", SaveBlockAccessor8LA.KMeritCurrent, 999_999), Block("Merit points earned", SaveBlockAccessor8LA.KMeritEarnedTotal, 999_999), Block("Survey rank", SaveBlockAccessor8LA.KExpeditionTeamRank, 10), Block("Satchel upgrades", SaveBlockAccessor8LA.KSatchelUpgrades, 39)),
            Ui.Section("Position", F.Row("Map", F.Text(() => c.M, v => c.M = v, 32, 240)), F.Row("X", Parts.Coordinate(F, () => c.X, v => c.X = v)), F.Row("Y", Parts.Coordinate(F, () => c.Y, v => c.Y = v)), F.Row("Height", Parts.Coordinate(F, () => c.Z, v => c.Z = v)), F.Row("Facing", Parts.Facing(F, () => (c.RZ, c.RW), (z, w) => (c.RX, c.RZ, c.RY, c.RW) = (0, z, 0, w)))),
        ]));
    }
}

/// <summary>Brilliant Diamond and Shining Pearl.</summary>
public sealed class Trainer8b : SaveEditor<SAV8BS>
{
    private const int FirstBadge = 124; // system flags 124 to 131
    private SAV8BS A => Data;

    public override Control Build()
    {
        int Badges() { int v = 0; for (int i = 0; i < 8; i++) if (A.FlagWork.GetSystemFlag(FirstBadge + i)) v |= 1 << i; return v; }
        void SetBadges(int v) { for (int i = 0; i < 8; i++) A.FlagWork.SetSystemFlag(FirstBadge + i, (v & (1 << i)) != 0); }
        DateTime Keep(DateTime old, DateTime now) => now.AddTicks(old.Ticks % TimeSpan.TicksPerSecond); // the game stores fractions of a second too
        return Page(Parts.TrainerCards(
        [
            Identity(),
            Ui.Section("Dates", F.Row("Adventure started", Parts.When(F, () => A.System.LocalTimestampStart, v => A.System.LocalTimestampStart = Keep(A.System.LocalTimestampStart, v))), F.Row("Last saved", Parts.When(F, () => A.System.LocalTimestampLatest, v => A.System.LocalTimestampLatest = Keep(A.System.LocalTimestampLatest, v)))),
        ],
        [
            Ui.Section("Badges", Parts.Badges(F, Badges, SetBadges, "Coal", "Forest", "Cobble", "Fen", "Relic", "Mine", "Icicle", "Beacon")),
            Ui.Section("Position", F.Row("Zone", F.Num(() => A.ZoneID, v => A.ZoneID = (short)v, short.MinValue, short.MaxValue, 110)), F.Row("X", F.Num(() => A.MyStatus.X, v => A.MyStatus.X = v, int.MinValue, int.MaxValue, 110)), F.Row("Y", F.Num(() => A.MyStatus.Y, v => A.MyStatus.Y = v, int.MinValue, int.MaxValue, 110)),
                F.Row("Height", Parts.Coordinate(F, () => A.MyStatus.Height, v => A.MyStatus.Height = v)), F.Row("Facing", F.Dec(() => A.MyStatus.Rotation, v => A.MyStatus.Rotation = v, -360, 360, 2, 110))),
        ]), Parts.Records(F, A, Record8b.RecordList_8b));
    }

    /// <summary>Name and ID are repeated inside saved records, so those copies have to follow.</summary>
    private Control Identity()
    {
        var known = A.Clone();
        F.OnRefresh(() =>
        {
            if (A.OT == known.OT && A.ID32 == known.ID32)
                return;
            if (A is { TID16: 0, SID16: 0 }) A.SID16 = 1; // the game never uses an all-zero ID
            if (A.HasFirstSaveFileExpansion) A.RecordAdd.ReplaceOT(known, A);
            known = A.Clone();
        });
        return Parts.Identity(F, A, null, F.Row("Rival", F.Text(() => A.RivalName, v => A.RivalName = v, A.MaxStringLengthTrainer, 190)), Parts.GameRow(F, A, GameVersion.BD, GameVersion.SP), Parts.LanguageRow(F, A),
            F.Row("Money", Parts.Money(F, A)), F.Row("Battle Points", Parts.MaxNum(F, () => A.BattleTower.BP, v => A.BattleTower.BP = (uint)v, 9999)), F.Row("Play time", Parts.PlayTime(F, A)));
    }
}
