using System.ComponentModel;
using System.Reflection;
using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Views;

namespace Hexify.Editors;

/// <summary>Builds fields for any object from its public properties. Used where PKHeX shows a raw property grid.</summary>
public static class PropertyPanel
{
    private static readonly string[] Hidden = ["Data", "Raw", "Buffer", "SAV", "State", "Metadata", "Blocks", "AllBlocks", "Accessor", "Personal", "HeldItems", "Span"];

    /// <param name="changed">Called after an edit, e.g. to write a copied object back.</param>
    /// <param name="readOnly">Properties to show but never change.</param>
    /// <param name="skipDeclaredBy">Leave out properties a subclass doesn't implement itself, such as <see cref="PKHeX.Core.SaveFile"/>'s defaults.</param>
    public static Control Build(Form f, Func<object> get, Action<object>? changed = null, int depth = 0, string filter = "", double labelWidth = 190, IReadOnlyCollection<string>? readOnly = null, Type? skipDeclaredBy = null)
    {
        var panel = Ui.V(8);
        var type = get().GetType();
        foreach (var p in Properties(type))
        {
            if (skipDeclaredBy is not null && p.DeclaringType == skipDeclaredBy)
                continue;
            if (filter.Length != 0 && !Loc.Words(p.Name).Contains(filter, StringComparison.OrdinalIgnoreCase) && !p.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                continue;
            if (Field(f, get, p, changed, depth, labelWidth, readOnly?.Contains(p.Name) == true) is { } row)
                panel.Children.Add(row);
        }
        if (panel.Children.Count == 0)
            panel.Children.Add(Ui.Txt(filter.Length == 0 ? "There is nothing to edit here." : "No matching property.", "muted"));
        return panel;
    }

    private static IEnumerable<PropertyInfo> Properties(Type type) => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanRead && p.GetMethod!.IsPublic && p.GetIndexParameters().Length == 0 && !p.PropertyType.IsByRefLike && !Hidden.Contains(p.Name) && !p.Name.EndsWith("Extension", StringComparison.Ordinal) && p.GetCustomAttribute<BrowsableAttribute>()?.Browsable != false)
        .GroupBy(p => p.Name).Select(g => g.OrderBy(p => p.DeclaringType == type ? 0 : 1).First());

    private static Control? Field(Form f, Func<object> get, PropertyInfo p, Action<object>? changed, int depth, double labelWidth, bool locked = false)
    {
        bool write = p.SetMethod?.IsPublic == true && !locked;
        var label = p.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? Loc.Words(p.Name);
        // Some values can't be read for every save. Check once before showing the field, and never let a later read fail.
        object? last;
        try { last = p.GetValue(get()); }
        catch (TargetInvocationException) { return null; }
        object? Value()
        {
            try { return last = p.GetValue(get()); }
            catch (TargetInvocationException) { return last; }
        }
        T Read<T>() => Value() is { } v ? (T)Convert.ChangeType(v, typeof(T), System.Globalization.CultureInfo.InvariantCulture) : default!;
        void Store(object? v)
        {
            var o = get();
            try { p.SetValue(o, v); }
            catch (Exception ex) when (ex is TargetInvocationException or ArgumentException or InvalidCastException or OverflowException)
            {
                // The game data refused the value; say so instead of failing.
                var why = ex is TargetInvocationException { InnerException: { } inner } ? inner.Message : ex.Message;
                Dialogs.Toast($"{label} can't be set to that: {why}", "triangle-alert", bad: true);
                return;
            }
            changed?.Invoke(o);
        }
        void Number(decimal v) => Store(Convert.ChangeType(v, p.PropertyType, System.Globalization.CultureInfo.InvariantCulture));
        var t = p.PropertyType;
        var tip = p.GetCustomAttribute<DescriptionAttribute>()?.Description;

        Control? field = null;
        try
        {
            if (t == typeof(bool)) field = f.Toggle(null, () => Read<bool>(), v => Store(v));
            else if (t.IsEnum) field = Enumeration(f, t, () => Value() ?? Enum.ToObject(t, 0), Store);
            else if (t == typeof(string)) field = f.Text(() => Value() as string ?? "", v => Store(v), 0, 260);
            else if (t == typeof(float)) field = f.Dec(() => Read<float>(), v => Store(v), -1e15f, 1e15f, 6, 160);
            else if (t == typeof(double)) field = f.Dec(() => (float)Read<double>(), v => Store((double)v), -1e15f, 1e15f, 6, 160);
            else if (t == typeof(decimal)) field = f.Num(() => Read<decimal>(), v => Store(v), decimal.MinValue, decimal.MaxValue, 160).Also(b => b.Decimals = 6);
            else if (Limits(t) is { } range) field = f.Num(() => Value() is { } v ? Convert.ToDecimal(v) : 0, Number, range.Min, range.Max, 160);
            else if (t == typeof(DateTime)) field = Parts.When(f, () => Value() is DateTime d ? d : new DateTime(2000, 1, 1), v => Store(v), true, new DateTime(1970, 1, 1));
            else if (depth < 2 && t is { IsClass: true, IsArray: false } && last is { } child && child is not (System.Collections.IEnumerable or Delegate) && t.Namespace?.StartsWith("PKHeX", StringComparison.Ordinal) == true && Properties(t).Any())
                return new Expander { Header = label, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, Content = Build(f, () => Value() ?? child, o => { if (write) Store(o); else changed?.Invoke(get()); }, depth + 1, "", labelWidth - 20) };
        }
        catch (TargetInvocationException) { return null; } // value isn't available for this save
        if (field is null)
            return null;
        field.IsEnabled = write;
        return f.Row(label, field, Privacy.IsSecret(p.Name) ? Privacy.Shown : null, tip, labelWidth);
    }

    private static Control Enumeration(Form f, Type t, Func<object> get, Action<object> set)
    {
        var values = Enum.GetValues(t).Cast<object>().Distinct().ToList();
        var items = values.Select((v, i) => new PKHeX.Core.ComboItem(Loc.Raw($"{t.Name}.{v}") ?? Loc.Words(v.ToString()!), i)).ToList();
        return f.Pick(items, () => values.IndexOf(get()), i => set(values[i]), null, false, 260);
    }

    private static (decimal Min, decimal Max)? Limits(Type t) => Type.GetTypeCode(t) switch
    {
        TypeCode.Byte => (0, byte.MaxValue), TypeCode.SByte => (sbyte.MinValue, sbyte.MaxValue), TypeCode.UInt16 => (0, ushort.MaxValue), TypeCode.Int16 => (short.MinValue, short.MaxValue),
        TypeCode.UInt32 => (0, uint.MaxValue), TypeCode.Int32 => (int.MinValue, int.MaxValue), TypeCode.UInt64 => (0, ulong.MaxValue), TypeCode.Int64 => (long.MinValue, long.MaxValue),
        _ => null,
    };
}
