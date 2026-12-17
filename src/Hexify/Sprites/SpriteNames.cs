// Ported from PKHeX.Drawing.PokeSprite (SpriteName, SpriteBuilder, SpriteBuilderMode), GPL-3.0-or-later, (C) Kaphotics and contributors.
using System.Text;
using PKHeX.Core;
using static PKHeX.Core.Species;

namespace Hexify.Sprites;

/// <summary>The sprite families PKHeX offers.</summary>
public enum SpriteStyle { Classic, Circle, Artwork }

public enum SpritePreference { UseSuggested, DoNotChange, ForceSprites, ForceMugshots, ForceArtwork }

public static class SpriteNames
{
    public static bool AllowShinySprite
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Sprite.ClearCache();
        }
    } = true;
    public static SpritePreference Preference { get; set; } = SpritePreference.UseSuggested;
    public static SpriteStyle Style { get; private set; } = SpriteStyle.Classic;
    private static GameVersion Gen3Version;

    public static void Initialize(SaveFile sav)
    {
        Style = Preference switch
        {
            SpritePreference.DoNotChange => Style,
            SpritePreference.ForceSprites => SpriteStyle.Classic,
            SpritePreference.ForceMugshots => SpriteStyle.Circle,
            SpritePreference.ForceArtwork => SpriteStyle.Artwork,
            _ => sav switch
            {
                SAV8LA => SpriteStyle.Circle,
                SAV9SV or SAV9ZA => SpriteStyle.Artwork,
                _ => SpriteStyle.Classic,
            },
        };
        var version = sav.Generation == 3 ? sav.Version : GameVersion.Any;
        if (version == GameVersion.FRLG)
            version = ReferenceEquals(sav.Personal, PersonalTable.FR) ? GameVersion.FR : GameVersion.LG;
        if (version != Gen3Version)
        {
            Gen3Version = version;
            Sprite.ClearCache(); // Deoxys's display form depends on the open game.
        }
    }

    private static char Prefix(SpriteStyle style) => style switch { SpriteStyle.Circle => 'c', SpriteStyle.Artwork => 'a', _ => 'b' };
    private static char FallbackPrefix(SpriteStyle style) => style == SpriteStyle.Classic ? 'c' : 'b';

    public static byte GetDisplayForm(ushort species, byte form, EntityContext context)
    {
        if (context == EntityContext.Gen3 && species == (int)Deoxys)
            return Gen3Version switch { GameVersion.FR => 1, GameVersion.LG => 2, GameVersion.E => 3, _ => 0 };
        if (context == EntityContext.Gen4 && species == (int)Arceus)
            return form switch { > 9 => (byte)(form - 1), 9 => byte.MaxValue, _ => form };
        return form;
    }

    /// <summary>Finds the best sprite, following PKHeX's fallback order. <c>Exact</c> is false when only the base species could be shown.</summary>
    public static (string Name, bool Exact) Find(ushort species, byte form, byte gender, uint formarg, bool shiny, EntityContext context, SpriteStyle style)
    {
        var name = FindExact(species, form, gender, formarg, shiny, context, style)
                   ?? (shiny ? FindExact(species, form, gender, formarg, false, context, style) : null);
        if (name is not null)
            return (name, true);
        var basic = $"{Prefix(style)}_{species}";
        if (SpriteStore.Has(SpriteSet.PokeSprite, basic))
            return (basic, false);
        var other = $"{FallbackPrefix(style)}_{species}";
        return SpriteStore.Has(SpriteSet.PokeSprite, other) ? (other, false) : ("b_unknown", true);
    }

    private static string? FindExact(ushort species, byte form, byte gender, uint formarg, bool shiny, EntityContext context, SpriteStyle style)
    {
        var tail = GetResourceName(species, form, gender, formarg, context, shiny);
        var first = Prefix(style) + tail;
        if (SpriteStore.Has(SpriteSet.PokeSprite, first))
            return first;
        var second = FallbackPrefix(style) + tail;
        return SpriteStore.Has(SpriteSet.PokeSprite, second) ? second : null;
    }

    public static string GetResourceName(ushort species, byte form, byte gender, uint formarg, EntityContext context, bool shiny)
    {
        if (DefaultFormOnly.Contains(species))
            form = 0;
        // Legends: Z-A always shows Xerneas in its Active Mode.
        if (species == (ushort)Xerneas && context == EntityContext.Gen9a)
            form = 1;

        var sb = new StringBuilder(12).Append('_').Append(species);
        if (form != 0)
        {
            sb.Append('_').Append(form);
            if (species == (ushort)Pikachu)
            {
                if (context == EntityContext.Gen6)
                    sb.Append('c'); // cosplay
                else if (form == 8)
                    sb.Append('p'); // Let's Go starter
            }
            else if (species == (ushort)Eevee && form == 1)
            {
                sb.Append('p');
            }
        }
        if (gender == 1 && Gendered.Contains(species))
            sb.Append('f');
        if (species == (ushort)Alcremie)
        {
            if (form == 0)
                sb.Append('_').Append(form);
            sb.Append('_').Append(formarg);
        }
        if (shiny && AllowShinySprite)
            sb.Append('s');
        return sb.ToString();
    }

    public static string Egg(ushort species, SpriteStyle style) => (style, species == (int)Manaphy) switch
    {
        (SpriteStyle.Artwork, true) => "a_490_e",
        (SpriteStyle.Artwork, false) => "a_egg",
        (_, true) => "b_490_e",
        _ => "b_egg",
    };

    public static string Item(int item, EntityContext context, SpriteStyle style) => HeldItemLumpUtil.GetIsLump(item, context) switch
    {
        HeldItemLumpImage.TechnicalMachine => style == SpriteStyle.Artwork ? "aitem_tm" : "bitem_tm",
        HeldItemLumpImage.TechnicalRecord => "bitem_tr",
        _ => FirstExisting(style == SpriteStyle.Artwork ? $"aitem_{item}" : $"bitem_{item}", $"bitem_{item}", $"aitem_{item}", "bitem_unk"),
    };

    private static string FirstExisting(params ReadOnlySpan<string> names)
    {
        foreach (var n in names)
        {
            if (SpriteStore.Has(SpriteSet.PokeSprite, n))
                return n;
        }
        return names[^1];
    }

    private static ReadOnlySpan<ushort> DefaultFormOnly =>
    [
        (ushort)Mothim, (ushort)Scatterbug, (ushort)Spewpa, (ushort)Rockruff, (ushort)Mimikyu, (ushort)Sinistea,
        (ushort)Polteageist, (ushort)Urshifu, (ushort)Dudunsparce, (ushort)Poltchageist, (ushort)Sinistcha,
    ];

    private static ReadOnlySpan<ushort> Gendered =>
        [(ushort)Hippopotas, (ushort)Hippowdon, (ushort)Unfezant, (ushort)Frillish, (ushort)Jellicent, (ushort)Pyroar];
}
