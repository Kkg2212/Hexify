using System.ComponentModel;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Hexify.Controls;
using Hexify.Editors;
using Hexify.Services;
using Hexify.Sprites;
using Hexify.Theme;

namespace Hexify.Views;

public sealed class SettingsPage : AppPage
{
    public override string Title => "Settings";
    public override bool ShowsEntity => false;

    private readonly ContentControl _updates = new();
    private readonly Action _updatesChanged;
    private readonly ContentControl _themes = new();
    private readonly Dictionary<string, Bitmap?> _thumbs = [];
    private readonly Form _form = new();
    private readonly Shell _shell;

    public override void Leaving() => Updater.Changed -= _updatesChanged;

    /// <summary>Shows settings that were changed elsewhere, like in the top bar.</summary>
    public void Refresh() => _form.Refresh();

    private void ShowUpdates(Shell shell)
    {
        var next = Updater.Update?.Version.ToString(3);
        var status = Updater.State switch
        {
            UpdateStatus.Checking => "Checking…",
            UpdateStatus.UpToDate => "You have the newest version.",
            UpdateStatus.Available => $"Version {next} is available.",
            UpdateStatus.Downloading => $"Downloading version {next}… {Updater.Percent}%",
            UpdateStatus.Ready => $"Version {next} is ready and installs when you close the app.",
            UpdateStatus.Manual => $"Version {next} is available, but this copy can't replace itself. Download it and install it by hand.",
            UpdateStatus.Failed => Updater.Problem,
            _ => "New versions come from the project's GitHub page.",
        };
        var button = Updater.State switch
        {
            UpdateStatus.Available => Ui.Btn("Update now", () => shell.UpdateNow().Forget(), null, "primary"),
            UpdateStatus.Ready => Ui.Btn("Restart to update", shell.RestartToUpdate, null, "primary"),
            UpdateStatus.Manual => Ui.Btn("Download", () => Shell.OpenWeb(Updater.Update!.Page), "external-link", "primary"),
            _ => Ui.Btn("Check for updates", () => shell.CheckForUpdates().Forget()).Also(b => b.IsEnabled = Updater.State is not (UpdateStatus.Checking or UpdateStatus.Downloading)),
        };
        _updates.Content = Ui.Row("*,Auto", 12, Ui.V(3, Ui.Txt($"Version {Updater.Current.ToString(3)}", "strong"), Ui.Txt(status, "muted wrap")), button.Id("check-updates"));
    }

    public SettingsPage(Shell shell)
    {
        _shell = shell;
        var s = Session.Current;
        var a = s.Settings.Appearance;
        var f = _form;
        f.Edited += () =>
        {
            s.Settings.ApplyToEngine();
            s.Settings.Save();
            shell.ApplyAppearance();
            s.ReloadAll();
        };
        var accents = Ui.Wrap(8, App.Accents.Select(x => (Control)f.Pill(
            Ui.Hz(8, new Border { Width = 12, Height = 12, CornerRadius = new Avalonia.CornerRadius(6), Background = new SolidColorBrush(App.AccentColors(x.Name).Light) }, Ui.Txt(x.Name)), () => a.Accent == x.Name, _ => a.Accent = x.Name, x.Name)
            .Tip(x.Name == App.GameAccent ? "The colour the open game is known by. Main buttons stay black or white" : null)));
        var codes = Loc.Languages.Select(l => l.Code).ToList();
        bool Picture() => Backdrops.Find(a, a.Backdrop) is not null;
        ShowThemes();
        var dims = new[] { 20, 30, 40, 50, 60, 70, 80 };
        var themes = Ui.Section("Themes",
            Ui.Txt("A picture behind the whole window, under frosted glass panels. Hexify darkens it so text stays readable.", "muted wrap"),
            _themes,
            f.EnabledWhen(f.Row("Darken picture", f.Pick([.. dims.Select(p => new PKHeX.Core.ComboItem($"{p}%", p))], () => dims.OrderBy(d => Math.Abs(d - a.BackdropDim)).First(), v => a.BackdropDim = v, null, false, 190),
                tip: "How dark the picture is behind the window. Bright pictures are darkened more when needed, so text stays readable."), Picture),
            f.EnabledWhen(f.Row("Glass", f.PickEnum(() => a.Glass, v => a.Glass = v, 190), tip: "How much the panels blur the picture behind them"), Picture),
            f.EnabledWhen(f.Row("Show Pokémon", f.Toggle(null, () => a.ShowPartner, v => a.ShowPartner = v), tip: "Shows the theme's Pokémon in the sidebar when there's room for it."), Picture));
        var look = Ui.Section("Look and language",
            f.EnabledWhen(f.Row("Light or dark", f.PickEnum(() => a.Theme, v => a.Theme = v, 190), tip: "Picture themes are always dark, so this applies when no picture is chosen."), () => !Picture()), f.Row("Accent", accents),
            f.Row("Auto-apply edits", f.Toggle(null, () => a.AutoApply, v => a.AutoApply = v), tip: "Apply edits to the selected Pokémon after you pause typing. Adding or replacing a Pokémon still needs your confirmation. Save writes changes to the file."),
            f.Row("Size", f.Pick([.. new[] { 80, 90, 100, 110, 125, 140, 160 }.Select(p => new PKHeX.Core.ComboItem($"{p}%", p))], () => a.Scale, v => a.Scale = v, null, false, 190)),
            f.Row("Fit to window", f.Toggle(null, () => a.FitWindow, v => a.FitWindow = v).Id("settings-fit"), tip: "Enlarges the interface to fill a big window. Size is applied on top."),
            f.Row("Language", f.Pick([.. Loc.Languages.Select(l => l.Name)], () => codes.IndexOf(s.Settings.Startup.Language), v => s.SetLanguage(codes[v]), 190), tip: "Names of Pokémon, moves, items and game text"));

        Control Part(string label, Func<bool> get, Action<bool> set, string tip) => f.EnabledWhen(f.Row(label, f.Toggle(null, get, set), tip: tip), () => !a.ReduceMotion);
        var motion = Ui.Section("Animations",
            f.Row("Animations", f.Toggle(null, () => !a.ReduceMotion, v => a.ReduceMotion = !v), tip: "Turns every animation on or off"),
            f.EnabledWhen(f.Row("Speed", f.PickEnum(() => a.AnimationSpeed, v => a.AnimationSpeed = v, 190)), () => !a.ReduceMotion),
            Part("Pages", () => a.AnimatePages, v => a.AnimatePages = v, "Pages, tabs and the Pokémon editor slide in and out"),
            Part("Pop-ups", () => a.AnimatePopups, v => a.AnimatePopups = v, "Menus, dialogs, tooltips and messages fade in and out"),
            Part("Controls", () => a.AnimateControls, v => a.AnimateControls = v, "Buttons, switches, tabs and lists react to the pointer"),
            Part("Pokémon", () => a.AnimateSlots, v => a.AnimateSlots = v, "Boxes slide as you page through them, and Pokémon grow under the pointer and fade in and out of slots"),
            f.When(Ui.Txt("Your system is set to reduce motion, so things fade and don't move.", "muted small wrap").Id("motion-calm"), () => Hexify.Theme.Motion.Calm && !a.ReduceMotion));

        var groups = typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType.IsClass && p.GetCustomAttribute<BrowsableAttribute>()?.Browsable != false && p.Name is not ("SlotExport" or "EntityDb" or "EncounterDb" or "MysteryDb" or "Report" or "Appearance" or "Backup")).ToList();
        var rest = Ui.Section("Everything else", Lists.MasterDetail(f, () => groups, g => Ui.Txt(Loc.Words(g.Name)),
            (df, g) => Ui.V(12, Ui.Txt(Loc.Words(g.Name), "h3"), PropertyPanel.Build(df, () => g.GetValue(s.Settings)!, null, 0, "", 260)), 220, 520));
        var folder = Ui.Section("Files", Ui.Txt($"Save replaces the open file without creating a backup. Settings are kept in {AppPaths.Root}", "muted wrap"));
        ShowUpdates(shell);
        Updater.Changed += _updatesChanged = () => ShowUpdates(shell);
        var updates = Ui.Section("Updates", _updates);
        Content = Ui.Scroll(Fit.Page(Ui.V(16, themes, look, motion, updates, rest, folder).Pad(24, 8, 24, 32), 1500));
    }

    // Themes
    private static readonly FilePickerFileType Pictures = new("Pictures")
    {
        Patterns = ["*.jpg", "*.jpeg", "*.png", "*.webp", "*.bmp", "*.gif"], AppleUniformTypeIdentifiers = ["public.image"], MimeTypes = ["image/*"],
    };

    private static AppearanceSettings A => Session.Current.Settings.Appearance;

    private void Choose(Backdrop? b)
    {
        _form.Set(() =>
        {
            // A theme brings its own accent. Going back to none returns to the game's colour if the accent was the theme's.
            if (b is not null)
                A.Accent = b.Accent;
            else if (Backdrops.Find(A, A.Backdrop) is { } old && old.Accent == A.Accent)
                A.Accent = App.GameAccent;
            A.Backdrop = b?.Id ?? "";
        });
        ShowThemes();
    }

    /// <summary>Asks for a picture and adds it as a theme.</summary>
    public async Task AddPicture()
    {
        if (await Files.PickFile("Choose a picture for the background", Pictures) is { } path)
            await AddPicture(path);
    }

    /// <summary>Copies a picture into Hexify's themes and switches to it.</summary>
    public async Task<bool> AddPicture(string path)
    {
        CustomBackdrop added;
        try
        {
            added = await Task.Run(() => Backdrops.Import(path));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Dialogs.Toast(ex is InvalidDataException ? ex.Message : $"That picture couldn't be copied: {ex.Message}", "triangle-alert", bad: true);
            return false;
        }
        A.CustomBackdrops.Add(added);
        Choose(Backdrops.Find(A, added.Id));
        Dialogs.Toast($"Added {added.Name}. It stays on this computer.", "image");
        return true;
    }

    public void RemovePicture(string id)
    {
        _thumbs.Remove(id);
        _form.Set(() => Backdrops.Remove(A, id));
        ShowThemes();
    }

    private Bitmap? Thumb(Backdrop b)
    {
        if (!_thumbs.TryGetValue(b.Id, out var t))
            _thumbs[b.Id] = t = Backdrops.Thumbnail(b);
        return t;
    }

    private void ShowThemes()
    {
        var a = A;
        var chosen = Backdrops.Find(a, a.Backdrop);
        var tiles = new List<Control> { Tile(null, chosen is null) };
        tiles.AddRange(Backdrops.All(a).Select(b => Tile(b, b.Id == chosen?.Id)));
        tiles.Add(AddTile());
        _themes.Content = Ui.V(12, Ui.Wrap(12, tiles), Credit(chosen));
    }

    private const double TileWidth = 208, PictureHeight = 117;

    private static Button Option(Control picture, string name, string caption, bool on, Action pick, string id)
    {
        var frame = new Border { Height = PictureHeight, CornerRadius = new CornerRadius(9, 9, 0, 0), ClipToBounds = true, Child = picture };
        var b = new Button
        {
            Content = Ui.V(0, frame, Ui.V(2, Ui.Txt(name, "strong").Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis),
                Ui.Txt(caption, "muted small").Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis)).Pad(10, 8, 10, 10)),
        }.Cls("theme-option").Named(name).Id($"theme-{id}");
        b.Classes.Set("on", on);
        Avalonia.Automation.AutomationProperties.SetItemStatus(b, on ? "On" : "Off");
        b.Click += (_, _) => pick();
        return b;
    }

    private Control Tile(Backdrop? b, bool on)
    {
        if (b is null)
        {
            var plain = new Border { Child = Ui.Ico("square-dashed", 26).Center().Mid().Res(Icon.ForegroundProperty, "Faint") }.Res(Border.BackgroundProperty, "Field");
            return Option(plain, "None", "Plain light or dark look", on, () => Choose(null), "none");
        }
        var picture = new Panel();
        if (Thumb(b) is { } thumb)
            picture.Children.Add(new Image { Source = thumb, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                .Also(i => RenderOptions.SetBitmapInterpolationMode(i, BitmapInterpolationMode.HighQuality)));
        else
            picture.Children.Add(Ui.Txt("The picture is missing", "muted small").Center().Mid());
        if (b.Partner is { } partner && Sprite.Poke(partner, 2) is { } sprite)
            picture.Children.Add(new Image { Source = sprite, Width = 76, Height = 63, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 2, 0) });
        if (b.IsCustom)
        {
            var remove = Ui.IconBtn("trash-2", $"Remove {b.Name}", () => RemovePicture(b.Id), "icon small").Id($"theme-remove-{b.Id}");
            remove.HorizontalAlignment = HorizontalAlignment.Right;
            remove.VerticalAlignment = VerticalAlignment.Top;
            remove.Margin = new Thickness(6);
            picture.Children.Add(remove);
        }
        return Option(picture, b.Name, b.Scene, on, () => Choose(b), b.Id);
    }

    private Control AddTile()
    {
        var plus = new Border { Child = Ui.V(6, Ui.Ico("image-plus", 26).Center().Res(Icon.ForegroundProperty, "Faint"), Ui.Txt("JPEG, PNG, WebP, GIF or BMP", "faint caption").Center()).Center().Mid() }
            .Res(Border.BackgroundProperty, "Field");
        return Option(plus, "Add your own…", "Any picture on this computer", false, () => AddPicture().Forget(), "add");
    }

    private static Control? Credit(Backdrop? b)
    {
        if (b is null)
            return null;
        if (b.Credit is not { } c)
            return Ui.Txt($"{b.Name} is your own picture. It's kept in Hexify's settings folder on this computer and isn't shared.", "muted small wrap").Id("theme-credit");
        var parts = new List<Control?>
        {
            Ui.Txt($"Photo: “{c.Title}” by {c.Author}, {c.License}.", "muted small wrap").Mid(),
            Ui.Btn("Source", () => Shell.OpenWeb(c.Source), "external-link", "link small"),
            c.LicenseUrl is { } url ? Ui.Btn("License", () => Shell.OpenWeb(url), "external-link", "link small") : null,
        };
        return Ui.V(2, Ui.Hz(10, parts).Id("theme-credit"),
            Ui.Txt($"Cropped and resized for Hexify; the app darkens and blurs it on screen. {b.Name} artwork comes from the PKHeX sprites. Every credit is in About and licenses › Themes.", "faint caption wrap"));
    }
}

public sealed class AboutPage : AppPage
{
    public override string Title => "About and licenses";
    public override bool ShowsEntity => false;

    public AboutPage()
    {
        var root = AppContext.BaseDirectory;
        var resources = Path.Combine(root, "..", "Resources"); // where the Mac app bundle keeps them
        if (!File.Exists(Path.Combine(root, "LICENSE")) && Directory.Exists(resources))
            root = resources;
        var files = new List<string>();
        if (File.Exists(Path.Combine(root, "LICENSE"))) files.Add(Path.Combine(root, "LICENSE"));
        if (Directory.Exists(Path.Combine(root, "licenses"))) files.AddRange(Directory.EnumerateFiles(Path.Combine(root, "licenses")).Order(StringComparer.OrdinalIgnoreCase));
        var about = Ui.Section("Hexify", Ui.Txt($"Version {Updater.Current.ToString(3)}", "muted"),
            Ui.Txt("A save editor for Pokémon games, built on the PKHeX engine by Kaphotics and contributors. Copyright (C) 2026 Hexify contributors; engine (C) Kaphotics and PKHeX contributors.", "wrap"),
            Ui.Txt("Hexify is free software under the GNU General Public License, version 3: you may use, share and change it, and anyone you give it to must get the same rights and the source code. It comes with absolutely no warranty. The full license is below.", "wrap"),
            Ui.Txt("Pokémon names, characters and artwork belong to Nintendo, Creatures and GAME FREAK, and aren't covered by that license. Hexify is an unofficial fan project, not affiliated with or endorsed by them, The Pokémon Company or PKHeX.", "muted wrap"),
            Ui.Btn("Source code and downloads", () => Shell.OpenWeb(Updater.ProjectPage), "external-link").Left());
        var viewer = Ui.Section("Licenses and credits", Lists.MasterDetail(new Form(), () => files, p => Ui.Txt(Path.GetFileName(p) == "LICENSE" ? "Hexify and PKHeX (GPL-3.0)" : Path.GetFileNameWithoutExtension(p)),
            (_, p) => new SelectableTextBlock { Text = File.ReadAllText(p), TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 18 }, 270, 520));
        Content = Ui.Scroll(Fit.Page(Ui.V(16, about, files.Count == 0 ? null : viewer).Pad(24, 8, 24, 32), 1500));
    }
}
