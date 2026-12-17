using Hexify.Controls;
using PKHeX.Core;

namespace Hexify.Services;

/// <summary>
/// Turns a typed query into a filter. Words match names (species, nickname, trainer, moves, item, nature, ability, type);
/// "shiny", "egg", "illegal", "lv50", "lv20-40" are understood, and PKHeX batch filters such as "=IV_HP=31" work too.
/// </summary>
public static class PkmSearch
{
    public static Func<PKM, bool>? Parse(string? query)
    {
        query = query?.Trim();
        if (string.IsNullOrEmpty(query))
            return null;
        var checks = new List<Func<PKM, bool>>();
        var words = new List<string>();
        foreach (var part in Split(query))
        {
            if (part.Length > 2 && part[0] is '=' or '!' or '>' or '<' or '≥' or '≤' && part.IndexOf('=', 1) > 1)
            {
                var filter = new StringInstructionSet(new[] { part }).Filters;
                if (filter.Count != 0)
                    checks.Add(pk => EntityBatchEditor.Instance.IsFilterMatch(filter, pk));
                continue;
            }
            words.Add(Picker.Fold(part));
        }
        foreach (var w in words)
            checks.Add(Word(w));
        return pk => pk.Species != 0 && checks.TrueForAll(c => c(pk));
    }

    private static IEnumerable<string> Split(string q)
    {
        int i = 0;
        while (i < q.Length)
        {
            if (char.IsWhiteSpace(q[i])) { i++; continue; }
            int end;
            if (q[i] == '"' && (end = q.IndexOf('"', i + 1)) > i) { yield return q[(i + 1)..end]; i = end + 1; continue; }
            end = i;
            while (end < q.Length && !char.IsWhiteSpace(q[end])) end++;
            yield return q[i..end];
            i = end;
        }
    }

    private static Func<PKM, bool> Word(string w)
    {
        switch (w)
        {
            case "shiny": return pk => pk.IsShiny;
            case "egg": return pk => pk.IsEgg;
            case "notes":
            case "illegal": return pk => !new LegalityAnalysis(pk).Valid;
            case "legal": return pk => new LegalityAnalysis(pk).Valid;
            case "male": return pk => pk.Gender == 0;
            case "female": return pk => pk.Gender == 1;
            case "pokerus": return pk => pk.IsPokerusInfected || pk.IsPokerusCured;
            case "item": return pk => pk.HeldItem > 0;
            case "nicknamed": return pk => pk.IsNicknamed;
        }
        if (w.StartsWith("lv", StringComparison.Ordinal) && w.Length > 2)
        {
            var range = w[2..].TrimStart('.', ':').Split('-');
            if (int.TryParse(range[0], out var lo))
            {
                var hi = range.Length > 1 && int.TryParse(range[1], out var h) ? h : lo;
                return pk => pk.CurrentLevel >= lo && pk.CurrentLevel <= hi;
            }
        }
        var s = GameInfo.Strings;
        bool Has(string? text) => text is not null && Picker.Fold(text).Contains(w, StringComparison.Ordinal);
        var species = Set(s.Species, Has);
        var moves = Set(s.Move, Has);
        var natures = Set(s.Natures, Has);
        var abilities = Set(s.Ability, Has);
        var types = Set(s.Types, t => Picker.Fold(t) == w);
        Dictionary<EntityContext, HashSet<int>> items = [];
        HashSet<int> Items(PKM pk)
        {
            if (!items.TryGetValue(pk.Context, out var set))
                items[pk.Context] = set = Set(s.GetItemStrings(pk.Context, pk.Version).ToArray(), Has);
            return set;
        }
        bool number = int.TryParse(w.TrimStart('#'), out var id);
        return pk => species.Contains(pk.Species) || number && pk.Species == id || Has(pk.Nickname) || Has(pk.OriginalTrainerName)
            || moves.Contains(pk.Move1) || moves.Contains(pk.Move2) || moves.Contains(pk.Move3) || moves.Contains(pk.Move4)
            || pk.HeldItem > 0 && Items(pk).Contains(pk.HeldItem)
            || pk.Format >= 3 && (natures.Contains((int)pk.Nature) || abilities.Contains(pk.Ability))
            || types.Contains(pk.PersonalInfo.Type1) || types.Contains(pk.PersonalInfo.Type2);
    }

    private static HashSet<int> Set(IReadOnlyList<string> names, Func<string, bool> match)
    {
        var set = new HashSet<int>();
        for (int i = 1; i < names.Count; i++) { if (match(names[i])) set.Add(i); }
        if (names.Count > 0 && names.Count < 40 && match(names[0])) set.Add(0); // types and natures start at 0
        return set;
    }
}
