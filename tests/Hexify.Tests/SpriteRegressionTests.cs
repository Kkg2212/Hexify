using Avalonia.Platform;
using Hexify.Controls;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Tests;

[Trait("Suite", "SpriteRegression")]
public class SpriteRegressionTests
{
    [Fact]
    public void AllBundledImagesAreAddressableAndDecodable()
    {
        var images = typeof(Assets.Marker).Assembly.GetManifestResourceNames()
            .Count(n => n.StartsWith("img/", StringComparison.Ordinal));
        Assert.True(images > 7000);
        var total = 0;
        foreach (var set in Enum.GetValues<SpriteSet>())
        {
            foreach (var name in SpriteStore.Names(set))
            {
                var bitmap = SpriteStore.Raw(set, name);
                Assert.True(bitmap is { Width: > 0, Height: > 0 }, $"{set}/{name}");
                total++;
            }
        }
        Assert.Equal(images, total);
    }

    [Fact]
    public Task BundledIconsParse() => Ux.Run(() =>
    {
        using var reader = new StreamReader(AssetLoader.Open(new Uri("avares://Hexify/Assets/icons.txt")));
        while (reader.ReadLine() is { } line)
        {
            var name = line.Split('|')[0];
            Assert.True(Icon.Find(name) is not null, name);
        }
    });

    [Theory]
    [InlineData(GameVersion.COLO, 0, "box_wp01colo")]
    [InlineData(GameVersion.XD, 1, "box_wp02xd")]
    [InlineData(GameVersion.X, 0, "box_wp01xy")]
    [InlineData(GameVersion.SL, 19, "box_wp20sv_n")]
    [InlineData(GameVersion.VL, 19, "box_wp20sv_u")]
    public void WallpaperResolves(GameVersion version, int index, string expected)
    {
        Assert.Equal(expected, Wallpaper.GetResourceName(version, index));
        Assert.True(SpriteStore.Has(SpriteSet.Misc, expected));
    }

    [Fact]
    public Task ChangingShinyPreferenceUpdatesCachedSprite() => Ux.Run(() =>
    {
        var original = SpriteNames.AllowShinySprite;
        try
        {
            SpriteNames.AllowShinySprite = true;
            var colored = Sprite.Pokemon(25, shiny: true);
            var cropped = SpriteArt.Of(25, shiny: true);
            SpriteNames.AllowShinySprite = false;
            Assert.NotSame(cropped!.Image, SpriteArt.Of(25, shiny: true)!.Image);
            Assert.NotSame(colored, Sprite.Pokemon(25, shiny: true));
        }
        finally { SpriteNames.AllowShinySprite = original; }
    });

    [Fact]
    public Task SwitchingGen3GamesUpdatesDeoxys() => Ux.Run(() =>
    {
        SpriteNames.Initialize(new SAV3FRLG { Version = GameVersion.FR });
        var attack = Sprite.Pokemon(386, context: EntityContext.Gen3);
        SpriteNames.Initialize(new SAV3FRLG { Version = GameVersion.LG });
        var defense = Sprite.Pokemon(386, context: EntityContext.Gen3);
        Assert.NotSame(attack, defense);
    });

    [Fact]
    public void ShinyIndicatorSurvivesDisablingAlternateColors()
    {
        var original = SpriteNames.AllowShinySprite;
        try
        {
            SpriteNames.AllowShinySprite = false;
            var key = new SpriteKey(25, 0, 0, 0, 0, false, false, EntityContext.Gen6, SpriteStyle.Classic);
            using var plain = Sprite.Compose(key, 1);
            using var shiny = Sprite.Compose(key with { IsShiny = true }, 1);
            Assert.False(plain.GetPixelSpan().SequenceEqual(shiny.GetPixelSpan()));
        }
        finally { SpriteNames.AllowShinySprite = original; }
    }

    [Fact]
    public void CacheEvictsByBytesAndRecency()
    {
        var cache = new LruCache<int, byte[]>(8, data => data.Length);
        byte[] Get(int key) => cache.GetOrAdd(key, n => new byte[n]);
        var a = Get(3);
        var b = Get(4);
        Assert.Same(a, Get(3));
        Get(5);
        Assert.Same(a, Get(3));
        Assert.NotSame(b, Get(4));
        Assert.NotSame(Get(9), Get(9));
        cache.Clear();
        Assert.NotSame(a, Get(3));
    }

    [Fact]
    public Task ItemsAndBadgesShareOnlyTheBaseImage() => Ux.Run(() =>
    {
        var key = new SpriteKey(25, 0, 0, 0, 0, false, false, EntityContext.Gen6, SpriteStyle.Classic);
        var bare = SpriteArt.Of(key);
        var marked = SpriteArt.Of(key with { Item = 1, Mark = SpriteMark.Alpha });
        Assert.Same(bare.Image, marked.Image);
        Assert.Null(bare.Item);
        Assert.NotNull(marked.Item);
        Assert.Equal(SpriteMark.Alpha, marked.Marks);
        var egg = key with { IsEgg = true };
        Assert.NotSame(SpriteArt.Of(egg).Image, SpriteArt.Of(egg with { Item = 1 }).Image);
    });
}
