using System.Globalization;
using PKHeX.Core;

namespace Hexify.Services;

/// <summary>
/// What a batch change means for the rest of a Pokémon. The engine sets one property at a time: it leaves a party
/// member's stats as they were, and lets a trainer ID that is too large wrap around to another one.
/// </summary>
internal sealed class BatchEffects
{
    private static readonly string[] Ids = [nameof(PKM.TID16), nameof(PKM.SID16), nameof(PKM.ID32), nameof(PKM.DisplayTID), nameof(PKM.DisplaySID), nameof(PKM.TrainerTID7), nameof(PKM.TrainerSID7)];

    private readonly ushort[] _stats;
    private readonly byte _level;
    private readonly Dictionary<string, decimal> _ids;

    /// <summary>Remembers a Pokémon as it is before the change.</summary>
    public BatchEffects(PKM pk)
    {
        _stats = pk.GetStats(pk.PersonalInfo);
        _level = pk.CurrentLevel;
        _ids = Ids.Select(n => (Name: n, Value: Read(pk, n))).Where(i => i.Value is not null).ToDictionary(i => i.Name, i => i.Value!.Value);
    }

    /// <summary>Why the change can't be kept, or null when every trainer ID is the one that was asked for.</summary>
    public string? CheckIds(PKM pk, IReadOnlyList<StringInstruction> changes)
    {
        var own = changes.Where(c => Ids.Contains(c.PropertyName)).ToList();
        foreach (var name in own.Select(c => c.PropertyName).Distinct())
        {
            if (Read(pk, name) is not { } now || !_ids.TryGetValue(name, out var before))
                continue;
            var last = own.FindLast(c => c.PropertyName == name)!;
            if (last.Random || !decimal.TryParse(last.PropertyValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
                continue;
            decimal? wanted = last.Operation switch
            {
                InstructionOperation.Set => value,
                // With several ID changes the starting point isn't known any more.
                InstructionOperation.Add when own.Count == 1 => before + value,
                InstructionOperation.Subtract when own.Count == 1 => before - value,
                InstructionOperation.Multiply when own.Count == 1 => before * value,
                _ => null,
            };
            if (wanted is { } w && w != now)
                return $"{name} can't be {w:0} here. Trainer IDs go up to 65535, or up to 999999 with a secret ID up to 4294 (967295 with 4294) from Generation 7 on.";
        }
        // The six-digit ID and its secret ID share one number, so a value that is too large spills into the other.
        if (own.Count == 1 && own[0].PropertyName is var only)
        {
            var other = only switch
            {
                nameof(PKM.TrainerTID7) => nameof(PKM.TrainerSID7), nameof(PKM.TrainerSID7) => nameof(PKM.TrainerTID7),
                nameof(PKM.DisplayTID) => nameof(PKM.DisplaySID), nameof(PKM.DisplaySID) => nameof(PKM.DisplayTID),
                _ => null,
            };
            if (other is not null && _ids.TryGetValue(other, out var kept) && Read(pk, other) != kept)
                return $"That {only} doesn't fit together with {other} {kept:0}.";
        }
        return null;
    }

    /// <summary>
    /// Recalculates stored stats when the change altered what they are made of. Damage and status conditions stay, and so
    /// does any stat the change set itself.
    /// </summary>
    public void UpdateStats(PKM pk, IReadOnlyList<StringInstruction> changes, bool party)
    {
        if (!party && !pk.PartyStatsPresent)
            return;
        var stats = pk.GetStats(pk.PersonalInfo);
        if (pk.CurrentLevel == _level && stats.AsSpan().SequenceEqual(_stats))
            return;
        var chosen = changes.Where(c => c.PropertyName.StartsWith("Stat_", StringComparison.Ordinal)).Select(c => c.PropertyName).Distinct()
            .Select(n => EntityBatchEditor.Instance.TryGetHasProperty(pk, n, out var pi) && pi is { CanRead: true, CanWrite: true } ? pi : null)
            .OfType<System.Reflection.PropertyInfo>().Select(pi => (Property: pi, Value: pi.GetValue(pk))).ToList();

        var (max, hp) = (pk.Stat_HPMax, pk.Stat_HPCurrent);
        pk.SetStats(stats);
        if (max != 0) // otherwise there were no stats yet, so it's at full health
            pk.Stat_HPCurrent = hp == 0 ? 0 : Math.Clamp(stats[0] - Math.Max(0, max - hp), 1, (int)stats[0]);
        pk.Stat_Level = pk.CurrentLevel;
        (pk as PB7)?.ResetCP();
        foreach (var (property, value) in chosen)
            property.SetValue(pk, value);
        pk.RefreshChecksum();
    }

    private static decimal? Read(PKM pk, string name)
        => EntityBatchEditor.Instance.TryGetHasProperty(pk, name, out var pi) && pi.CanRead ? Convert.ToDecimal(pi.GetValue(pk), CultureInfo.InvariantCulture) : null;
}
