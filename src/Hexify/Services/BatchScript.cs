using System.Globalization;
using System.Reflection;
using PKHeX.Core;

namespace Hexify.Services;

/// <summary>
/// Reads the batch editor's instructions. PKHeX's reader drops the lines it can't understand, and with its filter gone
/// a change applies to everyone, so one bad line stops the whole script here.
/// </summary>
internal static class BatchScript
{
    /// <exception cref="FormatException">A line can't be used. The message says which and why.</exception>
    public static IReadOnlyList<StringInstructionSet> Parse(string? text, SaveFile sav)
    {
        var sets = new List<StringInstructionSet>();
        var filters = new List<StringInstruction>();
        var changes = new List<StringInstruction>();
        int number = 0;
        foreach (var raw in (text ?? "").ReplaceLineEndings("\n").Split('\n'))
        {
            number++;
            var line = raw.TrimStart();
            while (line.StartsWith(';')) // starts the next set of filters and changes
            {
                Finish();
                line = line[1..].TrimStart();
            }
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal))
                continue;
            if (StringInstruction.TryParseFilter(line, out var filter))
            {
                filter = Decimal(filter, sav.BlankPKM, number);
                Check(filter, sav.BlankPKM, number);
                filters.Add(filter);
            }
            else if (StringInstruction.TryParseInstruction(line, out var change))
            {
                if (string.IsNullOrWhiteSpace(change.PropertyValue))
                    throw new FormatException($"Line {number}: every instruction needs a value.");
                changes.Add(Decimal(change, sav.BlankPKM, number));
            }
            else
            {
                throw new FormatException($"Line {number} can't be read: {line.TrimEnd()}\nWrite a filter like =Species=25 and a change like .CurrentLevel=50.");
            }
        }
        Finish();
        foreach (var set in sets)
            EntityBatchEditor.ScreenStrings(set.Instructions);
        return sets;

        void Finish()
        {
            // A filter only counts for the changes in its own set. Alone, it would look active and do nothing.
            if (changes.Count == 0 && filters.Count != 0)
                throw new FormatException("A filter has no change to go with it. Put the filter and its changes together, with no ; between them.");
            if (changes.Count != 0)
                sets.Add(new StringInstructionSet([.. filters], [.. changes]));
            filters.Clear();
            changes.Clear();
        }
    }

    /// <summary>False when a filter asks about something this Pokémon has no value for, which PKHeX counts as a match.</summary>
    public static bool CanCompare(StringInstructionSet set, PKM pk)
    {
        foreach (var filter in set.Filters)
        {
            if (EntityBatchEditor.Instance.TryGetHasProperty(pk, filter.PropertyName, out var pi) && MayBeEmpty(pi) && pi.GetValue(pk) is null)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Sizes and other fractions can be typed with a point or a comma. The engine reads them the way this computer's region
    /// writes them, and there the other sign can separate thousands: 1.5 would become 15.
    /// </summary>
    private static StringInstruction Decimal(StringInstruction line, PKM blank, int number)
    {
        if (!EntityBatchEditor.Instance.TryGetHasProperty(blank, line.PropertyName, out var pi) || pi.PropertyType != typeof(float) && pi.PropertyType != typeof(double) || line.Random
            || line.PropertyValue.Length == 0 || line.PropertyValue[0] is BatchEditingUtil.PointerToken or '$')
            return line;
        if (!Controls.NumberBox.TryParseNumber(line.PropertyValue, true, CultureInfo.CurrentCulture, out var value))
            throw new FormatException($"Line {number}: \"{line.PropertyValue.Trim()}\" isn't a value {line.PropertyName} can have.");
        // Calculations are read without regard to the region, plain values with it.
        var culture = line.Operation == InstructionOperation.Set ? CultureInfo.CurrentCulture : CultureInfo.InvariantCulture;
        return new StringInstruction(line.PropertyName, value.ToString(culture), line.Comparer, line.Operation);
    }

    private static bool MayBeEmpty(PropertyInfo pi) => pi.CanRead && Nullable.GetUnderlyingType(pi.PropertyType) is not null;

    private static void Check(StringInstruction filter, PKM blank, int line)
    {
        EntityBatchEditor.ScreenStrings([filter]); // turns names such as Pikachu into numbers
        var (name, value) = (filter.PropertyName, filter.PropertyValue);
        if (BatchFilters.FilterMods.Find(f => f.IsMatch(name)) is { } special)
        {
            if (filter.Comparer is not (InstructionComparer.IsEqual or InstructionComparer.IsNotEqual))
                throw new FormatException($"Line {line}: {name} can only be compared with = or !.");
            // A value these filters understand matches either "equal" or "different". One they don't matches neither.
            var usable = name == BatchEditingUtil.PROP_TYPENAME
                ? EntityBatchEditor.Instance.Types.Any(t => t.Name == value)
                : special.IsFiltered(blank, filter with { Comparer = InstructionComparer.IsEqual }) || special.IsFiltered(blank, filter with { Comparer = InstructionComparer.IsNotEqual });
            if (!usable)
                throw BadValue();
            return;
        }
        if (!EntityBatchEditor.Instance.TryGetHasProperty(blank, name, out var pi) || !pi.CanRead)
            throw new FormatException($"Line {line}: Pokémon in this game can't be filtered by {name}.");
        if (value.StartsWith(BatchEditingUtil.PointerToken) && EntityBatchEditor.Instance.TryGetHasProperty(blank, value.AsSpan(1), out var other))
        {
            if (!other.CanRead || !CanConvert(pi, blank, other.GetValue(blank) ?? ""))
                throw BadValue();
            return;
        }
        if (!CanConvert(pi, blank, value))
            throw BadValue();

        FormatException BadValue() => new($"Line {line}: \"{value.Trim()}\" isn't a value {name} can have.");
    }

    private static bool CanConvert(PropertyInfo pi, PKM blank, object value)
    {
        // An unreadable date turns into "no date" instead of failing.
        if (pi.PropertyType == typeof(DateOnly?))
            return value is DateOnly || DateOnly.TryParseExact(value.ToString(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
        try { pi.CompareTo(blank, value); return true; }
        catch (TargetInvocationException) { return true; } // the blank Pokémon's value is the problem, not the filter's
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException or ArgumentException or NotSupportedException) { return false; }
    }
}
