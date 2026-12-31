using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Hexify.Controls;
using Hexify.Editors;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views;

/// <summary>Type to jump to any tool, page, action, box or stored Pokémon.</summary>
public static class CommandPalette
{
    private sealed record Entry(string Text, string Kind, string Icon, Action Run, Avalonia.Media.Imaging.Bitmap? Image = null)
    {
        public string SearchText { get; init; } = Text;

        public Entry Localized()
        {
            var label = Loc.Text(Text);
            return label == Text ? this : this with { Text = label, SearchText = $"{label} {Text}" };
        }
    }

    public static async Task Show(Shell shell)
    {
        var s = Session.Current;
        var commands = new List<Entry>
        {
            new("Open file", "Action", "folder-open", () => Files.OpenDialog().Forget()), new("Save", "Action", "save", () => Files.Save().Forget()), new("Save a copy as", "Action", "save-all", () => Files.SaveAs().Forget()),
            new("Undo", "Action", "undo-2", s.History.Undo), new("Redo", "Action", "redo-2", s.History.Redo), new("Check every Pokémon", "Action", "shield-check", () => HomePage.CheckAll().Forget()),
            new("Import Showdown set", "Action", "clipboard-paste", () => Files.ImportShowdown().Forget()), new("Copy as Showdown set", "Action", "clipboard-copy", () => Files.CopyShowdown([shell.Editor.PreparePKM()]).Forget()),
            new("Read QR code", "Action", "scan-line", () => QrView.Import().Forget()), new("Overview", "Page", "house", () => shell.Navigate("home")), new("Boxes", "Page", "boxes", () => shell.Navigate("boxes")), new("All tools", "Page", "layout-grid", () => shell.Navigate("tools")),
            new("Pokémon database", "Page", "database", () => shell.Navigate("db")), new("Encounters", "Page", "map-pin", () => shell.Navigate("encounters")), new("Mystery Gift database", "Page", "gift", () => shell.Navigate("giftdb")),
            new("Batch editor", "Page", "layers", () => shell.Navigate("batch")), new("Box report", "Page", "table-2", () => shell.Navigate("report")), new("Settings", "Page", "settings", () => shell.Navigate("settings")), new("About and licenses", "Page", "info", () => shell.Navigate("about")),
        };
        // Keep English shortcuts searchable. Only the built-in commands are interface strings.
        commands = commands.ConvertAll(c => c.Localized());
        commands.AddRange(EditorRegistry.For(s.Sav).Select(t => new Entry(t.DisplayTitle, "Tool", t.Icon, () => shell.Navigate("tool:" + t.Id))));
        if (s.Sav.HasBox)
        {
            for (int i = 0; i < s.Sav.BoxCount; i++)
            {
                var box = i;
                commands.Add(new Entry(s.BoxName(i), "Box", "box", () => { shell.Navigate("boxes"); (shell.CurrentPage as BoxesPage)?.ShowBox(box); }));
            }
        }
        var stored = new List<SlotCache>();
        if (s.Sav is not FakeSaveFile)
            SlotInfoLoader.AddFromSaveFile(s.Sav, stored);

        var run = await Dialogs.Show<Action>(close =>
        {
            var box = new TextBox { PlaceholderText = "Find a tool, page, box or Pokémon", FontSize = 15, MinHeight = 40 }.Id("palette-search");
            var list = new ListBox { Height = 360 };
            list.ItemTemplate = new FuncDataTemplate<Entry>((e, _) => e is null ? new Panel() : Ui.Row("Auto,*,Auto", 11, e.Image is null ? Ui.Ico(e.Icon, 17).Res(Icon.ForegroundProperty, "Muted").W(28) : Ui.Img(e.Image, 28, 23), Ui.Txt(e.Text), Ui.Txt(e.Kind, "faint small")));
            void Update()
            {
                var q = box.Text ?? "";
                var items = Picker.Find([.. commands.Select((c, i) => new ComboItem(c.SearchText, i))], q).Select(c => commands[c.Value]).Take(40).ToList();
                if (PkmSearch.Parse(q) is { } filter && q.Trim().Length >= 2)
                    items.AddRange(stored.Where(c => filter(c.Entity)).Take(40).Select(c => new Entry($"{(c.Entity.IsNicknamed ? c.Entity.Nickname + " · " : "")}{GameInfo.Strings.Species[c.Entity.Species]}  Lv {c.Entity.CurrentLevel}", s.Describe(c.Source), "box", () => { if (c.Source is SlotInfoBox b) { shell.Navigate("boxes"); (shell.CurrentPage as BoxesPage)?.ShowBox(b.Box); } else shell.Navigate("boxes"); SlotActions.View(c.Source).Forget(); }, Sprite.Pokemon(c.Entity, 2))));
                list.ItemsSource = items;
                list.SelectedIndex = items.Count == 0 ? -1 : 0;
            }
            box.TextChanged += (_, _) => Update();
            Update();
            void Choose() { if (list.SelectedItem is Entry e) close(e.Run); }
            list.AddHandler(InputElement.PointerReleasedEvent, (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left && (e.Source as StyledElement)?.DataContext is Entry x) close(x.Run); }, RoutingStrategies.Bubble, true);
            var root = Ui.V(10, box, list);
            root.AddHandler(InputElement.KeyDownEvent, (_, e) =>
            {
                int by = e.Key switch { Key.Down => 1, Key.Up => -1, Key.PageDown => 8, Key.PageUp => -8, _ => 0 };
                if (by != 0 && list.ItemCount != 0) { list.SelectedIndex = Math.Clamp(list.SelectedIndex + by, 0, list.ItemCount - 1); list.ScrollIntoView(list.SelectedIndex); e.Handled = true; }
                else if (e.Key == Key.Enter) { Choose(); e.Handled = true; }
            }, RoutingStrategies.Tunnel);
            Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Background);
            return root;
        }, 600);
        run?.Invoke();
    }
}
