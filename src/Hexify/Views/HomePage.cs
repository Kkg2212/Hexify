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
    public override string Title => S.HasRealSave ? "Overview" : "Welcome to Hexify";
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
        var content = (S.HasRealSave ? Overview() : Start()).Pad(20, 6, 20, 24);
        var scroll = Ui.Scroll(content);
        Content = scroll;
        if (!first) Dispatcher.UIThread.Post(() => scroll.Offset = offset, DispatcherPriority.Loaded);
        else Reveal(content);
    }

    private static void Reveal(Control content)
    {
        if (S.Settings.Appearance.ReduceMotion) return;
        content.Opacity = 0.6;
        content.RenderTransform = TransformOperations.Parse("translateY(9px)");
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

    /// <summary>The colour each game is known by, shown as a dot next to the game name. Null for games without one, which use the accent colour.</summary>
    private static Color? GameColor(GameVersion v) => v switch
    {
        GameVersion.RD or GameVersion.R or GameVersion.Y or GameVersion.OR => Color.Parse("#C8303A"),
        GameVersion.FR or GameVersion.SL => Color.Parse("#D2582A"),
        GameVersion.GN or GameVersion.LG or GameVersion.E => Color.Parse("#2E9B5C"),
        GameVersion.BU or GameVersion.S or GameVersion.X or GameVersion.AS or GameVersion.D or GameVersion.BD => Color.Parse("#2F63B8"),
        GameVersion.YW or GameVersion.GP => Color.Parse("#D9A51C"),
        GameVersion.GD or GameVersion.HG => Color.Parse("#C0952A"),
        GameVersion.SI or GameVersion.SS or GameVersion.Pt or GameVersion.W or GameVersion.W2 => Color.Parse("#8C97A6"),
        GameVersion.C => Color.Parse("#3E9DB0"),
        GameVersion.P or GameVersion.SP => Color.Parse("#C4709C"),
        GameVersion.B or GameVersion.B2 => Color.Parse("#5B6474"),
        GameVersion.SN or GameVersion.US => Color.Parse("#E07A1F"),
        GameVersion.MN or GameVersion.UM or GameVersion.VL => Color.Parse("#6A55B8"),
        GameVersion.GE => Color.Parse("#A56A35"),
        GameVersion.SW => Color.Parse("#1C9FD6"),
        GameVersion.SH => Color.Parse("#C7307A"),
        GameVersion.PLA => Color.Parse("#4F8592"),
        GameVersion.ZA => Color.Parse("#3FA37A"),
        _ => null,
    };

    private static Border Swatch(Color? tint, double size) => new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), VerticalAlignment = VerticalAlignment.Center }
        .Also(d => { if (tint is { } c) d.Background = new SolidColorBrush(c); else d.Res(Border.BackgroundProperty, "Accent"); });

    // Start screen
    private static Control Start()
    {
        var drop = Ui.Card(Ui.V(10, Ui.Hz(12, Ui.Ico("folder-open", 26).Res(Icon.ForegroundProperty, "AccentText"), Ui.Txt("Open a save file", "h1")),
            Ui.Txt("Drop a save, Pokémon, box or gift file anywhere in the window. Hexify reads every game from Pokémon Red and Blue to Legends: Z-A.", "muted wrap").Also(t => { t.FontSize = 15; t.MaxWidth = 620; t.HorizontalAlignment = HorizontalAlignment.Left; }),
            Ui.Wrap(8, Ui.Btn("Open file", () => Files.OpenDialog().Forget(), "folder-open", "primary").Id("start-open"),
                Ui.Btn("Find saves on this computer", () => FindSaves().Forget(), "search")).Pad(0, 10, 0, 0)).Pad(8, 6));

        var recent = S.Settings.Startup.RecentlyLoaded.Where(File.Exists).Take(8).ToList();
        var recents = Ui.Section("Recent files", recent.Count == 0 ? [Ui.Txt("Files you open will be listed here.", "muted")] : recent.Select(p =>
        {
            var info = new FileInfo(p);
            var b = new Button { Content = Ui.Row("Auto,*,Auto", 10, Ui.Ico("save", 16).Res(Icon.ForegroundProperty, "Faint"), Ui.V(1, Ui.Txt(info.Name, "strong"), Ui.Txt(info.DirectoryName, "faint small").Also(t => t.TextTrimming = TextTrimming.PrefixCharacterEllipsis)), Ui.Txt(info.LastWriteTime.ToString("d MMM yyyy, HH:mm"), "muted small")) }.Cls("nav");
            b.Height = 46;
            b.Click += (_, _) => Files.OpenPath(p).Forget();
            return (Control)b.Tip(p);
        }));

        var games = GameInfo.Sources.VersionDataSource.Where(v => ((GameVersion)v.Value).IsValidSavedVersion()).ToList();
        var pick = new Picker { Items = games, Value = (int)S.Settings.Startup.DefaultSaveVersion, Width = 220 };
        var blank = Ui.Section("Make Pokémon without a save", Ui.Txt("Start from an empty save of any game, then export Pokémon as files or Showdown sets.", "muted wrap"),
            Ui.Hz(8, pick, Ui.Btn("Start", () => Files.NewBlank((GameVersion)pick.Value).Forget(), "sparkles").Id("start-blank")));
        return Ui.V(16, drop, AdaptiveGrid.Create(424, 2, [recents, blank], 16)).MaxW(1160);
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

        var cards = new List<Control>();
        if (sav.HasPokeDex)
        {
            var ids = Enumerable.Range(1, sav.MaxSpeciesID).Select(i => (ushort)i).Where(i => DexEditor.Includes(sav, i)).ToArray();
            var caught = ids.Count(sav.GetCaught);
            var seen = ids.Count(sav.GetSeen);
            cards.Add(Ui.Card(Heading("Pokédex", "book-open", "tool:pokedex"),
                Bar("Caught", caught, ids.Length, "Accent"), Bar("Seen", seen, ids.Length, "Ok"),
                Ui.Txt(caught == ids.Length ? "All entries caught" : $"{ids.Length - caught:N0} left to catch", "strong small accent")));
        }
        if (sav.HasBox)
        {
            cards.Add(Ui.Card(Heading("Storage", "boxes", "boxes"), Bar("Box slots", stored, sav.SlotCount, "Ok"),
                Ui.Txt($"{sav.SlotCount - stored:N0} free slots across {sav.BoxCount} boxes", "muted wrap"),
                Ui.Hz(7, Ui.Ico("sparkles", 17).Res(Icon.ForegroundProperty, "Warn"), Ui.Txt($"{shiny:N0} shiny Pokémon", "strong num"))));
        }

        var pending = sav.State.Edited;
        bool ok = sav.ChecksumsValid;
        var path = sav.Metadata.FilePath;
        var file = S.Settings.Privacy.HideSAVDetails || string.IsNullOrEmpty(path) ? null :
            Ui.Txt(path, "small muted").Also(t => t.TextTrimming = TextTrimming.PrefixCharacterEllipsis).Tip(path);
        var status = pending ? "Checksums refresh on save" : ok ? "Checksums verified" : "Checksum mismatch";
        cards.Add(Ui.Card(Heading("Save file", "save"),
            Ui.Hz(7, Ui.Ico(pending ? "clock" : ok ? "shield-check" : "shield-alert", 16).Res(Icon.ForegroundProperty, pending ? "Muted" : ok ? "Ok" : "Bad"), Ui.Txt(status, "strong")),
            file, sav is SAV6 s6 && s6.Played.LastSavedDate is not null ? Ui.Txt($"Last saved  {s6.Played.LastSavedTime.Replace('ː', ':')}", "muted small") : null,
            Ui.Wrap(6, Ui.Btn("Review all Pokémon", () => CheckAll().Forget(), "info", "small").Id("check-all").Tip("Review every Pokémon in this save"),
                string.IsNullOrEmpty(path) ? null : Ui.IconBtn("folder", "Show in folder", () => Shell.Reveal(path), "small"),
                Ui.Btn("Backups", () => Shell.Reveal(S.Settings.LocalResources.GetBackupPath()), "archive", "small"))));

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
            var vitals = health.Length == 0 ? null : AdaptiveGrid.Create(220, 2, [
                Bar("Party HP", health.Sum(p => (int)p.Stat_HPCurrent), health.Sum(p => (int)p.Stat_HPMax), fainted > 0 ? "Warn" : "Ok"),
                Ui.Wrap(10,
                    fainted == 0 && conditions == 0 ? Ui.Chip("No status conditions", "ok", "heart") : null,
                    fainted > 0 ? Ui.Chip($"{fainted} fainted", "warn", "heart") : null,
                    conditions > 0 ? Ui.Chip($"{conditions} with a condition", "accent", "info") : null).Mid(),
            ], 20);
            var summary = levels.Length == 0 ? "Select a slot to add a Pokémon" : $"Average level {levels.Average():0.#}";
            team = Ui.Card(Ui.Row("Auto,*,Auto", 10, Ui.Txt("Party", "h3"), Ui.Txt($"{sav.PartyCount} / 6    ·    {summary}", "muted num small wrap"),
                Ui.Btn(sav.HasBox ? "Open boxes" : "Edit party", () => Files.GoTo("boxes"), "arrow-right", "link")), view, vitals);
        }
        var tools = EditorRegistry.For(sav).Take(12).Select(t => (Control)Tile(t)).ToList();
        var quick = tools.Count == 0 ? null : Ui.V(10, Ui.Row("*,Auto", 8, Ui.Txt("Tools for this game", "h3"),
            Ui.Btn("All tools", () => Files.GoTo("tools"), "arrow-right", "link")), AdaptiveGrid.Create(240, 4, tools, even: true));
        return Ui.V(16, TrainerBanner(sav), team, AdaptiveGrid.Create(290, 3, cards, 14, even: true), quick).MaxW(1480);
    }

    private static Control TrainerBanner(SaveFile sav)
    {
        var tint = GameColor(sav.Version);
        var avatar = new Border
        {
            Width = 84, Height = 84, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1),
            Child = Sprite.Trainer(sav) is { } img ? Ui.Img(img, 76, 76) : Ui.Ico("user", 38).Center().Res(Icon.ForegroundProperty, "Muted"),
        }.Res(Border.BackgroundProperty, "Field").Res(Border.BorderBrushProperty, "Line");
        var revision = sav is ISaveFileRevision { SaveRevisionString: { Length: > 0 } r } ? $"  ·  {r.Trim('-', ' ')}" : "";
        var game = $"{Loc.Game(sav.Version)}  ·  Gen {sav.Generation}{revision}";
        var edit = EditorRegistry.Find("trainer")?.Available(sav) == true ? Ui.Btn("Edit trainer", () => Files.GoTo("tool:trainer"), "pencil") : null;
        var title = Ui.Txt(string.IsNullOrEmpty(sav.OT) ? "Trainer" : sav.OT, "h1").Also(t => { t.FontSize = 30; t.LetterSpacing = -0.6; t.TextTrimming = TextTrimming.CharacterEllipsis; });
        var name = Ui.V(6, title, Ui.Hz(8, Swatch(tint, 9), Ui.Txt(game, "muted").Also(t => t.FontSize = 15))).Mid();
        var facts = new List<Control>();
        void Fact(string label, string value, string icon) => facts.Add(Ui.Hz(10, Ui.Ico(icon, 18).Res(Icon.ForegroundProperty, "Faint"),
            Ui.V(2, Ui.Txt(label, "muted small").Also(t => t.FontSize = 13), Ui.Txt(value, "strong num").Also(t => { t.FontSize = 17; t.TextTrimming = TextTrimming.CharacterEllipsis; }))));
        Fact("Play time", sav.PlayTimeString.Replace('ː', ':'), "clock");
        if (sav.HasParty || sav is SAV7b) Fact("Money", $"{sav.Money:N0}", "coins");
        if (!S.Settings.Privacy.HideSecretDetails)
        {
            var six = sav.TrainerIDDisplayFormat == TrainerIDFormat.SixDigit;
            var id = sav.DisplayTID.ToString(six ? "D6" : "D5");
            if (sav.Generation >= 3) id += "  /  " + sav.DisplaySID.ToString(six ? "D4" : "D5");
            Fact(sav.Generation >= 3 ? "Trainer / Secret ID" : "Trainer ID", id, "user");
        }
        if (sav.Language > 0)
            Fact("Language", GameInfo.LanguageDataSource(sav.Generation, sav.Context).FirstOrDefault(l => l.Value == sav.Language)?.Text ?? "—", "globe");
        return Ui.Card(Ui.V(18, Ui.Row("Auto,*,Auto", 18, avatar, name, edit), Ui.Line(), AdaptiveGrid.Create(180, 4, facts, 14)).Pad(8, 6));
    }

    private static Control Heading(string label, string icon, string? page = null)
        => Ui.Row("Auto,*,Auto", 9, Ui.Ico(icon, 20).Res(Icon.ForegroundProperty, "Muted"), Ui.Txt(label, "h3"),
            page is null ? null : Ui.IconBtn("arrow-right", $"Open {label}", () => Files.GoTo(page), "ghost small")).Also(r => r.MinHeight = 26); // cards without the button keep the same title line

    public static Button Tile(ToolInfo t)
    {
        var b = new Button { Content = Ui.Row("Auto,*", 12, Ui.Ico(t.Icon, 20).Res(Icon.ForegroundProperty, "AccentText").Also(i => { i.VerticalAlignment = VerticalAlignment.Top; i.Margin = new Thickness(2, 1, 2, 0); }), Ui.V(2, Ui.Txt(t.DisplayTitle, "strong"), Ui.Txt(t.About, "muted small wrap"))) }.Cls("tile").Named(t.DisplayTitle).Id($"tool-{t.Id}");
        b.Click += (_, _) => Files.GoTo("tool:" + t.Id);
        return b;
    }

    private static string Percent(int value, int max)
    {
        if (value <= 0 || max <= 0) return "0%";
        if (value == max) return "100%";
        var percent = 100d * value / max;
        return percent switch { < 0.1 => "<0.1%", > 99.9 => ">99.9%", _ => $"{percent:0.#}%" };
    }

    private static Control Bar(string label, int value, int max, string color)
        => Ui.V(5, Ui.Row("*,Auto", 8, Ui.Txt(label, "muted"), Ui.Txt($"{value:N0} / {max:N0}   ·   {Percent(value, max)}", "strong num")), new ProgressBar { Minimum = 0, Maximum = Math.Max(1, max), Value = value, Height = 7, MinHeight = 7, CornerRadius = new CornerRadius(3.5) }.Cls(value > 0 ? "started" : "").Res(ProgressBar.ForegroundProperty, color));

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
