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
            _value = value;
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
        text = text?.Trim().Replace(",", "").Replace(" ", "") ?? "";
        if (text.Length == 0)
        {
            value = Math.Max(0, Min);
            return true;
        }
        if (HexDigits > 0)
        {
            text = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
            var ok = ulong.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex);
            value = hex;
            return ok;
        }
        return decimal.TryParse(text, Decimals > 0 ? NumberStyles.Float : NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    private void OnTyped()
    {
        if (_updating)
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
