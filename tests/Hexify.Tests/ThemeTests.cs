using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using Hexify.Theme;
using Hexify.Views;
using SkiaSharp;

namespace Hexify.Tests;

/// <summary>Picture themes: their pictures and credits, the glass, the plain look coming back, and pictures users add.</summary>
[Trait("Suite", "Themes")]
public class ThemeTests
{
    private static T Find<T>(Control root, string id) where T : Control => root.GetVisualDescendants().OfType<T>().First(c => AutomationProperties.GetAutomationId(c) == id);
    private static AppearanceSettings A => Session.Current.Settings.Appearance;
    private static Color Token(Control c, string key) => c.TryFindResource(key, c.ActualThemeVariant, out var v) ? ((ISolidColorBrush)v!).Color : throw new KeyNotFoundException(key);

    private static async Task<Shell> Launch(string backdrop = "", bool dark = true, double height = 900)
    {
        var shell = await ScreenTests.Launch(ScreenTests.LoadXY(), dark, 1440, height);
        A.Backdrop = backdrop;
        shell.ApplyAppearance();
        await Ready(shell);
        return shell;
    }

    private static async Task Ready(Shell shell)
    {
        await shell.AppearanceReady;
        await Ux.Settle(4);
    }

    private static async Task Use(Shell shell, string backdrop)
    {
        A.Backdrop = backdrop;
        shell.ApplyAppearance();
        await Ready(shell);
    }

    private static void Close(Shell shell)
    {
        A.Backdrop = "";
        A.CustomBackdrops.Clear();
        Session.Current.Settings.Save();
        shell.Close();
    }

    /// <summary>Everything that turns to glass over a picture: sections, panels and sheets.</summary>
    private static IEnumerable<Border> Cards(Control root) => root.GetVisualDescendants().OfType<Border>()
        .Where(b => (b.Classes.Contains("card") || b.Classes.Contains("panel") || b.Classes.Contains("sheet")) && b.IsEffectivelyVisible);

    private static double MaxLuma(SKBitmap b)
    {
        double max = 0;
        var px = b.GetPixelSpan();
        for (int i = 0; i < px.Length; i += 4)
            max = Math.Max(max, Backdrops.Luma(px[i + 2], px[i + 1], px[i]));
        return max;
    }

    private static double Percentile90(SKBitmap b, double dim)
    {
        var px = b.GetPixelSpan();
        var all = new List<double>(px.Length / 4);
        for (int i = 0; i < px.Length; i += 4)
            all.Add(Backdrops.Luma(px[i + 2], px[i + 1], px[i]) * (1 - dim));
        all.Sort();
        return all[(int)(all.Count * 0.9)];
    }

    [Fact]
    public Task BuiltInPicturesAreCreditedAndKeepTextReadable() => Ux.Run(() =>
    {
        var credits = File.ReadAllText(Path.Combine(Ux.Root, "licenses", "Themes.md"));
        Assert.Contains("Themes.md", File.ReadAllText(Path.Combine(Ux.Root, "licenses", "README.md")));
        Assert.Equal(6, Backdrops.BuiltIn.Length);
        Assert.Equal(Backdrops.BuiltIn.Length, Backdrops.BuiltIn.Select(b => b.Id).Distinct().Count());
        foreach (var b in Backdrops.BuiltIn)
        {
            // Every picture is credited in the app and in the licence file, with a source on Wikimedia Commons.
            var c = Assert.IsType<BackdropCredit>(b.Credit);
            Assert.StartsWith("https://commons.wikimedia.org/wiki/File:", c.Source);
            Assert.Contains(c.Source, credits);
            Assert.Contains(c.Author, credits);
            Assert.Contains(b.Name, credits);
            Assert.True(c.License is "Public domain" or "CC0 1.0" || c.LicenseUrl is { } url && credits.Contains(url), $"{b.Id} needs its licence linked");
            Assert.NotNull(Sprite.Poke(b.Partner!, 2));
            Assert.Contains(b.Accent, App.Accents.Select(x => x.Name));

            using var stream = Backdrops.Open(b);
            Assert.NotNull(stream);
            using var sharp = Backdrops.Decode(stream, Backdrops.MaxWidth);
            Assert.Equal((2560, 1440), (sharp.Width, sharp.Height));
            using var small = Backdrops.Shrink(sharp, Backdrops.GlassWidth);

            // Page text sits on the darkened picture: nine tenths of it stays dark enough even at the lightest setting.
            using (var images = Backdrops.Load(b, 0, GlassBlur.Medium))
            {
                Assert.InRange(images.Dim, 0, 0.85);
                Assert.True(Percentile90(small, images.Dim) <= Backdrops.PictureLimit + 1.5, $"{b.Id}: picture too bright for text at dim {images.Dim:0.00}");
                Assert.Equal(new PixelSize(Backdrops.GlassWidth, 270), images.Card!.PixelSize);
            }
            using (var images = Backdrops.Load(b, 60, GlassBlur.Off))
            {
                Assert.True(images.Dim >= 0.6);
                Assert.Null(images.Card);
            }
            // Text on glass: no part of any glass is brighter than its limit, so muted text keeps its contrast.
            foreach (var blur in new[] { GlassBlur.Light, GlassBlur.Strong })
            {
                using var frosted = Backdrops.Frost(small, blur);
                using var card = Backdrops.Tinted(frosted, Backdrops.CardTint, Backdrops.CardLimit);
                using var pane = Backdrops.Tinted(frosted, Backdrops.PaneTint, Backdrops.PaneLimit);
                Assert.True(MaxLuma(card) <= Backdrops.CardLimit + 1.5, $"{b.Id} card glass {MaxLuma(card):0}");
                Assert.True(MaxLuma(pane) <= Backdrops.PaneLimit + 1.5, $"{b.Id} pane glass {MaxLuma(pane):0}");
            }
            Assert.NotNull(Backdrops.Thumbnail(b));
        }
    });

    [Fact]
    public Task EveryThemeShowsGlassAndThePlainLookComesBack() => Ux.Run(async () =>
    {
        var shell = await Launch("", dark: false);
        var app = (App)Application.Current!;
        Assert.Equal(ThemeVariant.Light, Application.Current!.RequestedThemeVariant);
        Assert.False(app.GlassOn);
        Assert.Equal(0, Glass.Count);

        foreach (var b in Backdrops.BuiltIn)
        {
            await Use(shell, b.Id);
            // Always dark, glass on the sidebar, the editor and every card, and the picture behind it all.
            Assert.Equal(ThemeVariant.Dark, Application.Current.RequestedThemeVariant);
            Assert.True(app.GlassOn);
            Assert.True(Glass.Active);
            var cards = Cards(shell).ToList();
            Assert.NotEmpty(cards);
            Assert.All(cards, c => Assert.IsType<ImageBrush>(c.Background));
            Assert.True(Glass.Count >= cards.Count + 1);
            await Ux.Shot(shell, $"theme-{b.Id}-home");
        }

        // The partner stands under the navigation only when there is room for it.
        await Use(shell, "greninja");
        var partner = Find<Image>(shell, "partner");
        Assert.NotNull(partner.Source);
        shell.Height = 1100;
        await Ux.Settle(4);
        Assert.True(partner.IsVisible);
        // It never covers the navigation.
        var lastItem = shell.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("nav") && b.IsEffectivelyVisible && AutomationProperties.GetAutomationId(b) is not ("nav-settings" or "nav-about"))
            .Max(b => b.TranslatePoint(new Point(0, b.Bounds.Height), shell)!.Value.Y);
        Assert.True(partner.TranslatePoint(default, shell)!.Value.Y >= lastItem, $"partner at {partner.TranslatePoint(default, shell)}, navigation ends at {lastItem}");
        shell.Navigate("boxes");
        await Ux.Settle(6);
        await Ux.Shot(shell, "theme-greninja-boxes");
        shell.Editor.SelectTab("stats");
        await Ux.Settle(4);
        await Ux.Shot(shell, "theme-greninja-stats");
        A.ShowPartner = false;
        shell.ApplyAppearance();
        await Ready(shell);
        Assert.False(partner.IsVisible);
        A.ShowPartner = true;

        // Back to plain: the light look, the stored colours and no glass anywhere.
        await Use(shell, "");
        Assert.Equal(ThemeVariant.Light, Application.Current.RequestedThemeVariant);
        Assert.False(app.GlassOn);
        Assert.Equal(0, Glass.Count);
        Assert.Null(partner.Source);
        Assert.DoesNotContain(shell.GetVisualDescendants().OfType<StyledElement>(), e => e.Classes.Contains("glass"));
        // Sections lie flat on the page again, and panels are solid.
        Assert.All(Cards(shell), c => Assert.IsNotType<ImageBrush>(c.Background));
        Assert.All(Cards(shell).Where(c => c.Classes.Contains("panel")), c => Assert.Equal(0xFF, Assert.IsAssignableFrom<ISolidColorBrush>(c.Background).Color.A));
        Assert.False(Session.Current.Sav.State.Edited);
        Close(shell);
    });

    [Fact]
    public Task GlassStaysLinedUpWithThePicture() => Ux.Run(async () =>
    {
        var shell = await Launch("pikachu", height: 760);
        var host = shell.GetVisualDescendants().OfType<BackdropView>().Single();
        var place = host.Placement;
        Assert.True(place.Width >= shell.Bounds.Width && place.Height >= shell.Bounds.Height);

        // Where a card's brush puts the picture's corner, in window coordinates, is the picture's corner.
        Point Corner(Border card)
        {
            var rect = ((ImageBrush)card.Background!).DestinationRect.Rect;
            return card.TranslatePoint(rect.TopLeft, host)!.Value;
        }
        void Check(Border card)
        {
            place = host.Placement;
            var corner = Corner(card);
            Assert.True(Math.Abs(corner.X - place.X) < 0.5 && Math.Abs(corner.Y - place.Y) < 0.5, $"glass at {corner}, picture at {place.TopLeft}; tracked {Glass.Tracks(card)}; host {host.Bounds}; in {string.Join(" < ", card.GetVisualAncestors().Take(8).Select(a => a.GetType().Name))}");
        }
        var scroll = shell.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.Extent.Height > s.Viewport.Height + 200 && s.FindAncestorOfType<Views.Entity.EntityEditor>() is null);
        var card = Cards(scroll).Last(c => c.TranslatePoint(default, scroll)!.Value.Y < scroll.Viewport.Height);
        Check(card);
        foreach (var b in Cards(shell))
            Check(b);

        // Scrolling moves the cards over a picture that stays put.
        var before = card.TranslatePoint(default, host)!.Value;
        scroll.Offset = new Vector(0, 180);
        await Ux.Settle(3);
        Assert.Equal(before.Y - 180, card.TranslatePoint(default, host)!.Value.Y, 1);
        Check(card);

        // So does resizing and zooming the interface.
        shell.Width = 1200;
        await Ux.Settle(4);
        Check(Cards(shell).First());
        A.Scale = 125;
        shell.ApplyAppearance();
        await Ready(shell);
        Check(Cards(shell).First());
        A.Scale = 100;
        shell.ApplyAppearance();
        await Ux.Shot(shell, "theme-pikachu-scrolled");
        Close(shell);
    });

    [Fact]
    public Task SettingsPageChoosesThemes() => Ux.Run(async () =>
    {
        var shell = await Launch("");
        shell.Navigate("settings");
        await Ux.Settle(4);
        Assert.Empty(shell.GetVisualDescendants().OfType<Icon>().Where(i => !Icon.Exists(i.NameKey)).Select(i => i.NameKey));
        foreach (var id in Backdrops.BuiltIn.Select(b => b.Id).Append("none").Append("add"))
            Find<Button>(shell, $"theme-{id}");
        Assert.Contains(shell.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Darken picture" && !t.IsEffectivelyEnabled);

        Find<Button>(shell, "theme-rayquaza").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Ready(shell);
        Assert.Equal("rayquaza", A.Backdrop);
        Assert.Equal("Teal", A.Accent);
        Assert.True(Glass.Active);
        Assert.Contains("on", Find<Button>(shell, "theme-rayquaza").Classes);
        Assert.Contains(shell.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Darken picture" && t.IsEffectivelyEnabled);
        Assert.Contains("CC0", string.Join(" ", Find<Control>(shell, "theme-credit").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)));
        await Ux.Shot(shell, "theme-settings");

        // The settings are kept.
        var saved = AppSettings.Load().Appearance;
        Assert.Equal("rayquaza", saved.Backdrop);
        Find<Button>(shell, "theme-none").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Ready(shell);
        Assert.False(Glass.Active);
        Assert.Equal("", AppSettings.Load().Appearance.Backdrop);
        // The accent came with the theme, so it goes back to the game's colour with it.
        Assert.Equal(App.GameAccent, A.Accent);
        Close(shell);
    });

    /// <summary>A JPEG whose EXIF says it was taken with the camera turned (orientation 6, turn 90° clockwise to show).</summary>
    private static byte[] TurnedJpeg(int width, int height)
    {
        using var bmp = new SKBitmap(width, height);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(new SKColor(30, 90, 200));
            using var p = new SKPaint { Color = new SKColor(250, 200, 40) };
            c.DrawRect(0, 0, width / 4f, height, p);
        }
        using var data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Jpeg, 90);
        var jpeg = data.ToArray();
        byte[] tiff = [(byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0, 0, 0, 0, 0];
        byte[] exif = [.. "Exif\0\0"u8, .. tiff];
        int length = exif.Length + 2;
        return [jpeg[0], jpeg[1], 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. exif, .. jpeg[2..]];
    }

    private static string Png(string folder, string name, int width, int height)
    {
        using var bmp = new SKBitmap(width, height);
        using (var c = new SKCanvas(bmp))
        {
            using var shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(width, height), [new SKColor(250, 250, 255), new SKColor(255, 120, 180)], SKShaderTileMode.Clamp);
            using var p = new SKPaint { Shader = shader };
            c.DrawRect(0, 0, width, height, p);
        }
        var path = Path.Combine(folder, name);
        using var data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    [Fact]
    public Task UsersAddAndRemoveTheirOwnPictures() => Ux.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("hexify-pictures-").FullName;
        try
        {
            var shell = await Launch("");
            shell.Navigate("settings");
            await Ux.Settle(4);
            var page = Assert.IsType<SettingsPage>(shell.CurrentPage);

            // Files that can't be backgrounds are refused with a reason, and nothing is added.
            var text = Path.Combine(folder, "notes.png");
            File.WriteAllText(text, "not a picture");
            Assert.False(await page.AddPicture(text));
            Assert.Contains("isn't a picture", Dialogs.LastToast);
            Assert.False(await page.AddPicture(Png(folder, "tiny.png", 200, 120)));
            Assert.Contains("at least 1280", Dialogs.LastToast);
            Assert.False(await page.AddPicture(Path.Combine(folder, "gone.jpg")));
            Assert.Empty(A.CustomBackdrops);
            Assert.Equal("", A.Backdrop);

            // A very bright picture: added, chosen, copied as a JPEG, and darkened enough for text.
            var bright = Png(folder, "My bright beach.png", 3000, 1500);
            Assert.True(await page.AddPicture(bright));
            await Ready(shell);
            var added = Assert.Single(A.CustomBackdrops);
            Assert.Equal("My bright beach", added.Name);
            Assert.Equal(added.Id, A.Backdrop);
            var copy = Path.Combine(Backdrops.Folder, added.Id + ".jpg");
            Assert.True(File.Exists(copy));
            using (var s = File.OpenRead(copy))
            using (var stored = Backdrops.Decode(s, 9999))
                Assert.Equal((3000, 1500), (stored.Width, stored.Height));
            Assert.True(Glass.Active);
            Assert.Null(Find<Image>(shell, "partner").Source);
            Assert.Contains("your own picture", string.Join(" ", Find<Control>(shell, "theme-credit").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Append((Find<Control>(shell, "theme-credit") as TextBlock)?.Text)));
            var b = Backdrops.Find(A, added.Id)!;
            using (var images = Backdrops.Load(b, 0, GlassBlur.Medium))
                Assert.True(images.Dim >= 0.65, $"bright picture dimmed only {images.Dim:0.00}");
            shell.Navigate("home");
            await Ux.Settle(4);
            await Ux.Shot(shell, "theme-custom-home");

            // A photo taken with the camera turned is stored the right way up, and big photos are made smaller.
            var turned = Path.Combine(folder, "turned.jpg");
            File.WriteAllBytes(turned, TurnedJpeg(4000, 2000));
            shell.Navigate("settings");
            await Ux.Settle(4);
            page = Assert.IsType<SettingsPage>(shell.CurrentPage);
            Assert.True(await page.AddPicture(turned));
            await Ready(shell);
            var second = A.CustomBackdrops[1];
            using (var s = File.OpenRead(Path.Combine(Backdrops.Folder, second.Id + ".jpg")))
            using (var stored = Backdrops.Decode(s, 9999))
            {
                Assert.Equal((1600, 3200), (stored.Width, stored.Height));
                // The yellow strip was on the left before turning, so it is now along the top.
                var top = stored.GetPixel(800, 100);
                Assert.True(top.Red > 200 && top.Blue < 120, $"top is {top}");
            }

            // Removing the picture in use deletes the copy and goes back to the plain look.
            page.RemovePicture(second.Id);
            await Ready(shell);
            Assert.False(File.Exists(Path.Combine(Backdrops.Folder, second.Id + ".jpg")));
            Assert.Equal("", A.Backdrop);
            Assert.False(Glass.Active);

            // A picture deleted behind Hexify's back: a message, and the plain look instead of a crash.
            A.Backdrop = added.Id;
            File.Delete(copy);
            shell.ApplyAppearance();
            await shell.AppearanceReady;
            await Ready(shell);
            Assert.Equal("", A.Backdrop);
            Assert.False(Glass.Active);
            Assert.Contains("couldn't be opened", Dialogs.LastToast);
            Close(shell);
        }
        finally { Directory.Delete(folder, true); }
    });

    [Fact]
    public Task SettingsWithoutThemesStillLoad() => Ux.Run(() =>
    {
        // Settings saved by older versions have no theme fields; an unknown theme is treated as none.
        var path = AppPaths.Settings;
        var before = File.Exists(path) ? File.ReadAllText(path) : null;
        try
        {
            File.WriteAllText(path, """{ "Appearance": { "Theme": "Light", "Accent": "Teal" } }""");
            var a = AppSettings.Load().Appearance;
            Assert.Equal(("", 40, GlassBlur.Medium, true), (a.Backdrop, a.BackdropDim, a.Glass, a.ShowPartner));
            Assert.Empty(a.CustomBackdrops);
            File.WriteAllText(path, """{ "Appearance": { "Backdrop": "missingno", "BackdropDim": 400, "Glass": "Strong" } }""");
            a = AppSettings.Load().Appearance;
            Assert.Null(Backdrops.Find(a, a.Backdrop));
            Assert.Equal(85, a.BackdropDim);
            Assert.Equal(GlassBlur.Strong, a.Glass);

            // Whoever kept the old default accent moves to the game's colour, once; a colour someone chose stays.
            File.WriteAllText(path, """{ "Appearance": { "Accent": "Cobalt" } }""");
            Assert.Equal(App.GameAccent, AppSettings.Load().Appearance.Accent);
            File.WriteAllText(path, """{ "Appearance": { "Accent": "Cobalt", "StyleRevision": 1 } }""");
            Assert.Equal("Cobalt", AppSettings.Load().Appearance.Accent);
            File.WriteAllText(path, """{ "Appearance": { "Accent": "Cobalt", "Backdrop": "greninja" } }""");
            Assert.Equal("Cobalt", AppSettings.Load().Appearance.Accent);
            Assert.Equal(App.GameAccent, new AppSettings().Appearance.Accent);
        }
        finally
        {
            if (before is null) File.Delete(path);
            else File.WriteAllText(path, before);
        }
    });

    [Fact]
    public Task DialogsAndMenusStaySolidOverPictures() => Ux.Run(async () =>
    {
        var shell = await Launch("charizard");
        var dialog = Dialogs.Confirm("A question", "Over a picture theme, a dialog stays solid so nothing shows through it.");
        await Ux.Settle(4);
        var card = Find<Border>(shell, "dialog");
        Assert.True(Assert.IsAssignableFrom<ISolidColorBrush>(card.Background).Color.A >= 0xF0);
        Assert.Equal(0xFF, Token(card, "Raised").A);
        Assert.DoesNotContain(card.GetVisualDescendants().OfType<StyledElement>(), e => e.Classes.Contains("glass"));
        await Ux.Shot(shell, "theme-charizard-dialog");
        Dialogs.CloseAll();
        await dialog;
        Close(shell);
    });
}
