using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Hexify.Theme;
using PKHeX.Core;

namespace Hexify.Controls;

/// <summary>Why a flag is highlighted.</summary>
public enum Mark { None, Good, Hint, Bad, Current }

public sealed record FlagItem(int Index, string Name, IImage? Icon = null, Mark Mark = Mark.None, string? Number = null);

/// <summary>A column of a <see cref="Lists.Table{T}"/>. Width uses grid syntax: "*", "Auto" or pixels.</summary>
public sealed record Col<T>(string Header, string Width, Func<Form, T, Control> Cell);

/// <summary>Long lists. Only visible rows exist as controls, so thousands of entries stay fast.</summary>
public static class Lists
{
    /// <summary>A scrolling list whose rows have their own fields. Rows re-read their values when the parent form refreshes.</summary>
    public static Control Virtual<T>(Form parent, Func<IReadOnlyList<T>> items, Func<Form, T, Control> row, double height = double.NaN) where T : notnull
    {
        var live = new Dictionary<Control, Form>();
        var list = new ItemsControl { ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()) };
        list.ItemTemplate = new FuncDataTemplate<T>((item, _) =>
        {
            if (item is null)
                return new Panel();
            var f = new Form();
            f.Edited += () => parent.Set(() => { });
            var c = row(f, item);
            c.AttachedToVisualTree += (_, _) => { live[c] = f; f.Refresh(); };
            c.DetachedFromVisualTree += (_, _) => live.Remove(c);
            return c;
        });
        IReadOnlyList<T>? shown = null;
        void Update()
        {
            var now = items();
            if (shown is null || !ReferenceEquals(now, shown) && !now.SequenceEqual(shown))
                list.ItemsSource = now;
            shown = now;
            foreach (var f in live.Values.ToArray())
                f.Refresh();
        }
        Update();
        parent.OnRefresh(Update);
        return new ScrollViewer { Content = list, Height = height, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    }

    /// <summary>Searchable checklist with All and None buttons that act on the rows currently shown.</summary>
    public static Control Flags(Form f, IReadOnlyList<FlagItem> items, Func<int, bool> get, Action<int, bool> set, double height = 380, params Control[] extra)
        => Flags(f, () => items, get, set, height, extra);

    public static Control Flags(Form f, Func<IReadOnlyList<FlagItem>> source, Func<int, bool> get, Action<int, bool> set, double height = 380, params Control[] extra)
    {
        var search = new TextBox { PlaceholderText = "Filter", MinWidth = 120 };
        IReadOnlyList<FlagItem>? all = null;
        IReadOnlyList<FlagItem> shown = [];
        string query = "";
        IReadOnlyList<FlagItem> Filter()
        {
            var now = source();
            if (ReferenceEquals(now, all) && query == (search.Text ?? ""))
                return shown;
            all = now;
            query = search.Text ?? "";
            var q = Picker.Fold(query.Trim());
            return shown = q.Length == 0 ? now : [.. now.Where(i => Picker.Fold(i.Name).Contains(q, StringComparison.Ordinal) || i.Index.ToString() == q)];
        }
        search.TextChanged += (_, _) => f.Refresh();

        void SetAll(bool value) => f.Set(() => { foreach (var i in Filter()) set(i.Index, value); });
        var count = f.Label(() => $"{source().Count(i => get(i.Index)):N0} of {source().Count:N0}", "muted small num");
        var bar = Ui.Row("*,Auto,Auto,Auto,Auto", 8, search, count, Ui.Hz(6, extra), Ui.Btn("All", () => SetAll(true), null, "small"), Ui.Btn("None", () => SetAll(false), null, "small"));
        var list = Virtual(f, Filter, (rf, i) =>
        {
            var check = rf.Check(null, () => get(i.Index), v => set(i.Index, v)).Named(i.Name);
            var text = Ui.Txt(i.Name).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis);
            var row = Ui.Row("Auto,Auto,*,Auto", 8, check, i.Icon is null ? new Panel() : Ui.Img(i.Icon, 22, 22), text, MarkOf(i) ?? (i.Number is null ? null : Ui.Txt(i.Number, "faint caption num")));
            row.Background = Brushes.Transparent;
            row.MinHeight = 29;
            row.Margin = new Thickness(0, 0, 10, 0); // keeps the numbers clear of the scroll bar
            row.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
            row.PointerReleased += (_, e) => { if (e.Source is not CheckBox && !check.IsPointerOver) check.IsChecked = check.IsChecked != true; };
            return row;
        });
        return Ui.G("*", "Auto,*", bar.Pad(0, 0, 0, 8).At(0), new Border { Child = list, Height = height, Padding = new Thickness(10, 4) }.Cls("inset").At(1));
    }

    private static Control? MarkOf(FlagItem i) => i.Mark switch
    {
        Mark.Good => Ui.Chip("Standard", "ok"),
        Mark.Current => Ui.Chip("Known", "accent"),
        Mark.Hint => Ui.Chip("By evolution", "warn"),
        Mark.Bad => Ui.Chip("Non-standard", "warn"),
        _ => null,
    };

    /// <summary>Spreadsheet-like table with typed cells and a fixed header.</summary>
    public static Control Table<T>(Form f, Func<IReadOnlyList<T>> rows, double height, params Col<T>[] cols) where T : notnull
    {
        var widths = string.Join(',', cols.Select(c => c.Width));
        var head = Ui.Row(widths, 8, cols.Select(c => Ui.Txt(c.Header, "muted small strong"))).Pad(10, 6, 18, 6);
        // Rows stop short of the scroll bar by as much as the header does, so cells line up under their headings.
        var list = Virtual(f, rows, (rf, item) => Ui.Row(widths, 8, cols.Select(c => c.Cell(rf, item))).Also(r => { r.MinHeight = 36; r.Margin = new Thickness(0, 0, 14, 0); }));
        return new Border { Child = Ui.G("*", "Auto,Auto,*", head.At(0), Ui.Line().At(1), list.Pad(10, 4, 4, 4).At(2)), Height = height }.Cls("inset");
    }

    /// <summary>List of entries on the left, the selected entry's fields on the right.</summary>
    public static Control MasterDetail<T>(Form parent, Func<IReadOnlyList<T>> items, Func<T, Control> label, Func<Form, T, Control> detail, double listWidth = 220, double height = 520, Control? header = null, int start = 0, Action<T>? opened = null) where T : notnull
        => MasterDetail(parent, items, (_, i) => label(i), detail, listWidth, height, header, start, opened);

    /// <param name="start">Row to open first.</param>
    /// <param name="opened">Called with the row being shown, so a page can come back to it after undo.</param>
    public static Control MasterDetail<T>(Form parent, Func<IReadOnlyList<T>> items, Func<Form, T, Control> label, Func<Form, T, Control> detail, double listWidth = 220, double height = 520, Control? header = null, int start = 0, Action<T>? opened = null) where T : notnull
    {
        var host = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top };
        var list = new ListBox { SelectionMode = SelectionMode.Single | SelectionMode.AlwaysSelected };
        var live = new Dictionary<Control, Form>();
        list.ItemTemplate = new FuncDataTemplate<T>((item, _) =>
        {
            if (item is null)
                return new Panel();
            var f = new Form();
            var c = label(f, item);
            c.AttachedToVisualTree += (_, _) => { live[c] = f; f.Refresh(); };
            c.DetachedFromVisualTree += (_, _) => live.Remove(c);
            return c;
        });
        Form? current = null;
        T? open = default;
        void Open()
        {
            if (list.SelectedItem is not T item)
            {
                if (list.ItemCount == 0)
                    (host.Content, current, open) = (Ui.Txt("Nothing matches", "muted").Pad(4, 10), null, default);
                return;
            }
            if (current is not null && EqualityComparer<T>.Default.Equals(open, item))
                return;
            open = item;
            var f = new Form();
            f.Edited += () => parent.Set(() => { });
            current = f;
            opened?.Invoke(item);
            host.Content = detail(f, item);
            // Running through the list with the arrow keys shows each entry as it is.
            if (host.IsLoaded && !Motion.Keyboard) Motion.Enter(host, MotionPart.Pages, 0, 6, 160);
        }
        list.SelectionChanged += (_, _) => Open();
        IReadOnlyList<T>? shown = null;
        parent.OnRefresh(() =>
        {
            var now = items();
            if (shown is null || !ReferenceEquals(now, shown) && !now.SequenceEqual(shown))
            {
                var old = list.SelectedIndex;
                var keep = open is null ? -1 : now.ToList().IndexOf(open);
                list.ItemsSource = shown = now;
                list.SelectedIndex = keep >= 0 ? keep : Math.Clamp(old, -1, now.Count - 1) is var i && i < 0 && now.Count > 0 ? 0 : i;
                Open();
            }
            foreach (var f in live.Values.ToArray())
                f.Refresh();
            current?.Refresh();
        });
        list.ItemsSource = shown = items();
        if (shown.Count > 0)
            list.SelectedIndex = Math.Clamp(start, 0, shown.Count - 1);
        else
            Open();
        list.AttachedToVisualTree += (_, _) => { if (list.SelectedIndex > 0) list.ScrollIntoView(list.SelectedIndex); };
        var left = new Border { Child = header is null ? list : new DockPanel { Children = { header.Dock(Dock.Top), list } }, Width = listWidth }.Cls("inset");
        // Selecting the first entry must not scroll the whole page to the list; only keyboard use moves the page along.
        left.AddHandler(Control.RequestBringIntoViewEvent, (_, e) => { if (!list.IsKeyboardFocusWithin) e.Handled = true; });
        return Ui.Row("Auto,*", 18, left, Ui.Scroll(host.Pad(0, 0, 12, 0))).Also(g => g.Height = height);
    }
}
