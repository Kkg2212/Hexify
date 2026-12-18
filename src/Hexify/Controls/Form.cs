using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Controls;

/// <summary>
/// Connects controls to data with plain getters and setters. After any edit every field re-reads its value,
/// so dependent fields (stats, legality, names) always show what is really stored.
/// </summary>
public sealed class Form
{
    private readonly List<Action> _refresh = [];
    private int _lock, _generation;
    private bool _again;

    public event Action? Edited;
    public bool IsRefreshing => _lock > 0;
    /// <summary>While this returns true, edits are dropped and the fields show the stored values again.</summary>
    public Func<bool>? ReadOnly { get; set; }

    public void Refresh()
    {
        if (_lock > 0) { _again = true; return; }
        _lock++;
        try { foreach (var a in _refresh.ToArray()) a(); }
        finally { _lock--; }
        if (_again) { _again = false; Refresh(); }
    }

    /// <summary>Runs a user edit, then refreshes every field.</summary>
    public void Set(Action apply)
    {
        if (_lock > 0)
            return;
        if (ReadOnly?.Invoke() == true)
        {
            Refresh();
            return;
        }
        apply();
        Edited?.Invoke();
        Refresh();
    }

    private bool _warned;

    public T Track<T>(T control, Action<T> refresh)
    {
        void Run()
        {
            // A value a damaged or hacked save holds can be one the engine can't show (an impossible date, an item
            // past the end of a list). That field is skipped; the rest of the page keeps working.
            try { refresh(control); }
            catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or OverflowException or InvalidCastException or FormatException or KeyNotFoundException)
            {
                Errors.Report(ex, show: false);
                if (!_warned)
                {
                    _warned = true;
                    Dialogs.Toast("Some values in this save are out of range and can't be shown", "triangle-alert");
                }
            }
        }
        _refresh.Add(Run);
        _lock++;
        try { Run(); } finally { _lock--; }
        return control;
    }

    public void OnRefresh(Action action) => _refresh.Add(action);
    // Text and date controls can post change notifications after the form has been rebuilt.
    public void Clear()
    {
        _generation++;
        _refresh.Clear();
    }

    // Fields
    public NumberBox Num(Func<decimal> get, Action<decimal> set, decimal min = 0, decimal max = int.MaxValue, double width = double.NaN, int pad = 0)
    {
        var b = new NumberBox { Min = min, Max = max, PadDigits = pad, Width = width };
        b.Edited += v => Set(() => set(v));
        return Track(b, x => x.Value = get());
    }

    public NumberBox Num(Func<int> get, Action<int> set, int min = 0, int max = int.MaxValue, double width = double.NaN, int pad = 0)
        => Num(() => (decimal)get(), v => set((int)v), min, max, width, pad);

    public NumberBox Hex(Func<ulong> get, Action<ulong> set, int digits, double width = double.NaN)
    {
        var max = digits >= 16 ? ulong.MaxValue : (1UL << (digits * 4)) - 1;
        var b = new NumberBox { Min = 0, Max = max, HexDigits = digits, Width = width, MaxLength = digits }.Cls("mono");
        b.Edited += v => Set(() => set((ulong)v));
        return Track(b, x => x.Value = get());
    }

    public NumberBox Dec(Func<float> get, Action<float> set, float min, float max, int decimals = 4, double width = double.NaN)
    {
        static decimal Safe(float f) => float.IsFinite(f) ? (decimal)Math.Clamp(f, -1e15f, 1e15f) : 0;
        var b = new NumberBox { Min = Safe(min), Max = Safe(max), Decimals = decimals, Width = width };
        b.Edited += v => Set(() => set((float)v));
        return Track(b, x => x.Value = Safe(get()));
    }

    public TextBox Text(Func<string> get, Action<string> set, int maxLength = 0, double width = double.NaN)
    {
        var b = new TextBox { MaxLength = maxLength, Width = width };
        int generation = _generation;
        b.TextChanged += (_, _) => { if (generation == _generation && !IsRefreshing && b.Text != get()) Set(() => set(b.Text ?? "")); };
        b.LostFocus += (_, _) => { _lock++; b.Text = get(); _lock--; };
        return Track(b, x =>
        {
            var v = get();
            // Never rewrite the box the user is typing in; it shows the stored value again when they leave it.
            if (!x.IsFocused && x.Text != v)
                x.Text = v;
        });
    }

    public Switch Toggle(string? text, Func<bool> get, Action<bool> set)
    {
        var b = new Switch { Content = text };
        if (text is not null)
            b.Named(text);
        b.IsCheckedChanged += (_, _) => Set(() => set(b.IsChecked == true));
        return Track(b, x => x.IsChecked = get());
    }

    /// <summary>A button that stays highlighted while the value is true. Good for short sets such as languages or badges.</summary>
    public Button Pill(object content, Func<bool> get, Action<bool> set, string? name = null)
    {
        var b = new Button { Content = content is string s ? Ui.Txt(s) : content }.Cls("small");
        if ((name ?? content as string) is { } n)
            b.Named(n);
        b.Click += (_, _) => Set(() => set(!get()));
        return Track(b, x =>
        {
            var on = get();
            x.Classes.Set("on", on);
            Avalonia.Automation.AutomationProperties.SetItemStatus(x, on ? "On" : "Off");
        });
    }

    public CheckBox Check(string? text, Func<bool> get, Action<bool> set)
    {
        var b = new CheckBox { Content = text };
        if (text is not null)
            b.Named(text);
        b.IsCheckedChanged += (_, _) => Set(() => set(b.IsChecked == true));
        return Track(b, x => x.IsChecked = get());
    }

    public Picker Pick(Func<IReadOnlyList<ComboItem>> items, Func<int> get, Action<int> set, Func<int, IImage?>? icon = null, bool numbers = false, double width = double.NaN)
    {
        var b = new Picker { IconOf = icon, ShowNumbers = numbers, Width = width };
        if (!double.IsNaN(width))
            b.HorizontalAlignment = HorizontalAlignment.Left;
        b.Edited += v => Set(() => set(v));
        IReadOnlyList<ComboItem>? last = null;
        return Track(b, x =>
        {
            var list = items();
            if (!ReferenceEquals(list, last))
                x.Items = last = list;
            x.Value = get();
        });
    }

    public Picker Pick(IReadOnlyList<ComboItem> items, Func<int> get, Action<int> set, Func<int, IImage?>? icon = null, bool numbers = false, double width = double.NaN)
        => Pick(() => items, get, set, icon, numbers, width);

    public Picker Pick(IReadOnlyList<string> names, Func<int> get, Action<int> set, double width = double.NaN)
        => Pick([.. names.Select((n, i) => new ComboItem(n, i))], get, set, null, false, width);

    public Picker PickEnum<T>(Func<T> get, Action<T> set, double width = double.NaN) where T : struct, Enum => PickEnumOf([.. Enum.GetValues<T>().Distinct()], get, set, width);

    public Picker PickEnumOf<T>(IReadOnlyList<T> values, Func<T> get, Action<T> set, double width = double.NaN) where T : struct, Enum
    {
        var items = values.Select(v => new ComboItem(Loc.Enum(v), Convert.ToInt32(v))).ToArray();
        return Pick(items, () => Convert.ToInt32(get()), v => set((T)Enum.ToObject(typeof(T), v)), null, false, width);
    }

    public CalendarDatePicker Date(Func<DateTime?> get, Action<DateTime?> set, DateTime? min = null, DateTime? max = null)
    {
        var b = new CalendarDatePicker { DisplayDateStart = min ?? new DateTime(2000, 1, 1), DisplayDateEnd = max ?? new DateTime(2099, 12, 31), HorizontalAlignment = HorizontalAlignment.Stretch, SelectedDateFormat = CalendarDatePickerFormat.Custom, CustomDateFormatString = "yyyy-MM-dd", MinHeight = 32 };
        int generation = _generation;
        b.SelectedDateChanged += (_, _) =>
        {
            if (generation == _generation && !IsRefreshing && b.SelectedDate?.Date != get()?.Date)
                Set(() => set(b.SelectedDate));
        };
        return Track(b, x => x.SelectedDate = get());
    }

    public TextBlock Label(Func<string?> get, string cls = "") => Track(Ui.Txt(null, cls), x => x.Text = get());

    public Image Pic(Func<IImage?> get, double w, double h) => Track(Ui.Img(null, w, h), x => x.Source = get());

    // Layout
    public const double LabelWidth = 112;

    /// <summary>Label on the left, field on the right. Hidden entirely when <paramref name="visible"/> returns false.</summary>
    public Control Row(string label, Control field, Func<bool>? visible = null, string? tip = null, double labelWidth = LabelWidth)
    {
        field.Named(label);
        if (!double.IsNaN(field.Width))
            field.HorizontalAlignment = HorizontalAlignment.Left;
        if (field.VerticalAlignment == VerticalAlignment.Stretch)
            field.VerticalAlignment = VerticalAlignment.Center; // a label on two lines must not stretch the field
        var text = Ui.Txt(label, "muted").Also(t => { t.Width = labelWidth; t.TextWrapping = TextWrapping.Wrap; });
        if (tip is not null)
            text.Tip(tip);
        var row = Ui.Row("Auto,*", 10, text, field);
        return visible is null ? row : Track(row, r => r.IsVisible = visible());
    }

    public T When<T>(T control, Func<bool> visible) where T : Control => Track(control, c => c.IsVisible = visible());
    public T EnabledWhen<T>(T control, Func<bool> enabled) where T : Control => Track(control, c => c.IsEnabled = enabled());

    /// <summary>Label above the field, for dense grids.</summary>
    public static StackPanel Stack(string label, Control field)
    {
        field.Named(label);
        return Ui.V(4, Ui.Txt(label, "muted small"), field);
    }
}
