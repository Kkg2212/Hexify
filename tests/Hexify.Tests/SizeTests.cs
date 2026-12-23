using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Services;

namespace Hexify.Tests;

/// <summary>The Size setting enlarges what opens over a page as well as the page.</summary>
[Trait("Suite", "Size")]
public class SizeTests
{
    [Fact]
    public Task DropDownsAreAsLargeAsTheirFields() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ShowcaseTests.Sample(), false, 1440, 900);
        var look = Session.Current.Settings.Appearance;
        look.Scale = 125;
        shell.ApplyAppearance();
        shell.Navigate("settings");
        await Ux.Settle(4);
        var picker = shell.GetVisualDescendants().OfType<Picker>().First(p => p.IsEffectivelyEnabled && p.IsEffectivelyVisible);
        var at = picker.TranslatePoint(picker.Bounds.WithX(0).WithY(0).Center, shell)!.Value;
        shell.MouseDown(at, MouseButton.Left);
        shell.MouseUp(at, MouseButton.Left);
        await Ux.Settle(6);
        var item = shell.GetVisualDescendants().OfType<ListBoxItem>().First(i => i.FindAncestorOfType<OverlayPopupHost>() is not null);
        Assert.Equal(1.25, item.TransformToVisual(shell)!.Value.M11, 2);
        look.Scale = 100;
        shell.ApplyAppearance();
        shell.Close();
    });
}
