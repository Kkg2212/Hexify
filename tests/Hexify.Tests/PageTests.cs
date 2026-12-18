using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Editors;
using Hexify.Editors.Common;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Tests;

/// <summary>Visits every app page and X/Y tool in the real window, and checks the main actions.</summary>
[Trait("Suite", "Pages")]
public class PageTests
{
    private static T Find<T>(Control root, string id) where T : Control => root.GetVisualDescendants().OfType<T>().First(c => AutomationProperties.GetAutomationId(c) == id);

    [Fact]
    public Task EveryPageOpens() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ScreenTests.LoadXY());
        foreach (var page in (string[])["tools", "db", "encounters", "giftdb", "batch", "report", "settings", "about", .. EditorRegistry.For(Session.Current.Sav).Select(t => "tool:" + t.Id)])
        {
            shell.Navigate(page);
            await Ux.Settle(page == "encounters" ? 40 : 4);
            Assert.Empty(shell.GetVisualDescendants().OfType<Icon>().Where(i => !Icon.Exists(i.NameKey)).Select(i => i.NameKey));
            await Ux.Shot(shell, "page-" + page.Replace(':', '-'));
        }
        Assert.False(Session.Current.Sav.State.Edited);
        shell.Close();
    });

    /// <summary>Same path as starting the app with a file, then opening others while it runs.</summary>
    [Fact]
    public Task SavesCanBeOpenedOneAfterAnother() => Ux.Run(async () =>
    {
        Session.Reset();
        App.Startup([]);
        Dialogs.AutoAnswer = (_, _) => 0;
        var folder = Directory.CreateTempSubdirectory("hexify-open-").FullName;
        string Write(string name, SaveFile sav) { var p = Path.Combine(folder, name); File.WriteAllBytes(p, sav.Write().ToArray()); return p; }
        var x = Write("main", ScreenTests.LoadXY());
        var bytes = File.ReadAllBytes(x);
        var shell = new Views.Shell { Width = 1440, Height = 900 };
        shell.Show();
        await shell.Start([x]);
        await Ux.Settle(4);
        Assert.IsType<SAV6XY>(Session.Current.Sav);
        shell.Navigate("boxes");
        await Ux.Settle(4);
        Assert.False(Session.Current.Sav.State.Edited);
        Assert.False(shell.Editor.HasUnappliedChanges);
        Assert.True(await Files.OpenPath(x));
        await Ux.Settle(4);
        Assert.True(await Files.OpenPath(Write("w2.sav", SampleSaves.Make(GameVersion.W2))));
        await Ux.Settle(4);
        Assert.True(await Files.OpenPath(x));
        await Ux.Settle(4);
        Assert.IsType<SAV6XY>(Session.Current.Sav);
        Session.Current.SetLanguage("fr");
        await Ux.Settle(4);
        Session.Current.SetLanguage("en");
        await Ux.Settle(4);
        Assert.Equal(bytes, File.ReadAllBytes(x)); // opening never writes
        Dialogs.AutoAnswer = null;
        shell.Close();
    });

    /// <summary>Edit, press Save, and the same file on disk holds the new data.</summary>
    [Fact]
    public Task SaveReplacesTheOpenedFile() => Ux.Run(async () =>
    {
        Session.Reset();
        App.Startup([]);
        Dialogs.AutoAnswer = (_, _) => 0;
        var path = Path.Combine(Directory.CreateTempSubdirectory("hexify-save-").FullName, "main");
        File.WriteAllBytes(path, ScreenTests.LoadXY().Write().ToArray());
        var original = File.ReadAllBytes(path);
        var shell = new Views.Shell { Width = 1440, Height = 900 };
        shell.Show();
        await shell.Start([path]);
        shell.Navigate("tool:trainer");
        await Ux.Settle(4);
        Find<TextBox>(shell, "trainer-name").Text = "Changed";
        await Ux.Settle(2); // the text box reports typing on the next UI turn
        Assert.True(Session.Current.Sav.State.Edited);
        Assert.True(Find<Button>(shell, "save").IsEffectivelyEnabled);
        Find<Button>(shell, "save").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for (int i = 0; i < 40 && Session.Current.Sav.State.Edited; i++) await Ux.Settle(2);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(original.Length, bytes.Length);
        var again = (SAV6XY)SaveUtil.GetSaveFile(bytes)!;
        Assert.Equal("Changed", again.OT);
        Assert.True(again.ChecksumsValid, again.ChecksumInfo);
        Assert.Empty(Directory.EnumerateFiles(AppPaths.Root, "*.bak", SearchOption.AllDirectories)); // Save makes no backups
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
        Dialogs.AutoAnswer = null;
        shell.Close();
    });

    private static async Task<(Views.Shell Shell, string Path)> OpenAndEdit(string name)
    {
        Session.Reset();
        App.Startup([]);
        Dialogs.AutoAnswer = (_, _) => 0;
        var path = Path.Combine(Directory.CreateTempSubdirectory("hexify-save-").FullName, name);
        File.WriteAllBytes(path, ScreenTests.LoadXY().Write().ToArray());
        var shell = new Views.Shell { Width = 1440, Height = 900 };
        shell.Show();
        await shell.Start([path]);
        await Ux.Settle(4);
        Assert.Equal(path, Session.Current.Sav.Metadata.FilePath);
        EditMoney();
        return (shell, path);
    }

    private static void EditMoney() => Assert.True(Session.Current.Edit("Money", () => ((SAV6XY)Session.Current.Sav).Money ^= 1));

    /// <summary>These saves go to the file picker, which the headless window cancels, so the opened file must not change.</summary>
    [Theory]
    [InlineData("main [old].bak", false)]
    [InlineData("main", true)]
    public Task SaveAsksForANewFile(string name, bool always) => Ux.Run(async () =>
    {
        var (shell, path) = await OpenAndEdit(name);
        try
        {
            var original = File.ReadAllBytes(path);
            Session.Current.Settings.Advanced.SaveExportForceSaveAs = always;
            Assert.False(await Files.Save());
            Assert.True(Session.Current.Sav.State.Edited);
            Assert.Equal(original, File.ReadAllBytes(path));
        }
        finally { Session.Current.Settings.Advanced.SaveExportForceSaveAs = false; Dialogs.AutoAnswer = null; shell.Close(); }
    });

    [Fact]
    public Task SaveAsksBeforeReplacingOutsideChanges() => Ux.Run(async () =>
    {
        var (shell, path) = await OpenAndEdit("main");
        try
        {
            int asked = 0, answer = 0;
            Dialogs.AutoAnswer = (title, _) => { Assert.Equal("This file changed outside Hexify", title); asked++; return answer; };

            // Hexify's own saves never trigger the question, including the second one.
            Assert.True(await Files.Save());
            EditMoney();
            Assert.True(await Files.Save());
            Assert.Equal(0, asked);

            // The game saves while the file is open.
            var game = File.ReadAllBytes(path);
            game[0] ^= 1;
            File.WriteAllBytes(path, game);
            EditMoney();
            foreach (var cancel in new[] { 0, -1 }) // Cancel, then dismissed with Escape
            {
                answer = cancel;
                Assert.False(await Files.Save());
                Assert.Equal(game, File.ReadAllBytes(path));
                Assert.True(Session.Current.Sav.State.Edited);
            }
            answer = 1;
            Assert.True(await Files.Save());
            Assert.Equal(3, asked);
            Assert.Equal(((SAV6XY)Session.Current.Sav).Money, new SAV6XY(File.ReadAllBytes(path)).Money);

            EditMoney();
            Assert.True(await Files.Save());
            Assert.Equal(3, asked);
        }
        finally { Dialogs.AutoAnswer = null; shell.Close(); }
    });

    [Fact]
    public Task BatchEditChangesThePartyAndCanBeUndone() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ScreenTests.LoadXY());
        var sav = Session.Current.Sav;
        sav.SetBoxSlotAtIndex(sav.GetPartySlotAtIndex(0), 0, 0);
        var before = sav.GetBoxSlotAtIndex(0, 0).CurrentLevel;
        shell.Navigate("batch");
        await Ux.Settle();
        Find<TextBox>(shell, "batch-text").Text = ".CurrentLevel=77";
        Find<Button>(shell, "batch-run").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(77, sav.GetBoxSlotAtIndex(0, 0).CurrentLevel);
        Session.Current.History.Undo();
        Assert.Equal(before, sav.GetBoxSlotAtIndex(0, 0).CurrentLevel);
        shell.Close();
    });

    [Fact]
    public Task GiftCardsAndEncountersWorkOnX() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ScreenTests.LoadXY());
        var sav = (SAV6XY)Session.Current.Sav;
        var gift = EncounterEvent.MGDB_G6.First(g => g.IsEntity && g.IsCardCompatible(sav, out _));
        Assert.True(await GiftsEditor.AddToSave(gift));
        Assert.Contains(Enumerable.Range(0, 24).Select(i => ((IMysteryGiftStorageProvider)sav).MysteryGiftStorage.GetMysteryGift(i)), g => g.CardID == gift.CardID);
        var pk = sav.BlankPKM;
        pk.Species = 25;
        var made = EncounterMovesetGenerator.GenerateEncounters(pk, sav, ReadOnlyMemory<ushort>.Empty, GameVersion.X).First().ConvertToPKM(sav);
        Assert.True(new LegalityAnalysis(made).Valid);
        // The changed save has to survive being written and read again.
        var again = SaveUtil.GetSaveFile(sav.Write().ToArray())!;
        Assert.True(again.ChecksumsValid, again.ChecksumInfo);
        shell.Close();
    });
}
