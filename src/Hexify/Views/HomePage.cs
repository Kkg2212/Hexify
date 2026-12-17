using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Editors;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views;

/// <summary>Start screen when nothing is open, overview of the save otherwise.</summary>
public sealed class HomePage : AppPage
{
    private static Session S => Session.Current;
    public override string Title => S.HasRealSave ? "Overview" : "Welcome to Hexify";
    public override bool ShowsEntity => S.HasRealSave;

    public HomePage()
    {
        Build();
        AttachedToVisualTree += (_, _) => { S.Reloaded += Build; S.SlotsChanged += OnSlots; };
        DetachedFromVisualTree += (_, _) => { S.Reloaded -= Build; S.SlotsChanged -= OnSlots; };
    }

    private void OnSlots(IReadOnlyList<ISlotInfo> a, SlotTouchType b) => Build();
    private void Build() => Content = Ui.Scroll((S.HasRealSave ? Overview() : Start()).Pad(20, 6, 20, 24));

    // Start screen
    private static Control Start()
    {
        var drop = new Border
        {
            CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1.5), Padding = new Thickness(28, 34),
            Child = Ui.V(12, Ui.Ico("folder-open", 36).Center().Res(Icon.ForegroundProperty, "AccentText"), Ui.Txt("Drop a save file here", "h2").Center(),
                new TextBlock { Text = "Any Pokémon game from Red and Blue to Legends: Z-A. Pokémon files, box data and gifts work too.", TextAlignment = TextAlignment.Center, MaxWidth = 440 }.Cls("muted wrap").Center(),
                Ui.Hz(8, Ui.Btn("Open file", () => _ = Files.OpenDialog(), "folder-open", "primary").Id("start-open"), Ui.Btn("Find saves on this computer", () => _ = FindSaves(), "search")).Center().Pad(0, 6, 0, 0)),
        }.Res(Border.BackgroundProperty, "Surface").Res(Border.BorderBrushProperty, "LineStrong");

        var recent = S.Settings.Startup.RecentlyLoaded.Where(File.Exists).Take(8).ToList();
        var recents = Ui.Section("Recent files", recent.Count == 0 ? [Ui.Txt("Files you open will be listed here.", "muted")] : recent.Select(p =>
        {
            var info = new FileInfo(p);
            var b = new Button { Content = Ui.Row("Auto,*,Auto", 10, Ui.Ico("save", 16).Res(Icon.ForegroundProperty, "Faint"), Ui.V(1, Ui.Txt(info.Name, "strong"), Ui.Txt(info.DirectoryName, "faint small").Also(t => t.TextTrimming = TextTrimming.PrefixCharacterEllipsis)), Ui.Txt(info.LastWriteTime.ToString("d MMM yyyy, HH:mm"), "muted small")) }.Cls("nav");
            b.Height = 46;
            b.Click += (_, _) => _ = Files.OpenPath(p);
            return (Control)b.Tip(p);
        }));

        var games = GameInfo.Sources.VersionDataSource.Where(v => ((GameVersion)v.Value).IsValidSavedVersion()).ToList();
        var pick = new Picker { Items = games, Value = (int)S.Settings.Startup.DefaultSaveVersion, Width = 220 };
        var blank = Ui.Section("Make Pokémon without a save", Ui.Txt("Start from an empty save of any game, then export Pokémon as files or Showdown sets.", "muted wrap"),
            Ui.Hz(8, pick, Ui.Btn("Start", () => _ = Files.NewBlank((GameVersion)pick.Value), "sparkles").Id("start-blank")));
        return Ui.V(16, drop, recents, blank).Also(p => p.MaxWidth = 860);
    }

    private static async Task FindSaves()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        Dialogs.Toast("Looking for save files…", "search");
        var found = await Task.Run(() =>
        {
            // Emulator folders first, then memory cards and the usual backup locations that PKHeX knows.
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] roots = [.. new[] { "Library/Application Support/Citra", "Library/Application Support/Azahar", "Library/Application Support/Lime3DS", ".local/share/citra-emu", ".local/share/azahar-emu", "AppData/Roaming/Citra", "AppData/Roaming/Azahar", "Library/Application Support/Ryujinx", "Library/Application Support/melonDS", "Library/Application Support/OpenEmu" }
                .Select(p => Path.Combine(home, p)).Where(Directory.Exists), .. S.Settings.Backup.OtherBackupPaths.Where(Directory.Exists)];
            var list = new List<SaveFile>();
            try
            {
                foreach (var root in roots)
                {
                    if (!SaveUtil.GetSavesFromFolder(root, true, cts.Token, out var paths))
                        continue;
                    foreach (var p in paths.Take(60))
                    {
                        if (SaveUtil.TryGetSaveFile(p, out var sav)) { sav.Metadata.SetExtraInfo(p); list.Add(sav); }
                    }
                }
                list.AddRange(SaveFinder.DetectSaveFiles(cts.Token).Take(20));
            }
            catch (OperationCanceledException) { }
            return list.DistinctBy(s => s.Metadata.FilePath).ToList();
        });
        if (found.Count == 0)
        {
            await Dialogs.Alert("No saves found", "Hexify looked in the usual emulator folders and memory cards. Use Open file, or drop the save onto the window.");
            return;
        }
        var i = await Dialogs.Pick("Open which save?", $"Found {found.Count}.", [.. found.Select(s => $"{s.OT} · {Loc.Game(s.Version)} · {s.PlayTimeString}   {s.Metadata.FilePath}")]);
        if (i >= 0)
            await Files.OpenPath(found[i].Metadata.FilePath!);
    }

    // Overview
    private static Control Overview()
    {
        var sav = S.Sav;
        var facts = new List<(string, string)>();
        facts.Add(("Trainer ID", S.Settings.Privacy.HideSecretDetails ? "Hidden" : sav.Generation >= 3 ? $"{sav.DisplayTID.ToString(sav.TrainerIDDisplayFormat is TrainerIDFormat.SixDigit ? "D6" : "D5")}   secret {sav.DisplaySID.ToString(sav.TrainerIDDisplayFormat is TrainerIDFormat.SixDigit ? "D4" : "D5")}" : $"{sav.TID16:D5}"));
        if (sav.Language > 0)
            facts.Add(("Language", GameInfo.LanguageDataSource(sav.Generation, sav.Context).FirstOrDefault(l => l.Value == sav.Language)?.Text ?? "—"));
        facts.Add(("Play time", sav.PlayTimeString.Replace('ː', ':')));
        if (sav.HasParty || sav is SAV7b)
            facts.Add(("Money", $"{sav.Money:N0}"));
        if (sav is SAV6 s6)
            facts.Add(("Last saved", s6.Played.LastSavedTime.Replace('ː', ':')));

        var avatar = new Border { Width = 92, Height = 92, CornerRadius = new CornerRadius(14), ClipToBounds = true, Child = (Control?)(Sprite.Trainer(sav) is { } img ? Ui.Img(img, 84, 84) : Ui.Ico("user", 40).Center()) }.Res(Border.BackgroundProperty, "Field");
        var title = Ui.V(4, Ui.Txt(sav.OT, "h1"), Ui.Hz(8, Ui.Chip(Loc.Game(sav.Version), "accent"), Ui.Txt($"Generation {sav.Generation}", "muted"), sav is ISaveFileRevision { SaveRevisionString: { Length: > 0 } r } ? Ui.Txt(r.Trim('-', ' '), "muted") : null));
        var details = Ui.Cols(3, 14, facts.Select(f => (Control)Ui.V(2, Ui.Txt(f.Item1, "faint small"), Ui.Txt(f.Item2, "strong num"))));
        var trainer = Ui.Card(Ui.Row("Auto,*", 16, avatar, Ui.V(14, title, details)));

        // Health of the file
        var ok = sav.ChecksumsValid;
        var health = Ui.Section("Save file",
            Ui.Hz(8, Ui.Ico(ok ? "shield-check" : "shield-alert", 18).Res(Icon.ForegroundProperty, ok ? "Ok" : "Bad"), Ui.Txt(ok ? "Every checksum is correct" : "Some checksums are wrong", "strong")),
            Ui.Txt(S.Settings.Privacy.HideSAVDetails ? "" : sav.Metadata.FilePath, "muted small wrap"),
            Ui.Wrap(8, Ui.Btn("Check every Pokémon", () => _ = CheckAll(), "shield-check", "small").Id("check-all"), Ui.Btn("Show in folder", () => Shell.Reveal(sav.Metadata.FilePath), "folder", "small"), Ui.Btn("Backups", () => Shell.Reveal(S.Settings.LocalResources.GetBackupPath()), "archive", "small")));

        // Pokédex and boxes
        var bars = new List<Control?>();
        if (sav.HasPokeDex)
        {
            bars.Add(Bar("Pokédex caught", sav.CaughtCount, sav.MaxSpeciesID));
            bars.Add(Bar("Pokédex seen", sav.SeenCount, sav.MaxSpeciesID));
        }
        if (sav.HasBox)
        {
            var all = sav.BoxData;
            bars.Add(Bar("Box space used", all.Count(p => p.Species != 0), sav.SlotCount));
            var shiny = all.Count(p => p.Species != 0 && p.IsShiny) + (sav.HasParty ? sav.PartyData.Count(p => p.IsShiny) : 0);
            bars.Add(Ui.Hz(6, Ui.Ico("sparkles", 14).Also(i => i.Foreground = Brushes.Goldenrod), Ui.Txt(shiny == 1 ? "1 shiny Pokémon" : $"{shiny:N0} shiny Pokémon", "muted")));
        }
        var progress = Ui.Section("Collection", bars);

        Control? party = null;
        if (sav is { HasParty: true, PartyCount: > 0 })
        {
            var view = new BoxView();
            view.ShowSlots([.. Enumerable.Range(0, 6).Select(i => ((ISlotInfo)new SlotInfoParty(i), (string?)null))], 6, 118);
            party = Ui.Section(Loc.T("Main.Tab_PartyBattle", "Party"), view);
        }

        var tools = EditorRegistry.For(sav).Take(12).Select(t => (Control)Tile(t)).ToList();
        var quick = tools.Count == 0 ? null : Ui.V(10, Ui.Row("*,Auto", 8, Ui.Txt("Tools for this game", "h3"), Ui.Btn("All tools", () => Files.GoTo("tools"), null, "link")), Ui.Cols(3, 10, tools));
        return Ui.V(16, trainer, party, Ui.Cols(2, 16, health, progress), quick).Also(p => p.MaxWidth = 1000);
    }

    public static Button Tile(ToolInfo t)
    {
        var b = new Button { Content = Ui.Row("Auto,*", 12, Ui.Ico(t.Icon, 20).Res(Icon.ForegroundProperty, "AccentText"), Ui.V(2, Ui.Txt(t.DisplayTitle, "strong"), Ui.Txt(t.About, "faint small wrap"))) }.Cls("tile").Named(t.DisplayTitle).Id($"tool-{t.Id}");
        b.Click += (_, _) => Files.GoTo("tool:" + t.Id);
        return b;
    }

    private static Control Bar(string label, int value, int max)
        => Ui.V(5, Ui.Row("*,Auto", 8, Ui.Txt(label, "muted"), Ui.Txt($"{value:N0} of {max:N0}", "strong num small")), new ProgressBar { Minimum = 0, Maximum = Math.Max(1, max), Value = value, Height = 6, MinHeight = 6 });

    /// <summary>PKHeX's "Verify All Pokémon": legality of each one plus duplicates and trainer mismatches.</summary>
    public static async Task CheckAll()
    {
        var sav = S.Sav;
        Dialogs.Toast("Checking every Pokémon…", "shield-check");
        var (report, bad, total) = await Task.Run(() =>
        {
            var bulk = new PKHeX.Core.Bulk.BulkAnalysis(sav, S.Settings.Legality.Bulk);
            return (bulk.Valid ? "" : bulk.Report(LegalityLocalizationSet.GetLocalization(Loc.Language)), bulk.AllAnalysis.Count(a => !a.Valid), bulk.AllData.Count);
        });
        if (report.Length == 0 && bad == 0)
        {
            await Dialogs.Alert("Everything looks legal", $"{total:N0} Pokémon were checked, including for duplicates.");
            return;
        }
        var lines = new List<string>();
        var cache = new List<SlotCache>();
        SlotInfoLoader.AddFromSaveFile(sav, cache);
        foreach (var c in cache.Where(c => c.Entity.Species != 0))
        {
            var la = new LegalityAnalysis(c.Entity, sav.Personal, c.Source.Type);
            if (!la.Valid)
                lines.Add($"{S.Describe(c.Source)}: {GameInfo.Strings.Species[c.Entity.Species]}\n{la.Report(Loc.Language)}\n");
        }
        var text = string.Join('\n', lines) + (report.Length == 0 ? "" : "\n" + report);
        if (await Dialogs.Ask(bad == 1 ? "1 Pokémon isn't legal" : $"{bad:N0} of {total:N0} Pokémon aren't legal", "", ["Copy report", "Close"], 1, details: text) == 0)
            await Files.Copy(text, "Report copied");
    }
}
