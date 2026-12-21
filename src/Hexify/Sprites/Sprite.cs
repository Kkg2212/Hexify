using Avalonia.Media;
using Avalonia.Media.Imaging;
using PKHeX.Core;
using SkiaSharp;

namespace Hexify.Sprites;

/// <summary>Everything needed to pick and compose one Pokémon image.</summary>
public readonly record struct SpriteKey(ushort Species, byte Form, byte Gender, uint FormArgument, int Item, bool IsEgg, bool IsShiny,
    EntityContext Context, SpriteStyle Style, SpriteMark Mark = SpriteMark.None, bool EggAsItem = true, bool ShowShinyBadge = true);

[Flags]
public enum SpriteMark { None = 0, Shadow = 1, Gigantamax = 2, Alpha = 4, SquareShiny = 8 }

/// <summary>High-resolution image lookups for every kind of picture the app shows.</summary>
public static class Sprite
{
    public const int Width = 68, Height = 56; // native canvas of PKHeX's sprites
    private static readonly LruCache<(SpriteKey, int), Bitmap> Cache = new(16 << 20, SpriteStore.PixelBytes);

    public static bool EggSpriteAsItem { get; set; } = true;

    public static SpriteKey KeyOf(PKM pk, bool withItem = true)
    {
        var mark = SpriteMark.None;
        if (pk is IShadowCapture { IsShadow: true }) mark |= SpriteMark.Shadow;
        if (pk is IGigantamaxReadOnly { CanGigantamax: true }) mark |= SpriteMark.Gigantamax;
        if (pk is IAlphaReadOnly { IsAlpha: true }) mark |= SpriteMark.Alpha;
        var shiny = ShinyExtensions.GetType(pk);
        if (shiny == Shiny.AlwaysSquare) mark |= SpriteMark.SquareShiny;
        var arg = pk is IFormArgument f ? f.FormArgument : 0;
        return new(pk.Species, pk.Form, pk.Gender, arg, withItem ? pk.SpriteItem : 0, pk.IsEgg, shiny.IsShiny(), pk.Context, SpriteNames.Style, mark, EggSpriteAsItem);
    }

    public static SpriteKey KeyOf(IEncounterTemplate enc)
    {
        if (enc is MysteryGift g)
        {
            if (g is { IsEgg: true, Species: (int)Species.Manaphy })
                return new((int)Species.Manaphy, 0, 2, 0, 0, true, false, g.Context, SpriteNames.Style);
            return new(g.Species, g.Form, Math.Max((byte)0, g.Gender), 0, g.HeldItem, g.IsEgg, g.IsShiny, g.Context, SpriteNames.Style, MarkOf(g));
        }
        byte gender = enc switch
        {
            IFixedGender { IsFixedGender: true } s => Math.Max((byte)0, s.Gender),
            IPogoSlot p => (byte)((int)p.Gender & 1),
            _ => 0,
        };
        return new(enc.Species, enc.Form, gender, 0, 0, enc.IsEgg, enc.IsShiny, enc.Context, SpriteNames.Style, MarkOf(enc));
    }

    private static SpriteMark MarkOf(object o)
        => (o is IGigantamaxReadOnly { CanGigantamax: true } ? SpriteMark.Gigantamax : 0) | (o is IAlphaReadOnly { IsAlpha: true } ? SpriteMark.Alpha : 0);

    public static Bitmap Pokemon(PKM pk, int scale = 3, bool withItem = true) => Pokemon(KeyOf(pk, withItem), scale);
    public static Bitmap Pokemon(ushort species, byte form = 0, byte gender = 0, bool shiny = false, EntityContext context = EntityContext.None, int scale = 2)
        => Pokemon(new SpriteKey(species, form, gender, 0, 0, false, shiny, context, SpriteNames.Style), scale);

    public static Bitmap Pokemon(SpriteKey key, int scale) => Cache.GetOrAdd((key, scale), static k =>
    {
        using var bmp = Compose(k.Item1, k.Item2);
        return SpriteStore.ToAvalonia(bmp);
    });

    /// <summary>Layers base sprite, egg, held item and special marks exactly where PKHeX places them, at the requested scale.</summary>
    public static SKBitmap Compose(SpriteKey key, int scale)
    {
        var result = new SKBitmap(new SKImageInfo(Width * scale, Height * scale, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Transparent);
        if (key.Species == 0)
            return result;

        var form = SpriteNames.GetDisplayForm(key.Species, key.Form, key.Context);
        bool totem = FormInfo.IsTotemForm(key.Species, form, key.Context);
        if (totem)
            form = FormInfo.GetTotemBaseForm(key.Species, form);
        var (name, exact) = SpriteNames.Find(key.Species, form, key.Gender, key.FormArgument, key.IsShiny, key.Context, key.Style);
        if (key is { Species: (int)Species.Lugia } && key.Mark.HasFlag(SpriteMark.Shadow))
            (name, exact) = ("b_249x", true);

        bool eggFaded = key.IsEgg && (!key.EggAsItem || key.Item > 0);
        var opacity = eggFaded ? 0.33f : 1f;
        SKColor? glow = key.Mark.HasFlag(SpriteMark.Shadow) ? new SKColor(130, 0, 75) : totem ? new SKColor(255, 165, 0) : null;
        Draw(canvas, name, 0, 0, scale, opacity, glow);
        if (!exact)
            Draw(canvas, "b_unknown", 0, 0, scale, 0.5f);
        if (key.IsEgg)
        {
            var egg = SpriteNames.Egg(key.Species, key.Style);
            if (eggFaded) Draw(canvas, egg, 0, 0, scale);
            else Draw(canvas, egg, 18, 1, scale);
        }
        if (key.Item > 0)
        {
            var item = SpriteNames.Item(key.Item, key.Context, key.Style);
            var img = SpriteStore.Raw(SpriteSet.PokeSprite, item)!;
            Draw(canvas, item, Width - img.Width - ((32 - img.Width) / 4) - 2, Height - img.Height - 2, scale);
        }
        if (key.Mark.HasFlag(SpriteMark.Gigantamax))
        {
            var img = SpriteStore.Raw(SpriteSet.PokeSprite, "dyna")!;
            Draw(canvas, "dyna", (Width - img.Width) / 2, 0, scale);
        }
        if (key.Mark.HasFlag(SpriteMark.Alpha))
            Draw(canvas, "alpha_alt", Width - 19, 0, scale);
        if (key.IsShiny && key.ShowShinyBadge)
            Draw(canvas, key.Mark.HasFlag(SpriteMark.SquareShiny) ? "rare_icon_alt_2" : "rare_icon_alt", 0, 0, scale, 0.7f);
        return result;
    }

    private static void Draw(SKCanvas canvas, string name, int x, int y, int scale, float opacity = 1, SKColor? glow = null)
    {
        var raw = SpriteStore.Raw(SpriteSet.PokeSprite, name);
        if (raw is null)
            return;
        using var up = scale > 1 ? SpriteStore.Upscale(raw, scale) : null;
        using var image = SKImage.FromBitmap(up ?? raw);
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha((byte)(opacity * 255)) };
        if (glow is { } g)
        {
            using var halo = new SKPaint { ImageFilter = SKImageFilter.CreateDropShadowOnly(0, 0, 1.6f * scale, 1.6f * scale, g) };
            for (int i = 0; i < 2; i++) // twice for a denser aura
                canvas.DrawImage(image, x * scale, y * scale, halo);
        }
        canvas.DrawImage(image, x * scale, y * scale, paint);
    }

    // Single images
    public static Bitmap? Poke(string name, int scale = 2) => SpriteStore.Get(SpriteSet.PokeSprite, name, scale);
    public static Bitmap? Misc(string name, int scale = 1) => SpriteStore.Get(SpriteSet.Misc, name, scale);
    public static Bitmap? Program(string name, int scale = 1) => SpriteStore.Get(SpriteSet.Program, name, scale);

    public static Bitmap Ball(byte ball) => Poke($"_ball{ball}", 3) ?? Poke("_ball4", 3)!;
    public static Bitmap? Item(int item, EntityContext context) => item <= 0 ? null : Poke(SpriteNames.Item(item, context, SpriteNames.Style), 3);

    public static Bitmap? TypeIcon(byte type, byte generation = 9) => Misc($"type_icon_{Adjust(type, generation):00}");
    public static Bitmap? TypeWide(byte type, byte generation = 9) => Misc($"type_wide_{Adjust(type, generation):00}");
    public static Bitmap? TypeGem(byte type) => Misc($"gem_{type:00}");
    private static byte Adjust(byte type, byte generation) => generation <= 2 ? (byte)((MoveType)type).GetMoveTypeGeneration(generation) : type;

    public static Bitmap? Trainer(SaveFile sav) => sav is IMultiplayerSprite ms ? Misc($"tr_{ms.MultiplayerSpriteID:00}", 2) ?? Misc("tr_00", 2) : null;
    public static Bitmap? Ribbon(string name) => Misc(name.Replace("CountG3", "G3").ToLowerInvariant());

    public static Bitmap? Ribbon(string name, int max, int value)
    {
        if (max != 4) // memory ribbons turn gold once every ribbon of the kind was earned
            return Misc(name.ToLowerInvariant() + (value >= max ? "2" : "")) ?? Misc(name.ToLowerInvariant());
        var n = name.Replace("Count", string.Empty).ToLowerInvariant();
        return Misc(value switch { 2 => n + "super", 3 => n + "hyper", 4 => n + "master", _ => n });
    }

    public static Bitmap? Status(StatusCondition value) => value switch
    {
        0 => null,
        < StatusCondition.Poison => Poke("sicksleep"),
        _ when value.HasFlag(StatusCondition.PoisonBad) => Poke("sicktoxic"),
        _ when value.HasFlag(StatusCondition.Poison) => Poke("sickpoison"),
        _ when value.HasFlag(StatusCondition.Burn) => Poke("sickburn"),
        _ when value.HasFlag(StatusCondition.Paralysis) => Poke("sickparalyze"),
        _ when value.HasFlag(StatusCondition.Freeze) => Poke("sickfrostbite"),
        _ => null,
    };

    public static Bitmap Gift(MysteryGift gift)
    {
        // A damaged card can hold values its own properties can't read; it gets the unknown picture.
        try { return GiftOrThrow(gift); }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidCastException)
        {
            return Poke("b_unknown", 3)!;
        }
    }

    private static Bitmap GiftOrThrow(MysteryGift gift)
    {
        if (gift.IsEmpty)
            return Pokemon(default(SpriteKey), 1);
        if (gift.IsEntity || gift is { IsEgg: true, Species: (int)Species.Manaphy })
            return Pokemon(KeyOf(gift), 3);
        if (gift.IsItem)
        {
            var item = (ushort)gift.ItemID;
            if (ItemStorage7USUM.GetCrystalHeld(item, out var value))
                item = value;
            return Poke($"bitem_{item}", 3) ?? Misc("Bag_Key", 2) ?? Poke("b_unknown", 3)!;
        }
        return Poke("b_unknown", 3)!;
    }

    private static readonly LruCache<(string Name, Color Color, int Scale), Bitmap?> TintCache =
        new(1 << 20, b => b is null ? 0 : SpriteStore.PixelBytes(b));

    /// <summary>Recolours one of PKHeX's single-colour symbols, which are black and would vanish on dark backgrounds.</summary>
    public static Bitmap? Tinted(string name, Color color, int scale = 3) => TintCache.GetOrAdd((name, color, scale), static key =>
    {
        if (SpriteStore.Raw(SpriteSet.Program, key.Name) is not { } raw)
            return null;
        using var up = SpriteStore.Upscale(raw, key.Scale);
        var pixels = up.Pixels;
        var c = key.Color;
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new SKColor(c.R, c.G, c.B, pixels[i].Alpha);
        up.Pixels = pixels;
        return SpriteStore.ToAvalonia(up);
    });

    /// <summary>A symbol in the current theme's text colour.</summary>
    public static Bitmap? Themed(string? name) => name is null ? null
        : Tinted(name, Avalonia.Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? Color.FromRgb(0xD5, 0xDA, 0xE3) : Color.FromRgb(0x2A, 0x30, 0x3A));

    public static string? OriginMarkName(PKM pk) => OriginMarkUtil.GetOriginMark(pk) switch
    {
        PKHeX.Core.OriginMark.Gen6Pentagon => "gen_6",
        PKHeX.Core.OriginMark.Gen7Clover => "gen_7",
        PKHeX.Core.OriginMark.Gen8Galar => "gen_8",
        PKHeX.Core.OriginMark.Gen8Trio => "gen_bs",
        PKHeX.Core.OriginMark.Gen8Arc => "gen_la",
        PKHeX.Core.OriginMark.Gen9Paldea => "gen_sv",
        PKHeX.Core.OriginMark.GameBoy => "gen_vc",
        PKHeX.Core.OriginMark.GameBoyAdvance => "gen_gba",
        PKHeX.Core.OriginMark.Gen9ZA => "gen_za",
        PKHeX.Core.OriginMark.GO => "gen_go",
        PKHeX.Core.OriginMark.LetsGo => "gen_gg",
        _ => null,
    };

    public static void ClearCache()
    {
        Cache.Clear();
        SpriteArt.ClearCache();
    }
}

/// <summary>Colours PKHeX associates with types, contests and stats.</summary>
public static class GameColors
{
    private static readonly uint[] Types =
    [
        0x9FA19F, 0xFF8000, 0x81B9EF, 0x8F41CB, 0x915121, 0xAFA981, 0x91A119, 0x704170, 0x60A1B8,
        0xE62829, 0x2980EF, 0x3FA129, 0xFAC000, 0xEF4179, 0x3FD8FF, 0x5061E1, 0x50413F, 0xEF71EF,
    ];

    /// <summary>The colour each game is known by (its box art and logo), or null for games without one.
    /// Hexify uses it as the accent when the accent is set to match the game.</summary>
    public static Color? Version(GameVersion v) => v switch
    {
        GameVersion.RD or GameVersion.R or GameVersion.Y or GameVersion.OR => Color.Parse("#C8303A"),
        GameVersion.FR or GameVersion.SL => Color.Parse("#D2582A"),
        GameVersion.GN or GameVersion.LG or GameVersion.E => Color.Parse("#2E9B5C"),
        GameVersion.BU or GameVersion.S or GameVersion.X or GameVersion.AS or GameVersion.D or GameVersion.BD => Color.Parse("#2F63B8"),
        GameVersion.YW or GameVersion.GP => Color.Parse("#D9A51C"),
        GameVersion.GD or GameVersion.HG => Color.Parse("#C0952A"),
        GameVersion.SI or GameVersion.SS or GameVersion.Pt or GameVersion.W or GameVersion.W2 => Color.Parse("#8C97A6"),
        GameVersion.C => Color.Parse("#3E9DB0"),
        GameVersion.P or GameVersion.SP => Color.Parse("#C4709C"),
        GameVersion.B or GameVersion.B2 => Color.Parse("#5B6474"),
        GameVersion.SN or GameVersion.US => Color.Parse("#E07A1F"),
        GameVersion.MN or GameVersion.UM or GameVersion.VL => Color.Parse("#6A55B8"),
        GameVersion.GE => Color.Parse("#A56A35"),
        GameVersion.SW => Color.Parse("#1C9FD6"),
        GameVersion.SH => Color.Parse("#C7307A"),
        GameVersion.PLA => Color.Parse("#4F8592"),
        GameVersion.ZA => Color.Parse("#3FA37A"),
        _ => null,
    };

    public static Color Type(byte type) => type < Types.Length ? Color.FromUInt32(0xFF000000 | Types[type]) : Color.FromRgb(0x35, 0xC2, 0xB2);
    public static Color Tera(byte type) => type == TeraTypeUtil.Stellar ? Colors.LightYellow : Type(type);

    /// <summary>Red through yellow to green for a base stat (0-180+).</summary>
    public static Color BaseStat(int stat)
    {
        var hue = Math.Clamp(stat / 180.0, 0, 1) * 130;
        return HslColor.ToRgb(hue, 0.62, 0.5);
    }

    public static readonly Color[] Contest =
        [Color.FromRgb(248, 152, 96), Color.FromRgb(128, 152, 248), Color.FromRgb(248, 168, 208), Color.FromRgb(112, 224, 112), Color.FromRgb(248, 220, 56)];

    /// <summary>Stable colour per encounter kind, used to tint database results.</summary>
    public static Color Encounter(IEncounterTemplate enc)
    {
        uint hash = 2166136261;
        foreach (var c in enc.GetType().Name)
            hash = (hash ^ c) * 16777619;
        return HslColor.ToRgb(hash % 360, 0.55, 0.55);
    }
}
