using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views;

/// <summary>
/// A large window for choosing a species: every Pokémon with its picture, found by name or Pokédex number,
/// and narrowed down by generation or type. Opens from any species picker instead of its small drop-down.
/// </summary>
public static partial class SpeciesChooser
{
    /// <summary>The last national Pokédex number of each generation.</summary>
    private static readonly int[] GenerationEnds = [151, 251, 386, 493, 649, 721, 809, 905, 1025];
    private static readonly string[] Regions = ["Kanto", "Johto", "Hoenn", "Sinnoh", "Unova", "Kalos", "Alola", "Galar and Hisui", "Paldea"];

    public static int GenerationOf(int species)
    {
        for (int i = 0; i < GenerationEnds.Length; i++)
        {
            if (species <= GenerationEnds[i])
                return i + 1;
        }
        return GenerationEnds.Length;
    }

    /// <summary>Reads Pokédex numbers such as "25", "#025", "1-151", "1–9, 25" or "152-". Null when the text isn't numbers.</summary>
    public static Func<int, bool>? ParseNumbers(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text))
            return null;
        // "1 - 151", "1 to 151" and "1..151" all mean 1-151.
        text = RangeWord().Replace(text, "-");
        var parts = new List<(int From, int To)>();
        foreach (var raw in text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var m = NumberPart().Match(raw);
            if (!m.Success)
                return null;
            int from = int.Parse(m.Groups[1].Value);
            int to = !m.Groups[2].Success ? from : m.Groups[3].Length == 0 ? int.MaxValue : int.Parse(m.Groups[3].Value);
            if (to < from)
                (from, to) = (to, from);
            parts.Add((from, to));
        }
        return parts.Count == 0 ? null : v => parts.Exists(p => v >= p.From && v <= p.To);
    }

    [GeneratedRegex(@"^#?0*(\d{1,4})(-#?0*(\d{0,4}))?$")]
    private static partial Regex NumberPart();

    [GeneratedRegex(@"\s*(?:-|–|—|\bto\b|\.\.)\s*", RegexOptions.IgnoreCase)]
    private static partial Regex RangeWord();

    private sealed record Entry(ComboItem Item, int Generation, byte Type1, byte Type2);

    /// <summary>Opens the chooser for <paramref name="picker"/>'s species and returns the one picked, or null.</summary>
    public static Task<int?> Show(Picker picker, string query = "")
    {
        var layer = Dialogs.Layer;
        double width = layer is null ? 960 : Math.Max(560, layer.Bounds.Width - 72);
        double height = layer is null ? 640 : Math.Max(380, layer.Bounds.Height - 112);
        return Dialogs.Show<int?>(close => Build(picker, query, close, width - 42, height), width);
    }

    private static Control Build(Picker picker, string query, Action<int?> close, double width, double height)
    {
        var sav = Session.Current.Sav;
        var personal = sav.Personal;
        var entries = picker.Items.Where(i => i.Value > 0).OrderBy(i => i.Value).Select(i =>
        {
            byte t1 = 0, t2 = 0;
            if (i.Value <= personal.MaxSpeciesID)
            {
                var pi = personal[(ushort)i.Value];
                (t1, t2) = (pi.Type1, pi.Type2);
            }
            return new Entry(i, GenerationOf(i.Value), t1, t2);
        }).ToList();

        // Filters
        int mode = ParseNumbers(query) is not null ? 1 : 0, generation = 0, type = -1;
        var search = new TextBox { Text = query, MinWidth = 260 }.Id("chooser-search").Named("Search Pokémon");
        var modes = new TabStrip { ItemsSource = new[] { "Name", "Pokédex no." }, SelectedIndex = mode, Width = 220 }.Id("chooser-mode");
        int maxGeneration = entries.Count == 0 ? 1 : entries.Max(e => e.Generation);
        var generations = new Picker { Items = [new ComboItem("All generations", 0), .. Enumerable.Range(1, maxGeneration).Select(g => new ComboItem($"Gen {g} · {Regions[g - 1]}", g))], Value = 0, Width = 210 }.Id("chooser-generation");
        var typeNames = GameInfo.Strings.Types;
        var usedTypes = entries.SelectMany(e => new[] { e.Type1, e.Type2 }).Distinct().Order().ToList();
        var types = new Picker
        {
            Items = [new ComboItem("Any type", -1), .. usedTypes.Where(t => t < typeNames.Count).Select(t => new ComboItem(typeNames[t], t))],
            Value = -1, Width = 170, IconOf = v => v < 0 ? null : Sprite.TypeIcon((byte)v),
        }.Id("chooser-type");
        var count = Ui.Txt("", "muted small num").Mid().Id("chooser-count");
        var hint = Ui.Txt("", "faint small").Mid();

        // Results, as rows of tiles so only the visible rows are built
        const double tileWidth = 128, gap = 8;
        List<Entry> shown = [];
        int columns = Math.Max(1, (int)((width - 16 + gap) / (tileWidth + gap)));
        double tile = tileWidth;
        int highlight = 0;
        var rows = new ItemsControl { ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()) };
        var scroll = new ScrollViewer { Content = rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }.Id("chooser-results");
        var none = Ui.V(6, Ui.Ico("search", 26).Center().Res(Icon.ForegroundProperty, "Faint"), Ui.Txt("No Pokémon match", "strong").Center(), Ui.Txt("Try fewer letters, another number or range, or clear the filters", "muted small").Center())
            .Center().Mid().Show(false);

        var tiles = new Dictionary<int, Button>(); // the ones on screen
        Button Tile(Entry e, int index)
        {
            var name = Ui.Txt(e.Item.Text, "strong small").Center().Also(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxWidth = tile - 16; });
            var image = Ui.Img(picker.IconOf?.Invoke(e.Item.Value), 60, 50);
            var b = new Button
            {
                Width = tile, Height = 112, Padding = new Thickness(6, 8, 6, 6),
                Content = Ui.V(4, image.Center(), name, Ui.Txt($"#{e.Item.Value:000}", "faint caption num").Center()),
            }.Cls("species-tile").Named($"{e.Item.Text} #{e.Item.Value}").Id($"chooser-{e.Item.Value}");
            b.Classes.Set("current", e.Item.Value == picker.Value);
            b.Classes.Set("highlight", index == highlight);
            b.Click += (_, _) => close(e.Item.Value);
            b.AttachedToVisualTree += (_, _) => { tiles[index] = b; b.Classes.Set("highlight", index == highlight); };
            b.DetachedFromVisualTree += (_, _) => { if (tiles.GetValueOrDefault(index) == b) tiles.Remove(index); };
            return b;
        }

        void Fill()
        {
            var rowList = new List<int>();
            for (int i = 0; i < shown.Count; i += columns)
                rowList.Add(i);
            rows.ItemTemplate = new FuncDataTemplate<int>((start, _) =>
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = gap, Margin = new Thickness(0, 0, 0, gap) };
                for (int i = start; i < Math.Min(shown.Count, start + columns); i++)
                    row.Children.Add(Tile(shown[i], i));
                return row;
            });
            rows.ItemsSource = rowList;
        }

        void Apply()
        {
            var text = search.Text?.Trim() ?? "";
            var numbers = mode == 1 || ParseNumbers(text) is not null ? ParseNumbers(text) : null;
            IEnumerable<Entry> found = entries.Where(e => (generation == 0 || e.Generation == generation) && (type < 0 || e.Type1 == type || e.Type2 == type));
            if (text.Length != 0)
            {
                if (numbers is not null)
                    found = found.Where(e => numbers(e.Item.Value));
                else if (mode == 1)
                    found = [];
                else
                {
                    // Best name matches first, as in the small lists.
                    var order = Picker.Find([.. found.Select(e => e.Item)], text).Select((item, rank) => (item.Value, rank)).ToDictionary(z => z.Value, z => z.rank);
                    found = found.Where(e => order.ContainsKey(e.Item.Value)).OrderBy(e => order[e.Item.Value]);
                }
            }
            shown = [.. found];
            highlight = text.Length == 0 ? Math.Max(0, shown.FindIndex(e => e.Item.Value == picker.Value)) : 0;
            count.Text = shown.Count == entries.Count ? $"{shown.Count:N0} Pokémon" : $"{shown.Count:N0} of {entries.Count:N0}";
            hint.Text = mode == 1 && text.Length != 0 && numbers is null ? "Type a number such as 25, or a range such as 1-151." : "";
            none.IsVisible = shown.Count == 0;
            scroll.IsVisible = shown.Count != 0;
            Fill();
            if (shown.Count != 0)
                Dispatcher.UIThread.Post(() => Reveal(highlight), DispatcherPriority.Loaded);
        }

        void Reveal(int index)
        {
            if (index < 0 || index >= shown.Count)
                return;
            double rowHeight = 112 + gap, top = index / columns * rowHeight;
            if (top < scroll.Offset.Y)
                scroll.Offset = new Vector(0, top);
            else if (top + rowHeight > scroll.Offset.Y + scroll.Viewport.Height)
                scroll.Offset = new Vector(0, top + rowHeight - scroll.Viewport.Height);
        }

        void Move(int by)
        {
            if (shown.Count == 0)
                return;
            tiles.GetValueOrDefault(highlight)?.Classes.Set("highlight", false);
            highlight = Math.Clamp(highlight + by, 0, shown.Count - 1);
            tiles.GetValueOrDefault(highlight)?.Classes.Set("highlight", true);
            Reveal(highlight);
        }

        void SetPlaceholder() => search.PlaceholderText = mode == 1 ? "Pokédex number: 25, 1-151 or 1, 4, 7" : "Name, or a Pokédex number";
        SetPlaceholder();
        search.TextChanged += (_, _) => Apply();
        modes.SelectionChanged += (_, _) => { mode = Math.Max(0, modes.SelectedIndex); SetPlaceholder(); Apply(); search.Focus(); };
        generations.Edited += v => { generation = v; Apply(); };
        types.Edited += v => { type = v; Apply(); };
        var clear = Ui.Btn("Clear filters", () =>
        {
            (generation, type) = (0, -1);
            generations.Value = 0;
            types.Value = -1;
            search.Text = "";
            Apply();
        }, "x", "ghost small").Id("chooser-clear");

        var body = new DockPanel { Width = width, Height = height, LastChildFill = true };
        body.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Enter when shown.Count != 0: close(shown[highlight].Item.Value); break;
                case Key.Down: Move(columns); break;
                case Key.Up: Move(-columns); break;
                case Key.Right when !search.IsFocused || search.CaretIndex >= (search.Text?.Length ?? 0): Move(1); break;
                case Key.Left when !search.IsFocused || search.CaretIndex == 0: Move(-1); break;
                case Key.PageDown: Move(columns * 4); break;
                case Key.PageUp: Move(-columns * 4); break;
                default: return;
            }
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        // As many columns as fit, with the tiles widened to fill each row.
        scroll.SizeChanged += (_, _) =>
        {
            double room = scroll.Bounds.Width - 14;
            int fit = Math.Max(1, (int)((room + gap) / (tileWidth + gap)));
            double wide = Math.Floor((room - gap * (fit - 1)) / fit);
            if (fit != columns || Math.Abs(wide - tile) >= 1)
            {
                (columns, tile) = (fit, wide);
                Fill();
            }
        };

        var head = Ui.Row("*,Auto", 12, Ui.Txt("Choose a Pokémon", "h2"), Ui.IconBtn("x", "Close", () => close(null)).Id("chooser-close"));
        var filters = Ui.Wrap(10, search.Mid(), modes.Mid(), generations.Mid(), types.Mid(), clear.Mid(), count, hint).Pad(0, 12, 0, 14);
        body.Children.Add(head.Dock(Dock.Top));
        body.Children.Add(filters.Dock(Dock.Top));
        body.Children.Add(new Panel { Children = { scroll, none } });
        Apply();
        Dispatcher.UIThread.Post(() => { search.Focus(); search.CaretIndex = search.Text?.Length ?? 0; }, DispatcherPriority.Input);
        return body;
    }
}
