using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Hexify.Services;
using Hexify.Views.Entity;
using PKHeX.Core;

namespace Hexify.Tests;

[Trait("Suite", "EntityIntegration")]
public class EntityIntegrationTests
{
    [Theory]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.PLA)]
    [InlineData(GameVersion.ZA)]
    public Task RecordEditsCanBeCancelled(GameVersion game) => Ux.Run(async () =>
    {
        var session = Session.Reset();
        session.SetLanguage("en");
        var editor = new EntityEditor();
        session.Open(BlankSaveFile.Get(game));
        var original = editor.Pk.Data.ToArray();
        var oldLayer = Dialogs.Layer;
        var layer = new Grid();
        var window = Ux.Show(layer, 800, 700);
        Dialogs.Layer = layer;
        try
        {
            await Ux.Settle();
            var task = game switch
            {
                GameVersion.SW => RecordSheets.TechRecords(editor),
                GameVersion.PLA => RecordSheets.MoveShop(editor),
                _ => RecordSheets.PlusRecords(editor),
            };
            await Ux.Settle();
            var list = layer.GetVisualDescendants().OfType<ListBox>().Single();
            Assert.True(list.ItemCount > 0);
            var check = list.GetVisualDescendants().OfType<CheckBox>().First();
            check.IsChecked = check.IsChecked != true;
            Dialogs.CloseTop();
            await task;
            Assert.True(editor.Pk.Data.SequenceEqual(original));
        }
        finally
        {
            Dialogs.CloseAll();
            Dialogs.Layer = oldLayer;
            window.Close();
        }
    });

    [Fact]
    public Task SymbolFontLoadsAndCoversGameSymbols() => Ux.Run(() =>
    {
        var font = new Typeface(new FontFamily("avares://Hexify/Assets/Fonts#Hexify Symbols"));
        Assert.True(FontManager.Current.TryGetGlyphTypeface(font, out var glyphs));
        Assert.Equal("Hexify Symbols", glyphs!.FamilyName);
        foreach (var c in TextBytesSheet.Symbols(EntityContext.Gen6).Where(c => c is not ('\uE088' or '\uE089'))) // the games leave these two empty
            Assert.True(glyphs.CharacterToGlyphMap.ContainsGlyph(c), $"U+{(int)c:X4}");
        return Task.CompletedTask;
    });

    [Fact]
    public Task HexEditsPreserveFieldBoundariesAndAllowCancellation() => Ux.Run(async () =>
    {
        var pk = new PK6 { Nickname = "Test" };
        pk.NicknameTrash[^1] = 77;
        var original = pk.NicknameTrash.ToArray();
        var body = TextBytesSheet.Build(pk, TextBytesSheet.Target.Nickname, original, _ => { });
        var window = Ux.Show(body, 540, 500);
        try
        {
            await Ux.Settle();
            T Find<T>(string id) where T : Control => body.GetVisualDescendants().OfType<T>().Single(c => AutomationProperties.GetAutomationId(c) == id);
            var raw = Find<TextBox>("name-bytes");
            var name = Find<TextBox>("name-text");
            var apply = Find<Button>("apply-name");
            raw.Text = "FF";
            Assert.False(apply.IsEnabled);
            name.Text = "Blue";
            Assert.True(apply.IsEnabled);
            Assert.EndsWith("4D", raw.Text);
            raw.Text = Convert.ToHexString(original);
            Assert.Equal("Test", name.Text);
            Assert.True(original.AsSpan().SequenceEqual(pk.NicknameTrash));
            TextBytesSheet.ClearTrailing(pk, original);
            Assert.Equal("Test", pk.GetString(original));
            Assert.Equal(0, original[^1]);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task OpeningEditorAndReadingLegalityLeavesSaveUntouched() => Ux.Run(async () =>
    {
        var session = Session.Reset();
        session.SetLanguage("en");
        var editor = new EntityEditor();
        var fixture = Environment.GetEnvironmentVariable("HEXIFY_XY_FIXTURE");
        var sav = string.IsNullOrEmpty(fixture) ? new SAV6XY { Version = GameVersion.X, Language = 2 }
            : Assert.IsType<SAV6XY>(SaveUtil.GetSaveFile(File.ReadAllBytes(fixture)));
        if (sav.PartyCount == 0)
            sav.SetPartySlotAtIndex(new PK6 { Species = 25, Version = GameVersion.X, Language = 2, EXP = 1000 }, 0, EntityImportSettings.Verbatim);
        var original = sav.Data.ToArray();
        session.Open(sav);
        var window = Ux.Show(editor, 540, 820);
        try
        {
            await Ux.Settle();
            editor.SelectTab("legality");
            await Ux.Settle();
            Assert.Equal("legality", editor.SelectedTab);
            Assert.False(editor.HasUnappliedChanges);
            Assert.False(sav.State.Edited);
            Assert.True(sav.Data.SequenceEqual(original));
        }
        finally { window.Close(); }
    });
}
