using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Hexify.Services;
using Hexify.Sprites;
using SkiaSharp;

namespace Hexify.Theme;

/// <summary>Who made a built-in theme picture and under which licence Hexify shares it. Listed in full in licenses/Themes.md.</summary>
public sealed record BackdropCredit(string Title, string Author, string License, string? LicenseUrl, string Source);

/// <summary>A picture theme: a built-in photo with a partner Pokémon, or a picture the user added.</summary>
/// <param name="Focus">The part of the picture to keep in view when the window's shape crops it (0 to 1 across and down).</param>
public sealed record Backdrop(string Id, string Name, string Scene, string Accent, string? Partner, string? Resource, BackdropCredit? Credit, Point Focus)
{
    public bool IsCustom => Resource is null;
    public string? FilePath => IsCustom ? Path.Combine(Backdrops.Folder, Id + ".jpg") : null;
}

/// <summary>The images one theme needs on screen. Only the chosen theme is kept in memory.</summary>
public sealed class BackdropImages : IDisposable
{
    public required Bitmap Sharp { get; init; }
    /// <summary>Frosted glass for the sidebar and the Pokémon editor, already blurred and darkened.</summary>
    public Bitmap? Pane { get; init; }
    /// <summary>Frosted glass for cards, a little lighter than <see cref="Pane"/>.</summary>
    public Bitmap? Card { get; init; }
    /// <summary>How much the picture is darkened on screen, 0 to 1.</summary>
    public double Dim { get; init; }
    public Point Focus { get; init; }
    public void Dispose() { Sharp.Dispose(); Pane?.Dispose(); Card?.Dispose(); }
}

public static class Backdrops
{
    public static readonly Backdrop[] BuiltIn =
    [
        new("greninja", "Ash-Greninja", "Floating torii at night, Miyajima", "Cobalt", "a_658_2", "themes/greninja.jpg",
            new("Itsukushima Torrii Nightview Sep08", "Arcimboldo (Eckhard Pecher)", "CC BY-SA 3.0", "https://creativecommons.org/licenses/by-sa/3.0/",
                "https://commons.wikimedia.org/wiki/File:Itsukushima_Torrii_Nightview_Sep08.jpg"), new(0.5, 0.35)),
        new("pikachu", "Pikachu", "Thunderstorm at night", "Amber", "a_25_5", "themes/pikachu.jpg",
            new("Fury of the sky", "Yuriy Stolypin", "CC BY 4.0", "https://creativecommons.org/licenses/by/4.0/",
                "https://commons.wikimedia.org/wiki/File:Fury_of_the_sky.jpg"), new(0.62, 0.4)),
        new("rayquaza", "Rayquaza", "Northern lights in Jasper", "Teal", "a_384", "themes/rayquaza.jpg",
            new("Northern lights over a lake", "I'm Priscilla (artographybyp)", "CC0 1.0", "https://creativecommons.org/publicdomain/zero/1.0/",
                "https://commons.wikimedia.org/wiki/File:Northern_lights_over_a_lake_(Unsplash).jpg"), new(0.5, 0.6)),
        new("charizard", "Charizard", "Kīlauea eruption, Hawaiʻi", "Rose", "a_6", "themes/charizard.jpg",
            new("Kilauea eastern rift zone fissure eruption May 2018", "U.S. Geological Survey", "Public domain", null,
                "https://commons.wikimedia.org/wiki/File:Kilauea_eastern_rift_zone_fissure_eruption_May_2018.jpg"), new(0.45, 0.5)),
        new("xerneas", "Xerneas", "Mont-Saint-Michel at dusk", "Violet", "a_716", "themes/xerneas.jpg",
            new("Mont Saint-Michel at night", "BeBo86", "CC BY-SA 4.0", "https://creativecommons.org/licenses/by-sa/4.0/",
                "https://commons.wikimedia.org/wiki/File:Mont_Saint-Michel_at_night_-_BeBo86.jpg"), new(0.42, 0.45)),
        new("sylveon", "Sylveon", "Mount Fuji in spring", "Rose", "a_700", "themes/sylveon.jpg",
            new("Chuurei-tou Fujiyoshida", "reggiepen on Flickr", "CC BY 2.0", "https://creativecommons.org/licenses/by/2.0/",
                "https://commons.wikimedia.org/wiki/File:Chuurei-tou_Fujiyoshida_17025277650_c59733d6ba_o.jpg"), new(0.45, 0.2)),
    ];

    /// <summary>Where pictures the user adds are kept.</summary>
    public static string Folder => Path.Combine(AppPaths.Root, "themes");

    public static IEnumerable<Backdrop> All(AppearanceSettings a)
        => BuiltIn.Concat(a.CustomBackdrops.Select(c => new Backdrop(c.Id, c.Name, "Your picture", c.Accent, null, null, null, new Point(0.5, 0.5))));

    public static Backdrop? Find(AppearanceSettings a, string? id)
        => string.IsNullOrEmpty(id) ? null : All(a).FirstOrDefault(b => b.Id == id);

    public static Stream? Open(Backdrop b)
    {
        if (b.Resource is { } r)
            return SpriteStore.OpenAsset(r);
        try { return File.OpenRead(b.FilePath!); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    // Sizes. The glass is blurred at a small size and stretched, which is what makes it soft.
    public const int MaxWidth = 2560, ImportMax = 3200, GlassWidth = 480;
    private const long MaxPixels = 60_000_000;
    // Brightness limits (0 to 255) for text to stay readable: the picture under most page text, and the two kinds of glass.
    public const double PictureLimit = 72, CardLimit = 50, PaneLimit = 42;
    internal const double CardTint = 0.40, PaneTint = 0.50;
    private static readonly SKColor Tint = new(16, 16, 17); // the dark graphite of the plain look

    /// <summary>Decodes, darkens and frosts a theme. Slow enough to run off the interface thread.</summary>
    public static BackdropImages Load(Backdrop b, int dimPercent, GlassBlur blur, int maxWidth = MaxWidth)
    {
        using var stream = Open(b) ?? throw new FileNotFoundException($"The picture for {b.Name} is missing.");
        using var sharp = Decode(stream, maxWidth);
        using var small = Shrink(sharp, GlassWidth);
        Bitmap? pane = null, card = null;
        if (blur != GlassBlur.Off)
        {
            using var frosted = Frost(small, blur);
            using (var p = Tinted(frosted, PaneTint, PaneLimit)) pane = SpriteStore.ToAvalonia(p);
            using (var c = Tinted(frosted, CardTint, CardLimit)) card = SpriteStore.ToAvalonia(c);
        }
        return new BackdropImages
        {
            Sharp = SpriteStore.ToAvalonia(sharp), Pane = pane, Card = card, Focus = b.Focus,
            Dim = Math.Max(Math.Clamp(dimPercent, 0, 85) / 100.0, NeededDim(small)),
        };
    }

    /// <summary>A small picture for the theme list, or null if it can't be read.</summary>
    public static Bitmap? Thumbnail(Backdrop b, int width = 360)
    {
        try
        {
            using var stream = Open(b);
            if (stream is null)
                return null;
            using var bmp = Decode(stream, width);
            return SpriteStore.ToAvalonia(bmp);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Copies a picture into the themes folder as a JPEG no bigger than needed, and describes it.</summary>
    /// <exception cref="InvalidDataException">The file isn't a picture Hexify can use; the message says why.</exception>
    public static CustomBackdrop Import(string path)
    {
        if (!File.Exists(path))
            throw new InvalidDataException("That file can't be found any more.");
        SKBitmap bmp;
        using (var stream = File.OpenRead(path))
            bmp = Decode(stream, ImportMax);
        using (bmp)
        {
            if (bmp.Width < 640 || bmp.Height < 360)
                throw new InvalidDataException($"That picture is {bmp.Width} × {bmp.Height} pixels. Use one at least 1280 pixels wide so it stays sharp.");
            var id = "custom-" + Guid.NewGuid().ToString("N")[..12];
            Directory.CreateDirectory(Folder);
            var file = Path.Combine(Folder, id + ".jpg");
            var temp = file + ".tmp";
            // JPEG has no transparency: put see-through parts on black, like the window behind them.
            using (var flat = new SKBitmap(new SKImageInfo(bmp.Width, bmp.Height, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                using (var c = new SKCanvas(flat)) { c.Clear(SKColors.Black); c.DrawBitmap(bmp, 0, 0); }
                using var image = SKImage.FromBitmap(flat);
                using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90) ?? throw new InvalidDataException("That picture couldn't be converted.");
                using (var output = File.Create(temp))
                    data.SaveTo(output);
            }
            File.Move(temp, file, true);
            using var small = Shrink(bmp, 160);
            var name = Path.GetFileNameWithoutExtension(path).Trim();
            return new CustomBackdrop { Id = id, Name = name.Length == 0 ? "My picture" : name.Length > 40 ? name[..40].TrimEnd() + "…" : name, Accent = SuggestAccent(small) };
        }
    }

    /// <summary>Forgets a picture the user added and deletes its copy. The theme switches off if it was in use.</summary>
    public static void Remove(AppearanceSettings a, string id)
    {
        a.CustomBackdrops.RemoveAll(c => c.Id == id);
        if (a.Backdrop == id)
            a.Backdrop = "";
        try { File.Delete(Path.Combine(Folder, id + ".jpg")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.WriteLine($"Could not delete theme picture: {ex.Message}"); }
    }

    // Image work

    /// <summary>Decodes a picture, turned the way the camera meant and no larger than <paramref name="longSide"/> on its longer side.</summary>
    internal static SKBitmap Decode(Stream stream, int longSide)
    {
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("That file isn't a picture Hexify can read. Use a JPEG, PNG, WebP, GIF or BMP picture.");
        // JPEG can decode straight to a half, quarter or eighth of its size, which saves time and memory on big photos.
        var size = codec.Info.Size;
        foreach (var f in new[] { 0.125f, 0.25f, 0.5f })
        {
            var scaled = codec.GetScaledDimensions(f);
            if (Math.Max(scaled.Width, scaled.Height) >= longSide && scaled.Width < size.Width)
            {
                size = scaled;
                break;
            }
        }
        if ((long)size.Width * size.Height > MaxPixels)
            throw new InvalidDataException($"That picture is too large ({codec.Info.Width} × {codec.Info.Height} pixels). Use a smaller copy.");
        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bmp = new SKBitmap(info);
        var result = codec.GetPixels(info, bmp.GetPixels());
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            bmp.Dispose();
            throw new InvalidDataException("That picture is damaged and can't be read.");
        }
        bmp = Orient(bmp, codec.EncodedOrigin);
        if (Math.Max(bmp.Width, bmp.Height) > longSide)
        {
            double s = longSide / (double)Math.Max(bmp.Width, bmp.Height);
            var smaller = Resize(bmp, Math.Max(1, (int)Math.Round(bmp.Width * s)), Math.Max(1, (int)Math.Round(bmp.Height * s)));
            bmp.Dispose();
            bmp = smaller;
        }
        return bmp;
    }

    private static SKBitmap Orient(SKBitmap src, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft)
            return src;
        int w = src.Width, h = src.Height;
        bool turned = origin >= SKEncodedOrigin.LeftTop;
        var m = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            _ => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1), // LeftBottom
        };
        var dst = new SKBitmap(new SKImageInfo(turned ? h : w, turned ? w : h, src.ColorType, src.AlphaType));
        using (var c = new SKCanvas(dst))
        {
            c.SetMatrix(m);
            c.DrawBitmap(src, 0, 0);
        }
        src.Dispose();
        return dst;
    }

    private static SKBitmap Resize(SKBitmap src, int width, int height)
    {
        var dst = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var image = SKImage.FromBitmap(src);
        using var c = new SKCanvas(dst);
        c.DrawImage(image, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return dst;
    }

    internal static SKBitmap Shrink(SKBitmap src, int width)
        => Resize(src, width, Math.Max(1, (int)Math.Round(src.Height * (double)width / src.Width)));

    internal static SKBitmap Frost(SKBitmap small, GlassBlur blur)
    {
        float sigma = blur switch { GlassBlur.Light => 3f, GlassBlur.Medium => 6f, _ => 11f };
        var dst = new SKBitmap(small.Info);
        using var c = new SKCanvas(dst);
        // A little extra colour, as frosted glass seems to have, and edges that don't fade to black.
        using var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp), ColorFilter = SKColorFilter.CreateColorMatrix(Saturation(1.25f)) };
        c.DrawBitmap(small, 0, 0, paint);
        return dst;
    }

    private static float[] Saturation(float s)
    {
        float r = 0.2126f * (1 - s), g = 0.7152f * (1 - s), b = 0.0722f * (1 - s);
        return [r + s, g, b, 0, 0, r, g + s, b, 0, 0, r, g, b + s, 0, 0, 0, 0, 0, 1, 0];
    }

    /// <summary>Darkens frosted glass by at least <paramref name="tint"/>, and more where the picture is bright, so that no
    /// part of it is brighter than <paramref name="limit"/>.</summary>
    internal static SKBitmap Tinted(SKBitmap frosted, double tint, double limit)
    {
        var copy = frosted.Copy();
        var px = MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(copy.GetPixelSpan()), copy.ByteCount);
        double tv = Luma(Tint.Red, Tint.Green, Tint.Blue);
        for (int i = 0; i < px.Length; i += 4)
        {
            double b = px[i], g = px[i + 1], r = px[i + 2];
            double v = Luma(r, g, b), a = tint;
            if (v - (v - tv) * a > limit)
                a = Math.Min(1, (v - limit) / (v - tv));
            px[i] = (byte)Math.Round(b + (Tint.Blue - b) * a);
            px[i + 1] = (byte)Math.Round(g + (Tint.Green - g) * a);
            px[i + 2] = (byte)Math.Round(r + (Tint.Red - r) * a);
            px[i + 3] = 255;
        }
        return copy;
    }

    /// <summary>How much a picture needs darkening so that nine tenths of it is no brighter than <see cref="PictureLimit"/>.</summary>
    internal static double NeededDim(SKBitmap small)
    {
        var px = small.GetPixelSpan();
        var counts = new int[256];
        int total = 0;
        for (int i = 0; i < px.Length; i += 4, total++)
            counts[(int)Luma(px[i + 2], px[i + 1], px[i])]++;
        int seen = 0, p90 = 0;
        for (; p90 < 255 && (seen += counts[p90]) < total * 0.9; p90++) { }
        return p90 <= PictureLimit ? 0 : Math.Min(0.85, 1 - PictureLimit / p90);
    }

    internal static double Luma(double r, double g, double b) => 0.2126 * r + 0.7152 * g + 0.0722 * b;

    /// <summary>The accent colour closest to the picture's strongest colour.</summary>
    internal static string SuggestAccent(SKBitmap small)
    {
        double x = 0, y = 0, weight = 0;
        var px = small.GetPixelSpan();
        for (int i = 0; i < px.Length; i += 4)
        {
            double b = px[i] / 255.0, g = px[i + 1] / 255.0, r = px[i + 2] / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), chroma = max - min;
            if (chroma < 0.18 || max < 0.2)
                continue;
            double hue = max == r ? (g - b) / chroma % 6 : max == g ? (b - r) / chroma + 2 : (r - g) / chroma + 4;
            hue *= Math.PI / 3;
            x += Math.Cos(hue) * chroma;
            y += Math.Sin(hue) * chroma;
            weight += chroma;
        }
        if (weight < px.Length / 4 * 0.02)
            return "Graphite";
        double deg = (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
        return deg switch
        {
            < 18 or >= 325 => "Rose",
            < 70 => "Amber",
            < 195 => "Teal",
            < 258 => "Cobalt",
            _ => "Violet",
        };
    }
}
