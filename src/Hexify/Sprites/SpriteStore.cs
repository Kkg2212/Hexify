using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;
using Xbrz;

namespace Hexify.Sprites;

/// <summary>Which of PKHeX's image collections a resource belongs to.</summary>
public enum SpriteSet { PokeSprite, Misc, Program }

/// <summary>
/// Loads embedded images by the same resource names PKHeX uses, and upscales pixel art so it stays crisp on high-DPI screens.
/// </summary>
public static class SpriteStore
{
    private static readonly Assembly Source = typeof(Assets.Marker).Assembly;
    private static readonly FrozenDictionary<string, string>[] Index = BuildIndex();
    private static readonly ConcurrentDictionary<(SpriteSet, string), SKBitmap?> Decoded = new();
    private static readonly LruCache<(SpriteSet, string, int), Bitmap> Scaled = new(1500);

    private static FrozenDictionary<string, string>[] BuildIndex()
    {
        var sets = Enum.GetNames<SpriteSet>();
        var maps = sets.Select(_ => new Dictionary<string, string>(StringComparer.Ordinal)).ToArray();
        foreach (var path in Source.GetManifestResourceNames())
        {
            if (!path.StartsWith("img/", StringComparison.Ordinal))
                continue;
            var end = path.IndexOf('/', 4);
            var set = Array.IndexOf(sets, path[4..end]);
            var name = Path.GetFileNameWithoutExtension(path[(path.LastIndexOf('/') + 1)..]).Replace('-', '_');
            maps[set][name] = path;
        }
        return maps.Select(z => z.ToFrozenDictionary(StringComparer.Ordinal)).ToArray();
    }

    public static IEnumerable<string> Names(SpriteSet set) => Index[(int)set].Keys;
    public static bool Has(SpriteSet set, string name) => Index[(int)set].ContainsKey(name);

    /// <summary>Gets the original image as straight (non-premultiplied) BGRA pixels. The result is shared; do not modify it.</summary>
    public static SKBitmap? Raw(SpriteSet set, string name) => Decoded.GetOrAdd((set, name), static key =>
    {
        if (!Index[(int)key.Item1].TryGetValue(key.Item2, out var path))
            return null;
        using var stream = Source.GetManifestResourceStream(path)!;
        using var codec = SKCodec.Create(stream);
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        var bmp = new SKBitmap(info);
        codec.GetPixels(info, bmp.GetPixels());
        return bmp;
    });

    /// <summary>Gets an image for display, enlarged by <paramref name="scale"/> with an edge-preserving filter.</summary>
    public static Bitmap? Get(SpriteSet set, string name, int scale = 1)
    {
        if (!Has(set, name))
            return null;
        return Scaled.GetOrAdd((set, name, scale), static key =>
        {
            var raw = Raw(key.Item1, key.Item2)!;
            if (key.Item3 <= 1)
                return ToAvalonia(raw);
            using var up = Upscale(raw, key.Item3);
            return ToAvalonia(up);
        });
    }

    /// <summary>Enlarges pixel art 2-6x using xBRZ, which keeps outlines sharp instead of blurring them.</summary>
    public static SKBitmap Upscale(SKBitmap src, int factor)
    {
        int w = src.Width, h = src.Height;
        var input = MemoryMarshal.Cast<byte, int>(src.GetPixelSpan()).ToArray(); // BGRA in memory == ARGB int
        var output = XbrzScaler.ScaleImage(factor, true, input, null, w, h);
        var result = new SKBitmap(new SKImageInfo(w * factor, h * factor, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        MemoryMarshal.AsBytes(output.AsSpan()).CopyTo(MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(result.GetPixelSpan()), result.ByteCount));
        return result;
    }

    public static Bitmap ToAvalonia(SKBitmap bmp)
    {
        var alpha = bmp.AlphaType switch
        {
            SKAlphaType.Premul => AlphaFormat.Premul,
            SKAlphaType.Opaque => AlphaFormat.Opaque,
            _ => AlphaFormat.Unpremul,
        };
        return new Bitmap(PixelFormat.Bgra8888, alpha, bmp.GetPixels(), new PixelSize(bmp.Width, bmp.Height), new Vector(96, 96), bmp.RowBytes);
    }

    /// <summary>Turns 32-bit BGRA pixels, as decoded from a save, into an image.</summary>
    public static Bitmap FromBgra(byte[] pixels, int width, int height)
    {
        using var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bmp.GetPixels(), Math.Min(pixels.Length, bmp.ByteCount));
        return ToAvalonia(bmp);
    }

    public static Stream? OpenAsset(string path) => Source.GetManifestResourceStream(path);

    /// <summary>Reads one of the raw data files bundled with the artwork, such as the fashion unlock lists.</summary>
    public static byte[] ReadBytes(string name)
    {
        using var s = Source.GetManifestResourceStream("byte/" + name) ?? throw new FileNotFoundException(name);
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    public static string ReadText(string path)
    {
        using var s = OpenAsset(path) ?? throw new FileNotFoundException(path);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }
}

/// <summary>Small least-recently-used cache; evicted bitmaps are left to the GC because controls may still draw them.</summary>
public sealed class LruCache<TKey, TValue>(int capacity) where TKey : notnull
{
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> _map = [];
    private readonly LinkedList<(TKey Key, TValue Value)> _order = [];
    private readonly Lock _lock = new();

    public TValue GetOrAdd(TKey key, Func<TKey, TValue> create)
    {
        lock (_lock)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _order.Remove(node);
                _order.AddFirst(node);
                return node.Value.Value;
            }
        }
        var value = create(key);
        lock (_lock)
        {
            if (_map.TryGetValue(key, out var existing))
                return existing.Value.Value;
            _map[key] = _order.AddFirst((key, value));
            if (_map.Count > capacity)
            {
                _map.Remove(_order.Last!.Value.Key);
                _order.RemoveLast();
            }
            return value;
        }
    }

    public void Clear() { lock (_lock) { _map.Clear(); _order.Clear(); } }
}
