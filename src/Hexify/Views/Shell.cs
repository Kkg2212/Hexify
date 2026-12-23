using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Hexify.Controls;
using Hexify.Editors;
using Hexify.Services;
using Hexify.Sprites;
using Hexify.Theme;
using Hexify.Views.Entity;
using PKHeX.Core;

namespace Hexify.Views;

/// <summary>The main window: navigation on the left, the page in the middle, the Pokémon editor on the right.</summary>
public sealed class Shell : Window
{
    private static Session S => Session.Current;
    private static readonly KeyModifiers Cmd = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    private readonly StackPanel _nav = Ui.V(2);
    private readonly StackPanel _navBottom = Ui.V(2);
    private readonly ContentControl _page = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly TextBlock _title = Ui.Txt("", "h1");
    private readonly StackPanel _actions = Ui.Hz(8).Mid();
    private readonly Button _undo, _redo, _save, _toggleEntity, _fit;
    private readonly ContentControl _saveCard = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly Border _entityPanel;
    private readonly Border _updateBar = new Border { IsVisible = false, MinHeight = 52, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(OperatingSystem.IsMacOS() ? 92 : 20, 8, 16, 8) }
        .Res(Border.BackgroundProperty, "AccentSoft").Res(Border.BorderBrushProperty, "Line").Id("update-bar");
    /// <summary>Shown while a file is held over the window, where letting go opens it.</summary>
    private readonly Border _dropOutline = new Border { IsVisible = false, IsHitTestVisible = false, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(10), Margin = new Thickness(5) }
        .Res(Border.BorderBrushProperty, "Accent").Id("drop-outline");
    private readonly LayoutTransformControl _zoom = new();
    private readonly BackdropView _backdrop = new();
    private readonly ScrollViewer _navScroll;
    private readonly Image _partner = new Image { Width = 136, Height = 112, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, IsVisible = false }.Id("partner");
    private readonly EntityEditor _editor = new();
    private bool _entityHidden, _compact;
    private readonly Border _side;
    private AppPage? _current;
    private SaveFile? _pageSave;
    public string CurrentKey { get; private set; } = "";
    public AppPage? CurrentPage => _current;
    public EntityEditor Editor => _editor;

    public Shell()
    {
        Title = "Hexify";
        base.Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Hexify/Assets/icon.png")));
        MinWidth = 1080; MinHeight = 680;
        Width = Math.Max(MinWidth, S.Settings.Appearance.WindowWidth);
        Height = Math.Max(MinHeight, S.Settings.Appearance.WindowHeight);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        bool mac = OperatingSystem.IsMacOS();
        if (mac)
        {
            ExtendClientAreaToDecorationsHint = true;
            ExtendClientAreaTitleBarHeightHint = 52;
        }
        SlotActions.Editor = _editor;
        Files.Top = this;

        // Sidebar. A picture theme's Pokémon stands under the navigation when there is room for it.
        _navScroll = Ui.Scroll(_nav);
        RenderOptions.SetBitmapInterpolationMode(_partner, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        _side = Glass.Pane(new Border
        {
            Width = 226, BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(12, mac ? 44 : 14, 12, 12),
            Child = Ui.G("*", "Auto,*,Auto", _saveCard.At(0), new Panel { Children = { _navScroll, _partner } }.Pad(0, 12, 0, 8).At(1), _navBottom.At(2)),
        }.Res(Border.BackgroundProperty, "SidebarBg").Res(Border.BorderBrushProperty, "Line"), "SidebarBg");
        MakeDraggable(_side);
        MakeDraggable(_updateBar);

        // Top bar
        _undo = Ui.IconBtn("undo-2", "Undo", () => S.History.Undo()).Id("undo");
        _redo = Ui.IconBtn("redo-2", "Redo", () => S.History.Redo()).Id("redo");
        _save = Ui.Btn("Save", () => Files.Save().Forget(), "save", "primary").Id("save");
        _toggleEntity = Ui.IconBtn("panel-right", "Show or hide the Pokémon editor", () => { _entityHidden = !_entityHidden; UpdateEntityPanel(); });
        _fit = Ui.Btn("Fit to window", ToggleFit, "maximize-2", "ghost small").Mid().Id("fit-window");
        var find = Ui.IconBtn("search", $"Find anything ({(mac ? "⌘" : "Ctrl+")}K)", () => CommandPalette.Show(this).Forget()).Id("palette");
        var bar = new Border
        {
            Height = 60, Padding = new Thickness(24, 0, 16, 0),
            Child = Ui.Row("*,Auto,Auto", 12, _title, _actions, Ui.Hz(4, _fit, find, _undo, _redo, _toggleEntity, _save.Pad(6, 0, 0, 0))),
        };
        MakeDraggable(bar);

        _entityPanel = Glass.Pane(new Border { Width = 486, BorderThickness = new Thickness(1, 0, 0, 0), Child = _editor }.Res(Border.BackgroundProperty, "Surface").Res(Border.BorderBrushProperty, "Line"), "Surface");
        var layout = Ui.G("Auto,*,Auto", "Auto,*", _side.At(0, 0, 2), bar.At(0, 1), _page.At(1, 1), _entityPanel.At(0, 2, 2));
        var dialogs = new Panel();
        var toasts = new Panel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 24) };
        Dialogs.Layer = dialogs;
        Dialogs.ToastLayer = toasts;
        // Keep notifications in the page column so the editor actions stay accessible.
        layout.Children.Add(toasts.At(1, 1));
        _zoom.Child = new Grid { Children = { Ui.G("*", "Auto,*", _updateBar.At(0), layout.At(1)), _dropOutline, dialogs } };
        History.Entry? latest = null;
        S.Touched += () =>
        {
            var current = S.History.Latest;
            if (!ReferenceEquals(latest, current)) Dialogs.ClearToast();
            latest = current;
        };
        S.SaveLoaded += Dialogs.ClearToast;
        // The theme picture lies behind everything and isn't zoomed with the interface.
        var root = new Panel { Children = { _backdrop, _zoom } };
        root.SizeChanged += (_, _) => ApplyZoom();
        RenderOptions.SetBitmapInterpolationMode(root, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        Content = root;
        // After every layout pass (the window itself never raises this; its content does).
        root.LayoutUpdated += (_, _) => { Glass.Align(); UpdatePartnerRoom(); };
        AddHandler(ScrollViewer.ScrollChangedEvent, (_, _) => Glass.Align(), RoutingStrategies.Bubble, handledEventsToo: true);
        layout.SizeChanged += (_, _) =>
        {
            bool compact = layout.Bounds.Width < 1260;
            _entityPanel.Width = Math.Clamp(layout.Bounds.Width * 0.34, 456, 528);
            if (compact == _compact) return;
            _compact = compact;
            _side.Width = compact ? 68 : 226;
            UpdatePartnerRoom();
            ShowFit();
            BuildNav();
            UpdateState();
        };
        _editor.Opened += () =>
        {
            if (_current?.ShowsEntity != true) Navigate("boxes");
            _entityHidden = false;
            UpdateEntityPanel();
        };
        _editor.DraftChanged += () =>
        {
            if (_draftPending != _editor.HasUnappliedChanges) UpdateState();
            else UpdateSaveButton();
        };

        DragDrop.SetAllowDrop(this, true);
        int seen = 0;
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            seen++;
            if (!e.Handled) e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
            Motion.Show(_dropOutline, !e.Handled && e.DragEffects != DragDropEffects.None && !SlotHost.Dragging);
        }, RoutingStrategies.Bubble, true);
        // Also raised on the way from one part of the window to the next, so wait and see.
        AddHandler(DragDrop.DragLeaveEvent, (_, _) =>
        {
            var last = seen;
            DispatcherTimer.RunOnce(() => { if (last == seen) _dropOutline.IsVisible = false; }, TimeSpan.FromMilliseconds(80));
        }, RoutingStrategies.Bubble, true);
        AddHandler(DragDrop.DropEvent, (_, _) => { seen++; _dropOutline.IsVisible = false; }, RoutingStrategies.Bubble, true);
        DragDrop.AddDropHandler(this, async (_, e) => { if (!e.Handled && Files.LocalPaths(e.DataTransfer.TryGetFiles()) is { Count: > 0 } p) await Files.OpenPath(p[0]); });
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);

        S.Touched += UpdateState;
        S.SaveLoaded += OnSaveLoaded;
        S.Reloaded += () => { BuildNav(); UpdateState(); };
        Files.NavigateRequested += Navigate;
        Updater.Changed += OnUpdateChanged;
        ApplyAppearance();
        if (mac)
            NativeMenu.SetMenu(this, MacMenu());
    }

    protected override void OnClosed(EventArgs e)
    {
        Files.NavigateRequested -= Navigate;
        Updater.Changed -= OnUpdateChanged;
        _appearanceGeneration++;
        Glass.Leave(_backdrop);
        _images?.Dispose();
        (_images, _imagesKey) = (null, null);
        if (Application.Current is App { GlassOn: true } app)
        {
            app.SetGlass(false);
            app.SetAccent(S.Settings.Appearance.Accent);
        }
        base.OnClosed(e);
    }

    /// <summary>Opens the first save, or a blank one so the Pokémon editor is usable right away.</summary>
    public async Task Start(string[] files)
    {
        S.Open(BlankSaveFile.Get(S.Settings.Startup.DefaultSaveVersion, null));
        Navigate("home");
        var path = files.FirstOrDefault(File.Exists);
        path ??= S.Settings.Startup.AutoLoadSaveOnStartup switch
        {
            SaveFileLoadSetting.LastLoaded => S.Settings.Startup.RecentlyLoaded.FirstOrDefault(File.Exists),
            SaveFileLoadSetting.RecentBackup => await Task.Run(() => { using var cts = new CancellationTokenSource(5000); return SaveFinder.TryDetectSaveFile(cts.Token, out var s) ? s.Metadata.FilePath : null; }),
            _ => null,
        };
        if (path is not null)
            await Files.OpenPath(path);
    }

    // Updates

    /// <summary>Whether the computer is shutting down, when there is no time to install an update.</summary>
    public bool SystemShutdown { get; private set; }
    private UpdateStatus _updateShown;

    /// <summary>Says when a new version was installed, and looks for the next one.</summary>
    public async Task StartUpdates()
    {
        var s = S.Settings.Startup;
        var now = Updater.Current.ToString(3);
        if (s.Version != now)
        {
            if (Version.TryParse(s.Version, out var before) && before < Updater.Current)
                Dialogs.Toast($"Updated to Hexify {now}", "circle-check", "What's new", () => OpenWeb($"{Updater.ProjectPage}/releases/tag/v{now}"));
            s.Version = now;
            S.Settings.Save();
        }
        await Task.Run(Updater.CleanUp);
        // A release can come out while the app is open, so keep looking.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
        timer.Tick += (_, _) => { if (s.UpdateAutomatically && Updater.State is not (UpdateStatus.Available or UpdateStatus.Manual)) Updater.Run().Forget(); };
        timer.Start();
        Closed += (_, _) => timer.Stop();
        if (s.UpdateAutomatically)
            await Updater.Run();
    }

    private bool _updateHidden, _updateAccepted;
    private (ProgressBar Bar, TextBlock Text)? _updateProgress;

    /// <summary>Looks for a new version because the user asked, so an earlier "Not now" no longer counts.</summary>
    public Task CheckForUpdates()
    {
        _updateHidden = false;
        return Updater.Run();
    }

    /// <summary>Downloads the new version, then closes the app, installs it and opens it again. Unsaved changes are asked about first.</summary>
    public async Task UpdateNow()
    {
        (_updateHidden, _updateAccepted) = (false, true);
        await Updater.Fetch();
        if (Updater.State == UpdateStatus.Ready)
            RestartToUpdate();
    }

    /// <summary>The bar across the top of the window that offers a new version and shows how far the update is.</summary>
    private void ShowUpdateBar()
    {
        var next = $"Hexify {Updater.Update?.Version.ToString(3)}";
        var later = Ui.Btn("Not now", () => { (_updateHidden, _updateAccepted) = (true, false); ShowUpdateBar(); BuildNav(); }, null, "ghost").Id("update-later");
        Control? Bar(string title, string text, string? action = null, Action? run = null)
        {
            var about = Ui.Txt(text, "muted small wrap");
            var progress = action is null ? new ProgressBar { Maximum = 100, Value = Updater.Percent, Width = 180, Height = 6, MinHeight = 6, CornerRadius = new CornerRadius(3) }.Mid() : null;
            if (progress is not null) _updateProgress = (progress, about);
            return Ui.Row("Auto,*,Auto,Auto", 10,
                Ui.Ico(Updater.State == UpdateStatus.Failed ? "triangle-alert" : "download", 18).Res(Controls.Icon.ForegroundProperty, Updater.State == UpdateStatus.Failed ? "Bad" : "AccentText"),
                Ui.V(1, Ui.Txt(title, "strong"), about).Mid(),
                progress is null ? later : progress,
                action is null ? null : Ui.Btn(action, run!, null, "primary").Id("update-now"));
        }
        if (Updater.State == UpdateStatus.Downloading && !_updateHidden && _updateBar is { IsVisible: true, Child: not null } && _updateProgress is { } shown)
        {
            // Only the figure moves on, so the bar fills up evenly.
            shown.Bar.Value = Updater.Percent;
            shown.Text.Text = Progress();
            return;
        }
        _updateProgress = null;
        static string Progress() => Updater.Percent < 100 ? $"Downloading… {Updater.Percent}%" : "Getting ready to restart…";
        var content = _updateHidden ? null : Updater.State switch
        {
            UpdateStatus.Available => Bar("Update available", $"{next} is out. You have {Updater.Current.ToString(3)}. Hexify restarts by itself when it's done.", "Update now", () => UpdateNow().Forget()),
            UpdateStatus.Downloading => Bar($"Updating to {next}", Progress()),
            UpdateStatus.Ready => Bar($"{next} is ready", "It installs when you close the app.", "Restart now", RestartToUpdate),
            UpdateStatus.Manual => Bar("Update available", $"{next} is out, but this copy can't replace itself. Download it and install it by hand.", "Download", () => OpenWeb(Updater.Update!.Page)),
            UpdateStatus.Failed when _updateAccepted => Bar("The update didn't work", Updater.Problem ?? "", "Try again", () => UpdateNow().Forget()),
            _ => null,
        };
        void Change() { _updateBar.Child = content; _updateBar.IsVisible = content is not null; }
        if (content is null && _updateBar.IsVisible) Motion.Swap(_updateBar, MotionPart.Popups, Change, 0, -10);
        else
        {
            if (content is not null && !_updateBar.IsVisible) Motion.Enter(_updateBar, MotionPart.Popups, 0, -10, 200);
            Change();
        }
        if (OperatingSystem.IsMacOS()) // the window buttons sit on the bar instead of the sidebar
            _side.Padding = new Thickness(12, _updateBar.IsVisible ? 14 : 44, 12, 12);
    }

    private void OnUpdateChanged()
    {
        if (Updater.State != UpdateStatus.Checking)
            ShowUpdateBar();
        if (Updater.State == _updateShown)
            return; // only the progress changed
        _updateShown = Updater.State;
        BuildNav();
    }

    public void RestartToUpdate()
    {
        if (Updater.OtherCopyRunning())
        {
            Dialogs.Toast("Close the other Hexify window first, then press Restart now", "triangle-alert", bad: true);
            return;
        }
        Updater.RestartAfterInstall = true;
        Close();
    }

    public static void OpenWeb(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Dialogs.Toast($"Couldn't open {url}", "triangle-alert", bad: true); }
    }

    private void OnSaveLoaded()
    {
        if (S.Settings.Appearance.Accent == App.GameAccent) // the accent is the open game's colour
            (Application.Current as App)?.SetAccent(App.GameAccent);
        BuildNav();
        UpdateState();
    }

    // Navigation
    private string? _navShown;

    private void BuildNav()
    {
        var sav = S.Sav;
        var tools = EditorRegistry.For(sav).ToDictionary(t => t.Id);
        // Also called after every undo and setting; the buttons stay as they are unless there is something new to show.
        var shows = string.Join('|', [_compact, S.HasRealSave, sav.HasBox, sav.HasParty, Loc.Language, _updateHidden, Updater.State, Updater.Update?.Version, .. tools.Values.Select(t => t.DisplayTitle)]);
        if (shows == _navShown)
            return;
        _navShown = shows;
        _nav.Children.Clear();
        _navBottom.Children.Clear();
        void Add(Panel to, string key, string text, string icon)
        {
            var b = new Button { Content = _compact ? Ui.Ico(icon, 19).Center() : Ui.Row("Auto,*", 11, Ui.Ico(icon, 17), Ui.Txt(text)) }.Cls("nav").Named(text).Id($"nav-{key}");
            if (_compact) b.Tip(text);
            b.Click += (_, _) => Navigate(key);
            b.Classes.Set("active", key == CurrentKey);
            b.Tag = key;
            to.Children.Add(b);
        }
        void Head(string text) => _nav.Children.Add(_compact ? Ui.Line().Pad(2, 7) : Ui.Txt(text, "eyebrow").Pad(10, 14, 0, 4));

        Add(_nav, "home", S.HasRealSave ? "Overview" : "Home", "house");
        if (sav.HasBox || sav.HasParty)
            Add(_nav, "boxes", sav.HasBox ? Loc.T("Main.Tab_Box", "Boxes") : Loc.T("Main.Tab_PartyBattle", "Party"), "boxes");
        foreach (var id in new[] { "trainer", "bag", "pokedex", "events", "gifts" })
        {
            if (tools.TryGetValue(id, out var t))
                Add(_nav, "tool:" + id, t.DisplayTitle, t.Icon);
        }
        if (tools.Count != 0)
            Add(_nav, "tools", "All tools", "layout-grid");

        Head("Library");
        Add(_nav, "db", Loc.T("Main.Menu_Database", "Pokémon database"), "database");
        Add(_nav, "encounters", Loc.T("Main.Menu_EncDatabase", "Encounters"), "map-pin");
        Add(_nav, "giftdb", "Gift database", "gift");
        if (sav.HasBox)
        {
            Head("Bulk");
            Add(_nav, "batch", Loc.T("Main.Menu_BatchEditor", "Batch editor"), "layers");
            Add(_nav, "report", Loc.T("Main.Menu_Report", "Box report"), "table-2");
        }
        if (_updateHidden && Updater.State is (UpdateStatus.Available or UpdateStatus.Ready or UpdateStatus.Manual)) // "Not now" leaves a way back
        {
            var (text, run) = Updater.State switch
            {
                UpdateStatus.Available => ("Update now", () => UpdateNow().Forget()),
                UpdateStatus.Ready => ("Restart to update", RestartToUpdate),
                _ => ("Download update", (Action)(() => OpenWeb(Updater.Update!.Page))),
            };
            var update = Ui.Btn(text, run, "download", "primary").Stretch().Named(text)
                .Tip($"{text}: Hexify {Updater.Update!.Version.ToString(3)}").Id("update");
            if (_compact)
            {
                update.Content = Ui.Ico("download", 18).Center();
                update.Padding = new Thickness(4, 9);
            }
            _navBottom.Children.Add(update.Pad(0, 0, 0, 8));
        }
        Add(_navBottom, "settings", Loc.T("Main.Menu_Settings", "Settings"), "settings");
        Add(_navBottom, "about", "About and licenses", "info");
    }

    private AppPage? Create(string key) => key switch
    {
        "home" => new HomePage(),
        "boxes" => new BoxesPage(),
        "tools" => new ToolsPage(),
        "db" => new DatabasePage(),
        "encounters" => new EncountersPage(),
        "giftdb" => new GiftDatabasePage(),
        "batch" => new BatchPage(),
        "report" => new ReportPage(),
        "settings" => new SettingsPage(this),
        "about" => new AboutPage(),
        _ when key.StartsWith("tool:", StringComparison.Ordinal) && EditorRegistry.Find(key[5..]) is { } t && t.Available(S.Sav) => new ToolPage(t),
        _ => null,
    };

    public void Navigate(string key)
    {
        if (Create(key) is not { } page)
            return;
        if (_current is not null)
        {
            _current.HeaderChanged -= UpdateHeader;
            _current.Leaving();
        }
        if (key == "home" || CurrentKey == "home") _entityHidden = key == "home" && !_editor.HasUnappliedChanges;
        bool moved = CurrentKey != key || !ReferenceEquals(_pageSave, S.Sav); // another save fills the same page anew
        _pageSave = S.Sav;
        CurrentKey = key;
        _current = page;
        page.HeaderChanged += UpdateHeader;
        if (moved) Motion.Enter(page, MotionPart.Pages, 0, 12, 240);
        _page.Content = page;
        foreach (var b in _nav.Children.Concat(_navBottom.Children).OfType<Button>())
            b.Classes.Set("active", (string?)b.Tag == key || b.Tag is "tools" && key.StartsWith("tool:", StringComparison.Ordinal) && !_nav.Children.Any(c => (string?)c.Tag == key));
        UpdateHeader();
        UpdateEntityPanel();
        UpdateState();
    }

    private void UpdateHeader()
    {
        _title.Text = _current?.Title;
        _actions.Children.Clear();
        foreach (var a in _current?.Actions ?? [])
        {
            (a.Parent as Panel)?.Children.Remove(a);
            _actions.Children.Add(a);
        }
    }

    private void UpdateEntityPanel()
    {
        bool useful = _current?.ShowsEntity == true;
        _toggleEntity.IsVisible = useful;
        bool show = useful && !_entityHidden;
        if (show && !_entityPanel.IsVisible) Motion.Enter(_entityPanel, MotionPart.Pages, 28, 0, 240);
        // It goes the way it came. The page takes the room at once, so nothing is laid out again and again on the way.
        if (!show && _entityPanel.IsVisible) Motion.Swap(_entityPanel, MotionPart.Pages, () => _entityPanel.IsVisible = false, 28, 0, 170);
        _entityPanel.IsVisible = show;
        _toggleEntity.Classes.Set("on", _entityPanel.IsVisible);
    }

    private bool _draftPending;

    private void UpdateSaveButton()
    {
        _draftPending = _editor.HasUnappliedChanges;
        _save.IsEnabled = S.HasRealSave && (S.Sav.State.Edited || _draftPending && _editor.Target is not null);
        _save.Tip(_draftPending ? "Save file and review pending Pokémon edits" : "Save changes to the open file");
    }

    private void UpdateState()
    {
        var sav = S.Sav;
        var h = S.History;
        // The current tool becomes a history entry when Undo flushes the page.
        var pending = _current is ToolPage { HasPendingEdits: true } tool ? tool.Title : null;
        var undo = pending ?? h.UndoLabel;
        var redo = pending is null ? h.RedoLabel : null;
        _undo.IsEnabled = undo is not null;
        _redo.IsEnabled = redo is not null;
        _undo.Tip(undo is null ? "Nothing to undo" : $"Undo: {undo}");
        _redo.Tip(redo is null ? "Nothing to redo" : $"Redo: {redo}");
        UpdateSaveButton();
        _save.IsVisible = S.HasRealSave;
        Title = !S.HasRealSave ? "Hexify" : S.Settings.Privacy.HideSAVDetails ? $"Hexify · {Loc.Game(sav.Version)}" : $"{(sav.State.Edited || _draftPending ? "• " : "")}{sav.Metadata.FileName} · {sav.OT} ({Loc.Game(sav.Version)}) · Hexify";
        // The card stays in place while only its status changes, so its dot can change colour gently.
        var card = (S.HasRealSave, S.HasRealSave ? sav.OT : "", Loc.Game(sav.Version), _compact);
        if (card != _cardShown || _compact) { _cardShown = card; _saveCard.Content = SaveCard(sav); }
        else ShowStatus(sav);
    }

    private (bool, string, string, bool)? _cardShown;
    private Avalonia.Controls.Shapes.Ellipse? _dot;
    private TextBlock? _status;

    private string StatusText(SaveFile sav) => !S.HasRealSave ? "No save open" : _draftPending ? "Unapplied edits" : sav.State.Edited ? "Unsaved changes" : "Saved";

    private void ShowStatus(SaveFile sav)
    {
        _dot?.Res(Avalonia.Controls.Shapes.Shape.FillProperty, !S.HasRealSave ? "Faint" : sav.State.Edited || _draftPending ? "Warn" : "Ok");
        _status?.Text = StatusText(sav);
    }

    private Control SaveCard(SaveFile sav)
    {
        bool real = S.HasRealSave;
        var status = StatusText(sav);
        _dot = new Avalonia.Controls.Shapes.Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center };
        Motion.SetKind(_dot, "MotionDot");
        _status = Ui.Txt(status, "faint caption");
        ShowStatus(sav);
        var b = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 8, 12, 8), CornerRadius = new CornerRadius(8),
            Content = Ui.Row("Auto,*,Auto", 10, GameStrip(sav.Version, real), Ui.V(2, Ui.Txt(real ? $"{sav.OT}" : "No save open", "strong").Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis),
                Ui.Txt(real ? Loc.Game(sav.Version) : $"Blank {Loc.Game(sav.Version)}", "muted small").Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis), real ? Ui.Hz(6, _dot, _status) : null), Ui.Ico("chevrons-up-down", 14).Res(Controls.Icon.ForegroundProperty, "Faint")),
        }.Named("Save file menu").Id("save-card");
        if (_compact)
        {
            b.Content = Ui.Ico("save", 18).Center().Res(Controls.Icon.ForegroundProperty, sav.State.Edited || _draftPending ? "Warn" : "AccentText");
            b.Padding = new Thickness(4, 10);
            b.Tip($"{Loc.Game(sav.Version)} · {status}");
        }
        b.Click += (_, _) => Ui.OpenMenu(b, SaveMenu());
        return b;
    }

    /// <summary>A thin bar in the colour the game is known by, like the label on its cartridge.</summary>
    public static Border GameStrip(GameVersion version, bool real = true, double height = double.NaN)
    {
        var strip = new Border { Width = 4, Height = height, CornerRadius = new CornerRadius(2), VerticalAlignment = double.IsNaN(height) ? VerticalAlignment.Stretch : VerticalAlignment.Center }.Id("game-strip");
        if (real && Sprites.GameColors.Version(version) is { } c)
            strip.Background = new SolidColorBrush(c);
        else
            strip.Res(Border.BackgroundProperty, "LineStrong");
        return strip;
    }

    private static IEnumerable<Control> SaveMenu()
    {
        yield return Ui.Item("Open…", () => Files.OpenDialog().Forget(), "folder-open", new KeyGesture(Key.O, Cmd));
        var recent = S.Settings.Startup.RecentlyLoaded.Where(File.Exists).Take(8).ToList();
        if (recent.Count != 0)
            yield return Ui.Sub("Open recent", "history", recent.Select(p => (Control)Ui.Item($"{Path.GetFileName(p)}   ({Path.GetFileName(Path.GetDirectoryName(p))})", () => Files.OpenPath(p).Forget())));
        yield return Ui.Sep();
        yield return Ui.Item("Save", () => Files.Save().Forget(), "save", new KeyGesture(Key.S, Cmd), S.HasRealSave);
        yield return Ui.Item("Save a copy as…", () => Files.SaveAs().Forget(), "save-all", new KeyGesture(Key.S, Cmd | KeyModifiers.Shift), S.HasRealSave);
        yield return Ui.Item("Copy the original file…", () => Files.ExportBackup().Forget(), "archive", enabled: S.HasRealSave);
        yield return Ui.Sep();
        yield return Ui.Item("Check every Pokémon", () => HomePage.CheckAll().Forget(), "shield-check", enabled: S.HasRealSave);
        yield return Ui.Item("Show in folder", () => Reveal(S.Sav.Metadata.FilePath), "folder", enabled: S.HasRealSave);
        yield return Ui.Item("Open as another game…", () => Troubleshoot.ForceLoad().Forget(), "wrench");
        yield return Ui.Item("Open data from the clipboard (hex)", () => Troubleshoot.HexImport().Forget(), "binary");
    }

    /// <summary>Opens Finder, Explorer or the file manager at a path.</summary>
    public static void Reveal(string? path)
    {
        if (path is null)
            return;
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            try { Directory.CreateDirectory(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        }
        try
        {
            if (OperatingSystem.IsMacOS()) Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { File.Exists(path) ? "-R" : "--", path } });
            else if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { File.Exists(path) ? $"/select,{path}" : path } });
            else Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { File.Exists(path) ? Path.GetDirectoryName(path)! : path } });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Dialogs.Toast("Couldn't open the folder", "triangle-alert", bad: true); }
    }

    // Appearance
    private BackdropImages? _images;
    private string? _imagesKey;
    private int _appearanceGeneration;
    private Backdrop? _theme;

    /// <summary>Finishes when the picture theme asked for last is on screen. For tests.</summary>
    public Task AppearanceReady { get; private set; } = Task.CompletedTask;

    public void ApplyAppearance()
    {
        var a = S.Settings.Appearance;
        var look = (a.Backdrop, a.Theme, a.Accent, a.Glass);
        // A new look dissolves into place. The first one, and changes that only move a slider along, are just there.
        var cover = _look is { } before && before != look && IsLoaded && Motion.On(MotionPart.Pages) ? Cover() : null;
        _look = look;
        _theme = Backdrops.Find(a, a.Backdrop);
        // Picture themes are dark: the glass darkens the picture so light text stays readable on it.
        Application.Current!.RequestedThemeVariant = _theme is not null ? ThemeVariant.Dark
            : a.Theme switch { AppTheme.Light => ThemeVariant.Light, AppTheme.Dark => ThemeVariant.Dark, _ => ThemeVariant.Default };
        (Application.Current as App)?.SetAccent(a.Accent);
        Motion.Apply(Application.Current!);
        MinWidth = Math.Max(1000, 1000 * a.Scale / 100.0);
        ApplyZoom();
        ShowFit();
        UpdatePartner();
        AppearanceReady = ShowBackdrop(_theme, a);
        AppearanceReady.Forget();
        if (cover is not null) Uncover(cover).Forget();
    }

    private double _zoomed = 1;

    /// <summary>The chosen size, enlarged to fill the window when "Fit to window" is on.</summary>
    private void ApplyZoom()
    {
        var a = S.Settings.Appearance;
        var root = (Control)Content!;
        root.SetValue(Fit.OnProperty, a.FitWindow);
        var zoom = a.Scale / 100.0 * (a.FitWindow ? Fit.Factor(root.Bounds.Size) : 1);
        if (Math.Abs(zoom - _zoomed) < 0.001)
            return;
        _zoomed = zoom;
        _zoom.LayoutTransform = Math.Abs(zoom - 1) < 0.001 ? null : new ScaleTransform(zoom, zoom);
    }

    /// <summary>Turns "Fit to window" on or off, from the top bar of any screen.</summary>
    public void ToggleFit()
    {
        S.Settings.Appearance.FitWindow = !S.Settings.Appearance.FitWindow;
        ApplyAppearance();
        S.Settings.Save();
        (_current as SettingsPage)?.Refresh();
    }

    private void ShowFit()
    {
        bool on = S.Settings.Appearance.FitWindow;
        if (_compact == _fit.Content is StackPanel) // a narrow window has room for the icon only
            _fit.Content = _compact ? Ui.Ico("maximize-2", 14) : Ui.Hz(8, Ui.Ico("maximize-2", 13), Ui.Txt("Fit to window"));
        _fit.Classes.Set("on", on);
        _fit.Tip(on ? "The interface fills the window. Click for its normal size" : "Enlarge the interface to fill the window");
        Avalonia.Automation.AutomationProperties.SetItemStatus(_fit, on ? "On" : "Off");
    }

    private (string, AppTheme, string, GlassBlur)? _look;
    private Panel? _cover;

    /// <summary>A picture of the window as it is, laid over it.</summary>
    private Panel? Cover()
    {
        var root = (Panel)Content!;
        _cover?.IsVisible = false; // the last one hasn't finished
        if (Motion.Picture(root) is not { } picture)
            return null;
        _cover = new Panel { Background = Background, IsHitTestVisible = false, Children = { picture } };
        root.Children.Add(_cover);
        return _cover;
    }

    private async Task Uncover(Panel cover)
    {
        await Task.WhenAny(AppearanceReady, Task.Delay(400)); // a theme's picture takes a moment to load
        Motion.Leave(cover, MotionPart.Pages, 0, 0, () =>
        {
            ((Panel)Content!).Children.Remove(cover);
            ((cover.Children[0] as Image)?.Source as IDisposable)?.Dispose();
            if (_cover == cover) _cover = null;
        }, 240);
    }

    private async Task ShowBackdrop(Backdrop? theme, AppearanceSettings a)
    {
        int generation = ++_appearanceGeneration;
        var key = theme is null ? null : $"{theme.Id}|{a.BackdropDim}|{a.Glass}";
        if (key == _imagesKey)
            return;
        BackdropImages? images = null;
        if (theme is not null)
        {
            int dim = a.BackdropDim;
            var glass = a.Glass;
            try
            {
                images = await Task.Run(() => Backdrops.Load(theme, dim, glass));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                if (generation != _appearanceGeneration)
                    return;
                Dialogs.Toast($"The picture for {theme.Name} couldn't be opened, so the plain look is back. {ex.Message}", "triangle-alert", bad: true);
                if (a.Backdrop == theme.Id)
                {
                    a.Backdrop = "";
                    S.Settings.Save();
                }
                ApplyAppearance();
                return;
            }
            if (generation != _appearanceGeneration)
            {
                images.Dispose();
                return;
            }
        }
        if (Application.Current is App app)
        {
            app.SetGlass(images is not null);
            app.SetAccent(a.Accent);
        }
        var old = _images;
        (_images, _imagesKey) = (images, key);
        Glass.Show(_backdrop, images);
        old?.Dispose();
    }

    private void UpdatePartner()
    {
        var a = S.Settings.Appearance;
        _partner.Source = _theme?.Partner is { } name && a.ShowPartner ? Sprite.Poke(name, 4) : null;
        UpdatePartnerRoom();
    }

    /// <summary>Shows the partner Pokémon only where it covers none of the navigation.</summary>
    private void UpdatePartnerRoom()
    {
        // The list stretches to fill its area, so measure what it needs rather than how tall it is.
        bool room = _partner.Source is not null && !_compact && _nav.DesiredSize.Height + _partner.Height + 12 <= _navScroll.Viewport.Height;
        if (_partner.IsVisible != room)
            _partner.IsVisible = room;
    }

    private void MakeDraggable(Control c)
    {
        if (!OperatingSystem.IsMacOS())
            return;
        c.PointerPressed += (_, e) =>
        {
            if (e.Handled || !e.GetCurrentPoint(c).Properties.IsLeftButtonPressed)
                return;
            if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else BeginMoveDrag(e);
        };
    }

    // Keyboard
    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (Dialogs.AnyOpen)
            return;
        bool cmd = e.KeyModifiers.HasFlag(Cmd), shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool typing = FocusManager?.GetFocusedElement() is TextBox;
        Action? run = (e.Key, cmd, shift) switch
        {
            (Key.O, true, false) => () => Files.OpenDialog().Forget(),
            (Key.S, true, false) => () => Files.Save().Forget(),
            (Key.S, true, true) => () => Files.SaveAs().Forget(),
            (Key.Z, true, false) when !typing => S.History.Undo,
            (Key.Z, true, true) when !typing => S.History.Redo,
            (Key.Y, true, false) when !typing => S.History.Redo,
            (Key.K, true, false) => () => CommandPalette.Show(this).Forget(),
            (Key.P, true, false) => () => CommandPalette.Show(this).Forget(),
            (Key.Enter, true, false) => () => _editor.Apply().Forget(),
            (Key.T, true, false) => () => Files.ImportShowdown().Forget(),
            (Key.T, true, true) => () => Files.CopyShowdown([_editor.PreparePKM()]).Forget(),
            (Key.OemComma, true, false) => () => Navigate("settings"),
            (Key.D1, true, false) => () => Navigate("home"),
            (Key.D2, true, false) => () => Navigate("boxes"),
            (Key.D3, true, false) => () => Navigate("tools"),
            (Key.D4, true, false) => () => Navigate("db"),
            (Key.D5, true, false) => () => Navigate("encounters"),
            (Key.OemPlus, true, _) => () => Zoom(10),
            (Key.OemMinus, true, _) => () => Zoom(-10),
            (Key.D0, true, false) => () => { S.Settings.Appearance.Scale = 100; ApplyAppearance(); },
            _ => null,
        };
        if (run is null)
            return;
        e.Handled = true;
        run();
    }

    private void Zoom(int by)
    {
        S.Settings.Appearance.Scale += by;
        ApplyAppearance();
        S.Settings.Save();
    }

    private NativeMenu MacMenu()
    {
        NativeMenuItem I(string text, Action a, Key key = Key.None, KeyModifiers mods = KeyModifiers.Meta)
        {
            var m = new NativeMenuItem(text);
            if (key != Key.None)
                m.Gesture = new KeyGesture(key, mods);
            m.Click += (_, _) => a();
            return m;
        }
        NativeMenuItem Top(string text, params NativeMenuItemBase[] items)
        {
            var menu = new NativeMenu();
            foreach (var i in items) menu.Add(i);
            return new NativeMenuItem(text) { Menu = menu };
        }
        return
        [
            Top("File", I("Open…", () => Files.OpenDialog().Forget(), Key.O), new NativeMenuItemSeparator(), I("Save", () => Files.Save().Forget(), Key.S), I("Save a Copy As…", () => Files.SaveAs().Forget(), Key.S, KeyModifiers.Meta | KeyModifiers.Shift), I("Copy the Original File…", () => Files.ExportBackup().Forget()),
                new NativeMenuItemSeparator(), I("Save Pokémon as File…", () => Files.SavePokemon(_editor.PreparePKM()).Forget())),
            Top("Edit", I("Undo", S.History.Undo), I("Redo", S.History.Redo), new NativeMenuItemSeparator(), I("Import Showdown Set", () => Files.ImportShowdown().Forget(), Key.T), I("Copy as Showdown Set", () => Files.CopyShowdown([_editor.PreparePKM()]).Forget(), Key.T, KeyModifiers.Meta | KeyModifiers.Shift),
                I("Copy Party as Showdown Sets", () => Files.CopyShowdown([.. S.Sav.HasParty ? S.Sav.PartyData : []]).Forget()), I("Copy Box as Showdown Sets", () => Files.CopyShowdown(S.Sav.HasBox ? S.Sav.GetBoxData(S.Sav.CurrentBox) : []).Forget())),
            Top("Data", I("Import Folder of Pokémon…", () => Files.LoadBoxes().Forget()), I("Export Pokémon as Files…", () => { if (S.Sav.HasBox) BoxExportSheet.Show(S.Sav.CurrentBox).Forget(); }), new NativeMenuItemSeparator(), I("Pokémon Database", () => Navigate("db"), Key.D4), I("Encounters", () => Navigate("encounters"), Key.D5), I("Mystery Gifts", () => Navigate("giftdb")),
                new NativeMenuItemSeparator(), I("Batch Editor", () => Navigate("batch")), I("Box Report", () => Navigate("report"))),
            Top("View", I("Find Anything…", () => CommandPalette.Show(this).Forget(), Key.K), I("Fit to Window", ToggleFit), new NativeMenuItemSeparator(), I("Overview", () => Navigate("home"), Key.D1), I("Boxes", () => Navigate("boxes"), Key.D2), I("All Tools", () => Navigate("tools"), Key.D3), new NativeMenuItemSeparator(), I("Settings", () => Navigate("settings"), Key.OemComma)),
        ];
    }

    private bool _closing;
    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closing)
            return;
        SystemShutdown = e.CloseReason == WindowCloseReason.OSShutdown;
        _current?.Leaving();
        var a = S.Settings.Appearance;
        if (WindowState == WindowState.Normal)
            (a.WindowWidth, a.WindowHeight) = (Width, Height);
        S.Settings.Save();
        if (!S.Sav.State.Edited && !_editor.HasUnappliedChanges)
            return;
        e.Cancel = true;
        Dialogs.CloseAll();
        if (!await Files.ConfirmLeave())
        {
            Updater.RestartAfterInstall = false;
            return;
        }
        _closing = true;
        Dispatcher.UIThread.Post(Close);
    }
}
