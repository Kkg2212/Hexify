using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using PKHeX.Core;
using SkiaSharp;

namespace Hexify.Sprites;

/// <summary>
/// A Pokémon image cropped to its visible pixels, with the held item and badges kept separate.
/// PKHeX draws everything on one 68x56 canvas with the Pokémon at the bottom; cropping lets us centre small ones and show them larger.
/// </summary>
public sealed record SpriteArt(Bitmap Image, Size Native, Bitmap? Item, Size ItemNative, SpriteMark Marks)
{
    private static readonly LruCache<(SpriteKey, int), SpriteArt> Cache = new(900);

    public static SpriteArt? Of(PKM pk, int scale = 3) => pk.Species == 0 || !pk.Valid ? null : Of(Sprite.KeyOf(pk), scale);
    public static SpriteArt? Of(ushort species, byte form = 0, byte gender = 0, bool shiny = false, EntityContext context = EntityContext.None, int scale = 3)
        => species == 0 ? null : Of(new SpriteKey(species, form, gender, 0, 0, false, shiny, context, SpriteNames.Style), scale);

    public static SpriteArt Of(SpriteKey key, int scale = 3) => Cache.GetOrAdd((key, scale), static k => Create(k.Item1, k.Item2));

    private static SpriteArt Create(SpriteKey key, int scale)
    {
        // Faded eggs depend on the item, so remember that before taking the item out.
        bool eggAsItem = key.EggAsItem && key.Item <= 0;
        var bare = key with { Item = 0, Mark = key.Mark & SpriteMark.Shadow, ShowShinyBadge = false, EggAsItem = eggAsItem };
        using var full = Sprite.Compose(bare, scale);
        var box = VisibleBounds(full);
        using var cut = new SKBitmap(new SKImageInfo(box.Width, box.Height, full.ColorType, full.AlphaType));
        full.ExtractSubset(cut, box);
        using var copy = cut.Copy();
        Bitmap? item = null;
        Size itemSize = default;
        if (key.Item > 0)
        {
            var name = SpriteNames.Item(key.Item, key.Context, key.Style);
            item = Sprite.Poke(name, scale);
            var raw = SpriteStore.Raw(SpriteSet.PokeSprite, name)!;
            itemSize = new Size(raw.Width, raw.Height);
        }
        return new SpriteArt(SpriteStore.ToAvalonia(copy), new Size(box.Width / (double)scale, box.Height / (double)scale), item, itemSize, key.Mark);
    }

    private static SKRectI VisibleBounds(SKBitmap bmp)
    {
        int left = bmp.Width, top = bmp.Height, right = -1, bottom = -1;
        var pixels = bmp.GetPixelSpan();
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                if (pixels[(y * bmp.RowBytes) + (x * 4) + 3] < 8)
                    continue;
                if (x < left) left = x;
                if (x > right) right = x;
                if (y < top) top = y;
                if (y > bottom) bottom = y;
            }
        }
        return right < 0 ? new SKRectI(0, 0, bmp.Width, bmp.Height) : new SKRectI(left, top, right + 1, bottom + 1);
    }

    /// <summary>Centres the Pokémon in an area. Small species grow, but never more than <paramref name="zoom"/> times the area's natural scale.</summary>
    public void Draw(DrawingContext g, Rect area, double zoom = 1.55, bool withItem = true)
    {
        var unit = Math.Min(area.Width / Sprite.Width, area.Height / Sprite.Height);
        var scale = Math.Min(Math.Min(area.Width / Native.Width, area.Height / Native.Height), unit * zoom);
        var size = Native * scale;
        using var quality = g.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality });
        g.DrawImage(Image, new Rect(area.Center.X - size.Width / 2, area.Center.Y - size.Height / 2, size.Width, size.Height));
        if (Marks.HasFlag(SpriteMark.Gigantamax) && Sprite.Poke("dyna", 3) is { } dyna)
            g.DrawImage(dyna, new Rect(area.Center.X - 9 * unit, area.Y, 18 * unit, 18 * unit * dyna.Size.Height / dyna.Size.Width));
        if (Marks.HasFlag(SpriteMark.Alpha) && Sprite.Poke("alpha_alt", 3) is { } alpha)
            g.DrawImage(alpha, new Rect(area.Right - 17 * unit, area.Y, 17 * unit, 17 * unit * alpha.Size.Height / alpha.Size.Width));
        if (!withItem || Item is null)
            return;
        var s = ItemNative * Math.Min(unit, 20 * unit / Math.Max(ItemNative.Width, ItemNative.Height));
        g.DrawImage(Item, new Rect(area.Right - s.Width, area.Bottom - s.Height, s.Width, s.Height));
    }
}

/// <summary>Shows a <see cref="SpriteArt"/>.</summary>
public sealed class SpriteView : Control
{
    private SpriteArt? _art;
    public double Zoom { get; set; } = 1.55;
    public bool ShowItem { get; set; } = true;
    public SpriteArt? Art { get => _art; set { _art = value; InvalidateVisual(); } }
    public SpriteView() { }
    public SpriteView(SpriteArt? art, double width, double height) { _art = art; Width = width; Height = height; }
    public override void Render(DrawingContext context) => _art?.Draw(context, new Rect(Bounds.Size), Zoom, ShowItem);
}
