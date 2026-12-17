using System.Reflection;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Editors;
using Hexify.Services;
using PKHeX.Core;
using static PKHeX.Core.GameVersion;

namespace Hexify.Tests;

/// <summary>
/// Opens every save tool for every game. Opening and closing a tool must not change a single byte, every control must work,
/// the edited save must still load with valid checksums, and undo must bring back the original bytes.
/// </summary>
public class EditorTests
{
    // Japanese Stadium 1 and Colosseum are missing: the engine cannot create blank ones to test with.
    private static readonly GameVersion[] Old = [RD, YW, GD, C, Stadium, Stadium2, R, E, FR, XD, RSBOX, D, Pt, HG, BATREV];
    private static readonly GameVersion[] Mid = [B, B2, X, AS, SN, US, GP];
    private static readonly GameVersion[] New = [SW, PLA, BD, SL, ZA];

    [Fact, Trait("Suite", "EditorsGen1to4")] public Task OpenOld() => Ux.Run(() => Visit(Old, false));
    [Fact, Trait("Suite", "EditorsGen5to7")] public Task OpenMid() => Ux.Run(() => Visit(Mid, false));
    [Fact, Trait("Suite", "EditorsGen8to9")] public Task OpenNew() => Ux.Run(() => Visit(New, false));
    [Fact, Trait("Suite", "EditingGen1to4")] public Task EditOld() => Ux.Run(() => Visit(Old, true));
    [Fact, Trait("Suite", "EditingGen5to7")] public Task EditMid() => Ux.Run(() => Visit(Mid, true));
    [Fact, Trait("Suite", "EditingGen8to9")] public Task EditNew() => Ux.Run(() => Visit(New, true));

    private static SaveFile Make(GameVersion v) => v == X ? ScreenTests.LoadXY() : SampleSaves.Make(v);

    /// <summary>HEXIFY_ONLY limits a run while working on one tool, e.g. "X:trainer" or ":bag".</summary>
    private static bool Wanted(GameVersion v, ToolInfo t)
    {
        if (Environment.GetEnvironmentVariable("HEXIFY_ONLY") is not { Length: > 0 } only)
            return true;
        var parts = only.Split(':');
        return (parts[0].Length == 0 || parts[0] == v.ToString()) && (parts.Length < 2 || parts[1].Length == 0 || t.Id == parts[1]);
    }

    private static async Task Visit(GameVersion[] games, bool edit)
    {
        var problems = new List<string>();
        int pages = 0, touched = 0;
        foreach (var game in games)
        {
            foreach (var tool in EditorRegistry.All.Where(t => Wanted(game, t)))
            {
                var sav = Make(game);
                if (!tool.Available(sav))
                    continue;
                var where = $"{game} · {tool.Id}";
                try
                {
                    Session.Reset();
                    App.Startup([]);
                    Dialogs.AutoAnswer = (_, _) => 0;
                    Session.Current.Open(sav);
                    sav.State.Edited = false;
                    var before = SaveSnapshot.Take(sav);
                    var page = new ToolPage(tool);
                    var window = Ux.Show(new ContentControl { Content = page, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Stretch }, 1300, 850);
                    await Ux.Settle(1);
                    pages++;
                    foreach (var icon in window.GetVisualDescendants().OfType<Icon>().Where(i => !Icon.Exists(i.NameKey)))
                        problems.Add($"{where}: no icon called '{icon.NameKey}'");
                    if (edit)
                        touched += await Poke(window, page, sav, before, where, problems);
                    page.Leaving();
                    if (!edit && before.Differs(sav))
                        problems.Add($"{where}: opening the page changed the save");
                    if (!edit && sav.State.Edited)
                        problems.Add($"{where}: opening the page marked the save as edited");
                    window.Close();
                }
                catch (Exception ex)
                {
                    problems.Add($"{where}: {Short(ex)}");
                }
            }
        }
        TestContext.Current.SendDiagnosticMessage($"{pages} pages, {touched} controls");
        Assert.True(problems.Count == 0, $"{pages} pages, {touched} controls, {problems.Count} problems\n" + string.Join('\n', problems.Distinct().Take(60)));
        Assert.True(pages > 0);
    }

    private static string Short(Exception ex)
    {
        while (ex is TargetInvocationException && ex.InnerException is { } inner) ex = inner;
        var at = ex.StackTrace?.Split('\n').Where(l => l.Contains("Hexify") && !l.Contains("Form.") && !l.Contains("EditorTests")).Take(2).Select(l => l.Trim());
        return $"{ex.GetType().Name}: {ex.Message.ReplaceLineEndings(" ")} {string.Join(" < ", at ?? [])}";
    }

    private static async Task<int> Poke(Window window, ToolPage page, SaveFile sav, SaveSnapshot before, string where, List<string> problems)
    {
        int count = 0;
        void Try(Control c, string action, Action a)
        {
            count++;
            try { a(); }
            catch (Exception ex) { problems.Add($"{where}: {action} '{AutomationProperties.GetName(c) ?? c.GetType().Name}' → {Short(ex)}"); }
        }

        var menus = new List<MenuFlyout>();
        void OnMenu(MenuFlyout m) => menus.Add(m);
        Ui.MenuOpened += OnMenu;
        try
        {
            // Values first. Detail views can rebuild while this runs, so skip anything no longer on screen.
            foreach (var c in page.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled).ToList())
            {
                if (TopLevel.GetTopLevel(c) is null)
                    continue;
                switch (c)
                {
                    case NumberBox { IsReadOnly: false } n:
                        var (min, max) = (Math.Max(n.Min, -1000), Math.Min(n.Max, ulong.MaxValue));
                        Try(n, "maximum", () => Type(n, max));
                        Try(n, "minimum", () => Type(n, min));
                        Try(n, "middle", () => Type(n, Math.Min(max, Math.Max(min, 1))));
                        break;
                    case TextBox { IsReadOnly: false, PlaceholderText: null } t:
                        Try(t, "text", () => t.Text = t.MaxLength > 0 ? "Ab1"[..Math.Min(3, t.MaxLength)] : "Ab1");
                        break;
                    case Picker { Items.Count: > 0 } p:
                        Try(p, "last choice", () => p.Choose(p.Items[^1].Value));
                        Try(p, "first choice", () => p.Choose(p.Items[0].Value));
                        Try(p, "middle choice", () => p.Choose(p.Items[p.Items.Count / 2].Value));
                        break;
                    case CheckBox k:
                        Try(k, "tick", () => k.IsChecked = k.IsChecked != true);
                        break;
                    case Switch s:
                        Try(s, "switch", () => s.IsChecked = s.IsChecked != true);
                        break;
                    case CalendarDatePicker d:
                        Try(d, "date", () => d.SelectedDate = new DateTime(2020, 2, 29));
                        break;
                }
            }
            await Ux.Settle(1);
            Verify("after changing values");

            foreach (var b in page.GetVisualDescendants().OfType<Button>().Where(b => b is not Picker && b.TemplatedParent is null && b.IsEffectivelyVisible && b.IsEffectivelyEnabled).ToList())
            {
                if (TopLevel.GetTopLevel(b) is null)
                    continue;
                Try(b, "click", () => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            }
            foreach (var m in menus.ToList())
            {
                foreach (var i in Flatten(m.Items).Where(i => i.IsEnabled && i.Items.Count == 0))
                    Try(i, $"menu item {i.Header}", () => i.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
                m.Hide();
            }
            await Ux.Settle(2);
            Dialogs.CloseAll();
            Verify("after using buttons");

            Session.Current.FlushPage?.Invoke();
            int steps = 0;
            while (Session.Current.History.CanUndo && steps++ < 50)
                Session.Current.History.Undo();
            if (before.Differs(Session.Current.Sav))
                problems.Add($"{where}: undo didn't bring the save back");
        }
        finally
        {
            Ui.MenuOpened -= OnMenu;
        }
        return count;

        static void Type(NumberBox n, decimal v) => n.Text = n.HexDigits > 0 ? ((ulong)v).ToString("X") : v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        static IEnumerable<MenuItem> Flatten(IEnumerable<object?> items) => items.OfType<MenuItem>().SelectMany(i => Flatten(i.Items).Prepend(i));

        void Verify(string when)
        {
            if (!ReferenceEquals(Session.Current.Sav, sav))
                return; // a button opened something else
            try
            {
                var data = sav.Clone().Write();
                if (SaveUtil.TryGetSaveFile(data.ToArray(), out var again))
                {
                    if (!again.ChecksumsValid)
                        problems.Add($"{where}: bad checksums {when}: {again.ChecksumInfo.ReplaceLineEndings(" ")}");
                }
            }
            catch (Exception ex) { problems.Add($"{where}: can't write the save {when} → {Short(ex)}"); }
        }
    }
}
