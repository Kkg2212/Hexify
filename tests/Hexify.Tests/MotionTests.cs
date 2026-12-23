using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Transformation;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Theme;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Tests;

/// <summary>How things arrive, leave and change, checked on drawn frames and with real clicks and keys.</summary>
public abstract class MotionBase
{
    protected static AppearanceSettings A => Session.Current.Settings.Appearance;

    protected static T By<T>(Control root, string id) where T : Control => root.GetVisualDescendants().OfType<T>().First(x => AutomationProperties.GetAutomationId(x) == id);
    protected static int Pictures(Shell shell) => shell.GetVisualDescendants().OfType<AdornerLayer>().Sum(l => l.Children.OfType<Image>().Count());

    protected static Task With(Func<Shell, Task> test) => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ShowcaseTests.Sample(), false, 1440, 1000);
        try
        {
            shell.MouseDown(new Point(700, 5), MouseButton.Right); shell.MouseUp(new Point(700, 5), MouseButton.Right); // the pointer was used last
            await Ux.Settle(20); // the first page has arrived
            await test(shell);
        }
        finally
        {
            var fresh = new AppearanceSettings();
            (A.Theme, A.Accent, A.Scale, A.ReduceMotion, A.AnimationSpeed) = (fresh.Theme, fresh.Accent, fresh.Scale, false, fresh.AnimationSpeed);
            A.AnimatePages = A.AnimatePopups = A.AnimateControls = A.AnimateSlots = true;
            Motion.Follow(false);
            Session.Current.Settings.Save();
            shell.ApplyAppearance();
            Dialogs.CloseAll();
            shell.Close();
        }
    });

    protected static async Task Click(Shell shell, Control c, int settle = 25)
    {
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), shell)!.Value;
        shell.MouseMove(p); shell.MouseDown(p, MouseButton.Left); shell.MouseUp(p, MouseButton.Left);
        await Ux.Settle(settle);
    }

    /// <summary>Presses a button without letting any time pass, so what it starts can be looked at on a slow computer too.</summary>
    protected static void Press(Button b) => b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    /// <summary>The colours on screen, four bytes for each pixel, and the same as a picture for looking at.</summary>
    protected static byte[] Frame(Shell shell, string? name = null)
    {
        using var frame = shell.CaptureRenderedFrame()!;
        if (name is not null)
            frame.Save(Path.Combine(Ux.Shots, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        var size = frame.PixelSize;
        var pixels = new byte[size.Width * size.Height * 4];
        var pin = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { frame.CopyPixels(new PixelRect(size), pin.AddrOfPinnedObject(), pixels.Length, size.Width * 4); }
        finally { pin.Free(); }
        return pixels;
    }

    /// <summary>How many pixels differ by more than rounding.</summary>
    protected static int Differences(byte[] a, byte[] b)
    {
        int n = 0;
        for (int i = 0; i < a.Length; i += 4)
            if (Math.Abs(a[i] - b[i]) > 4 || Math.Abs(a[i + 1] - b[i + 1]) > 4 || Math.Abs(a[i + 2] - b[i + 2]) > 4) n++;
        return n;
    }
}

[Trait("Suite", "Motion")]
public class MotionTests : MotionBase
{
    /// <summary>Switches that are on, buttons that are off and selected tabs are drawn that way at once when a page opens.</summary>
    [Theory]
    [InlineData("settings")]
    [InlineData("boxes")]
    [InlineData("tool:trainer")]
    public Task PagesOpenWithTheirControlsAlreadySettled(string page) => With(async shell =>
    {
        A.AnimatePages = A.AnimateSlots = false;
        shell.Navigate("about");
        await Ux.Settle(30);
        shell.MouseMove(new Point(700, 5));
        shell.Navigate(page);
        await Ux.Settle(3);
        var early = Frame(shell, "motion-open-early-" + page.Replace(':', '-'));
        await Ux.Settle(40);
        Assert.Equal(0, Differences(early, Frame(shell, "motion-open-late-" + page.Replace(':', '-'))));
    });

    /// <summary>Something called back while it leaves is fully there again, takes clicks, and doesn't leave after all.</summary>
    [Fact]
    public Task ComingBackCallsOffLeaving() => With(async shell =>
    {
        var card = By<Button>(shell, "save-card");
        var full = Frame(shell);
        bool gone = false;
        Motion.Leave(card, MotionPart.Popups, 0, 8, () => gone = true, 4000); // long, so a slow computer is still in the middle of it
        await Ux.Settle(12);
        Assert.False(card.IsHitTestVisible);
        Assert.True(Differences(full, Frame(shell)) > 100);
        Motion.Enter(card, MotionPart.Popups, 0, 8);
        await Ux.Settle(40);
        Assert.False(gone);
        Assert.True(card.IsHitTestVisible);
        Assert.Equal(0, Differences(full, Frame(shell, "motion-back")));
        // Shown again after it had left, without an entrance, it is at full strength too.
        Motion.Leave(card, MotionPart.Popups, 0, 8, () => gone = true);
        await Ux.Settle(30);
        Assert.True(gone);
        Assert.Equal(0, Differences(full, Frame(shell)));
    });

    [Fact]
    public Task ReducedMotionInTheSystemKeepsFadesOnly() => With(async shell =>
    {
        Assert.True(Motion.Moves(MotionPart.Pages));
        Assert.True(Motion.Follow(true));
        Assert.False(Motion.Follow(true));
        Assert.All(Enum.GetValues<MotionPart>(), p => { Assert.True(Motion.On(p)); Assert.False(Motion.Moves(p)); });
        Assert.Equal(TransformOperations.Parse("scale(1)").Value, ((TransformOperations)Application.Current!.Resources["PressScale"]!).Value);
        int n = Motion.Started;
        shell.Navigate("settings");
        await Ux.Settle(30);
        Assert.True(Motion.Started > n);
        Assert.True(By<TextBlock>(shell, "motion-calm").IsVisible);
        await Ux.Shot(shell, "motion-calm");
    });

    [Fact]
    public Task KeysAndPointerAreToldApart() => With(async shell =>
    {
        shell.Navigate("boxes");
        await Ux.Settle(20);
        await Click(shell, By<Button>(shell, "box-next"));
        Assert.False(Motion.Keyboard);
        shell.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); // the arrow has the focus
        shell.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Assert.True(Motion.Keyboard);
        Assert.Equal(0, Pictures(shell)); // the box is simply there
    });

    [Fact]
    public Task TurningTheBoxLeavesNothingBehind() => With(async shell =>
    {
        shell.Navigate("boxes");
        await Ux.Settle(20);
        var page = (BoxesPage)shell.CurrentPage!;
        int slots = shell.GetVisualDescendants().OfType<SlotView>().Count();
        var next = By<Button>(shell, "box-next");
        Press(next);
        Assert.Equal(1, page.CurrentBox);
        Assert.Equal(1, Pictures(shell));
        Assert.Equal(slots, shell.GetVisualDescendants().OfType<SlotView>().Count()); // the old box is only a picture
        Frame(shell, "motion-box-turning");
        await Click(shell, next, 0); // faster than the slide: still one picture at most
        await Click(shell, next, 2);
        Assert.Equal(3, page.CurrentBox);
        Assert.True(Pictures(shell) <= 1);
        await Ux.Settle(30);
        Assert.Equal(0, Pictures(shell));
        shell.Navigate("home");
        await Ux.Settle(20);
        shell.Navigate("boxes");
        await Ux.Settle(20);
        await Click(shell, By<Button>(shell, "box-next"), 1);
        shell.Navigate("home"); // leaves with the picture still fading
        await Ux.Settle(2);
        Assert.True(Pictures(shell) <= 1); // the editor panel leaving, but no longer the box
        await Ux.Settle(30);
        Assert.Equal(0, Pictures(shell));
    });

    [Fact]
    public void OneSwipeTurnsOneBox()
    {
        // A flick: the fingers speed up, lift, and the trackpad lets it run out.
        double[] flick = [0.1, 0.3, 0.9, 2.2, 4.5, 5.1, 4.2, 3.1, 2.4, 1.7, 1.2, 0.9, 0.6, 0.4, 0.3, 0.2, 0.1, 0.1, 0.05];
        var s = new BoxesPage.Swipe();
        long now = 1000;
        int Turns(IEnumerable<double> steps, int gap = 16) => steps.Count(d => s.Turns(d, now += gap));
        Assert.Equal(1, Turns(flick));
        Assert.Equal(1, Turns(flick)); // straight after it, a second push counts
        Assert.Equal(1, Turns(flick.Select(d => -d))); // and so does turning back
        now += 1000;
        Assert.Equal(0, Turns([0.1, 0.1, 0.2])); // resting fingers don't
        now += 1000;
        Assert.Equal(3, Turns([1, 1, 1], 400)); // a tilting wheel sends whole steps
    }

    [Fact]
    public Task TheEditorPanelGoesTheWayItCame() => With(async shell =>
    {
        shell.Navigate("boxes");
        await Ux.Settle(20);
        await SlotActions.View(new SlotInfoParty(0));
        await Ux.Settle(25);
        var toggle = shell.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "Show or hide the Pokémon editor");
        Press(toggle);
        Assert.False(shell.Editor.IsEffectivelyVisible);
        Assert.Equal(1, Pictures(shell));
        Frame(shell, "motion-panel-leaving");
        await Ux.Settle(25);
        Assert.Equal(0, Pictures(shell));
        await Click(shell, toggle);
        Assert.True(shell.Editor.IsEffectivelyVisible);
    });

}

[Trait("Suite", "MotionChanges")]
public class MotionChangeTests : MotionBase
{
    [Fact]
    public Task MessagesWaitForThePointerAndOldUndoDoesNothing() => With(async shell =>
    {
        int undone = 0;
        Dialogs.Toast("First", action: "Undo", onAction: () => undone++);
        await Ux.Settle(20);
        var layer = Dialogs.ToastLayer!;
        var first = layer.Children.Single();
        var link = first.GetVisualDescendants().OfType<Button>().Single();
        Dialogs.Toast("Second", action: "Undo", onAction: () => undone += 10);
        link.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(0, undone);
        await Ux.Settle(20);
        var second = layer.Children.Single();
        Assert.NotSame(first, second);
        await Click(shell, second.GetVisualDescendants().OfType<Button>().Single());
        Assert.Equal(10, undone);
        Assert.Empty(layer.Children);
    });

    [Fact]
    public Task HintsAfterTheFirstAreSimplyThere() => With(async shell =>
    {
        var undo = By<Button>(shell, "palette");
        int n = Motion.Started;
        ToolTip.SetIsOpen(undo, true);
        await Ux.Settle(2);
        Assert.Equal(1, Motion.Started - n);
        ToolTip.SetIsOpen(undo, false);
        var next = shell.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetAutomationId(b) == "redo");
        ToolTip.SetIsOpen(next, true);
        await Ux.Settle(2);
        Assert.Equal(1, Motion.Started - n);
        ToolTip.SetIsOpen(next, false);
    });

    /// <summary>Menus, their sub-menus and lists all fade in, once each.</summary>
    [Fact]
    public Task EveryPopUpHasAnEntrance() => With(async shell =>
    {
        int n = Motion.Started;
        await Click(shell, By<Button>(shell, "save-card"), 4);
        Assert.Equal(1, Motion.Started - n);
        Frame(shell, "motion-menu");
        shell.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Ux.Settle(5);
        shell.Navigate("boxes");
        await Ux.Settle(25);
        n = Motion.Started;
        await Click(shell, By<Picker>(shell, "box-name"), 4);
        Assert.Equal(1, Motion.Started - n);
    });

    [Fact]
    public Task ArrowKeysMoveTheHighlightWithoutRebuildingTheChooser() => With(async shell =>
    {
        shell.Navigate("boxes");
        await SlotActions.View(new SlotInfoParty(0));
        await Ux.Settle(20);
        var picker = shell.GetVisualDescendants().OfType<Picker>().First(p => p.Chooser is not null && p.IsEffectivelyVisible);
        await Click(shell, picker, 40);
        List<Button> Tiles() => [.. shell.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("species-tile"))];
        var before = Tiles();
        var lit = Assert.Single(before, b => b.Classes.Contains("highlight"));
        shell.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        await Ux.Settle(5);
        var after = Tiles();
        Assert.True(before.Intersect(after).Count() > before.Count / 2);
        Assert.NotSame(lit, Assert.Single(after, b => b.Classes.Contains("highlight")));
        for (int i = 0; i < 12; i++) shell.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        await Ux.Settle(10);
        Assert.Single(Tiles(), b => b.Classes.Contains("highlight"));
        Dialogs.CloseAll();
    });

    [Fact]
    public Task AThemeDissolvesIntoTheNext() => With(async shell =>
    {
        var root = (Panel)shell.Content!;
        int parts = root.Children.Count;
        A.Theme = AppTheme.Dark;
        shell.ApplyAppearance();
        Assert.Equal(parts + 1, root.Children.Count);
        await Ux.Settle(4);
        Frame(shell, "motion-theme-between");
        await Ux.Settle(30);
        Assert.Equal(parts, root.Children.Count);
        var slot = shell.GetVisualDescendants().OfType<SlotView>().Last(v => v.IsEffectivelyVisible); // draws itself, in the new colours too
        var at = slot.TranslatePoint(new Point(12, 12), shell)!.Value;
        Assert.True(Frame(shell, "motion-theme-after")[((int)at.Y * 1440 + (int)at.X) * 4] < 80);
        shell.ApplyAppearance(); // nothing changed
        Assert.Equal(parts, root.Children.Count);
    });

    [Fact]
    public Task TheSaveCardStaysWhileItsStatusChanges() => With(async shell =>
    {
        shell.Navigate("boxes");
        await SlotActions.View(new SlotInfoParty(0));
        await Ux.Settle(10);
        var card = By<Button>(shell, "save-card");
        shell.Editor.Change(pk => pk.CurrentLevel = 77);
        await Ux.Settle(5);
        Assert.Same(card, By<Button>(shell, "save-card"));
        Assert.Contains(card.GetVisualDescendants().OfType<TextBlock>(), t => t.Text is "Unapplied edits" or "No save open");
    });

    /// <summary>The pill of the selected tab moves between the tabs, and the words above it are never covered.</summary>
    [Fact]
    public Task ThePillSlidesUnderTheTabs() => With(async shell =>
    {
        A.AnimationSpeed = AnimationSpeed.Relaxed;
        shell.ApplyAppearance();
        shell.Navigate("boxes");
        await SlotActions.View(new SlotInfoParty(0));
        await Ux.Settle(40);
        await Click(shell, By<TabStripItem>(shell, "tab-moves"), 5);
        Frame(shell, "motion-pill-moving");
        await Ux.Settle(40);
        Frame(shell, "motion-pill-there");
        Assert.Equal("moves", shell.Editor.SelectedTab);
        Assert.Single(shell.Editor.GetVisualDescendants().OfType<Border>(), b => b.Name == "Pill" && b.IsEffectivelyVisible);
    });

    /// <summary>A file held over the window outlines it, and the outline goes when the file does.</summary>
    [Fact]
    public Task AFileOverTheWindowOutlinesIt() => With(async shell =>
    {
        var outline = By<Border>(shell, "drop-outline");
        Assert.False(outline.IsVisible);
        var path = Path.Combine(Path.GetTempPath(), "motion-held-file.txt");
        File.WriteAllText(path, "held");
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile((await shell.StorageProvider.TryGetFileFromPathAsync(new Uri(path)))!));
        var over = new Point(700, 500);
        void Drag(RawDragEventType type, IDataTransfer what) => shell.DragDrop(over, type, what, DragDropEffects.Copy, RawInputModifiers.None);
        Drag(RawDragEventType.DragEnter, data); Drag(RawDragEventType.DragOver, data);
        await Ux.Settle(12);
        Assert.True(outline.IsVisible);
        Frame(shell, "motion-drop-outline");
        Drag(RawDragEventType.DragLeave, data);
        await Ux.Settle(12);
        Assert.False(outline.IsVisible);
        var words = new DataTransfer();
        words.Add(DataTransferItem.CreateText("not a file"));
        Drag(RawDragEventType.DragEnter, words); Drag(RawDragEventType.DragOver, words);
        await Ux.Settle(5);
        Assert.False(outline.IsVisible);
        Drag(RawDragEventType.DragLeave, words);
        File.Delete(path);
    });

    /// <summary>A setting that has nothing to do with the navigation or the colours leaves both alone; one that does changes them.</summary>
    [Fact]
    public Task SettingsRedoOnlyWhatTheyChange() => With(async shell =>
    {
        shell.Navigate("settings");
        await Ux.Settle(20);
        var nav = By<Button>(shell, "nav-boxes");
        object? Accent() => ((Avalonia.Controls.ResourceDictionary)Application.Current!.Resources.ThemeDictionaries[Avalonia.Styling.ThemeVariant.Dark])["Accent"];
        var accent = Accent();
        A.AutoApply = !A.AutoApply;
        shell.ApplyAppearance();
        Session.Current.ReloadAll();
        A.AutoApply = !A.AutoApply;
        await Ux.Settle(5);
        Assert.Same(nav, By<Button>(shell, "nav-boxes"));
        Assert.Same(accent, Accent());
        A.Accent = "Rose";
        shell.ApplyAppearance();
        Assert.NotSame(accent, Accent());
        var language = Session.Current.Settings.Startup.Language;
        Session.Current.SetLanguage("de");
        Session.Current.ReloadAll();
        await Ux.Settle(5);
        Assert.NotSame(nav, By<Button>(shell, "nav-boxes"));
        Assert.Contains("active", By<Button>(shell, "nav-settings").Classes);
        Session.Current.SetLanguage(language);
        Session.Current.ReloadAll();
        await Ux.Settle(5);
    });

    /// <summary>The picture of an old look lies exactly over it on sharper screens and when the interface is zoomed.</summary>
    [Theory]
    [InlineData(1, 100)]
    [InlineData(2, 100)]
    [InlineData(1.5, 100)]
    [InlineData(2, 125)]
    public Task PicturesMatchWhatTheyWereTakenOf(double screen, int zoom) => With(async shell =>
    {
        shell.SetRenderScaling(screen);
        A.Scale = zoom;
        shell.ApplyAppearance();
        shell.Navigate("boxes");
        await Ux.Settle(40);
        var box = shell.GetVisualDescendants().OfType<BoxView>().First(v => v.IsEffectivelyVisible);
        foreach (var c in new Control[] { (Panel)shell.Content!, box })
        {
            var before = Frame(shell);
            var picture = Motion.Picture(c)!;
            var host = (Control)c.GetVisualParent()!;
            var layer = AdornerLayer.GetAdornerLayer(host)!;
            (picture.HorizontalAlignment, picture.VerticalAlignment) = (Avalonia.Layout.HorizontalAlignment.Left, Avalonia.Layout.VerticalAlignment.Top);
            picture.Margin = new Thickness(c.Bounds.X, c.Bounds.Y, 0, 0);
            AdornerLayer.SetAdornedElement(picture, host);
            layer.Children.Add(picture);
            await Ux.Settle(3);
            var over = Frame(shell, $"motion-picture-{screen}-{zoom}-{c.GetType().Name}");
            layer.Children.Remove(picture);
            await Ux.Settle(3);
            int off = Differences(before, over);
            Assert.True(off < before.Length / 4 / 50, $"{off} of {before.Length / 4} pixels differ in {c.GetType().Name}"); // the edges of letters are smoothed a little differently
        }
    });

    /// <summary>A removed Pokémon fades from its slot; the slot itself is empty at once.</summary>
    [Fact]
    public Task RemovedPokemonFadeAway() => With(async shell =>
    {
        shell.Navigate("boxes");
        await Ux.Settle(20);
        var slot = shell.GetVisualDescendants().OfType<SlotView>().First(v => v.Slot is SlotInfoBox { Slot: 2 });
        Assert.False(slot.IsEmpty);
        Assert.True(Session.Current.Write(slot.Slot!, Session.Current.Sav.BlankPKM, default));
        Assert.True(slot.IsEmpty);
        Assert.Equal(1, Pictures(shell));
        await Ux.Settle(25);
        Assert.Equal(0, Pictures(shell));
        Session.Current.History.Undo();
        await Ux.Settle(25);
        Assert.False(slot.IsEmpty);
        Assert.Equal(0, Pictures(shell));
    });
}
