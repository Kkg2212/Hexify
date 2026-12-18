using System.ComponentModel;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Editors;
using Hexify.Services;

namespace Hexify.Views;

public sealed class SettingsPage : AppPage
{
    public override string Title => "Settings";
    public override bool ShowsEntity => false;

    private readonly ContentControl _updates = new();
    private readonly Action _updatesChanged;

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
            UpdateStatus.Available => Ui.Btn("Update now", () => shell.UpdateNow().Forget(), "download", "primary"),
            UpdateStatus.Ready => Ui.Btn("Restart to update", shell.RestartToUpdate, "download", "primary"),
            UpdateStatus.Manual => Ui.Btn("Download", () => Shell.OpenWeb(Updater.Update!.Page), "download", "primary"),
            _ => Ui.Btn("Check for updates", () => shell.CheckForUpdates().Forget(), "refresh-cw").Also(b => b.IsEnabled = Updater.State is not (UpdateStatus.Checking or UpdateStatus.Downloading)),
        };
        _updates.Content = Ui.Row("*,Auto", 12, Ui.V(3, Ui.Txt($"Version {Updater.Current.ToString(3)}", "strong"), Ui.Txt(status, "muted wrap")), button.Id("check-updates"));
    }

    public SettingsPage(Shell shell)
    {
        var s = Session.Current;
        var a = s.Settings.Appearance;
        var f = new Form();
        f.Edited += () =>
        {
            s.Settings.ApplyToEngine();
            s.Settings.Save();
            shell.ApplyAppearance();
            s.ReloadAll();
        };
        var accents = Ui.Wrap(8, App.Accents.Select(x => (Control)f.Pill(
            Ui.Hz(7, new Border { Width = 14, Height = 14, CornerRadius = new Avalonia.CornerRadius(7), Background = new SolidColorBrush(Color.FromUInt32(x.Light)) }, Ui.Txt(x.Name)), () => a.Accent == x.Name, _ => a.Accent = x.Name, x.Name)));
        var codes = Loc.Languages.Select(l => l.Code).ToList();
        var look = Ui.Section("Look and language",
            f.Row("Theme", f.PickEnum(() => a.Theme, v => a.Theme = v, 190)), f.Row("Accent", accents),
            f.Row("Auto-apply edits", f.Toggle(null, () => a.AutoApply, v => a.AutoApply = v), tip: "Apply edits to the selected Pokémon after you pause typing. Adding or replacing a Pokémon still needs your confirmation. Save writes changes to the file."),
            f.Row("Reduce motion", f.Toggle(null, () => a.ReduceMotion, v => a.ReduceMotion = v)),
            f.Row("Size", f.Pick([.. new[] { 80, 90, 100, 110, 125, 140, 160 }.Select(p => new PKHeX.Core.ComboItem($"{p}%", p))], () => a.Scale, v => a.Scale = v, null, false, 190)),
            f.Row("Language", f.Pick([.. Loc.Languages.Select(l => l.Name)], () => codes.IndexOf(s.Settings.Startup.Language), v => s.SetLanguage(codes[v]), 190), tip: "Names of Pokémon, moves, items and game text"));

        var groups = typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType.IsClass && p.GetCustomAttribute<BrowsableAttribute>()?.Browsable != false && p.Name is not ("SlotExport" or "EntityDb" or "EncounterDb" or "MysteryDb" or "Report" or "Appearance" or "Backup")).ToList();
        var rest = Ui.Section("Everything else", Lists.MasterDetail(f, () => groups, g => Ui.Txt(Loc.Words(g.Name)),
            (df, g) => Ui.V(12, Ui.Txt(Loc.Words(g.Name), "h3"), PropertyPanel.Build(df, () => g.GetValue(s.Settings)!, null, 0, "", 260)), 220, 520));
        var folder = Ui.Section("Files", Ui.Txt($"Save replaces the open file without creating a backup. Settings are kept in {AppPaths.Root}", "muted wrap"));
        ShowUpdates(shell);
        Updater.Changed += _updatesChanged = () => ShowUpdates(shell);
        var updates = Ui.Section("Updates", _updates);
        Content = Ui.Scroll(Ui.V(16, look, updates, rest, folder).Pad(20, 6, 20, 24).MaxW(1500));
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
        Content = Ui.Scroll(Ui.V(16, about, files.Count == 0 ? null : viewer).Pad(20, 6, 20, 24).MaxW(1500));
    }
}
