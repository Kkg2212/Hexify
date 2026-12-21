using Avalonia;
using Avalonia.Controls;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Hexify.Editors.Common;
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
    public override string Title => S.HasRealSave ? "Overview" : "Open a save";
    public override bool ShowsEntity => S.HasRealSave;

    private bool _pending;
    private BoxView? _team;

    public HomePage()
    {
        Build();
        AttachedToVisualTree += (_, _) =>
        {
            S.Reloaded += Build;
            S.SlotsChanged += OnSlots;
            S.Touched += RefreshStatus;
            if (SlotActions.Editor is Entity.EntityEditor ed) ed.TargetChanged += UpdateSelection;
        };
        DetachedFromVisualTree += (_, _) =>
        {
            S.Reloaded -= Build;
            S.SlotsChanged -= OnSlots;
            S.Touched -= RefreshStatus;
            if (SlotActions.Editor is Entity.EntityEditor ed) ed.TargetChanged -= UpdateSelection;
        };
    }

    private void UpdateSelection() => _team?.UpdateSelection();

    private void RefreshStatus()
    {
        if (S.HasRealSave && _pending != S.Sav.State.Edited) Build();
    }

    private void OnSlots(IReadOnlyList<ISlotInfo> a, SlotTouchType b) => Build();
    private void Build()
    {
        _pending = S.HasRealSave && S.Sav.State.Edited;
        _team = null;
        var first = Content is null;
        var offset = (Content as ScrollViewer)?.Offset ?? default;
        var content = (S.HasRealSave ? Overview() : Start()).Pad(24, 8, 24, 32);
        var scroll = Ui.Scroll(content);
        Content = scroll;
        if (!first) Dispatcher.UIThread.Post(() => scroll.Offset = offset, DispatcherPriority.Loaded);
        else Reveal(content);
    }

    private static void Reveal(Control content)
    {
        if (S.Settings.Appearance.ReduceMotion) return;
        content.Opacity = 0.6;
        content.RenderTransform = TransformOperations.Parse("translateY(8px)");
        content.Transitions = new Transitions
        {
            new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = new CubicEaseOut() },
            new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(280), Easing = new CubicEaseOut() },
        };
        content.Loaded += (_, _) =>
        {
            content.Opacity = 1;
            content.RenderTransform = TransformOperations.Parse("translateY(0px)");
        };
    }

    // Start screen
    private static Control Start()
    {
        var intro = Ui.V(16,
            Ui.Txt("Drop a save, Pokémon, box or gift file onto this window. Hexify opens saves from Pokémon Red and Blue to Legends: Z-A.", "muted wrap").Also(t => { t.FontSize = 15; t.MaxWidth = 620; t.HorizontalAlignment = HorizontalAlignment.Left; }),
            Ui.Wrap(8, Ui.Btn("Open file…", () => Files.OpenDialog().Forget(), null, "primary").Id("start-open"),
                Ui.Btn("Find saves", () => FindSaves().Forget()).Id("start-find").Tip("Looks in the folders of Citra, Azahar, Lime3DS, Ryujinx, melonDS and OpenEmu, and on memory cards")));

        var recent = S.Settings.Startup.RecentlyLoaded.Where(File.Exists).Take(8).ToList();
        var recents = Ui.Section("Recent files", recent.Count == 0 ? [Ui.Txt("No recent files", "muted")] : recent.Select(p =>
        {
            var info = new FileInfo(p);
            var b = new Button { Content = Ui.Row("*,Auto", 12, Ui.V(2, Ui.Txt(info.Name, "strong"), Ui.Txt(info.DirectoryName, "faint small").Also(t => t.TextTrimming = TextTrimming.PrefixCharacterEllipsis)), Ui.Txt(info.LastWriteTime.ToString("d MMM yyyy, HH:mm"), "muted small num")) }.Cls("row").Named(info.Name);
            b.Click += (_, _) => Files.OpenPath(p).Forget();
            return (Control)b.Tip(p);
        }));

        var games = GameInfo.Sources.VersionDataSource.Where(v => ((GameVersion)v.Value).IsValidSavedVersion())
            .Select(v => new ComboItem(Loc.Game((GameVersion)v.Value), v.Value)).ToList();
        var pick = new Picker { Items = games, Value = (int)S.Settings.Startup.DefaultSaveVersion, Width = 240 };
        var blank = Ui.Section("Start without a save", Ui.Txt("Creates an empty save for the game you choose. Export Pokémon from it as files or Showdown sets.", "muted wrap"),
            Ui.Hz(8, pick, Ui.Btn("Create empty save", () => Files.NewBlank((GameVersion)pick.Value).Forget()).Id("start-blank")));
        return Ui.V(32, intro, AdaptiveGrid.Create(424, 2, [recents, blank], 32)).MaxW(1160).Left();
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
                        if (SaveUtil.TryGetSaveFile(p, out var sav)) { Files.SetPath(sav, p); list.Add(sav); }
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
    private Control Overview()
    {
        var sav = S.Sav;
        var party = sav.HasParty ? sav.PartyData.ToArray() : [];
        int shiny = party.Count(p => p.Species != 0 && p.IsShiny), stored = 0;
        if (sav.HasBox)
        {
            foreach (var p in sav.BoxData)
            {
                if (p.Species == 0) continue;
                stored++;
                if (p.IsShiny) shiny++;
            }
        }

        // Pokédex, boxes and the file: three different things, side by side as plain figures.
        var facts = new List<Control>();
        if (sav.HasPokeDex)
        {
            var ids = Enumerable.Range(1, sav.MaxSpeciesID).Select(i => (ushort)i).Where(i => DexEditor.Includes(sav, i)).ToArray();
            var caught = ids.Count(sav.GetCaught);
            var seen = ids.Count(sav.GetSeen);
            facts.Add(Stat("Pokédex", "tool:pokedex", caught, $"of {ids.Length:N0} caught", caught, ids.Length,
                caught == ids.Length ? $"{seen:N0} seen · every entry caught" : $"{seen:N0} seen · {ids.Length - caught:N0} left to catch").Id("overview-dex"));
        }
        if (sav.HasBox)
            facts.Add(Stat("Boxes", "boxes", stored, $"of {sav.SlotCount:N0} slots used", stored, sav.SlotCount,
                $"{sav.BoxCount} boxes{(shiny > 0 ? $" · {shiny:N0} shiny" : "")}").Id("overview-boxes"));
        facts.Add(SaveFacts(sav));

        Control? team = null;
        if (sav.HasParty)
        {
            var view = _team = new BoxView();
            var slots = Enumerable.Range(0, 6).Select(i =>
            {
                string? caption = null;
                if (i < party.Length && party[i] is { Species: > 0 } pk && pk.Species < GameInfo.Strings.Species.Count)
                    caption = pk.IsEgg ? "Egg" : $"{GameInfo.Strings.Species[pk.Species]} · Lv {pk.CurrentLevel}";
                return ((ISlotInfo)new SlotInfoParty(i), caption);
            }).ToList();
            view.ShowSlots(slots, 6, 240);
            var members = party.Where(p => p.Species != 0 && !p.IsEgg).ToArray();
            var levels = members.Select(p => (int)p.CurrentLevel).ToArray();
            var health = members.Where(p => p.Stat_HPMax > 0).ToArray();
            int fainted = health.Count(p => p.Stat_HPCurrent == 0);
            int conditions = health.Count(p => p.Stat_HPCurrent > 0 && p.Status_Condition != 0);
            // Only what needs attention gets a mark: nothing is shown while everyone is healthy.
            var trouble = fainted == 0 && conditions == 0 ? null : Ui.Wrap(8,
                fainted > 0 ? Ui.Chip($"{fainted} fainted", "warn") : null,
                conditions > 0 ? Ui.Chip(conditions == 1 ? "1 with a status condition" : $"{conditions} with a status condition", "warn") : null).Id("party-trouble");
            var hp = health.Length == 0 ? "" : $" · HP {health.Sum(p => (int)p.Stat_HPCurrent):N0} of {health.Sum(p => (int)p.Stat_HPMax):N0}";
            var summary = levels.Length == 0 ? "Empty. Select a slot to add a Pokémon" : $"{sav.PartyCount} of 6 · average level {levels.Average():0.#}{hp}";
            team = Ui.SectionWith("Party", Ui.Btn(sav.HasBox ? "Open boxes" : "Edit party", () => Files.GoTo("boxes"), null, "link").Id("open-boxes"),
                Ui.Row("Auto,*", 12, Ui.Txt(summary, "muted num").Id("party-summary"), trouble?.Left()).Pad(0, -6, 0, 0), view);
        }
        var tools = EditorRegistry.For(sav).Take(12).Select(t => (Control)ToolRow(t)).ToList();
        var quick = tools.Count == 0 ? null : Ui.SectionWith("Tools for this game", Ui.Btn("All tools", () => Files.GoTo("tools"), null, "link"),
            AdaptiveGrid.Create(250, 4, tools, 4, even: true));
        var figures = Ui.Card(AdaptiveGrid.Create(240, 3, facts, 32));
        return Ui.V(32, TrainerBanner(sav), team, figures, quick).MaxW(1480).Left();
    }

    private static Control TrainerBanner(SaveFile sav)
    {
        var avatar = new Border
        {
            Width = 72, Height = 72, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top,
            Child = Sprite.Trainer(sav) is { } img ? Ui.Img(img, 64, 64) : Ui.Ico("user", 32).Center().Res(Icon.ForegroundProperty, "Faint"),
        }.Res(Border.BackgroundProperty, "Field").Res(Border.BorderBrushProperty, "Line");
        var revision = sav is ISaveFileRevision { SaveRevisionString: { Length: > 0 } r } ? $" · {r.Trim('-', ' ')}" : "";
        var game = $"{Loc.Game(sav.Version)} · Generation {sav.Generation}{revision}";
        var edit = EditorRegistry.Find("trainer")?.Available(sav) == true ? Ui.Btn("Edit trainer", () => Files.GoTo("tool:trainer")).Id("edit-trainer").Top() : null;
        var title = Ui.Txt(string.IsNullOrEmpty(sav.OT) ? "Trainer" : sav.OT, "h1").Also(t => { t.FontSize = 32; t.FontWeight = FontWeight.Medium; t.TextTrimming = TextTrimming.CharacterEllipsis; });
        var line = Ui.Hz(8, Shell.GameStrip(sav.Version, true, 14), Ui.Txt(game, "muted"));

        // The figures straight from the save, in one line, labels quiet and values in the data face.
        var facts = Ui.Wrap(24).Id("trainer-facts");
        void Fact(string label, string value, bool figure = true) => facts.Children.Add(Ui.Hz(6, Ui.Txt(label, "muted"), Ui.Txt(value, figure ? "data" : "").Also(t => t.FontSize = 14)));
        Fact("Played", sav.PlayTimeString.Replace('ː', ':'));
        if (sav.HasParty || sav is SAV7b) Fact("Money", $"{sav.Money:N0}");
        if (!S.Settings.Privacy.HideSecretDetails)
        {
            var six = sav.TrainerIDDisplayFormat == TrainerIDFormat.SixDigit;
            var id = sav.DisplayTID.ToString(six ? "D6" : "D5");
            if (sav.Generation >= 3) id += " / " + sav.DisplaySID.ToString(six ? "D4" : "D5");
            Fact(sav.Generation >= 3 ? "ID / SID" : "ID", id);
        }
        if (sav.Language > 0)
            Fact("Language", GameInfo.LanguageDataSource(sav.Generation, sav.Context).FirstOrDefault(l => l.Value == sav.Language)?.Text ?? "—", false);
        return new Border { Child = Ui.Row("Auto,*,Auto", 20, avatar, Ui.V(8, title, line, facts.Pad(0, 4, 0, 0)), edit) }.Cls("sheet").Id("trainer-banner");
    }

    /// <summary>One figure with what it counts, a thin meter and a quiet second line.</summary>
    private static Control Stat(string label, string page, int value, string of, int done, int max, string note)
    {
        var name = Ui.Btn(label, () => Files.GoTo(page), null, "link").Also(b => b.Margin = new Thickness(-6, 0, 0, 0)).Left().Tip($"Open {label}");
        var figure = Ui.Hz(8, Ui.Txt($"{value:N0}", "num").Also(t => { t.FontSize = 28; t.FontWeight = FontWeight.Medium; }), Ui.Txt(of, "muted").Also(t => t.VerticalAlignment = VerticalAlignment.Bottom).Pad(0, 0, 0, 5));
        return Ui.V(8, name, figure, Meter(done, max, "Accent"), Ui.Txt(note, "muted small num"));
    }

    /// <summary>The open file: where it is and the two things to do with it. Checksums are mentioned only when they need attention.</summary>
    private static Control SaveFacts(SaveFile sav)
    {
        bool pending = sav.State.Edited, ok = sav.ChecksumsValid;
        var path = sav.Metadata.FilePath;
        var file = S.Settings.Privacy.HideSAVDetails || string.IsNullOrEmpty(path) ? null :
            Ui.Txt(path, "small muted").Also(t => t.TextTrimming = TextTrimming.PrefixCharacterEllipsis).Tip(path);
        Control? check = pending ? Ui.Txt("Checksums refresh when you save", "muted small")
            : ok ? null : Ui.Hz(6, Ui.Ico("shield-alert", 14).Res(Icon.ForegroundProperty, "Bad"), Ui.Txt("Checksums don't match", "bad small"));
        var saved = sav is SAV6 s6 && s6.Played.LastSavedDate is not null ? Ui.Txt($"Last saved in the game {s6.Played.LastSavedTime.Replace('ː', ':')}", "muted small") : null;
        return Ui.V(8, Ui.Txt("Save file", "muted").Pad(0, 2, 0, 2), file, saved, check?.Id("checksums"),
            Ui.Wrap(8, Ui.Btn("Review all Pokémon", () => CheckAll().Forget(), null, "small").Id("check-all").Tip("Look for encounter notes and duplicates in every Pokémon"),
                Ui.Btn("Backups", () => Shell.Reveal(S.Settings.LocalResources.GetBackupPath()), null, "small").Tip("Show the backups folder"),
                string.IsNullOrEmpty(path) ? null : Ui.IconBtn("folder", "Show in folder", () => Shell.Reveal(path), "small")).Pad(0, 4, 0, 0)).Id("overview-file");
    }

    /// <summary>A tool as a row in a list: its name and what you can change there.</summary>
    public static Button ToolRow(ToolInfo t)
    {
        var b = new Button { Content = Ui.Row("Auto,*", 10, Ui.Ico(t.Icon, 16).Res(Icon.ForegroundProperty, "Faint").Also(i => { i.VerticalAlignment = VerticalAlignment.Top; i.Margin = new Thickness(0, 2, 0, 0); }), Ui.V(2, Ui.Txt(t.DisplayTitle, "strong"), Ui.Txt(t.About, "muted small wrap"))) }.Cls("row").Named(t.DisplayTitle).Id($"tool-{t.Id}");
        b.Click += (_, _) => Files.GoTo("tool:" + t.Id);
        return b;
    }

    private static ProgressBar Meter(int value, int max, string color)
        => new ProgressBar { Minimum = 0, Maximum = Math.Max(1, max), Value = value, Height = 4, MinHeight = 4, CornerRadius = new CornerRadius(2) }.Cls(value > 0 ? "started" : "").Res(ProgressBar.ForegroundProperty, color);

    /// <summary>PKHeX's "Verify All Pokémon": legality of each one plus duplicates and trainer mismatches.</summary>
    public static async Task CheckAll()
    {
        var sav = S.Sav;
        Dialogs.Toast("Checking every Pokémon…", "loader-circle");
        var (report, bad, total) = await Task.Run(() =>
        {
            var bulk = new PKHeX.Core.Bulk.BulkAnalysis(sav, S.Settings.Legality.Bulk);
            return (bulk.Valid ? "" : bulk.Report(LegalityLocalizationSet.GetLocalization(Loc.Language)), bulk.AllAnalysis.Count(a => !a.Valid), bulk.AllData.Count);
        });
        if (report.Length == 0 && bad == 0)
        {
            await Dialogs.Alert("No differences found", $"{total:N0} Pokémon were checked, including for duplicates.");
            return;
        }
        var lines = new List<string>();
        var cache = new List<SlotCache>();
        SlotInfoLoader.AddFromSaveFile(sav, cache);
        foreach (var c in cache.Where(c => c.Entity.Species != 0))
        {
            var la = new LegalityAnalysis(c.Entity, sav.Personal, c.Source.Type);
            if (!la.Valid)
                lines.Add($"{S.Describe(c.Source)}: {GameInfo.Strings.Species[c.Entity.Species]}\n{LegalityView.Notes(la)}\n");
        }
        var text = string.Join('\n', lines);
        var heading = bad == 0 ? "Collection notes" : $"Notes for {bad:N0} of {total:N0} Pokémon";
        var message = LegalityView.Explanation + (report.Length == 0 ? "" : " The full report includes collection checks.");
        if (await Dialogs.Ask(heading, message, ["Copy full report", "Close"], 1, details: text.Length == 0 ? null : text) == 0)
            await Files.Copy(text + "\n" + report, "Report copied");
    }
}
