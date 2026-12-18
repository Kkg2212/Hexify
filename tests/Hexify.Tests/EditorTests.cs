using System.Reflection;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
    // Split so the suites can run side by side.
    private static readonly GameVersion[] Gen12 = [RD, YW, GD, C, Stadium, Stadium2];
    private static readonly GameVersion[] Gen3 = [R, E, FR, XD, RSBOX];
    private static readonly GameVersion[] Gen4 = [D, Pt];
    private static readonly GameVersion[] Gen4Johto = [HG, BATREV];
    private static readonly GameVersion[] Gen5 = [B, B2];
    private static readonly GameVersion[] Gen6 = [X, AS];
    private static readonly GameVersion[] Gen7 = [SN, US, GP];
    private static readonly GameVersion[] Gen8 = [SW, PLA, BD];
    private static readonly GameVersion[] Gen9 = [SL];
    private static readonly GameVersion[] Gen9ZA = [ZA];

    /// <summary>For every tool: change one value, press Revert page, and the save must be as it was.</summary>
    [Fact, Trait("Suite", "RevertGen1to4")] public Task RevertOld() => Ux.Run(() => Revert([.. Gen12, .. Gen3, .. Gen4, .. Gen4Johto], 20));
    [Fact, Trait("Suite", "RevertGen5to7")] public Task RevertMid() => Ux.Run(() => Revert([.. Gen5, .. Gen6, .. Gen7], 20));
    [Fact, Trait("Suite", "RevertGen8to9")] public Task RevertNew() => Ux.Run(() => Revert([.. Gen8, .. Gen9, .. Gen9ZA], 10));

    private static async Task Revert(GameVersion[] games, int expected)
    {
        var problems = new List<string>();
        int checkedPages = 0;
        foreach (var game in games)
        {
            foreach (var tool in EditorRegistry.All.Where(t => Wanted(game, t)))
            {
                var sav = Make(game);
                if (!tool.Available(sav))
                    continue;
                var where = $"{game} · {tool.Id}";
                Session.Reset();
                App.Startup([]);
                Dialogs.AutoAnswer = (_, _) => 0;
                Session.Current.Open(sav);
                sav.State.Edited = false;
                var before = SaveSnapshot.Take(sav);
                var page = new ToolPage(tool);
                var window = Ux.Show(new ContentControl { Content = page }, 1300, 850);
                await Ux.Settle(1);
                try
                {
                    // The first field that changes the save when given a new value.
                    foreach (var c in page.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled && !c.Classes.Contains("view")).ToList())
                    {
                        switch (c)
                        {
                            case NumberBox { IsReadOnly: false } n when n.Max > n.Min: n.Text = (n.Value == n.Max ? n.Min : n.Max).ToString(System.Globalization.CultureInfo.InvariantCulture); break;
                            case CheckBox k: k.IsChecked = k.IsChecked != true; break;
                            case Switch sw: sw.IsChecked = sw.IsChecked != true; break;
                            default: continue;
                        }
                        await Ux.Settle(1);
                        if (before.Differs(sav))
                            break;
                    }
                    if (!before.Differs(sav))
                        continue; // nothing on the first screen changes the save
                    var revert = page.Actions.OfType<Button>().First(b => AutomationProperties.GetAutomationId(b) == "tool-revert");
                    if (!revert.IsVisible)
                        problems.Add($"{where}: Revert page isn't offered after an edit");
                    revert.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Ux.Settle(1);
                    checkedPages++;
                    if (before.Differs(sav))
                        problems.Add($"{where}: Revert page didn't bring the save back");
                    if (revert.IsVisible)
                        problems.Add($"{where}: Revert page is still offered after reverting");
                }
                catch (Exception ex) { problems.Add($"{where}: {Short(ex)}"); }
                finally { page.Leaving(); window.Close(); }
            }
        }
        Assert.True(problems.Count == 0, $"{checkedPages} pages reverted, {problems.Count} problems\n" + string.Join('\n', problems.Take(40)));
        Assert.True(checkedPages >= expected, $"only {checkedPages} pages could be reverted");
    }

    // Every tool in other languages, whose names and lists differ in length and content.
    private static GameVersion[] All => [.. Gen12, .. Gen3, .. Gen4, .. Gen4Johto, .. Gen5, .. Gen6, .. Gen7, .. Gen8, .. Gen9, .. Gen9ZA];
    [Fact, Trait("Suite", "EditorsJapanese")] public Task OpenInJapanese() => Ux.Run(() => Visit(All, false, "ja"));
    [Fact, Trait("Suite", "EditorsGerman")] public Task OpenInGerman() => Ux.Run(() => Visit(All, false, "de"));
    [Fact, Trait("Suite", "EditorsChinese")] public Task OpenInChinese() => Ux.Run(() => Visit(All, false, "zh-Hant"));

    [Fact, Trait("Suite", "EditorsGen1to4")] public Task OpenOld() => Ux.Run(() => Visit([.. Gen12, .. Gen3, .. Gen4, .. Gen4Johto], false));
    [Fact, Trait("Suite", "EditorsGen5to7")] public Task OpenMid() => Ux.Run(() => Visit([.. Gen5, .. Gen6, .. Gen7], false));
    [Fact, Trait("Suite", "EditorsGen8to9")] public Task OpenNew() => Ux.Run(() => Visit([.. Gen8, .. Gen9, .. Gen9ZA], false));
    [Fact, Trait("Suite", "EditingGen1to2")] public Task EditGen12() => Ux.Run(() => Visit(Gen12, true));
    [Fact, Trait("Suite", "EditingGen3")] public Task EditGen3() => Ux.Run(() => Visit(Gen3, true));
    [Fact, Trait("Suite", "EditingGen4")] public Task EditGen4() => Ux.Run(() => Visit(Gen4, true));
    [Fact, Trait("Suite", "EditingGen4Johto")] public Task EditGen4Johto() => Ux.Run(() => Visit(Gen4Johto, true));
    [Fact, Trait("Suite", "EditingGen5")] public Task EditGen5() => Ux.Run(() => Visit(Gen5, true));
    [Fact, Trait("Suite", "EditingGen6")] public Task EditGen6() => Ux.Run(() => Visit(Gen6, true));
    [Fact, Trait("Suite", "EditingGen7")] public Task EditGen7() => Ux.Run(() => Visit(Gen7, true));
    [Fact, Trait("Suite", "EditingGen8")] public Task EditGen8() => Ux.Run(() => Visit(Gen8, true));
    [Fact, Trait("Suite", "EditingGen9")] public Task EditGen9() => Ux.Run(() => Visit(Gen9, true));
    [Fact, Trait("Suite", "EditingGen9ZA")] public Task EditGen9ZA() => Ux.Run(() => Visit(Gen9ZA, true));

    private static SaveFile Make(GameVersion v) => v == X ? ScreenTests.LoadXY() : SampleSaves.Make(v);

    /// <summary>
    /// HEXIFY_FUZZ="all" or "E,HG": fills sample saves with random bytes (the way a damaged or hacked save can look),
    /// opens every tool on them without editing, and lists what failed in artifacts/fuzz-*.txt.
    /// </summary>
    [Fact, Trait("Suite", "Fuzz")]
    public Task Fuzz() => Ux.Run(async () =>
    {
        if (Environment.GetEnvironmentVariable("HEXIFY_FUZZ") is not { Length: > 0 } spec)
            return;
        var games = spec == "all" ? All : [.. spec.Split(',').Select(Enum.Parse<GameVersion>)];
        var lines = new List<string>();
        bool preserveStructure = Environment.GetEnvironmentVariable("HEXIFY_FUZZ_PAYLOAD") == "1";
        var errors = new List<Exception>();
        void Seen(Exception e) => errors.Add(e);
        Errors.Reported += Seen;
        Dialogs.AutoAnswer = (_, _) => 0;
        try
        {
            foreach (var game in games)
            {
                for (int seed = 1; seed <= 3; seed++)
                {
                    SaveFile sav;
                    try
                    {
                        sav = Make(game);
                        Scramble(sav, seed, preserveStructure);
                        // Opened from its bytes, the way a damaged file is.
                        if (sav is not (ISCBlockArray or SAV3 or SAV_STADIUM or SAV3RSBox or SAV4BR or SAV3XD or SAV3Colosseum))
                            sav = JourneyTests.Load(sav.GetType(), sav.Data.ToArray(), sav);
                    }
                    catch (Exception ex)
                    {
                        lines.Add($"OPEN\t{game}\t-\tseed {seed}\t{Short(ex)}");
                        continue;
                    }
                    foreach (var tool in EditorRegistry.All.Where(t => Wanted(game, t)))
                    {
                        bool available;
                        try { available = tool.Available(sav); }
                        catch (Exception ex) { lines.Add($"AVAILABLE\t{game}\t{tool.Id}\tseed {seed}\t{Short(ex)}"); continue; }
                        if (!available)
                            continue;
                        Session.Reset();
                        App.Startup([]);
                        try { Session.Current.Open(sav); }
                        catch (Exception ex) { lines.Add($"OPEN\t{game}\t-\tseed {seed}\t{Short(ex)}"); break; }
                        sav.State.Edited = false;
                        SaveSnapshot before;
                        try { before = SaveSnapshot.Take(sav); }
                        catch (Exception ex) { lines.Add($"SNAPSHOT\t{game}\t-\tseed {seed}\t{Short(ex)}"); break; }
                        errors.Clear();
                        Window? window = null;
                        try
                        {
                            var page = new ToolPage(tool);
                            window = Ux.Show(new ContentControl { Content = page }, 1300, 850);
                            await Ux.Settle(1);
                            foreach (var strip in page.GetVisualDescendants().OfType<TabStrip>().Where(t => t.IsEffectivelyVisible).ToList())
                            {
                                for (int i = 0; i < strip.ItemCount; i++) { strip.SelectedIndex = i; await Ux.Settle(1); }
                            }
                            Session.Current.FlushPage?.Invoke();
                        }
                        catch (Exception ex) { errors.Add(ex); }
                        finally
                        {
                            Session.Current.FlushPage = null;
                            window?.Close();
                        }
                        foreach (var ex in errors.DistinctBy(e => e.GetType().Name + e.Message))
                            lines.Add($"ERROR\t{game}\t{tool.Id}\tseed {seed}\t{Short(ex)}");
                        if (before.Differs(sav))
                            lines.Add($"CHANGED\t{game}\t{tool.Id}\tseed {seed}\tlooking changed the save");
                    }
                }
            }
        }
        finally
        {
            Errors.Reported -= Seen;
            Dialogs.AutoAnswer = null;
            ((List<Exception>)typeof(Ux).GetField("Caught", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!).Clear();
        }
        var file = Path.Combine(Ux.Root, "artifacts", $"fuzz-{(preserveStructure ? "payload-" : "")}{spec.Replace(',', '-')}.txt");
        File.WriteAllLines(file, lines);
        TestContext.Current.SendDiagnosticMessage($"{lines.Count} problems: {file}");
    });

    /// <summary>Random bytes everywhere a game keeps its data, leaving the save's own structure alone.</summary>
    private static void Scramble(SaveFile sav, int seed, bool preserveStructure)
    {
        var rng = new Random(seed);
        if (sav is ISCBlockArray blocks)
        {
            foreach (var b in blocks.Accessor.BlockInfo)
            {
                if (b.Type is SCTypeCode.Object or SCTypeCode.Array)
                    rng.NextBytes(b.Data);
            }
            return;
        }
        if (sav is SAV3 s3)
        {
            // The file's sectors stay readable; the game's data inside them gets random bytes.
            rng.NextBytes(s3.Small);
            rng.NextBytes(s3.Large);
            rng.NextBytes(s3.Storage);
            return;
        }
        // A second pass can keep the structural fields that prevent some randomized
        // files from reaching any tools. Keep the original whole-file pass separate.
        if (preserveStructure && sav is SAV3XD)
        {
            rng.NextBytes(sav.Data[0xA8..]); // leave the sub-block directory intact
            return;
        }
        if (preserveStructure && sav is SAV3RSBox)
        {
            var raw = new byte[sav.SIZE_BOXSLOT];
            for (int i = 0; i < sav.SlotCount; i++)
            {
                rng.NextBytes(raw);
                sav.SetBoxSlotRaw(raw, i);
            }
            return;
        }
        rng.NextBytes(sav.Data);
        if (!preserveStructure) return;
        if (sav is SAV7 seven)
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(seven.Zukan.Data, 0x2F120F17);
        if (sav is SAV7b letsGo)
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(letsGo.Blocks.Zukan.Data, 0x2F120F17);
        if (sav is SAV8BS bd)
            bd.MyStatus.ROMCode = 0;
    }

    /// <summary>
    /// HEXIFY_BUTTON_REPORT="all" or "E,HG": clicks each action button of every tool on its own, on a fresh save,
    /// and lists the ones that changed nothing in artifacts/button-effects.txt, to find buttons that quietly fail.
    /// </summary>
    [Fact, Trait("Suite", "ButtonEffects")]
    public Task ButtonEffects() => Ux.Run(async () =>
    {
        if (Environment.GetEnvironmentVariable("HEXIFY_BUTTON_REPORT") is not { Length: > 0 } spec)
            return;
        var games = spec == "all" ? All : [.. spec.Split(',').Select(Enum.Parse<GameVersion>)];
        var skip = new System.Text.RegularExpressions.Regex("^(Import|Export|Copy|Play|Open|Show|Save|Revert|Remove|Delete|Move|Clear|Reset|Report|Read|Filter|Search|Close|Cancel)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var lines = new List<string>();
        Dialogs.AutoAnswer = (_, _) => 0;
        try
        {
            foreach (var game in games)
            {
                foreach (var tool in EditorRegistry.All.Where(t => Wanted(game, t)))
                {
                    if (!tool.Available(Make(game)) || tool.Id == "blocks")
                        continue;
                    int tabs = 1;
                    for (int t = 0; t < tabs; t++)
                    {
                    List<string>? labels = null;
                    for (int k = 0; labels is null || k < labels.Count; k++)
                    {
                        var sav = Make(game);
                        Session.Reset();
                        App.Startup([]);
                        Session.Current.Open(sav);
                        sav.State.Edited = false;
                        var page = new ToolPage(tool);
                        var window = Ux.Show(new ContentControl { Content = page }, 1300, 850);
                        await Ux.Settle(1);
                        try
                        {
                            // Each tab of the page in turn.
                            if (page.GetVisualDescendants().OfType<TabStrip>().FirstOrDefault(x => x.IsEffectivelyVisible) is { } strip)
                            {
                                tabs = strip.ItemCount;
                                strip.SelectedIndex = t;
                                await Ux.Settle(1);
                            }
                            else if (t > 0)
                            {
                                labels = [];
                                continue;
                            }
                            var buttons = page.GetVisualDescendants().OfType<Button>().Where(b => b is not (Picker or ToggleButton) && b.TemplatedParent is null && b.IsEffectivelyVisible && b.IsEffectivelyEnabled).ToList();
                            static string Label(Button b) => AutomationProperties.GetName(b) is { Length: > 0 } n ? n : b.Content as string ?? ToolTip.GetTip(b) as string ?? b.GetType().Name;
                            labels ??= [.. buttons.Select(Label)];
                            if (labels.Count == 0 || k >= buttons.Count || Label(buttons[k]) != labels[k] || skip.IsMatch(labels[k]))
                                continue;
                            var before = SaveSnapshot.Take(sav);
                            try
                            {
                                buttons[k].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                await Ux.Settle(2);
                            }
                            catch (Exception ex)
                            {
                                lines.Add($"ERROR    \t{game}\t{tool.Id}\t{labels[k]}\ttab {t + 1}\t{Short(ex)}");
                                continue;
                            }
                            Dialogs.CloseAll();
                            lines.Add($"{(before.Differs(sav) ? "changed  " : "NO CHANGE")}\t{game}\t{tool.Id}\t{labels[k]}\ttab {t + 1}");
                        }
                        finally
                        {
                            Session.Current.FlushPage = null;
                            window.Close();
                        }
                    }
                    }
                }
            }
        }
        finally { Dialogs.AutoAnswer = null; }
        var file = Path.Combine(Ux.Root, "artifacts", $"button-effects-{spec.Replace(',', '-')}.txt");
        File.WriteAllLines(file, lines.OrderBy(l => l.StartsWith("ERROR", StringComparison.Ordinal) ? 0 : l.StartsWith("NO", StringComparison.Ordinal) ? 1 : 2));
        TestContext.Current.SendDiagnosticMessage($"{lines.Count(l => l.StartsWith("NO", StringComparison.Ordinal))} of {lines.Count} buttons changed nothing: {file}");
    });

    /// <summary>HEXIFY_ONLY limits a run while working on one tool, e.g. "X:trainer" or ":bag".</summary>
    private static bool Wanted(GameVersion v, ToolInfo t)
    {
        if (Environment.GetEnvironmentVariable("HEXIFY_ONLY") is not { Length: > 0 } only)
            return true;
        var parts = only.Split(':');
        return (parts[0].Length == 0 || parts[0] == v.ToString()) && (parts.Length < 2 || parts[1].Length == 0 || t.Id == parts[1]);
    }

    private static async Task Visit(GameVersion[] games, bool edit, string language = "en")
    {
        var problems = new List<string>();
        var timings = new List<(string Where, long Ms)>();
        int pages = 0, touched = 0;
        foreach (var game in games)
        {
            foreach (var tool in EditorRegistry.All.Where(t => Wanted(game, t)))
            {
                var sav = Make(game);
                if (!tool.Available(sav))
                    continue;
                var where = language == "en" ? $"{game} · {tool.Id}" : $"{game} · {tool.Id} ({language})";
                try
                {
                    Session.Reset();
                    App.Startup([]);
                    Dialogs.AutoAnswer = (_, _) => 0;
                    Session.Current.Open(sav);
                    if (language != "en")
                        Session.Current.SetLanguage(language);
                    sav.State.Edited = false;
                    var before = SaveSnapshot.Take(sav);
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var page = new ToolPage(tool);
                    var window = Ux.Show(new ContentControl { Content = page, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Stretch }, 1300, 850);
                    await Ux.Settle(1);
                    if (!edit)
                        timings.Add((where, clock.ElapsedMilliseconds));
                    pages++;
                    foreach (var icon in window.GetVisualDescendants().OfType<Icon>().Where(i => !Icon.Exists(i.NameKey)))
                        problems.Add($"{where}: no icon called '{icon.NameKey}'");
                    if (edit)
                        touched += await Poke(window, page, sav, before, where, problems, tool);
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
                finally
                {
                    if (language != "en")
                        Session.Current.SetLanguage("en");
                }
            }
        }
        TestContext.Current.SendDiagnosticMessage($"{pages} pages, {touched} controls");
        if (timings.Count != 0)
        {
            // The slowest pages to open, for spotting tools that need to load less up front.
            var report = string.Join('\n', timings.OrderByDescending(t => t.Ms).Take(12).Select(t => $"{t.Ms,6} ms  {t.Where}"));
            File.WriteAllText(Path.Combine(Ux.Shots, "..", $"slow-pages-{language}-{string.Join("", games.Take(2))}.txt"), report);
        }
        Assert.True(problems.Count == 0, $"{pages} pages, {touched} controls, {problems.Count} problems\n" + string.Join('\n', problems.Distinct().Take(60)));
        Assert.True(pages > 0);
    }

    /// <summary>
    /// Builds the page twice, once from the edited save and once from that save written to a file and opened again.
    /// Every field must show the same thing, or an edit didn't make it into the file.
    /// </summary>
    private static async Task CheckSavedFileShowsTheSame(SaveFile sav, ToolInfo tool, string where, List<string> problems)
    {
        if (sav is SAV3RSBox)
            return; // the engine's blank Pokémon Box save has no storage blocks, so nothing in it can be saved (the app never saves blank saves)
        var data = sav.Clone().Write().ToArray();
        if (!SaveUtil.TryGetSaveFile(data, out var again) || again.GetType() != sav.GetType())
            return;
        var session = Session.Current;
        try
        {
            var mine = await Fields(tool);
            if (sav is SAV4BR br && again is SAV4BR other)
                other.CurrentSlot = br.CurrentSlot; // a reopened file starts on the first player
            Session.Reset();
            Session.Current.Open(again);
            var saved = await Fields(tool);
            int n = Math.Min(mine.Count, saved.Count);
            for (int i = 0; i < n; i++)
            {
                if (mine[i] == saved[i])
                    continue;
                problems.Add($"{where}: after saving, '{mine[i]}' reads back as '{saved[i]}'");
                break;
            }
            if (mine.Count != saved.Count)
                problems.Add($"{where}: after saving, the page shows {saved.Count} fields instead of {mine.Count}");
        }
        finally
        {
            typeof(Session).GetProperty(nameof(Session.Current))!.GetSetMethod(true)!.Invoke(null, [session]);
        }
    }

    /// <summary>What a freshly built page shows in its fields, in order.</summary>
    private static async Task<List<string>> Fields(ToolInfo tool)
    {
        var page = new ToolPage(tool);
        var window = Ux.Show(new ContentControl { Content = page, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Stretch }, 1300, 850);
        await Ux.Settle(1);
        var result = new List<string>();
        // Controls marked "view" only choose what is shown, so they aren't part of the save.
        foreach (var c in page.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled && !c.Classes.Contains("view")))
        {
            var name = AutomationProperties.GetName(c) ?? c.GetType().Name;
            string? value = c switch
            {
                NumberBox n => n.Text,
                TextBox { PlaceholderText: null } t => t.Text,
                Picker p => p.Value.ToString(),
                CheckBox k => k.IsChecked?.ToString(),
                Switch sw => sw.IsChecked?.ToString(),
                CalendarDatePicker d => d.SelectedDate?.ToString("yyyy-MM-dd"),
                _ => null,
            };
            if (value is not null || c is TextBox { PlaceholderText: null })
                result.Add($"{name} = {value}");
        }
        page.Leaving();
        window.Close();
        return result;
    }

    private static string Short(Exception ex)
    {
        while (ex is TargetInvocationException && ex.InnerException is { } inner) ex = inner;
        var at = ex.StackTrace?.Split('\n').Where(l => l.Contains("Hexify") && !l.Contains("Form.") && !l.Contains("EditorTests")).Take(2).Select(l => l.Trim());
        return $"{ex.GetType().Name}: {ex.Message.ReplaceLineEndings(" ")} {string.Join(" < ", at ?? [])}";
    }

    private static async Task<int> Poke(Window window, ToolPage page, SaveFile sav, SaveSnapshot before, string where, List<string> problems, ToolInfo tool)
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
            // Every tab and a few entries of every list, so hidden parts of a page get used too.
            await Visit();
            foreach (var strip in page.GetVisualDescendants().OfType<TabStrip>().Where(t => t.IsEffectivelyVisible).ToList())
            {
                for (int i = 0; i < strip.ItemCount && TopLevel.GetTopLevel(strip) is not null; i++)
                {
                    strip.SelectedIndex = i;
                    await Ux.Settle(1);
                    await Visit();
                }
            }
            foreach (var list in page.GetVisualDescendants().OfType<ListBox>().Where(l => l.IsEffectivelyVisible && l.ItemCount > 1).Take(3).ToList())
            {
                foreach (var i in new[] { list.ItemCount - 1, list.ItemCount / 2 }.Distinct())
                {
                    if (TopLevel.GetTopLevel(list) is null)
                        break;
                    list.SelectedIndex = i;
                    await Ux.Settle(1);
                    await Visit();
                }
            }
            foreach (var m in menus.ToList())
            {
                foreach (var i in Flatten(m.Items).Where(i => i.IsEnabled && i.Items.Count == 0))
                    Try(i, $"menu item {i.Header}", () => i.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
                m.Hide();
            }
            await Ux.Settle(2);
            Dialogs.CloseAll();
            Verify("after using menus");

            Session.Current.FlushPage?.Invoke();
            await CheckSavedFileShowsTheSame(sav, tool, where, problems);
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

        // Values first, then buttons. Detail views can rebuild while this runs, so skip anything no longer on screen.
        async Task Visit()
        {
            foreach (var c in page.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled).ToList())
            {
                if (TopLevel.GetTopLevel(c) is null || !c.IsEffectivelyVisible)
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
                    case Switch sw:
                        Try(sw, "switch", () => sw.IsChecked = sw.IsChecked != true);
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
                if (TopLevel.GetTopLevel(b) is null || !b.IsEffectivelyVisible)
                    continue;
                Try(b, "click", () => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            }
            await Ux.Settle(2);
            Dialogs.CloseAll();
            Verify("after using buttons");
        }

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
                    // Saving the file, opening it and saving it again must give the same bytes; otherwise an edit is lost or changed on the way.
                    else if (!again.Write().Span.SequenceEqual(data.Span))
                        problems.Add($"{where}: the saved file changes when it is opened and saved again {when}");
                }
            }
            catch (Exception ex) { problems.Add($"{where}: can't write the save {when} → {Short(ex)}"); }
        }
    }
}
