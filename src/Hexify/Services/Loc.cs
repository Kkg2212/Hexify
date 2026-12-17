using System.Collections.Frozen;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Services;

/// <summary>Interface text. Reuses PKHeX's community translations where a label has an equivalent there.</summary>
public static class Loc
{
    private static FrozenDictionary<string, string> Lines = FrozenDictionary<string, string>.Empty;
    private static FrozenDictionary<string, string> English = FrozenDictionary<string, string>.Empty;
    public static string Language { get; private set; } = GameLanguage.DefaultLanguage;

    public static readonly (string Code, string Name)[] Languages =
    [
        ("en", "English"), ("ja", "日本語"), ("fr", "Français"), ("it", "Italiano"), ("de", "Deutsch"), ("es", "Español"),
        ("es-419", "Español (LA)"), ("ko", "한국어"), ("zh-Hans", "简体中文"), ("zh-Hant", "繁體中文"),
    ];

    public static void Load(string language)
    {
        Language = language;
        English = Read("en");
        Lines = language == "en" ? English : Read(language);
    }

    private static FrozenDictionary<string, string> Read(string language)
    {
        var path = $"text/lang_{language}.txt";
        if (SpriteStore.OpenAsset(path) is not { } s)
            return FrozenDictionary<string, string>.Empty;
        s.Dispose();
        var map = new Dictionary<string, string>();
        foreach (var line in SpriteStore.ReadText(path).AsSpan().EnumerateLines())
        {
            var i = line.IndexOf('=');
            if (i > 0)
                map[line[..i].ToString()] = line[(i + 1)..].ToString();
        }
        return map.ToFrozenDictionary();
    }

    /// <summary>Looks up a PKHeX label key; falls back to the given English text when there is no translation.</summary>
    public static string T(string key, string fallback)
    {
        // In English keep Hexify's own, clearer wording; other languages use the translated label.
        if (Language == "en")
            return fallback;
        return Lines.TryGetValue(key, out var v) && v.Length != 0 ? Clean(v) : fallback;
    }

    /// <summary>The label exactly as PKHeX words it, or null when the key is unknown.</summary>
    public static string? Raw(string key) => Lines.TryGetValue(key, out var v) || English.TryGetValue(key, out v) ? Clean(v) : null;

    private static string Clean(string text) => text.Replace("&&", "\u0001").Replace("&", "").Replace('\u0001', '&').TrimEnd(' ', ':', '：').Replace("...", "…");

    /// <summary>Full game name, such as "Pokémon X".</summary>
    public static string Game(GameVersion version)
    {
        var name = GameInfo.GetVersionName(version);
        return Language is "ja" or "ko" or "zh-Hans" or "zh-Hant" || name.Contains("Pok", StringComparison.Ordinal) ? name : $"Pokémon {name}";
    }

    /// <summary>Translated name of an enum value, e.g. in lists.</summary>
    public static string Enum<T>(T value) where T : struct, Enum
        => Raw($"{typeof(T).Name}.{value}") ?? Words(value.ToString());

    /// <summary>"MaxAllGVs" to "Max All GVs".</summary>
    public static string Words(string id)
    {
        var sb = new System.Text.StringBuilder(id.Length + 8);
        for (int i = 0; i < id.Length; i++)
        {
            var c = id[i];
            if (c == '_') { sb.Append(' '); continue; }
            bool boundary = i > 0 && char.IsUpper(c) && (char.IsLower(id[i - 1]) || (i + 1 < id.Length && char.IsLower(id[i + 1]) && char.IsUpper(id[i - 1])))
                            || i > 0 && char.IsDigit(c) && char.IsLetter(id[i - 1]);
            if (boundary && sb.Length > 0 && sb[^1] != ' ')
                sb.Append(' ');
            sb.Append(c);
        }
        return sb.Replace("Ha X", "HaX").ToString();
    }
}
