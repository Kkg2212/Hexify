using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Hexify.Controls;

/// <summary>Text box for whole numbers (decimal or hexadecimal) that keeps its value inside a range.</summary>
public sealed class NumberBox : TextBox
{
    protected override Type StyleKeyOverride => typeof(TextBox);

    public decimal Min { get; set; }
    public decimal Max { get; set; } = int.MaxValue;
    public int HexDigits { get; set; }
    public int PadDigits { get; set; }
    public int Decimals { get; set; }
    public decimal Step { get; set; } = 1;
    /// <summary>Emptying the box changes nothing until a number is typed. For fields where 0 would remove something.</summary>
    public bool KeepWhenEmpty { get; set; }
    private decimal _value;
    private bool _updating;

    /// <summary>Raised only for changes the user makes.</summary>
    public event Action<decimal>? Edited;

    public NumberBox()
    {
        Classes.Add("num");
        Text = "0";
        // TextChanged runs after Show has cleared _updating, so it would write rounded values back.
        TextChanging += (_, _) => OnTyped();
    }

    public decimal Value
    {
        get => _value;
        set
        {
            var same = _value == value;
            _value = value;
            if (IsFocused && same && KeepWhenEmpty && string.IsNullOrWhiteSpace(Text))
                return;
            // While typing, keep what the user wrote as long as it means the same number ("05", "").
            if (IsFocused && TryParse(Text, out var typed) && typed == value)
                return;
            Show();
        }
    }

    private void Show()
    {
        _updating = true;
        try { Text = Format(_value); }
        finally { _updating = false; }
    }

    private string Format(decimal v)
    {
        if (HexDigits > 0)
            return ((ulong)v).ToString("X" + HexDigits, CultureInfo.InvariantCulture);
        if (Decimals > 0)
            return v.ToString("0." + new string('#', Decimals), CultureInfo.InvariantCulture);
        return PadDigits > 0 ? ((long)v).ToString("D" + PadDigits, CultureInfo.InvariantCulture) : v.ToString("0", CultureInfo.InvariantCulture);
    }

    private bool TryParse(string? text, out decimal value)
    {
        text = text?.Trim() ?? "";
        if (text.Length == 0)
        {
            value = Math.Max(0, Min);
            return true;
        }
        if (HexDigits > 0)
        {
            text = text.Replace(",", "").Replace(" ", "");
            text = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
            var ok = ulong.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex);
            value = hex;
            return ok;
        }
        return TryParseNumber(text, Decimals > 0, CultureInfo.CurrentCulture, out value);
    }

    /// <summary>
    /// Reads a number the way people write it in any region: 1.5 and 1,5 are the same, and 1,234.5 and 1.234,5 are too.
    /// A separator is never just dropped, which would turn 1,5 into 15. The fields themselves always show a point, so a
    /// single point is a decimal point everywhere; a single comma is one unless the region groups thousands with it.
    /// </summary>
    internal static bool TryParseNumber(string text, bool decimals, CultureInfo culture, out decimal value)
    {
        value = 0;
        text = text.Trim().Replace('٫', '.').Replace('٬', '\'').Replace('’', '\'').Replace('\u00A0', ' ').Replace('\u202F', ' ');
        int point = text.LastIndexOf('.'), comma = text.LastIndexOf(',');
        char mark = '\0'; // the decimal separator
        if (point >= 0 && comma >= 0)
            mark = point > comma ? '.' : ',';
        else if (decimals && point >= 0)
            mark = '.';
        else if (decimals && comma >= 0 && !(culture.NumberFormat.NumberGroupSeparator == "," && IsGrouped(text, ',')))
            mark = ',';

        int at = mark == '\0' ? -1 : text.LastIndexOf(mark);
        var (whole, rest) = at < 0 ? (text, "") : (text[..at], text[(at + 1)..]);
        if (at >= 0 && !decimals)
            return false;
        if (whole.IndexOfAny([',', '.', ' ', '\'']) is >= 0 and var first)
        {
            if (whole[first] == mark || !IsGrouped(whole, whole[first]))
                return false;
            whole = whole.Replace(whole[first].ToString(), "");
        }
        return decimal.TryParse(at < 0 ? whole : $"{whole}.{rest}", decimals ? NumberStyles.Float : NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Thousands in groups of three, such as 12,345,678.</summary>
    private static bool IsGrouped(string text, char separator)
    {
        var parts = text.TrimStart('-', '+').Split(separator);
        return parts.Length > 1 && parts[0].Length is >= 1 and <= 3 && parts[0][0] != '0' && parts.Skip(1).All(p => p.Length == 3) && parts.All(p => p.All(char.IsAsciiDigit));
    }

    private void OnTyped()
    {
        if (_updating)
        {
            Classes.Set("invalid", false);
            return;
        }
        if (KeepWhenEmpty && string.IsNullOrWhiteSpace(Text))
        {
            Classes.Set("invalid", false);
            return;
        }
        var valid = TryParse(Text, out var v);
        Classes.Set("invalid", !valid);
        if (valid)
            Commit(v);
    }

    private void Commit(decimal v)
    {
        var clamped = Math.Clamp(v, Min, Max);
        if (clamped == _value)
        {
            if (clamped != v)
                Show();
            return;
        }
        _value = clamped;
        if (clamped != v)
        {
            Show();
            CaretIndex = Text?.Length ?? 0;
        }
        Edited?.Invoke(clamped);
    }

    private void Nudge(decimal delta)
    {
        Commit(Math.Clamp(_value + delta, Min, Max));
        Show();
        SelectAll();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Up or Key.Down && !IsReadOnly)
        {
            var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? Step * 10 : Step;
            Nudge(e.Key == Key.Up ? step : -step);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Enter)
            Show();
        base.OnKeyDown(e);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (IsFocused && !IsReadOnly && e.Delta.Y != 0)
        {
            Nudge(e.Delta.Y > 0 ? Step : -Step);
            e.Handled = true;
            return;
        }
        base.OnPointerWheelChanged(e);
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        SelectAll();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        Classes.Set("invalid", false);
        Show(); // drop anything unparseable and tidy the formatting
    }
}
