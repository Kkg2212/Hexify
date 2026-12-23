using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Editors;
using Hexify.Services;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Tests;

/// <summary>"Fit to window": on a big monitor every screen uses the whole window, and one button turns that off again.</summary>
[Trait("Suite", "FitWindow")]
public class FitWindowTests
{
    private static readonly string[] Pages = ["home", "boxes", "tools", "db", "encounters", "giftdb", "batch", "report", "settings", "about"];
    private static AppearanceSettings A => Session.Current.Settings.Appearance;
    private static Button FitButton(Shell shell) => shell.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "fit-window");

    /// <summary>The part of the page's own width its content reaches, leaving out the page margins.</summary>
    private static double Reach(Shell shell)
    {
        var page = shell.CurrentPage!;
        var body = page.Content is ScrollViewer { Content: Control inner } ? inner : (Control)page.Content!;
        return (body.TranslatePoint(new Point(body.Bounds.Width, 0), page)!.Value.X + body.Margin.Right) / page.Bounds.Width;
    }

    private static double Zoom(Shell shell) => shell.CurrentPage!.TransformToVisual(shell)!.Value.M11;

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    [InlineData(3440, 1440)]
    [InlineData(3840, 2160)]
    public Task EveryScreenFillsABigWindow(int width, int height) => Ux.Run(async () =>
    {
        var sav = ShowcaseTests.Sample();
        var shell = await ScreenTests.Launch(sav, false, width, height);
        Assert.True(A.FitWindow);
        foreach (var page in Pages.Concat(EditorRegistry.For(sav).Select(t => "tool:" + t.Id)))
        {
            shell.Navigate(page);
            await Ux.Settle(4);
            Assert.True(FitButton(shell).IsEffectivelyVisible, page);
            Assert.True(Reach(shell) > 0.98, $"{page} stops at {Reach(shell):P0} of the page");
            if (Environment.GetEnvironmentVariable("HEXIFY_FIT_SHOTS") is { Length: > 0 })
                await Ux.Shot(shell, $"fit-{width}-{page.Replace("tool:", "")}", 1);
        }
        Assert.False(Session.Current.Sav.State.Edited);
        shell.Close();
    });

    [Fact]
    public Task TheButtonTurnsItOffAndOn() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ShowcaseTests.Sample(), false, 2560, 1440);
        shell.Navigate("tools");
        await Ux.Settle(4);
        var page = shell.CurrentPage;
        Assert.Equal(1.51, Zoom(shell), 2);

        void Press() => FitButton(shell).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Press();
        await Ux.Settle(4);
        Assert.Equal(1, Zoom(shell), 3);
        Assert.True(Reach(shell) < 0.7);
        Assert.False(AppSettings.Load().Appearance.FitWindow);
        Press();
        await Ux.Settle(4);
        Assert.Equal(1.51, Zoom(shell), 2);
        Assert.True(Reach(shell) > 0.98);
        Assert.Same(page, shell.CurrentPage); // nothing on the page is lost
        Assert.True(AppSettings.Load().Appearance.FitWindow);

        // Follows the window, and the chosen size still counts.
        (shell.Width, shell.Height) = (1440, 900);
        await Ux.Settle(4);
        Assert.Equal(1, Zoom(shell), 3);
        A.Scale = 125;
        shell.ApplyAppearance();
        await Ux.Settle(4);
        Assert.Equal(1.25, Zoom(shell), 3);
        A.Scale = 100;
        shell.ApplyAppearance();
        shell.Close();
    });

    [Fact]
    public Task DropDownsAreAsLargeAsTheirFields() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ShowcaseTests.Sample(), false, 2560, 1440);
        shell.Navigate("settings");
        await Ux.Settle(4);
        var picker = shell.GetVisualDescendants().OfType<Picker>().First(p => p.IsEffectivelyEnabled && p.IsEffectivelyVisible);
        var at = picker.TranslatePoint(picker.Bounds.WithX(0).WithY(0).Center, shell)!.Value;
        shell.MouseDown(at, Avalonia.Input.MouseButton.Left);
        shell.MouseUp(at, Avalonia.Input.MouseButton.Left);
        await Ux.Settle(6);
        var list = shell.GetVisualDescendants().OfType<ListBoxItem>().First(i => i.FindAncestorOfType<OverlayPopupHost>() is not null);
        Assert.Equal(Zoom(shell), list.TransformToVisual(shell)!.Value.M11, 2);
        if (Environment.GetEnvironmentVariable("HEXIFY_FIT_SHOTS") is { Length: > 0 })
            await Ux.Shot(shell, "fit-popup", 1);
        shell.Close();
    });

    /// <summary>The button leaves room for the title and the other buttons in smaller windows.</summary>
    [Theory]
    [InlineData(1080, 680)]
    [InlineData(1262, 800)]
    [InlineData(1440, 900)]
    public Task TheTopBarHasRoom(int width, int height) => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ShowcaseTests.Sample(), false, width, height);
        foreach (var page in new[] { "home", "boxes", "tools", "tool:bag", "tool:gifts", "db", "report" })
        {
            shell.Navigate(page);
            await Ux.Settle(4);
            var title = shell.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains("h1") && t.Text == shell.CurrentPage!.Title && t.FindAncestorOfType<AppPage>() is null);
            Assert.True(title.Bounds.Width >= title.DesiredSize.Width - 0.5 && title.TextLayout.TextLines.All(l => l.WidthIncludingTrailingWhitespace <= title.Bounds.Width + 0.5), $"{page}: the title is cut off");
            var save = shell.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "save");
            var bar = shell.CurrentPage!;
            Assert.True(save.TranslatePoint(new Point(save.Bounds.Width, 0), bar)!.Value.X <= bar.Bounds.Width, $"{page}: Save is pushed out of the window");
            if (Environment.GetEnvironmentVariable("HEXIFY_FIT_SHOTS") is { Length: > 0 })
                await Ux.Shot(shell, $"fit-{width}-{page.Replace("tool:", "")}", 1);
        }
        shell.Close();
    });

    [Fact]
    public Task TheStartScreenAndPictureThemesFillItToo() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(BlankSaveFile.Get(GameVersion.X, null), false, 2560, 1440);
        Assert.True(Reach(shell) > 0.98);
        var shots = Environment.GetEnvironmentVariable("HEXIFY_FIT_SHOTS") is { Length: > 0 };
        if (shots) await Ux.Shot(shell, "fit-start", 1);
        shell.Close();
        shell = await ScreenTests.Launch(ShowcaseTests.Sample(), true, 2560, 1440);
        A.Backdrop = "rayquaza";
        shell.ApplyAppearance();
        await shell.AppearanceReady;
        await Ux.Settle(4);
        Assert.True(Reach(shell) > 0.98);
        if (shots) await Ux.Shot(shell, "fit-theme", 1);
        A.Backdrop = "";
        shell.ApplyAppearance();
        await shell.AppearanceReady;
        shell.Close();
    });
}
