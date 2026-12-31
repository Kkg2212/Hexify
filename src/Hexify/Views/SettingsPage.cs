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
    public override string Title => Loc.Text("Settings");
    public override bool ShowsEntity => false;

    private readonly ContentControl _updates = new();
    private readonly Action _updatesChanged;
    private readonly ContentControl _themes = new();
    private readonly Dictionary<string, Bitmap?> _thumbs = [];
    private readonly Form _form = new();
    private readonly Shell _shell;
    private readonly Picker _languagePicker = new() { Width = 392, DropWidth = 392 };

    public override void Leaving() => Updater.Changed -= _updatesChanged;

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
            UpdateStatus.Available => Ui.Btn(Loc.Text("Update now"), () => shell.UpdateNow().Forget(), null, "primary"),
            UpdateStatus.Ready => Ui.Btn("Restart to update", shell.RestartToUpdate, null, "primary"),
            UpdateStatus.Manual => Ui.Btn("Download", () => Shell.OpenWeb(Updater.Update!.Page), "external-link", "primary"),
            _ => Ui.Btn(Loc.Text("Check for updates"), () => shell.CheckForUpdates().Forget()).Also(b => b.IsEnabled = Updater.State is not (UpdateStatus.Checking or UpdateStatus.Downloading)),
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
        bool Picture() => Backdrops.Find(a, a.Backdrop) is not null;
        ShowThemes();
        var dims = new[] { 20, 30, 40, 50, 60, 70, 80 };
        Picker ThemeChoice<T>(Func<T> get, Action<T> set) where T : struct, Enum
        {
            var values = Enum.GetValues<T>();
            return f.Pick([.. values.Select(v => Loc.Text(v.ToString()))], () => Array.IndexOf(values, get()), i => set(values[i]), 190);
        }
        var themes = Ui.Section(Loc.Text("Themes"),
            Ui.Txt(Loc.Text("A picture behind the whole window, under frosted glass panels. Hexify darkens it so text stays readable."), "muted wrap"),
            _themes,
            f.EnabledWhen(f.Row(Loc.Text("Darken picture"), f.Pick([.. dims.Select(p => new PKHeX.Core.ComboItem($"{p}%", p))], () => dims.OrderBy(d => Math.Abs(d - a.BackdropDim)).First(), v => a.BackdropDim = v, null, false, 190),
                tip: "How dark the picture is behind the window. Bright pictures are darkened more when needed, so text stays readable."), Picture),
            f.EnabledWhen(f.Row(Loc.Text("Glass"), ThemeChoice(() => a.Glass, v => a.Glass = v), tip: "How much the panels blur the picture behind them"), Picture),
            f.EnabledWhen(f.Row(Loc.Text("Show Pokémon"), f.Toggle(null, () => a.ShowPartner, v => a.ShowPartner = v), tip: "Shows the theme's Pokémon in the sidebar when there's room for it."), Picture));
        var look = Ui.Section(Loc.Text("Appearance"),
            f.EnabledWhen(f.Row(Loc.Text("Light or dark"), ThemeChoice(() => a.Theme, v => a.Theme = v), tip: "Picture themes are always dark, so this applies when no picture is chosen."), () => !Picture()), f.Row(Loc.Text("Accent"), accents),
            f.Row(Loc.Text("Auto-apply edits"), f.Toggle(null, () => a.AutoApply, v => a.AutoApply = v), tip: "Apply edits to the selected Pokémon after you pause typing. Adding or replacing a Pokémon still needs your confirmation. Save writes changes to the file."),
            f.Row(Loc.Text("Size"), f.Pick([.. new[] { 80, 90, 100, 110, 125, 140, 160 }.Select(p => new PKHeX.Core.ComboItem($"{p}%", p))], () => a.Scale, v => a.Scale = v, null, false, 190)));

        Control Part(string label, Func<bool> get, Action<bool> set, string tip) => f.EnabledWhen(f.Row(label, f.Toggle(null, get, set), tip: tip), () => !a.ReduceMotion);
        var motion = Ui.Section(Loc.Text("Animations"),
            f.Row(Loc.Text("Animations"), f.Toggle(null, () => !a.ReduceMotion, v => a.ReduceMotion = !v), tip: "Turns every animation on or off"),
            f.EnabledWhen(f.Row(Loc.Text("Speed"), ThemeChoice(() => a.AnimationSpeed, v => a.AnimationSpeed = v)), () => !a.ReduceMotion),
            Part(Loc.Text("Pages"), () => a.AnimatePages, v => a.AnimatePages = v, "Pages, tabs and the Pokémon editor slide in and out"),
            Part(Loc.Text("Pop-ups"), () => a.AnimatePopups, v => a.AnimatePopups = v, "Menus, dialogs, tooltips and messages fade in and out"),
            Part(Loc.Text("Controls"), () => a.AnimateControls, v => a.AnimateControls = v, "Buttons, switches, tabs and lists react to the pointer"),
            Part("Pokémon", () => a.AnimateSlots, v => a.AnimateSlots = v, "Boxes slide as you page through them, and Pokémon grow under the pointer and fade in and out of slots"),
            f.When(Ui.Txt("Your system is set to reduce motion, so things fade and don't move.", "muted small wrap").Id("motion-calm"), () => Hexify.Theme.Motion.Calm && !a.ReduceMotion));

        var groups = typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType.IsClass && p.GetCustomAttribute<BrowsableAttribute>()?.Browsable != false && p.Name is not ("SlotExport" or "EntityDb" or "EncounterDb" or "MysteryDb" or "Report" or "Appearance" or "Backup")).ToList();
        var rest = Ui.Section(Loc.Text("Everything else"), Lists.MasterDetail(f, () => groups, g => Ui.Txt(Loc.Words(g.Name)),
            (df, g) => Ui.V(12, Ui.Txt(Loc.Words(g.Name), "h3"), PropertyPanel.Build(df, () => g.GetValue(s.Settings)!, null, 0, "", 260)), 220, 520));
        var folder = Ui.Section(Loc.Text("Files"), Ui.Txt($"Save replaces the open file without creating a backup. Settings are kept in {AppPaths.Root}", "muted wrap"));
        ShowUpdates(shell);
        Updater.Changed += _updatesChanged = () => ShowUpdates(shell);
        var updates = Ui.Section(Loc.Text("Updates"), _updates);
        Content = Ui.Scroll(Ui.V(16, LanguageSection(), themes, look, motion, updates, rest, folder).Pad(24, 8, 24, 32).MaxW(1500).Left());
    }

    private Control LanguageSection()
    {
        var languages = Loc.Languages;
        var label = Loc.Text("Language");
        // Keep an English landmark for anyone trying to switch back.
        var title = label == "Language" ? label : $"{label} / Language";
        var field = _languagePicker.Named(title).Id("app-language");
        field.Items = [.. languages.Select((l, i) => new PKHeX.Core.ComboItem(l.Name, i))];
        field.Value = Array.FindIndex(languages, l => l.Code == Loc.UiLanguage);
        // A language change rebuilds the labels once, without reapplying unrelated settings.
        field.Edited += index =>
        {
            var session = Session.Current;
            session.SetLanguage(languages[index].Code);
            session.Settings.Save();
            _shell.Navigate("settings");
            if (_shell.CurrentPage is SettingsPage next)
                next._languagePicker.Focus();
        };
        var hint = Loc.UiLanguage == Loc.Language
            ? Loc.Text("Changes the interface and game text in Hexify only. Your save stays in its original language.")
            : Loc.Text("Game text and untranslated labels appear in English. Your save stays in its original language.");
        return Ui.SectionWith(title, field, Ui.Txt(hint, "muted small wrap"));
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
            return Option(plain, Loc.Text("None"), Loc.Text("Plain light or dark look"), on, () => Choose(null), "none");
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
        return Option(plus, Loc.Text("Add your own…"), Loc.Text("Any picture on this computer"), false, () => AddPicture().Forget(), "add");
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
    public override string Title => Loc.Text("About and licenses");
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
        Content = Ui.Scroll(Ui.V(16, about, files.Count == 0 ? null : viewer).Pad(24, 8, 24, 32).MaxW(1500).Left());
    }
}
