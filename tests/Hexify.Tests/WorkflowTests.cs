using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Editors;
using Hexify.Editors.Common;
using Hexify.Services;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Tests;

[Trait("Suite", "Workflow")]
public class WorkflowTests
{
    private static T Find<T>(Control root, string id) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => AutomationProperties.GetAutomationId(c) == id);

    private static SAV6XY Save()
    {
        var blank = (SAV6XY)SampleSaves.Make(GameVersion.X);
        foreach (ushort id in new ushort[] { 4, 7 })
        {
            var pk = blank.GetPartySlotAtIndex(0);
            pk.Species = id;
            pk.CurrentLevel = (byte)(id * 4);
            pk.ClearNickname();
            blank.SetPartySlotAtIndex(pk, blank.PartyCount);
        }
        var pocket = blank.Inventory;
        foreach (var pouch in pocket.Pouches.Take(1))
            pouch.GiveAllItems(pocket, pouch.GetAllItems()[..12].ToArray(), 25);
        pocket.CopyTo(blank);
        return new SAV6XY(blank.Write().ToArray());
    }

    [Fact]
    public Task SaveIncludesPendingDraftOnlyAfterConfirmation() => Ux.Run(async () =>
    {
        var bytes = ScreenTests.LoadXY().Write().ToArray();
        var sav = new SAV6XY(bytes.ToArray());
        var path = Path.Combine(Directory.CreateTempSubdirectory("hexify-draft-").FullName, "main");
        File.WriteAllBytes(path, bytes);
        sav.Metadata.SetExtraInfo(path);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("boxes");
            var index = Enumerable.Range(0, sav.SlotCount).First(i => sav.GetBoxSlotAtIndex(i).Species == 0);
            var slot = new SlotInfoBox(index / sav.BoxSlotCount, index % sav.BoxSlotCount, sav);
            await SlotActions.View(slot);
            await Ux.Settle();
            Find<Picker>(shell.Editor, "species").Choose(133);
            Dialogs.AutoAnswer = (_, _) => 2;
            Assert.False(await Files.Save());
            Assert.True(shell.Editor.HasUnappliedChanges);
            Assert.Equal(0, slot.Read(sav).Species);
            Assert.Equal(bytes, File.ReadAllBytes(path));
            Dialogs.AutoAnswer = (_, _) => 0;
            Assert.True(await Files.Save());
            Assert.False(shell.Editor.HasUnappliedChanges);
            Assert.False(sav.State.Edited);
            var reopened = new SAV6XY(File.ReadAllBytes(path));
            Assert.True(reopened.ChecksumsValid);
            Assert.Equal(133, slot.Read(reopened).Species);

            // The combined action must still ask before replacing the occupant.
            Find<Picker>(shell.Editor, "species").Choose(25);
            var combined = Find<Button>(shell.Editor, "entity-apply-save");
            Assert.True(combined.IsVisible);
            Dialogs.AutoAnswer = (_, _) => 1;
            combined.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Ux.Settle();
            Assert.Equal(133, slot.Read(sav).Species);
            Assert.Equal(133, slot.Read(new SAV6XY(File.ReadAllBytes(path))).Species);
            Dialogs.AutoAnswer = (_, _) => 0;
            combined.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 50 && (sav.State.Edited || shell.Editor.HasUnappliedChanges); i++)
                await Ux.Settle(1);
            Assert.False(sav.State.Edited);
            Assert.Equal(25, slot.Read(new SAV6XY(File.ReadAllBytes(path))).Species);
        }
        finally { Dialogs.AutoAnswer = null; shell.Close(); }
    });

    [Theory]
    [InlineData(GameVersion.RD)]
    [InlineData(GameVersion.C)]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.B2)]
    [InlineData(GameVersion.SN)]
    [InlineData(GameVersion.GP)]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.PLA)]
    [InlineData(GameVersion.BD)]
    [InlineData(GameVersion.SL)]
    [InlineData(GameVersion.ZA)]
    public Task AddFromEmptySlot(GameVersion version) => Ux.Run(async () =>
    {
        var s = Session.Reset();
        s.SetLanguage("en");
        var sav = SampleSaves.Make(version);
        var editor = new Hexify.Views.Entity.EntityEditor();
        SlotActions.Editor = editor;
        s.Open(sav);
        var window = Ux.Show(editor, 500, 810);
        Dialogs.AutoAnswer = (_, _) => 0;
        try
        {
            var slot = new SlotInfoBox(0, 0, sav);
            await SlotActions.View(slot);
            await Ux.Settle(1);
            Assert.False(editor.HasUnappliedChanges);
            Assert.Equal(0, editor.Pk.Species);
            Find<Picker>(editor, "species").Choose(25);
            Assert.True(editor.HasUnappliedChanges);
            Assert.Equal(0, slot.Read(sav).Species);
            Assert.True(await editor.Apply());
            Assert.Equal(25, slot.Read(sav).Species);
            Assert.False(editor.HasUnappliedChanges);
            s.History.Undo();
            Assert.Equal(0, slot.Read(sav).Species);
            Assert.Equal(0, editor.Pk.Species);
        }
        finally { Dialogs.AutoAnswer = null; window.Close(); }
    });

    [Theory]
    [InlineData(GameVersion.RD)]
    [InlineData(GameVersion.C)]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.FR)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.B2)]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.AS)]
    [InlineData(GameVersion.SN)]
    [InlineData(GameVersion.US)]
    [InlineData(GameVersion.GP)]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.PLA)]
    [InlineData(GameVersion.BD)]
    [InlineData(GameVersion.SL)]
    [InlineData(GameVersion.ZA)]
    [InlineData(GameVersion.R)]
    [InlineData(GameVersion.D)]
    public Task CompleteEveryEntry(GameVersion version) => Ux.Run(() =>
    {
        var s = Session.Reset();
        var sav = SampleSaves.Make(version);
        s.Open(sav);
        var editor = Assert.IsAssignableFrom<DexEditor>(EditorRegistry.Find("pokedex")!.Create());
        var before = SaveSnapshot.Take(sav);
        Assert.True(s.Edit("Complete Pokédex", editor.CompleteAll));
        for (ushort i = 1; i <= sav.MaxSpeciesID; i++)
        {
            if (!DexEditor.Includes(sav, i)) continue;
            Assert.True(sav.GetSeen(i), $"Seen {i}");
            Assert.True(sav.GetCaught(i), $"Caught {i}");
            if (sav is SAV8LA la) Assert.True(la.PokedexSave.IsComplete(i), $"Research {i}");
        }
        if (sav is SAV8SWSH sw) Assert.True(sw.TrainerCard.PokeDexComplete);
        if (sav is SAV7b gg) Assert.True(gg.EventWork.GetFlag(EventVarType.System, 20));
        if (sav is SAV6AO ao) Assert.True(ao.Zukan.GetCountObtained(721) > 0);
        if (sav is SAV5 bw) Assert.True(bw.Zukan.IsNationalDexUnlocked && bw.Zukan.IsNationalDexMode);
        if (sav is SAV4 dp) Assert.True(dp.NationalDex);
        if (sav is SAV3 rs) Assert.True(rs.NationalDex);
        if (sav is SAV3E emerald) Assert.True(emerald.GetEventFlag(2145) && emerald.GetEventFlag(2276));
        if (sav is SAV4HGSS hg) Assert.True(hg.GetEventFlag(107));
        var completed = SaveSnapshot.Take(sav);
        editor.CompleteAll();
        Assert.False(completed.Differs(sav), "Completion should be idempotent.");
        s.History.Undo();
        Assert.False(before.Differs(sav));
    });

    [Fact]
    public Task SlotEditsAndDexRoundTrip() => Ux.Run(async () =>
    {
        var sav = Save();
        var shell = await ScreenTests.Launch(sav, false);
        var s = Session.Current;
        var editor = shell.Editor;
        try
        {
            await Ux.Shot(shell, "overview");
            shell.Navigate("boxes");
            await Ux.Settle();
            var empty = shell.GetVisualDescendants().OfType<SlotView>().First(v => v.Slot is SlotInfoBox && v.IsEmpty);
            Find<Button>(shell, "box-add").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(empty.IsSelected);
            await SlotHost.Click(empty, KeyModifiers.None);
            Assert.True(empty.IsSelected);
            Assert.Equal(0, editor.Pk.Species);
            Assert.False(sav.State.Edited);
            Assert.False(Find<Button>(shell, "entity-apply").IsEnabled);
            await Ux.Shot(shell, "empty");
            Find<Picker>(shell, "species").Choose(133);
            editor.Change(p => { p.EV_HP = p.EV_ATK = p.EV_DEF = 200; });
            Assert.True(Find<Button>(shell, "save").IsEnabled);
            Assert.True(await editor.Apply());
            var a = empty.Slot!;
            Assert.Equal(600, a.Read(sav).EVTotal);
            var b = new SlotInfoBox(0, 1, sav);
            await SlotActions.Drop(a, b, KeyModifiers.None);
            Assert.True(editor.MatchesOriginal(b));
            Assert.Equal(133, editor.Pk.Species);
            Assert.Equal(0, a.Read(sav).Species);
            await SlotActions.Drop(b, a, KeyModifiers.None);
            Assert.True(editor.MatchesOriginal(a));
            Assert.Equal(133, editor.Pk.Species);
            SlotActions.Copy(editor.PreparePKM());
            await SlotActions.View(b);
            Assert.True(await SlotActions.Paste(b));
            Assert.Equal(133, editor.Pk.Species);
            bool asked = false;
            Dialogs.AutoAnswer = (_, _) => { asked = true; return 1; };
            SlotActions.Copy(sav.GetPartySlotAtIndex(0));
            Assert.False(await SlotActions.Paste(b));
            Assert.True(asked);
            await SlotActions.Drop(new SlotInfoParty(0), b, KeyModifiers.Shift);
            Assert.Equal(133, b.Read(sav).Species);
            await SlotActions.Delete(b);
            Assert.Equal(133, b.Read(sav).Species);
            Dialogs.AutoAnswer = (_, _) => 0;
            await SlotActions.Delete(b);
            Assert.Equal(0, editor.Pk.Species);
            s.History.Undo();
            Assert.Equal(133, editor.Pk.Species);
            await Ux.Settle(15); // the message fades away
            Assert.Empty(Dialogs.ToastLayer!.Children);
            shell.Width = 1050;
            await Ux.Shot(shell, "narrow");
            shell.Width = 1440;
            foreach (var key in new[] { "trainer", "bag", "pokedex" })
            {
                shell.Navigate("tool:" + key);
                await Ux.Settle();
                await Ux.Shot(shell, "updated-" + key);
            }
            var original = sav.Data.ToArray();
            Find<Button>(shell, "dex-complete-all").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(sav.Zukan.IsNationalDexUnlocked && sav.Zukan.IsNationalDexMode);
            Assert.True(sav.Zukan.GetLanguageFlag(721, 6));
            Assert.True(sav.Zukan.GetForeignFlag(649));
            Assert.True(sav.Zukan.GetFormSeen(sav.Zukan.GetFormIndex(201).Index + 27, true));
            s.History.Undo();
            Assert.True(sav.Data.SequenceEqual(original));
            s.History.Redo();
            var reopened = new SAV6XY(sav.Write().ToArray());
            Assert.True(reopened.ChecksumsValid);
            Assert.Equal(721, reopened.CaughtCount);
            Assert.Equal(721, reopened.SeenCount);
            Assert.Equal(600, a.Read(reopened).EVTotal);
        }
        finally
        {
            s.MarkSaved();
            Dialogs.AutoAnswer = null;
            shell.Close();
        }
    });
}
