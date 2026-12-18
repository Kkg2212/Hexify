using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Editors.Common;
using Hexify.Services;
using Hexify.Views;
using Hexify.Views.Entity;
using PKHeX.Core;

namespace Hexify.Tests;

[Trait("Suite", "Transitions")]
public class TransitionTests
{
    private static SAV6XY Party(params ushort[] species)
    {
        var sav = (SAV6XY)SampleSaves.Make(GameVersion.X);
        var pk = sav.GetPartySlotAtIndex(0);
        for (int i = 0; i < species.Length; i++)
        {
            pk.Species = species[i];
            pk.ClearNickname();
            sav.SetPartySlotAtIndex(pk, i);
        }
        return new SAV6XY(sav.Write().ToArray());
    }

    private static void Finish(Shell shell)
    {
        Session.Current.Settings.Appearance.AutoApply = false;
        Dialogs.AutoAnswer = (_, _) => 1;
        try
        {
            Dialogs.CloseAll();
            shell.Close();
        }
        finally { Dialogs.AutoAnswer = null; }
    }

    [Fact]
    public Task SwitchingFilesCannotUndoIntoThePreviousSave() => Ux.Run(async () =>
    {
        var sav = Party(25);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("tool:trainer");
            await Ux.Settle();
            var money = shell.GetVisualDescendants().OfType<NumberBox>()
                .First(n => n.IsEffectivelyVisible && n.Value == sav.Money && n.Max >= 1234);
            money.Text = "1234";
            await Ux.Settle();
            Assert.Equal(1234u, sav.Money);
            Dialogs.AutoAnswer = (_, _) => 1; // Don't save
            var next = Party(133);
            var before = next.Data.ToArray();
            await Files.OpenSave(next, "", null);
            Assert.Same(next, Session.Current.Sav);
            Session.Current.History.Undo();
            Assert.True(before.AsSpan().SequenceEqual(next.Data));
            Assert.Equal(133, next.GetPartySlotAtIndex(0).Species);
            Assert.False(Session.Current.History.CanRedo);
        }
        finally { Finish(shell); }
    });

    [Theory]
    [InlineData(KeyModifiers.None)]
    [InlineData(KeyModifiers.Alt)]
    public Task DragCannotRemoveOnlyPartyMember(KeyModifiers keys) => Ux.Run(async () =>
    {
        var sav = Party(25);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("boxes");
            Dialogs.AutoAnswer = (_, _) => 0;
            var box = new SlotInfoBox(0, 0, sav);
            var before = sav.Data.ToArray();
            await SlotActions.Drop(new SlotInfoParty(0), box, keys);
            Assert.Equal(1, sav.PartyCount);
            Assert.True(sav.Data.SequenceEqual(before));
            Assert.False(Session.Current.History.CanUndo);
            await SlotActions.Drop(new SlotInfoParty(0), box, KeyModifiers.Shift);
            Assert.Equal(25, box.Read(sav).Species);
        }
        finally { Finish(shell); }
    });

    [Theory]
    [InlineData(5, KeyModifiers.None, 2)]
    [InlineData(2, KeyModifiers.Alt, 1)]
    public Task DraftFollowsCompactedParty(int to, KeyModifiers keys, int actual) => Ux.Run(async () =>
    {
        var sav = Party(25, 4, 7);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("boxes");
            Dialogs.AutoAnswer = (_, _) => 0;
            shell.Editor.Change(pk => pk.OriginalTrainerFriendship = 184);
            await SlotActions.Drop(new SlotInfoParty(0), new SlotInfoParty(to), keys);
            Assert.Equal(25, sav.GetPartySlotAtIndex(actual).Species);
            Assert.Equal(new SlotInfoParty(actual), shell.Editor.Target);
            Assert.True(await shell.Editor.Apply());
            var reopened = new SAV6XY(sav.Write().ToArray());
            Assert.True(reopened.ChecksumsValid);
            Assert.Equal(184, reopened.GetPartySlotAtIndex(actual).OriginalTrainerFriendship);
            Assert.Equal(actual + 1, reopened.PartyCount);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task AutoApplyCanLeaveAnUnwritableEggDraft() => Ux.Run(async () =>
    {
        var sav = Party(25);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("boxes");
            Session.Current.Settings.Appearance.AutoApply = true;
            shell.Editor.Change(pk => pk.IsEgg = true);
            var next = new SlotInfoBox(0, 0, sav);
            Dialogs.AutoAnswer = (_, _) => 1; // Discard instead of retrying a blocked Apply
            await SlotActions.View(next);
            Assert.Equal(next, shell.Editor.Target);
            Assert.False(sav.GetPartySlotAtIndex(0).IsEgg);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task NestedDialogsCanFinishOutOfOrder() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(Party(25));
        try
        {
            Action<string?>? finish = null;
            var first = Dialogs.Show<string>(close => { finish = close; return new TextBlock(); });
            var second = Dialogs.Alert("Second");
            finish!("done");
            Assert.Equal("done", await first);
            Dialogs.CloseTop();
            Assert.True(second.IsCompleted);
            Assert.False(Dialogs.AnyOpen);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task ShiftClickDoesNotRenumberPartyControls() => Ux.Run(async () =>
    {
        var sav = Party(25);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("boxes");
            await Ux.Settle();
            var last = shell.GetVisualDescendants().OfType<SlotView>().First(v => v.Slot is SlotInfoParty { Slot: 5 });
            Dialogs.AutoAnswer = (_, _) => 0;
            await SlotHost.Click(last, KeyModifiers.Shift);
            Assert.Equal(2, sav.PartyCount);
            Assert.Equal(new SlotInfoParty(1), shell.Editor.Target);
            Assert.Equal(new SlotInfoParty(5), last.Slot);
            Assert.True(last.IsEmpty);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task AddingTwoDatabaseGiftsPreservesBothCards() => Ux.Run(async () =>
    {
        var sav = Party(25);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            var gifts = EncounterEvent.MGDB_G6.Where(g => g.IsEntity && g.IsCardCompatible(sav, out _))
                .DistinctBy(g => g.CardID).Take(2).ToArray();
            foreach (var gift in gifts) Assert.True(await GiftsEditor.AddToSave(gift));
            var reopened = new SAV6XY(sav.Write().ToArray());
            var cards = ((IMysteryGiftStorageProvider)reopened).MysteryGiftStorage;
            Assert.Equal(gifts[0].CardID, cards.GetMysteryGift(0).CardID);
            Assert.Equal(gifts[1].CardID, cards.GetMysteryGift(1).CardID);
            Session.Current.History.Undo();
            cards = ((IMysteryGiftStorageProvider)sav).MysteryGiftStorage;
            Assert.Equal(gifts[0].CardID, cards.GetMysteryGift(0).CardID);
            Assert.True(cards.GetMysteryGift(1).IsEmpty);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task ShowdownNeverSubstitutesAnotherSpecies() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(Party(25));
        try
        {
            Dialogs.AutoAnswer = (_, _) => 0;
            await Files.ImportShowdown("Rowlet\n- Tackle");
            Assert.Equal(25, shell.Editor.Pk.Species);
            Assert.False(shell.Editor.HasUnappliedChanges);
            await Files.ImportShowdown("Eevee\n- Tackle");
            Assert.Equal(133, shell.Editor.Pk.Species);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task SavingADraftFromAToolKeepsUndoStepsSeparate() => Ux.Run(async () =>
    {
        var sav = Party(25);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            var original = sav.Money;
            shell.Editor.Change(pk => pk.OriginalTrainerFriendship = 184);
            shell.Navigate("tool:trainer");
            await Ux.Settle();
            var money = shell.GetVisualDescendants().OfType<NumberBox>()
                .First(n => n.IsEffectivelyVisible && n.Value == original && n.Max >= 1234);
            money.Text = "1234";
            await Ux.Settle();
            Dialogs.AutoAnswer = (_, _) => 0;
            Assert.True(await shell.Editor.Apply());
            shell.Navigate("boxes");
            Session.Current.History.Undo();
            Assert.Equal(1234u, sav.Money);
            Assert.NotEqual(184, sav.GetPartySlotAtIndex(0).OriginalTrainerFriendship);
            Session.Current.History.Undo();
            Assert.Equal(original, sav.Money);
            Session.Current.History.Redo();
            Session.Current.History.Redo();
            Assert.Equal(184, sav.GetPartySlotAtIndex(0).OriginalTrainerFriendship);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task ImpossibleLegacyGendersDoNotStartAReroll() => Ux.Run(() =>
    {
        var fixedGender = new PK2 { Species = 81, DV16 = 1234 };
        MainTab.SetGender(fixedGender, 0);
        Assert.Equal(1234, fixedGender.DV16);
        var dual = new PK4 { Species = 25, Version = GameVersion.HG, PID = 12345, Gender = 0 };
        MainTab.SetGender(dual, 2);
        Assert.Equal(0, dual.Gender);
        Assert.Equal(12345u, dual.PID);
        dual.Gender = 2;
        MainTab.SetNature(dual, Nature.Adamant);
        Assert.Equal(12345u, dual.PID);
    });

    [Fact]
    public Task AllCrystalLettersPreserveUnrelatedDvs() => Ux.Run(async () =>
    {
        var sav = SampleSaves.Make(GameVersion.C);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("boxes");
            await SlotActions.View(new SlotInfoParty(0));
            await Ux.Settle();
            Picker Pick(string id) => shell.Editor.GetVisualDescendants().OfType<Picker>().First(p => AutomationProperties.GetAutomationId(p) == id);
            Pick("species").Choose(201);
            var pk = Assert.IsType<PK2>(shell.Editor.Pk);
            int keep = pk.DV16 & 0x9999;
            for (int i = 25; i >= 0; i--)
            {
                Pick("form").Choose(i);
                Assert.Equal(i, pk.Form);
                Assert.Equal(keep, pk.DV16 & 0x9999);
            }
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task ClickThroughCancelDiscardAndUndo() => Ux.Run(async () =>
    {
        var sav = ScreenTests.LoadXY();
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("boxes");
            await Ux.Settle(6);
            var before = sav.Data.ToArray();
            var shiny = shell.Editor.Pk.IsShiny;
            Control Find(string id) => shell.GetVisualDescendants().OfType<Control>().First(c =>
                c.IsEffectivelyVisible && AutomationProperties.GetAutomationId(c) == id);
            async Task Click(Control control)
            {
                var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), shell)!.Value;
                shell.MouseDown(point, MouseButton.Left);
                shell.MouseUp(point, MouseButton.Left);
                await Ux.Settle(5);
            }
            var next = shell.GetVisualDescendants().OfType<SlotView>().First(v => v.Slot is SlotInfoBox { Slot: 0 } && v.IsEffectivelyVisible);
            await Click(Find("shiny-toggle"));
            Assert.NotEqual(shiny, shell.Editor.Pk.IsShiny);
            await Click(next);
            await Ux.Shot(shell, "draft-navigation", 1);
            await Click(Find("dialog-2"));
            Assert.True(shell.Editor.HasUnappliedChanges);
            await Click(next);
            await Click(Find("dialog-1"));
            Assert.Equal(next.Slot, shell.Editor.Target);
            Assert.True(sav.Data.SequenceEqual(before));
            await Click(shell.GetVisualDescendants().OfType<SlotView>().First(v => v.Slot is SlotInfoParty { Slot: 0 } && v.IsEffectivelyVisible));
            await Click(Find("shiny-toggle"));
            await Click(Find("entity-apply"));
            Assert.NotEqual(shiny, sav.GetPartySlotAtIndex(0).IsShiny);
            await Click(Find("undo"));
            Assert.Equal(shiny, sav.GetPartySlotAtIndex(0).IsShiny);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task DelayedSearchCannotFilterTheNextFile() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(Party(25));
        try
        {
            shell.Navigate("boxes");
            await Ux.Settle();
            var search = shell.GetVisualDescendants().OfType<TextBox>().First(c => AutomationProperties.GetAutomationId(c) == "box-search");
            search.Text = "pikachu";
            await Ux.Settle(1);
            await Files.OpenSave(Party(133), "", null);
            await Ux.Settle(18);
            Assert.Null(Session.Current.Filter);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task BadBdspVersionCannotDisplaceAnOpenDraft() => Ux.Run(async () =>
    {
        var sav = Party(25);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Editor.Change(pk => pk.OriginalTrainerFriendship = 184);
            var invalid = (SAV8BS)SampleSaves.Make(GameVersion.BD);
            invalid.MyStatus.ROMCode = 255;
            var questions = new List<string>();
            Dialogs.AutoAnswer = (title, _) => { questions.Add(title); return 0; };
            await Files.OpenSave(invalid, "", null);
            Assert.Equal("This save can't be read", Assert.Single(questions));
            Assert.Same(sav, Session.Current.Sav);
            Assert.True(shell.Editor.HasUnappliedChanges);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task FullAlbumRejectsDatabaseAddWithoutChangingBytes() => Ux.Run(async () =>
    {
        var sav = Party(25);
        var gift = EncounterEvent.MGDB_G6.First(g => g.IsEntity && g.IsCardCompatible(sav, out _));
        var cards = ((IMysteryGiftStorageProvider)sav).MysteryGiftStorage;
        for (int i = 0; i < cards.GiftCountMax; i++) cards.SetMysteryGift(i, gift.Clone());
        var shell = await ScreenTests.Launch(sav);
        try
        {
            var before = sav.Data.ToArray();
            Dialogs.AutoAnswer = (_, _) => 0;
            Assert.False(await GiftsEditor.AddToSave(gift));
            Assert.True(sav.Data.SequenceEqual(before));
            Assert.False(Session.Current.History.CanUndo);
        }
        finally { Finish(shell); }
    });

    [Theory]
    [InlineData("delete")]
    [InlineData("box")]
    [InlineData("append")]
    [InlineData("overwrite")]
    public Task UnrelatedPartyDraftFollowsShift(string operation) => Ux.Run(async () =>
    {
        var sav = Party(25, 4, 7);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("boxes");
            Dialogs.AutoAnswer = (_, _) => 0;
            await SlotActions.View(new SlotInfoParty(1));
            shell.Editor.Change(pk => pk.OriginalTrainerFriendship = 184);
            var first = new SlotInfoParty(0);
            switch (operation)
            {
                case "delete": await SlotActions.Delete(first); break;
                case "box": await SlotActions.Drop(first, new SlotInfoBox(0, 0, sav), KeyModifiers.None); break;
                case "append": await SlotActions.Drop(first, new SlotInfoParty(5), KeyModifiers.None); break;
                case "overwrite": await SlotActions.Drop(first, new SlotInfoParty(2), KeyModifiers.Alt); break;
            }
            Assert.Equal(new SlotInfoParty(0), shell.Editor.Target);
            Assert.True(shell.Editor.HasUnappliedChanges);
            Session.Current.History.Undo();
            Assert.Equal(new SlotInfoParty(1), shell.Editor.Target);
            Session.Current.History.Redo();
            Assert.Equal(new SlotInfoParty(0), shell.Editor.Target);
            Assert.True(await shell.Editor.Apply());
            var reopened = new SAV6XY(sav.Write().ToArray());
            Assert.Equal(4, reopened.GetPartySlotAtIndex(0).Species);
            Assert.Equal(184, reopened.GetPartySlotAtIndex(0).OriginalTrainerFriendship);
            Assert.Equal(operation == "overwrite" ? 25 : 7, reopened.GetPartySlotAtIndex(1).Species);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task LetsGoExportCompactionPreservesUndoCoordinates() => Ux.Run(async () =>
    {
        var sample = (SAV7b)SampleSaves.Make(GameVersion.GP);
        sample.SetBoxSlotAtIndex(new PB7 { Species = 25 }, 0, EntityImportSettings.Verbatim);
        sample.SetBoxSlotAtIndex(new PB7 { Species = 7 }, 1, EntityImportSettings.Verbatim);
        sample.FixStoragePreWrite();
        var sav = new SAV7b(sample.Write().ToArray());
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "main");
        File.WriteAllBytes(path, sav.Write().ToArray());
        Files.SetPath(sav, path);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("boxes");
            Dialogs.AutoAnswer = (_, _) => 0;
            await SlotActions.Delete(new SlotInfoBox(0, 0, sav));
            Assert.True(await Files.Save());
            var reopened = new SAV7b(File.ReadAllBytes(path));
            Assert.Equal(7, reopened.GetBoxSlotAtIndex(0).Species);
            Assert.Equal(1, reopened.Storage.Count);
            Session.Current.History.Undo();
            Assert.Equal(25, sav.GetBoxSlotAtIndex(0).Species);
            Assert.Equal(7, sav.GetBoxSlotAtIndex(1).Species);
            Session.Current.History.Redo();
            Assert.True(await Files.Save());
            Assert.Equal(7, new SAV7b(File.ReadAllBytes(path)).GetBoxSlotAtIndex(0).Species);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task ImmediateFocusChangeKeepsTypedName() => Ux.Run(async () =>
    {
        var form = new Form();
        string value = "Before";
        var field = form.Text(() => value, s => value = s);
        var other = new TextBox();
        var window = Ux.Show(Ui.V(4, field, other));
        try
        {
            await Ux.Settle();
            field.Focus();
            field.SelectAll();
            window.KeyTextInput("After");
            other.Focus();
            await Ux.Settle();
            Assert.Equal("After", value);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task ToolbarUndoesTheFirstLiveToolEdit() => Ux.Run(async () =>
    {
        var sav = Party(25);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("tool:trainer");
            await Ux.Settle();
            Button Find(string id) => shell.GetVisualDescendants().OfType<Button>()
                .First(b => AutomationProperties.GetAutomationId(b) == id);
            void Edit(string amount) => shell.GetVisualDescendants().OfType<NumberBox>()
                .First(n => n.IsEffectivelyVisible && n.Value == sav.Money && n.Max >= 4321).Text = amount;
            var original = sav.Money;
            Edit("1234");
            Assert.True(Find("undo").IsEffectivelyEnabled);
            Find("undo").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Ux.Settle();
            Assert.Equal(original, sav.Money);
            Assert.True(Find("redo").IsEffectivelyEnabled);
            Edit("4321");
            Assert.False(Find("redo").IsEffectivelyEnabled);
            Find("tool-revert").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Ux.Settle();
            Assert.Equal(original, sav.Money);
            Assert.True(Find("redo").IsEffectivelyEnabled);
        }
        finally { Finish(shell); }
    });

    [Fact]
    public Task LetsGoPartySurvivesSwapExportUndoAndRemovalAttempt() => Ux.Run(async () =>
    {
        var sample = (SAV7b)SampleSaves.Make(GameVersion.GP);
        sample.SetBoxSlotAtIndex(new PB7 { Species = 25, Form = 1 }, 0, EntityImportSettings.Verbatim);
        sample.SetBoxSlotAtIndex(new PB7 { Species = 7 }, 1, EntityImportSettings.Verbatim);
        sample.FixStoragePreWrite();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(sample.Storage.Data, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(sample.Storage.Data[12..], 0);
        var sav = new SAV7b(sample.Write().ToArray());
        var shell = await ScreenTests.Launch(sav);
        try
        {
            Dialogs.AutoAnswer = (_, _) => 0;
            var first = new SlotInfoBox(0, 0, sav);
            var second = new SlotInfoBox(0, 1, sav);
            await SlotActions.Delete(first);
            Assert.False(Session.Current.History.CanUndo);
            await SlotActions.Drop(first, second, KeyModifiers.None);
            var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "main");
            Assert.True(await Files.Write(path));
            var reopened = new SAV7b(File.ReadAllBytes(path));
            Assert.Equal(1, reopened.Storage.StarterIndex);
            Assert.Equal(0, reopened.GetBoxSlotFlags(1).IsParty());
            Assert.Equal(25, reopened.GetBoxSlotAtIndex(1).Species);
            Session.Current.History.Undo();
            Assert.Equal(0, sav.Storage.StarterIndex);
            Assert.Equal(25, sav.GetBoxSlotAtIndex(0).Species);
        }
        finally { Finish(shell); }
    });
}
