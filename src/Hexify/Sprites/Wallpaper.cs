// Ported from PKHeX.Drawing.Misc.WallpaperUtil, GPL-3.0-or-later, (C) Kaphotics and contributors.
using Avalonia.Media.Imaging;
using PKHeX.Core;
using SkiaSharp;
using static PKHeX.Core.GameVersion;

namespace Hexify.Sprites;

public static class Wallpaper
{
    private const int Scale = 3;
    private static Bitmap Default => Sprite.Misc("box_wp16xy", Scale)!;

    public static Bitmap Get(SaveFile sav, int box)
    {
        if (sav is SAV3Colosseum or SAV3XD) // fixed for each box
            return Get(sav.Version, box);
        if (sav is SAV4BR)
            return Get(DP, box % 16);
        if (sav is not IBoxDetailWallpaper wp)
            return Default;
        if (sav is SAV9ZA)
            return Sprite.Misc("box_wp02bdsp", Scale)!;
        if (sav is SAV8LA)
            return Sprite.Misc("box_wp01bdsp", Scale)!;
        int wallpaper = wp.GetBoxWallpaper(box);
        if (sav is SAV3RSBox rsBox && wallpaper == 20)
            return DrawMyWallpaper(rsBox, box);
        return Get(sav.Version, wallpaper);
    }

    public static Bitmap Get(GameVersion version, int index) => Sprite.Misc(GetResourceName(version, index), Scale) ?? Default;

    public static string GetResourceName(GameVersion version, int index)
    {
        index++; // image names start at 1
        var variant = version switch
        {
            SL when index is 20 => "_n",
            VL when index is 20 => "_u",
            _ => string.Empty,
        };
        return $"box_wp{index:00}{GetSuffix(version, index)}{variant}";
    }

    private static string GetSuffix(GameVersion version, int index) => version.Context switch
    {
        EntityContext.Gen3 when version == E => "e",
        EntityContext.Gen3 when FRLG.Contains(version) && index > 12 => "frlg",
        EntityContext.Gen3 => "rs",
        _ when version == COLO => "colo",
        _ when version == XD => "xd",
        EntityContext.Gen4 when DP.Contains(version) || index <= 16 => "dp",
        EntityContext.Gen4 when version == Pt => "pt",
        EntityContext.Gen4 when HGSS.Contains(version) => "hgss",
        EntityContext.Gen5 => B2W2.Contains(version) && index > 16 ? "b2w2" : "bw",
        EntityContext.Gen6 => ORAS.Contains(version) && index > 16 ? "ao" : "xy",
        EntityContext.Gen7 => "xy",
        EntityContext.Gen8b => "bdsp",
        EntityContext.Gen8 => "swsh",
        EntityContext.Gen9 => "sv",
        _ => string.Empty,
    };

    public static SKBitmap? DecodeMyWallpaper(SAV3RSBox sav)
    {
        var cmpr = sav.MyWallpaper;
        if (!(sav.MyWallpaperEnabled || cmpr.ContainsAnyExcept<byte>(0)))
            return null;
        const int width = SAV3RSBox.WP_WIDTH, height = SAV3RSBox.WP_HEIGHT;
        var data = CMPR.Decompress(cmpr, width, height);
        var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        System.Runtime.InteropServices.Marshal.Copy(data, 0, bmp.GetPixels(), Math.Min(data.Length, bmp.ByteCount));
        return bmp;
    }

    private static Bitmap DrawMyWallpaper(SAV3RSBox sav, int box)
    {
        var frame = SpriteStore.Raw(SpriteSet.Misc, GetResourceName(sav.Version, 20)) ?? SpriteStore.Raw(SpriteSet.Misc, "box_wp16xy")!;
        using var picture = DecodeMyWallpaper(sav);
        if (picture is null)
            return Default;
        using var target = new SKBitmap(new SKImageInfo(frame.Width, frame.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(target))
        {
            canvas.DrawBitmap(frame, 0, 0);
            var half = picture.Width / 2;
            canvas.DrawBitmap(picture, new SKRect(half * (box % 2), 0, half * (box % 2 + 1), picture.Height), new SKRect(5, 5, 151, 111)); // left or right half
        }
        return SpriteStore.ToAvalonia(target);
    }
}
