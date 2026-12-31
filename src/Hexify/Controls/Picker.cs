using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PKHeX.Core;

namespace Hexify.Controls;

/// <summary>Drop-down with search, pictures and optional highlighting, used for species, moves, items, locations and so on.</summary>
public sealed class Picker : Button
{
    protected override Type StyleKeyOverride => typeof(Button);
    private const int SearchThreshold = 12;

    private readonly TextBlock _text = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.Normal };
    private readonly Image _icon = new() { Width = 22, Height = 22, Stretch = Stretch.Uniform, IsVisible = false, Margin = new Thickness(0, 0, 7, 0) };
    private IReadOnlyList<ComboItem> _items = [];
    private int _value = int.MinValue;
    private Popup? _popup;

    /// <summary>Picture for a value, or null for none.</summary>
    public Func<int, IImage?>? IconOf { get; set; }
    /// <summary>Marks recommended values (for example moves the Pokémon can legally learn).</summary>
    public Func<int, bool>? Recommended { get; set; }
    /// <summary>Loads the list when the drop-down opens, for sources that are slow or change often.</summary>
    public Func<IReadOnlyList<ComboItem>>? ItemsOnOpen { get; set; }
    public bool ShowNumbers { get; set; }
    public double DropWidth { get; set; } = 300;
    /// <summary>Opens a larger chooser instead of the drop-down, for long lists such as species. It gets what was typed and returns the choice, or null.</summary>
    public Func<Picker, string, Task<int?>>? Chooser { get; set; }
    private bool _choosing;

    public event Action<int>? Edited;

    public Picker()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Padding = new Thickness(9, 0, 7, 0);
        MinWidth = 60;
        this.Cls("field");
        RenderOptions.SetBitmapInterpolationMode(_icon, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        Content = Ui.Row("Auto,*,Auto", 0, _icon, _text, Ui.Ico("chevrons-up-down", 13).Res(Icon.ForegroundProperty, "Faint").Pad(7, 0, 0, 0));
        Click += (_, _) => OpenList("");
    }

    public IReadOnlyList<ComboItem> Items
    {
        get => _items;
        set { _items = value; UpdateText(); }
    }

    public int Value
    {
        get => _value;
        set
        {
            if (_value == value && _text.Text is not null)
                return;
            _value = value;
            UpdateText();
        }
    }

    /// <summary>Shown while nothing is chosen (value int.MinValue).</summary>
    public string Placeholder { get; set; } = "";

    public void UpdateText()
    {
        ComboItem? match = null;
        foreach (var i in _items)
        {
            if (i.Value == _value) { match = i; break; }
        }
        _text.Text = match?.Text ?? (_value == int.MinValue ? Placeholder : $"({_value})");
        Classes.Set("unknown", match is null);
        _text.Res(TextBlock.ForegroundProperty, match is not null ? "Text" : _value == int.MinValue ? "Faint" : "Bad");
        if (IconOf is not null)
        {
            _icon.Source = _value == int.MinValue ? null : IconOf(_value);
            _icon.IsVisible = _icon.Source is not null;
        }
        Avalonia.Automation.AutomationProperties.SetHelpText(this, _text.Text);
    }

    /// <summary>Same as clicking an entry in the list.</summary>
    public void Choose(int value)
    {
        Close();
        if (value == _value)
            return;
        _value = value;
        UpdateText();
        Edited?.Invoke(value);
    }

    private void Close() => _popup?.IsOpen = false;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Down or Key.F4 && _popup?.IsOpen != true)
        {
            OpenList("");
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(e.Text) && _popup?.IsOpen != true)
        {
            OpenList(e.Text);
            e.Handled = true;
            return;
        }
        base.OnTextInput(e);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Close();
        base.OnDetachedFromVisualTree(e);
    }

    private void OpenList(string query)
    {
        if (!IsEffectivelyEnabled)
            return;
        if (ItemsOnOpen is not null)
            _items = ItemsOnOpen();
        if (Chooser is { } chooser)
        {
            Services.Errors.Forget(OpenChooser(chooser, query));
            return;
        }

        var list = new ListBox { Background = Brushes.Transparent, SelectionMode = SelectionMode.Single };
        list.ItemTemplate = new FuncDataTemplate<ComboItem>((item, _) => item is null ? new Panel() : BuildRow(item));
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        var search = new TextBox { PlaceholderText = Services.Loc.Text("Search"), Text = query, Margin = new Thickness(6, 6, 6, 2), IsVisible = _items.Count > SearchThreshold };
        search.Id("picker-search");
        var empty = Ui.Txt(Services.Loc.Text("No matches"), "faint small").Center().Pad(12).Show(false);

        void Apply()
        {
            var result = Find(_items, search.Text);
            list.ItemsSource = result;
            empty.IsVisible = result.Count == 0;
            if (string.IsNullOrWhiteSpace(search.Text))
            {
                var index = result.ToList().FindIndex(z => z.Value == _value);
                list.SelectedIndex = index;
                if (index >= 0)
                    Dispatcher.UIThread.Post(() => list.ScrollIntoView(index), DispatcherPriority.Background);
            }
            else if (result.Count > 0)
            {
                list.SelectedIndex = 0;
            }
        }

        Apply();
        search.TextChanged += (_, _) => Apply();

        void OnKey(object? _, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Escape: Close(); Focus(); break;
                case Key.Enter or Key.Tab when list.SelectedItem is ComboItem c: Choose(c.Value); Focus(); break;
                case Key.Down: Move(1); break;
                case Key.Up: Move(-1); break;
                case Key.PageDown: Move(9); break;
                case Key.PageUp: Move(-9); break;
                default: return;
            }
            e.Handled = true;
        }

        void Move(int by)
        {
            if (list.ItemCount == 0)
                return;
            list.SelectedIndex = Math.Clamp(list.SelectedIndex + by, 0, list.ItemCount - 1);
            list.ScrollIntoView(list.SelectedIndex);
        }

        list.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true) is { DataContext: ComboItem c })
                Choose(c.Value);
        }, RoutingStrategies.Bubble, true);

        var body = new Border
        {
            CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), MaxHeight = 360, Width = Math.Max(Bounds.Width, DropWidth), Margin = new Thickness(6, 4, 6, 10),
            Child = new DockPanel { Children = { search.Dock(Avalonia.Controls.Dock.Top), empty.Dock(Avalonia.Controls.Dock.Top), list } },
        }.Res(Border.BackgroundProperty, "Raised").Res(Border.BorderBrushProperty, "LineStrong").Res(Border.BoxShadowProperty, "ShadowMenu");
        body.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);

        if (_popup is null)
        {
            _popup = new Popup { PlacementTarget = this, Placement = PlacementMode.BottomEdgeAlignedLeft, IsLightDismissEnabled = true, HorizontalOffset = -6 };
            ((ISetLogicalParent)_popup).SetParent(this);
            _popup.Closed += (_, _) => Classes.Set("open", false);
        }
        _popup.Child = body;
        _popup.IsOpen = true;
        Classes.Set("open", true);
        Dispatcher.UIThread.Post(() =>
        {
            if (search.IsVisible) { search.Focus(); search.CaretIndex = search.Text?.Length ?? 0; }
            else list.Focus();
        }, DispatcherPriority.Input);
    }

    private async Task OpenChooser(Func<Picker, string, Task<int?>> chooser, string query)
    {
        if (_choosing)
            return;
        _choosing = true;
        try
        {
            if (await chooser(this, query) is { } value)
                Choose(value);
            Focus();
        }
        finally { _choosing = false; }
    }

    private Control BuildRow(ComboItem item)
    {
        var good = Recommended?.Invoke(item.Value) == true;
        Control? icon = null;
        if (IconOf?.Invoke(item.Value) is { } img)
            icon = Ui.Img(img, 24, 24).Pad(0, 0, 8, 0);
        var text = Ui.Txt(item.Text).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis);
        if (good)
            text.Cls("ok strong");
        Control? tail = good ? Ui.Ico("check", 13).Res(Icon.ForegroundProperty, "Ok") : ShowNumbers && item.Value > 0 ? Ui.Txt(item.Value.ToString(), "faint caption num") : null;
        return Ui.Row("Auto,*,Auto", 0, icon, text, tail?.Pad(8, 0, 0, 0));
    }

    /// <summary>Ranks matches: starts-with first, then word starts, then anywhere. Ignores case and accents; a number matches the id.</summary>
    public static IReadOnlyList<ComboItem> Find(IReadOnlyList<ComboItem> items, string? query)
    {
        query = query?.Trim();
        if (string.IsNullOrEmpty(query))
            return items;
        if (query.StartsWith('#'))
            query = query[1..];
        var q = Fold(query);
        var ranked = new List<(int Rank, int Order, ComboItem Item)>();
        for (int i = 0; i < items.Count; i++)
        {
            var name = Fold(items[i].Text);
            int rank = name == q ? 0 : name.StartsWith(q, StringComparison.Ordinal) ? 1
                : items[i].Value.ToString() == q ? 2
                : name.Contains(' ' + q, StringComparison.Ordinal) ? 3
                : name.Contains(q, StringComparison.Ordinal) ? 4 : -1;
            if (rank >= 0)
                ranked.Add((rank, i, items[i]));
        }
        ranked.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Order.CompareTo(b.Order));
        return ranked.ConvertAll(z => z.Item);
    }

    public static string Fold(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c is '’' ? '\'' : char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}
