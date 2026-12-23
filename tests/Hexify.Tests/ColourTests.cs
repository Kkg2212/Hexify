using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Theme;
using Hexify.Views;

namespace Hexify.Tests;

/// <summary>Colours and animations chosen in Settings, with real clicks, checked on the controls that show them.</summary>
[Trait("Suite", "Colours")]
public class ColourTests
{
    private static AppearanceSettings A => Session.Current.Settings.Appearance;

    private static T Named<T>(Control root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().First(x => AutomationProperties.GetName(x) == name && x.IsEffectivelyVisible);
    private static Border Part(Control c, string name) => c.GetVisualDescendants().OfType<Border>().First(x => x.Name == name);
    private static Color Of(IBrush? b) => Assert.IsAssignableFrom<ISolidColorBrush>(b).Color;

    private static async Task Click(Shell shell, Control c)
    {
        c.BringIntoView();
        await Ux.Settle(3);
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), shell)!.Value;
        shell.MouseMove(p); shell.MouseDown(p, MouseButton.Left); shell.MouseUp(p, MouseButton.Left);
        shell.MouseMove(new Point(700, 5));
        await Ux.Settle(20);
    }

    private static void Reset(Shell shell)
    {
        var fresh = new AppearanceSettings();
        (A.Theme, A.Accent, A.ReduceMotion, A.AnimationSpeed) = (fresh.Theme, fresh.Accent, false, fresh.AnimationSpeed);
        A.AnimatePages = A.AnimatePopups = A.AnimateControls = A.AnimateSlots = true;
        Session.Current.Settings.Save();
        shell.ApplyAppearance();
        shell.Close();
    }

    [Theory]
    [InlineData(AppTheme.Light)]
    [InlineData(AppTheme.Dark)]
    public Task ChosenColourShowsOnButtonsNavigationAndSwitches(AppTheme theme) => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ScreenTests.LoadXY(), false, 1440, 1000);
        try
        {
            A.Theme = theme;
            shell.ApplyAppearance();
            shell.Navigate("settings");
            await Ux.Settle(6);
            bool dark = theme == AppTheme.Dark;
            foreach (var (name, _, _) in App.Accents.Reverse())
            {
                await Click(shell, Named<Button>(shell, name));
                Assert.Equal(name, A.Accent);
                Assert.Equal(name, AppSettings.Load().Appearance.Accent);
                var (l, d) = App.AccentColors(name);
                var want = dark ? d : l;
                Assert.Equal(want, Of(Part(Named<Button>(shell, name), "PART_Root").BorderBrush));
                Assert.Equal(want, Of(Part(Named<Switch>(shell, "Animations"), "Track").Background));
                var text = App.Readable(want, dark ? Color.FromRgb(0x19, 0x19, 0x1B) : Colors.White);
                var nav = shell.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("nav") && b.Classes.Contains("active"));
                Assert.Equal(text, Of(nav.GetVisualDescendants().OfType<Icon>().First().Foreground));
                // A chosen colour fills the main buttons; the game's colour leaves them ink.
                var save = shell.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetAutomationId(b) == "save");
                var fill = Of(Part(save, "PART_Root").Background);
                if (name == App.GameAccent) Assert.Equal(dark ? Color.Parse("#EDEDED") : Color.Parse("#1A1A18"), fill);
                else Assert.Equal(want, fill);
                Assert.True(App.Contrast(Of(save.Foreground), fill) >= 4.5, $"{name}: the text on main buttons is hard to read");
                await Ux.Shot(shell, $"colour-{theme}-{name}", 1);
            }
        }
        finally { Reset(shell); }
    });

    [Fact]
    public Task AnimationsCanBeTurnedOffTogetherAndOneByOne() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ScreenTests.LoadXY(), false, 1440, 1000);
        try
        {
            async Task<int> Go(string key) { int n = Motion.Started; shell.Navigate(key); await Ux.Settle(4); return Motion.Started - n; }
            Assert.True(await Go("settings") > 0);

            await Click(shell, Named<Switch>(shell, "Pages"));
            await Ux.Shot(shell, "motion-settings", 1);
            Assert.False(AppSettings.Load().Appearance.AnimatePages);
            Assert.Equal(0, await Go("tools"));
            Assert.True(Motion.On(MotionPart.Popups));

            await Go("settings");
            await Click(shell, Named<Switch>(shell, "Pages"));
            Assert.True(await Go("tools") > 0);

            await Go("settings");
            await Click(shell, Named<Switch>(shell, "Animations"));
            Assert.True(AppSettings.Load().Appearance.ReduceMotion);
            Assert.All(Enum.GetValues<MotionPart>(), p => Assert.False(Motion.On(p)));
            Assert.False(Named<Switch>(shell, "Pages").IsEffectivelyEnabled);
            Assert.Empty(Part(Named<Switch>(shell, "Animations"), "Track").Transitions!);
            Assert.Equal(0, await Go("boxes"));
        }
        finally { Reset(shell); }
    });

    [Fact]
    public Task DialogsAndBoxesFinishTheirAnimations() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ScreenTests.LoadXY(), false, 1440, 1000);
        try
        {
            shell.Navigate("boxes");
            await Ux.Settle(4);
            int n = Motion.Started;
            await Click(shell, shell.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetAutomationId(b) == "box-next"));
            Assert.True(Motion.Started > n);

            var layer = Dialogs.Layer!;
            var answer = Dialogs.Ask("Title", "Text", ["OK"]);
            await Ux.Settle(20);
            Assert.Single(layer.Children);
            Dialogs.CloseTop();
            Assert.False(Dialogs.AnyOpen);
            Assert.Equal(-1, await answer);
            await Ux.Settle(20);
            Assert.Empty(layer.Children);
            await Ux.Shot(shell, "motion-boxes-after", 1);
        }
        finally { Reset(shell); }
    });

    /// <summary>Compares drawn frames: a page that has just been opened looks different from the finished one only while it slides in.</summary>
    [Fact]
    public Task PagesAreDrawnSlidingIn() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ScreenTests.LoadXY(), false, 1440, 1000);
        try
        {
            async Task<bool> Moves()
            {
                shell.Navigate("tools");
                await Ux.Settle(12);
                shell.Navigate("settings");
                await Ux.Settle(2);
                var early = Pixels(shell, "motion-early");
                await Ux.Settle(60);
                return !early.AsSpan().SequenceEqual(Pixels(shell, "motion-late"));
            }
            A.AnimationSpeed = AnimationSpeed.Relaxed;
            Assert.True(await Moves());
            A.ReduceMotion = true;
            shell.ApplyAppearance();
            Assert.False(await Moves());
        }
        finally { Reset(shell); }
    });

    private static byte[] Pixels(Shell shell, string name)
    {
        using var frame = shell.CaptureRenderedFrame()!;
        using var m = new MemoryStream();
        frame.Save(m, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        if (!A.ReduceMotion) File.WriteAllBytes(Path.Combine(Ux.Shots, name + ".png"), m.ToArray());
        return m.ToArray();
    }
}
