using System.Collections.Frozen;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Services;

/// <summary>Interface text. Reuses PKHeX's community translations where a label has an equivalent there.</summary>
public static class Loc
{
    private static FrozenDictionary<string, string> Lines = FrozenDictionary<string, string>.Empty;
    private static readonly FrozenDictionary<string, string> English = Read("lang_en");
    private static FrozenDictionary<string, string> Interface = FrozenDictionary<string, string>.Empty;

    /// <summary>Always a supported PKHeX code for game data, reports and exports.</summary>
    public static string Language { get; private set; } = GameLanguage.DefaultLanguage;
    public static string UiLanguage { get; private set; } = GameLanguage.DefaultLanguage;

    public static readonly (string Code, string Name)[] Languages =
    [
        ("en", "English"),
        ("zh-Hans", "Chinese, Simplified (简体中文)"),
        ("zh-Hant", "Chinese, Traditional (繁體中文)"),
        ("fr", "French (Français)"),
        ("de", "German (Deutsch)"),
        ("hi", "Hindi (हिंदी)"),
        ("id", "Indonesian (Bahasa Indonesia)"),
        ("it", "Italian (Italiano)"),
        ("ja", "Japanese (日本語)"),
        ("ko", "Korean (한국어)"),
        ("pl", "Polish (Polski)"),
        ("pt-BR", "Portuguese, Brazil (Português do Brasil)"),
        ("ru", "Russian (Русский)"),
        ("es", "Spanish, Spain (Español de España)"),
        ("es-419", "Spanish, Latin America (Español de Latinoamérica)"),
        ("tr", "Turkish (Türkçe)"),
    ];

    public static bool Supports(string code) => Languages.Any(l => l.Code == code);

    public static void Load(string language)
    {
        UiLanguage = Supports(language) ? language : GameLanguage.DefaultLanguage;
        Language = GameLanguage.IsLanguageValid(UiLanguage) ? UiLanguage : GameLanguage.DefaultLanguage;
        Lines = Language == "en" ? English : Read($"lang_{Language}");
        // The two Spanish editions share interface wording but have distinct game resources.
        Interface = UiLanguage == "en" ? FrozenDictionary<string, string>.Empty
            : Read(UiLanguage == "es-419" ? "ui_es" : $"ui_{UiLanguage}");
    }

    /// <summary>Only pass interface labels here. Never translate names or data from a save.</summary>
    public static string Text(string english) => Interface.GetValueOrDefault(english, english);

    private static FrozenDictionary<string, string> Read(string resource)
    {
        var path = $"text/{resource}.txt";
        using var stream = SpriteStore.OpenAsset(path);
        if (stream is null)
            return FrozenDictionary<string, string>.Empty;
        using var reader = new StreamReader(stream);
        var map = new Dictionary<string, string>();
        while (reader.ReadLine() is { } line)
        {
            var i = line.IndexOf('=');
            if (i > 0)
                map[line[..i]] = line[(i + 1)..];
        }
        return map.ToFrozenDictionary();
    }

    /// <summary>Looks up a PKHeX label key; falls back to the given English text when there is no translation.</summary>
    public static string T(string key, string fallback)
    {
        // In English keep Hexify's own, clearer wording; other languages use the translated label.
        if (Language == "en")
            return Text(fallback);
        return Lines.TryGetValue(key, out var v) && v.Length != 0 ? Clean(v) : Text(fallback);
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
