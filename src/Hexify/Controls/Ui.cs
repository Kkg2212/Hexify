using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Hexify.Theme;

namespace Hexify.Controls;

/// <summary>Short helpers for building views in C#.</summary>
public static class Ui
{
    // Fluent modifiers
    public static T Cls<T>(this T c, params ReadOnlySpan<string> classes) where T : StyledElement
    {
        foreach (var s in classes)
        {
            foreach (var part in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                c.Classes.Add(part);
        }
        return c;
    }

    public static T At<T>(this T c, int row, int col = 0, int rowSpan = 1, int colSpan = 1) where T : Control
    {
        Grid.SetRow(c, row); Grid.SetColumn(c, col); Grid.SetRowSpan(c, rowSpan); Grid.SetColumnSpan(c, colSpan);
        return c;
    }

    public static T Dock<T>(this T c, Dock dock) where T : Control { DockPanel.SetDock(c, dock); return c; }
    public static T Pad<T>(this T c, double l, double t = double.NaN, double r = double.NaN, double b = double.NaN) where T : Layoutable
    {
        t = double.IsNaN(t) ? l : t; r = double.IsNaN(r) ? l : r; b = double.IsNaN(b) ? t : b;
        c.Margin = new Thickness(l, t, r, b);
        return c;
    }
    public static T W<T>(this T c, double w) where T : Layoutable { c.Width = w; return c; }
    public static T MaxW<T>(this T c, double w) where T : Layoutable { c.MaxWidth = w; return c; }
    public static T Left<T>(this T c) where T : Layoutable { c.HorizontalAlignment = HorizontalAlignment.Left; return c; }
    public static T Right<T>(this T c) where T : Layoutable { c.HorizontalAlignment = HorizontalAlignment.Right; return c; }
    public static T Center<T>(this T c) where T : Layoutable { c.HorizontalAlignment = HorizontalAlignment.Center; return c; }
    public static T Stretch<T>(this T c) where T : Layoutable { c.HorizontalAlignment = HorizontalAlignment.Stretch; return c; }
    public static T Mid<T>(this T c) where T : Layoutable { c.VerticalAlignment = VerticalAlignment.Center; return c; }
    public static T Top<T>(this T c) where T : Layoutable { c.VerticalAlignment = VerticalAlignment.Top; return c; }
    public static T Tip<T>(this T c, string? tip) where T : Control { ToolTip.SetTip(c, tip); return c; }
    public static T Res<T>(this T c, AvaloniaProperty property, string key) where T : StyledElement { c[!property] = new DynamicResourceExtension(key); return c; }
    public static T Named<T>(this T c, string name) where T : Control { Avalonia.Automation.AutomationProperties.SetName(c, name); return c; }
    /// <summary>Stable id so tests (and accessibility tools) can find a control.</summary>
    public static T Id<T>(this T c, string id) where T : Control { Avalonia.Automation.AutomationProperties.SetAutomationId(c, id); return c; }
    public static T Show<T>(this T c, bool visible) where T : Visual { c.IsVisible = visible; return c; }
    public static T Also<T>(this T c, Action<T> a) { a(c); return c; }

    // Layout
    public static StackPanel V(double gap, params IEnumerable<Control?> children) => Stack(Orientation.Vertical, gap, children);
    public static StackPanel Hz(double gap, params IEnumerable<Control?> children) => Stack(Orientation.Horizontal, gap, children);

    private static StackPanel Stack(Orientation o, double gap, IEnumerable<Control?> children)
    {
        var p = new StackPanel { Orientation = o, Spacing = gap };
        foreach (var c in children)
        {
            if (c is not null)
                p.Children.Add(c);
        }
        return p;
    }

    public static WrapPanel Wrap(double gap, params IEnumerable<Control?> children)
    {
        var p = new WrapPanel { ItemSpacing = gap, LineSpacing = gap };
        foreach (var c in children)
        {
            if (c is not null)
                p.Children.Add(c);
        }
        return p;
    }

    public static Grid G(string cols, string rows, params IEnumerable<Control?> children)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(cols), RowDefinitions = new RowDefinitions(rows) };
        foreach (var c in children)
        {
            if (c is not null)
                g.Children.Add(c);
        }
        return g;
    }

    /// <summary>A row whose columns follow <paramref name="cols"/>; children are placed left to right.</summary>
    public static Grid Row(string cols, double gap, params IEnumerable<Control?> children)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(cols), ColumnSpacing = gap };
        int i = 0;
        foreach (var c in children)
        {
            if (c is not null)
            {
                Grid.SetColumn(c, i);
                g.Children.Add(c);
            }
            i++;
        }
        return g;
    }

    /// <summary>Equal-width columns that keep the given gap; children fill row by row.</summary>
    public static Grid Cols(int columns, double gap, params IEnumerable<Control?> children)
    {
        var list = children.Where(c => c is not null).ToList();
        var rows = (list.Count + columns - 1) / columns;
        var g = new Grid { ColumnSpacing = gap, RowSpacing = gap };
        for (int i = 0; i < columns; i++) g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (int i = 0; i < rows; i++) g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < list.Count; i++) g.Children.Add(list[i]!.At(i / columns, i % columns));
        return g;
    }

    public static ScrollViewer Scroll(Control content, bool horizontal = false) => new()
    {
        Content = content,
        HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };

    /// <summary>Shows the page of the chosen tab. It comes in from the side its tab is on.</summary>
    public static Panel Pages(TabStrip tabs, IReadOnlyList<Control> pages, int start, Action<int>? shown = null)
    {
        var host = new Avalonia.Controls.Panel();
        host.Children.AddRange(pages);
        int at = -1;
        void Show()
        {
            var (from, to) = (at, Math.Max(0, tabs.SelectedIndex));
            at = to;
            shown?.Invoke(to);
            for (int i = 0; i < pages.Count; i++) pages[i].IsVisible = i == to;
            if (from >= 0 && from != to) Motion.Enter(pages[to], MotionPart.Pages, to > from ? 18 : -18, 0, 200);
        }
        tabs.SelectedIndex = Math.Clamp(start, 0, pages.Count - 1);
        tabs.SelectionChanged += (_, _) => Show();
        Show();
        return host;
    }

    // Pieces
    public static TextBlock Txt(string? text, string cls = "") => new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }.Cls(cls);
    public static Icon Ico(string name, double size = 16) => new(name, size);
    public static Image Img(IImage? source, double w = double.NaN, double h = double.NaN)
    {
        var i = new Image { Source = source, Width = w, Height = h, Stretch = Avalonia.Media.Stretch.Uniform };
        RenderOptions.SetBitmapInterpolationMode(i, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        return i;
    }
    public static Border Line() => new Border().Cls("line");

    /// <summary>A section of a page: its contents under a hairline (see Border.card in Styles.axaml).</summary>
    public static Border Card(params IEnumerable<Control?> children) => new Border { Child = V(12, children) }.Cls("card");

    /// <summary>A filled box for things that hold something, like slots or a list to pick from.</summary>
    public static Border Panel(params IEnumerable<Control?> children) => new Border { Child = V(12, children) }.Cls("panel");

    public static Border Section(string title, params IEnumerable<Control?> children)
        => Card([Txt(title, "h3"), .. children]);

    public static Border Section(string title, Button action, params IEnumerable<Control?> children) => SectionWith(title, action, children);

    public static Border SectionWith(string title, Control? action, params IEnumerable<Control?> children)
        => Card([Row("*,Auto", 8, Txt(title, "h3"), action), .. children]);

    public static Border Chip(string text, string cls = "", string? icon = null)
    {
        var kind = cls.Split(' ')[0];
        Control content = Txt(text, "caption strong " + kind);
        if (icon is not null)
            content = Hz(4, Ico(icon, 12).Also(i => { if (kind is "ok" or "bad" or "warn") i.Res(Icon.ForegroundProperty, char.ToUpperInvariant(kind[0]) + kind[1..]); }), content);
        return new Border { Child = content }.Cls("chip", cls);
    }

    public static Button Btn(string? text, Action onClick, string? icon = null, string cls = "")
    {
        Control? content = (icon, text) switch
        {
            (not null, not null) => Hz(8, Ico(icon, cls.Contains("small") ? 13 : 15), Txt(text)),
            (not null, null) => Ico(icon, cls.Contains("small") ? 14 : 16),
            _ => Txt(text),
        };
        var b = new Button { Content = content }.Cls(cls);
        if (text is null)
            b.Cls("icon");
        if (text is not null)
            b.Named(text);
        b.Click += (_, _) => onClick();
        return b;
    }

    public static Button IconBtn(string icon, string tip, Action onClick, string cls = "ghost") => Btn(null, onClick, icon, cls).Tip(tip).Named(tip);

    public static Button MenuBtn(string? text, string icon, Func<IEnumerable<Control>> items, string cls = "", string? tip = null)
    {
        Button b = null!;
        b = Btn(text, () => OpenMenu(b, items()), icon, cls).Tip(tip);
        if (tip is not null && text is null)
            b.Named(tip);
        return b;
    }

    /// <summary>Raised for every menu that opens, so tests can run its commands.</summary>
    public static event Action<MenuFlyout>? MenuOpened;

    public static void OpenMenu(Control target, IEnumerable<Control> items, PlacementMode placement = PlacementMode.BottomEdgeAlignedLeft)
    {
        var f = new MenuFlyout { Placement = placement };
        foreach (var i in items)
            f.Items.Add(i);
        f.ShowAt(target);
        MenuOpened?.Invoke(f);
    }

    public static MenuItem Item(string text, Action onClick, string? icon = null, KeyGesture? gesture = null, bool enabled = true)
    {
        var m = new MenuItem { Header = text, IsEnabled = enabled, InputGesture = gesture };
        if (icon is not null)
            m.Icon = Ico(icon, 15);
        m.Click += (_, _) => onClick();
        return m;
    }

    public static MenuItem Sub(string text, string? icon, params IEnumerable<Control> items)
    {
        var m = new MenuItem { Header = text };
        if (icon is not null)
            m.Icon = Ico(icon, 15);
        foreach (var i in items)
            m.Items.Add(i);
        return m;
    }

    public static Separator Sep() => new();

    public static Border Empty(string icon, string title, string text, Control? action = null) => new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        MaxWidth = 420,
        Padding = new Thickness(24),
        Child = V(10, Ico(icon, 34).Center().Res(Icon.ForegroundProperty, "Faint"), Txt(title, "h3").Center(),
            new TextBlock { Text = text, TextAlignment = TextAlignment.Center }.Cls("muted wrap"), action?.Center()),
    };
}
