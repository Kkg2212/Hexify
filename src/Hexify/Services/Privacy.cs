using System.Text.RegularExpressions;
using PKHeX.Core;

namespace Hexify.Services;

/// <summary>
/// "Hide secret details" keeps trainer IDs, PIDs, encryption constants, seeds and trackers off the screen and out of text
/// that is copied or exported. Every place that shows one asks here, so the setting means the same everywhere.
/// </summary>
internal static partial class Privacy
{
    public static bool Hidden => Session.Current.Settings.Privacy.HideSecretDetails;
    public static bool Shown() => !Hidden;

    /// <summary>Whether a property or save block of this name holds an identifier.</summary>
    public static bool IsSecret(string name) => SecretName().IsMatch(name);

    /// <summary>What a Wonder Card contains, without its trainer's ID while details are hidden.</summary>
    public static IEnumerable<string> Describe(MysteryGift gift)
    {
        var lines = gift.GetDescription();
        return Hidden ? lines.Select(l => WithoutId(l, gift)) : lines;
    }

    private static string WithoutId(string line, MysteryGift gift)
    {
        if (!gift.IsEntity || gift.IsEgg) return line;
        var id = gift.Generation < 7 ? $" - {gift.TID16:D5}/{gift.SID16:D5}" : $" - [{gift.TrainerSID7:D4}]{gift.TrainerTID7:D6}";
        return line.EndsWith(id, StringComparison.Ordinal) ? line[..^id.Length] : line;
    }

    /// <summary>Encounter details and legality reports, without the lines that give away the seed or an ID.</summary>
    public static IEnumerable<string> Clean(IEnumerable<string> lines, IEncounterable? encounter = null)
    {
        if (!Hidden) return lines;
        var loc = EncounterDisplayLocalization.Get(Loc.Language);
        string[] starts = [Start(loc.Format, loc.OriginSeed), Start(loc.Format, loc.Time), Start(loc.FrameInitial), Start(loc.FrameNewGame)];
        return lines.Where(l => !starts.Any(s => l.StartsWith(s, StringComparison.Ordinal)) && !ClockSeed().IsMatch(l) && !(RecordField().Match(l) is { Success: true } m && IsSecret(m.Groups[1].Value)))
            .Select(l => encounter is MysteryGift gift ? WithoutId(l, gift) : l);
    }

    public static string Clean(string text, IEncounterable? encounter = null)
        => Hidden ? string.Join(Environment.NewLine, Clean(text.ReplaceLineEndings("\n").Split('\n'), encounter)) : text;

    /// <summary>The fixed text a localized line begins with, up to its first value.</summary>
    private static string Start(string format, string label = "\0")
    {
        var text = string.Format(format, label, "\0");
        return text[..text.IndexOf('\0')];
    }

    [GeneratedRegex(@"(TID|SID|PID|ID32|TSV|PSV|ESV)(16|7)?$|^DexPID|Seed\d*$|^EC$|^(TrainerID|SecretID|PlayerID|GameSyncID|NexUniqueID|UniqueID|SecurityKey|Tracker)$|EncryptionConstant$")]
    private static partial Regex SecretName();
    [GeneratedRegex(@"^\s*(\w+) = ")]
    private static partial Regex RecordField();
    [GeneratedRegex(@"^\d{4}-\d\d-\d\d @ ")] // the clock a Generation 4 seed came from
    private static partial Regex ClockSeed();
}
