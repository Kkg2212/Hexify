using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Tests;

[Trait("Suite", "Language")]
public class LanguageTests
{
    private static T Find<T>(Shell shell, string id) where T : Control =>
        shell.GetVisualDescendants().OfType<T>().Single(c => AutomationProperties.GetAutomationId(c) == id);

    [Fact]
    public Task SwitchWithoutTouchingSaveOrDraft() => Ux.Run(async () =>
    {
        var sav = ScreenTests.LoadXY();
        var shell = await ScreenTests.Launch(sav);
        var original = sav.Data.ToArray();
        var ed = shell.Editor;
        ed.SelectTab("moves");
        ed.Change(pk => pk.CurrentLevel = 37);
        Assert.True(ed.HasUnappliedChanges);
        var draft = ed.PreparePKM().Data.ToArray();
        shell.Navigate("settings");
        await Ux.Settle();
        var codes = Loc.Languages.Select(l => l.Code).ToList();
        Assert.Distinct(codes);
        Assert.All(GameLanguage.AllSupportedLanguages.ToArray(), code => Assert.Contains(code, codes));
        foreach (var (code, name) in Loc.Languages.Skip(1).Append(Loc.Languages[0]))
        {
            var picker = Find<Picker>(shell, "app-language");
            var choice = picker.Items.Single(c => c.Text == name);
            if (code != "en")
            {
                Assert.EndsWith(")", name);
                Assert.Contains(choice, Picker.Find(picker.Items, name.Split('(')[1].TrimEnd(')')));
            }
            picker.Choose(choice.Value);
            await Ux.Settle();
            Assert.Equal(code, Loc.UiLanguage);
            Assert.Equal(code, AppSettings.Load().Startup.Language);
            Assert.Equal(GameLanguage.IsLanguageValid(code) ? code : "en", GameInfo.CurrentLanguage);
            Assert.Equal(Loc.Language, GameInfo.CurrentLanguage);
            Assert.Equal(name, AutomationProperties.GetHelpText(Find<Picker>(shell, "app-language")));
            var settings = shell.CurrentPage!.Title;
            Assert.Equal(settings, AutomationProperties.GetName(Find<Button>(shell, "nav-settings")));
            if (code != "en") Assert.NotEqual("Settings", settings);
            if (code == "hi")
            {
                Assert.Equal("सेटिंग्स", settings);
                Assert.Equal("प्रजाति", Loc.T("Main.Label_Species", "Species"));
                await Ux.Shot(shell, "settings-hindi", 1);
            }
            var move = ed.LegalMoves.Display.DataSource.First(m => m.Value == 1);
            Assert.Equal(GameInfo.GetStrings(Loc.Language).Move[1], move.Text);
            Assert.Equal("moves", ed.SelectedTab);
            Assert.True(ed.HasUnappliedChanges);
            Assert.Equal(draft, ed.PreparePKM().Data.ToArray());
            Assert.False(sav.State.Edited);
            Assert.Null(Session.Current.History.UndoLabel);
            Assert.Equal(original, sav.Data.ToArray());
        }
        ed.ReloadTarget();
        shell.Close();
    });

    [Fact]
    public Task SwitchingPreservesUndoAndRedo() => Ux.Run(async () =>
    {
        var sav = ScreenTests.LoadXY();
        var shell = await ScreenTests.Launch(sav);
        var session = Session.Current;
        var money = sav.Money;
        session.Edit("Money", () => sav.Money ^= 1);
        shell.Navigate("settings");
        await Ux.Settle();
        void Choose(string code) => Find<Picker>(shell, "app-language").Choose(Array.FindIndex(Loc.Languages, l => l.Code == code));
        Choose("ja");
        await Ux.Settle();
        Assert.True(sav.State.Edited);
        Assert.Equal("Money", session.History.UndoLabel);
        session.History.Undo();
        Assert.Equal(money, sav.Money);
        Choose("hi");
        await Ux.Settle();
        Assert.Equal("Money", session.History.RedoLabel);
        session.History.Redo();
        Assert.Equal(money ^ 1, sav.Money);
        session.History.Undo();
        Choose("en");
        session.MarkSaved();
        shell.Close();
    });

    [Fact]
    public Task SearchByNativeNameAndRestart() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ScreenTests.LoadXY(), false, 1080, 680);
        shell.Navigate("settings");
        await Ux.Settle();
        var picker = Find<Picker>(shell, "app-language");
        Assert.Equal("Hindi (हिंदी)", Picker.Find(picker.Items, "hindi").Single().Text);
        picker.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Ux.Settle();
        await Ux.Shot(shell, "language-picker", 1);
        var search = Find<TextBox>(shell, "picker-search");
        search.Text = "हिंदी";
        await Ux.Settle();
        shell.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Ux.Settle();
        Assert.Equal("hi", Loc.UiLanguage);
        shell.Close();

        Session.Reset();
        App.Startup([]);
        Assert.Equal("hi", Loc.UiLanguage);
        Assert.Equal("en", GameInfo.CurrentLanguage);
        Assert.Equal("भाषा", Loc.Text("Language"));
        Session.Current.SetLanguage("not-a-locale");
        Assert.Equal("en", Loc.UiLanguage);
        Assert.Equal("Language", Loc.Text("Language"));
        Session.Current.Settings.Save();
    });
}
