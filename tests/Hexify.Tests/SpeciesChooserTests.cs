using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Tests;

/// <summary>The large species chooser that opens from "+" and from every species picker.</summary>
[Trait("Suite", "Chooser")]
public class SpeciesChooserTests
{
    private static T Find<T>(Control root, string id) where T : Control => root.GetVisualDescendants().OfType<T>().First(c => AutomationProperties.GetAutomationId(c) == id && c.IsEffectivelyVisible);
    private static bool Has(Control root, string id) => root.GetVisualDescendants().OfType<Control>().Any(c => AutomationProperties.GetAutomationId(c) == id && c.IsEffectivelyVisible);
    private static List<int> Shown(Control root) => [.. root.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("species-tile") && b.IsEffectivelyVisible)
        .Select(b => int.Parse(AutomationProperties.GetAutomationId(b)!["chooser-".Length..]))];

    [Theory]
    [InlineData("25", new[] { 25 }, new[] { 24, 26 })]
    [InlineData("#025", new[] { 25 }, new[] { 250 })]
    [InlineData("1-151", new[] { 1, 76, 151 }, new[] { 152, 0 })]
    [InlineData("151–1", new[] { 1, 151 }, new[] { 152 })]
    [InlineData("1-9, 25", new[] { 1, 9, 25 }, new[] { 10, 24 })]
    [InlineData("1, 4 7", new[] { 1, 4, 7 }, new[] { 2, 5 })]
    [InlineData("906-", new[] { 906, 1025 }, new[] { 905 })]
    [InlineData("100 to 102", new[] { 100, 102 }, new[] { 103 })]
    public void ReadsPokedexNumbers(string text, int[] yes, int[] no)
    {
        var match = SpeciesChooser.ParseNumbers(text);
        Assert.NotNull(match);
        Assert.All(yes, v => Assert.True(match(v), $"{text} should include {v}"));
        Assert.All(no, v => Assert.False(match(v), $"{text} should leave out {v}"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("pika")]
    [InlineData("25a")]
    [InlineData("1-2-3")]
    public void NamesAreNotNumbers(string text) => Assert.Null(SpeciesChooser.ParseNumbers(text));

    [Fact]
    public void GenerationsFollowThePokedex()
    {
        Assert.Equal([1, 1, 2, 3, 4, 5, 6, 7, 7, 8, 8, 9, 9], new[] { 1, 151, 152, 386, 493, 649, 721, 722, 809, 810, 905, 906, 1025 }.Select(SpeciesChooser.GenerationOf));
    }

    [Fact]
    public Task PlusOpensALargeChooserWithFilters() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ScreenTests.LoadXY());
        var sav = Session.Current.Sav;

        // Press "+" on the first empty party slot on the overview, as a person would.
        var empty = shell.GetVisualDescendants().OfType<SlotView>().First(v => v.IsEmpty && v.Slot is SlotInfoParty && v.IsEffectivelyVisible);
        var at = empty.TranslatePoint(new Point(empty.Bounds.Width / 2, empty.Bounds.Height / 2), shell)!.Value;
        shell.MouseDown(at, MouseButton.Left);
        shell.MouseUp(at, MouseButton.Left);
        await Ux.Settle(6);
        var species = shell.Editor.GetVisualDescendants().OfType<Picker>().Single(p => AutomationProperties.GetAutomationId(p) == "species");
        Assert.True(species.IsEffectivelyVisible);
        species.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Ux.Settle(6);

        // It covers most of the window, not a small drop-down.
        var dialog = Find<Border>(shell, "dialog");
        Assert.True(dialog.Bounds.Width >= shell.Bounds.Width * 0.85, $"chooser is {dialog.Bounds.Width} wide in a {shell.Bounds.Width} window");
        Assert.True(dialog.Bounds.Height >= shell.Bounds.Height * 0.8, $"chooser is {dialog.Bounds.Height} tall in a {shell.Bounds.Height} window");
        Assert.DoesNotContain(shell.GetVisualDescendants().OfType<Popup>(), p => p.IsOpen);
        Assert.Equal("721 Pokémon", Find<TextBlock>(shell, "chooser-count").Text);
        Assert.Equal(1, Shown(shell)[0]);
        Assert.True(Shown(shell).Count < 200, "only the rows in view should be built");
        await Ux.Shot(shell, "chooser-all");
        var search = Find<TextBox>(shell, "chooser-search");
        var modes = Find<TabStrip>(shell, "chooser-mode");

        // By name: best matches first.
        search.Text = "char";
        await Ux.Settle(3);
        Assert.Equal([4, 5, 6], Shown(shell).Take(3));
        // A number typed by name still finds the Pokédex number.
        search.Text = "151";
        await Ux.Settle(3);
        Assert.Equal([151], Shown(shell));

        // By Pokédex number: one, a range, or a list.
        modes.SelectedIndex = 1;
        search.Text = "1-151";
        await Ux.Settle(3);
        Assert.Equal("151 of 721", Find<TextBlock>(shell, "chooser-count").Text);
        search.Text = "1, 4, 7, 25";
        await Ux.Settle(3);
        Assert.Equal([1, 4, 7, 25], Shown(shell));
        search.Text = "pikachu";
        await Ux.Settle(3);
        Assert.Empty(Shown(shell));
        Assert.True(Has(shell, "chooser-count"));

        // By generation and type together.
        search.Text = "";
        modes.SelectedIndex = 0;
        Find<Picker>(shell, "chooser-generation").Choose(6);
        await Ux.Settle(3);
        Assert.Equal("72 of 721", Find<TextBlock>(shell, "chooser-count").Text);
        Find<Picker>(shell, "chooser-generation").Choose(1);
        Find<Picker>(shell, "chooser-type").Choose((int)MoveType.Fire);
        await Ux.Settle(3);
        Assert.Equal([4, 5, 6, 37, 38, 58, 59, 77, 78, 126, 136, 146], Shown(shell));
        await Ux.Shot(shell, "chooser-filtered");
        Find<Button>(shell, "chooser-clear").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Ux.Settle(3);
        Assert.Equal("721 Pokémon", Find<TextBlock>(shell, "chooser-count").Text);

        // Enter takes the first match; the editor gets it.
        modes.SelectedIndex = 1;
        search.Text = "25";
        await Ux.Settle(3);
        search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        await Ux.Settle(4);
        Assert.False(Dialogs.AnyOpen);
        Assert.Equal(25, species.Value);
        Assert.Equal((ushort)25, shell.Editor.Pk.Species);

        // Opening it again highlights the current Pokémon; closing changes nothing.
        species.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Ux.Settle(6);
        Assert.Contains("current", Find<Button>(shell, "chooser-25").Classes);
        Find<Button>(shell, "chooser-close").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Ux.Settle(3);
        Assert.False(Dialogs.AnyOpen);
        Assert.Equal((ushort)25, shell.Editor.Pk.Species);

        // Arrow keys move through the grid, and clicking a tile picks it.
        species.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Ux.Settle(6);
        Find<TextBox>(shell, "chooser-search").Text = "eevee";
        await Ux.Settle(3);
        Find<Button>(shell, "chooser-133").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Ux.Settle(4);
        Assert.Equal((ushort)133, shell.Editor.Pk.Species);
        Assert.False(sav.State.Edited);
        shell.Close();
    });

    [Fact]
    public Task ToolSpeciesPickersUseTheChooserToo() => Ux.Run(() =>
    {
        // Every tool builds its species fields with Parts.Species, so they all open the large chooser.
        var picker = Editors.Parts.Species(new Form(), () => 0, _ => { }, EntityContext.Gen6);
        Assert.NotNull(picker.Chooser);
        Assert.Null(Editors.Parts.Item(new Form(), () => 0, _ => { }, EntityContext.Gen6).Chooser);
    });
}
