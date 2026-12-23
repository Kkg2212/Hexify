using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Hexify;

public sealed class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        SetAccent(GameAccent);
        Theme.Motion.Apply(this);
        // Menus, drop-downs and tooltips follow the Size setting, like the page they open from.
        Popup.ChildProperty.Changed.AddClassHandler<Popup>((p, _) => p.InheritsTransform = true);
        // Covers menus, drop-downs and tooltips too: each one is a window of its own.
        Control.LoadedEvent.AddClassHandler<TopLevel>((t, _) =>
        {
            TextOptions.SetBaselinePixelAlignment(t, BaselinePixelAlignment.Aligned);
            if (OperatingSystem.IsMacOS()) // as native text there; Windows keeps ClearType
                TextOptions.SetTextRenderingMode(t, TextRenderingMode.Antialias);
        });
    }

    /// <summary>Loads settings and text before any window exists.</summary>
    public static void Startup(string[] args)
    {
        var s = Services.Session.Current;
        Services.Session.HaX = s.Settings.Startup.ForceHaXOnLaunch || args.Any(a => a.Trim('-').Equals("HaX", StringComparison.OrdinalIgnoreCase));
        s.SetLanguage(s.Settings.Startup.Language);
        s.Settings.ApplyToEngine();
    }

    /// <summary>"Game" follows the open save: the colour its game is known by. The others are fixed.</summary>
    public const string GameAccent = "Game";

    public static readonly (string Name, uint Light, uint Dark)[] Accents =
    [
        (GameAccent, 0, 0),
        ("Cobalt", 0xFF2440E0, 0xFF8193FF),
        ("Teal", 0xFF0B7F7B, 0xFF3CC2B8),
        ("Violet", 0xFF6B4AA8, 0xFFA992E0),
        ("Amber", 0xFFA65F00, 0xFFF0AD3C),
        ("Rose", 0xFFC22B5E, 0xFFFF7BA3),
        ("Graphite", 0xFF4A4A45, 0xFFB5B5AE),
    ];

    /// <summary>The accent's light and dark colours. For "Game" that is the open game's colour, lighter on dark backgrounds.</summary>
    public static (Color Light, Color Dark) AccentColors(string name)
    {
        if (name == GameAccent)
        {
            var game = Services.Session.Current.Sav is { } sav ? Sprites.GameColors.Version(sav.Version) : null;
            if (game is { } g)
                return (g, Mix(g, Colors.White, 0.22));
            name = "Graphite";
        }
        var (_, light, dark) = Accents.FirstOrDefault(a => a.Name == name && a.Light != 0, Accents[1]);
        return (Color.FromUInt32(light), Color.FromUInt32(dark));
    }

    /// <summary>Points the stock controls' colours at Hexify's own tokens.</summary>
    private static readonly (string Keys, string Token)[] ControlColors =
    [
        ("TextControlBackground TextControlBackgroundPointerOver TextControlBackgroundFocused CalendarDatePickerBackground CalendarDatePickerBackgroundPointerOver CalendarDatePickerBackgroundFocused CalendarDatePickerBackgroundPressed CheckBoxCheckBackgroundFillUnchecked CheckBoxCheckBackgroundFillUncheckedPointerOver", "Field"),
        ("TextControlBorderBrush CalendarDatePickerBorderBrush CheckBoxCheckBackgroundStrokeUnchecked ScrollBarPanningThumbBackground ScrollBarThumbFill", "LineStrong"),
        ("TextControlBorderBrushPointerOver CalendarDatePickerBorderBrushPointerOver CheckBoxCheckBackgroundStrokeUncheckedPointerOver ScrollBarThumbFillPointerOver ScrollBarThumbFillPressed TextControlPlaceholderForeground TextControlPlaceholderForegroundPointerOver TextControlPlaceholderForegroundFocused", "Faint"),
        ("TextControlBorderBrushFocused CalendarDatePickerBorderBrushPressed", "Accent"),
        ("TextControlForeground TextControlForegroundPointerOver TextControlForegroundFocused CalendarDatePickerForeground CalendarDatePickerTextForeground MenuFlyoutItemForeground MenuFlyoutItemForegroundPointerOver", "Text"),
        ("TextControlBackgroundDisabled TextControlBorderBrushDisabled", "Hover"),
        ("CalendarDatePickerCalendarGlyphForeground MenuFlyoutItemKeyboardAcceleratorTextForeground", "Muted"),
        ("MenuFlyoutPresenterBackground FlyoutPresenterBackground", "Raised"),
        ("MenuFlyoutPresenterBorderBrush", "LineStrong"),
        ("MenuFlyoutItemBackgroundPointerOver", "Hover"),
        ("ScrollBarTrackFill ScrollBarTrackFillPointerOver", "Bg"),
    ];

    /// <summary>Dark colours that let a picture theme show through as frosted glass. Menus, tooltips and dialogs stay solid.</summary>
    private static readonly (string Key, uint Color)[] GlassTokens =
    [
        ("Bg", 0x00000000), ("SidebarBg", 0x990F0F10), ("Surface", 0xA819191B), ("Control", 0x1FFFFFFF), ("Field", 0x4D000000),
        ("Hover", 0x1AFFFFFF), ("Pressed", 0x2BFFFFFF), ("NavActive", 0x2BFFFFFF), ("Line", 0x24FFFFFF), ("LineStrong", 0x3DFFFFFF), ("Faint", 0xFF8E8E94),
        ("SlotBg", 0x66111112), ("SlotLine", 0x33FFFFFF), ("DialogBg", 0xF519191B),
    ];

    /// <summary>Whether the glass colours are in use. Picture themes are always dark.</summary>
    public bool GlassOn { get; private set; }

    /// <summary>Switches the dark colours to their see-through versions for a picture theme, or back. Call <see cref="SetAccent"/> after it.</summary>
    public void SetGlass(bool on)
    {
        GlassOn = on;
        _accentShown = null; // the tokens it copies from are about to change
        var d = Resources.ThemeDictionaries.TryGetValue(ThemeVariant.Dark, out var existing) ? (Avalonia.Controls.ResourceDictionary)existing : [];
        foreach (var (key, color) in GlassTokens)
        {
            if (on) d[key] = new SolidColorBrush(Color.FromUInt32(color));
            else d.Remove(key);
        }
        Resources.ThemeDictionaries[ThemeVariant.Dark] = d;
    }

    /// <summary>Applies an accent colour to every token and to the built-in control theme.</summary>
    public void SetAccent(string name)
    {
        var (light, dark) = AccentColors(name);
        // Every control on screen looks its colours up again after this, so only when they are different.
        var wanted = (light, dark, name == GameAccent, GlassOn);
        if (_accentShown == wanted)
            return;
        _accentShown = wanted;
        foreach (var (variant, c) in new[] { (ThemeVariant.Light, light), (ThemeVariant.Dark, dark) })
        {
            var d = Resources.ThemeDictionaries.TryGetValue(variant, out var existing) ? (Avalonia.Controls.ResourceDictionary)existing : [];
            d["Accent"] = new SolidColorBrush(c);
            // Text in the accent colour reads at 4.5:1 on panels, whatever colour the game has.
            d["AccentText"] = new SolidColorBrush(Readable(c, variant == ThemeVariant.Light ? Colors.White : Color.FromRgb(0x19, 0x19, 0x1B)));
            d["AccentHover"] = new SolidColorBrush(Mix(c, variant == ThemeVariant.Light ? Colors.Black : Colors.White, 0.12));
            d["AccentPressed"] = new SolidColorBrush(Mix(c, Colors.Black, 0.18));
            d["AccentSoft"] = new SolidColorBrush(Color.FromArgb(variant == ThemeVariant.Light ? (byte)0x1C : (byte)0x2E, c.R, c.G, c.B));
            d["FocusRing"] = new BoxShadows(new BoxShadow { Spread = 3, Color = Color.FromArgb(variant == ThemeVariant.Light ? (byte)0x2E : (byte)0x47, c.R, c.G, c.B) });
            var on = On(c);
            d["OnAccent"] = new SolidColorBrush(on);
            // Main buttons are ink while the colour follows the game, and take the colour once someone chooses one.
            if (name == GameAccent)
            {
                foreach (var key in InkTokens)
                    d.Remove(key);
            }
            else
            {
                // Hover and press move away from the text on the button, so it stays as readable.
                var away = on == Colors.White ? Colors.Black : Colors.White;
                d["Ink"] = new SolidColorBrush(c);
                d["InkHover"] = new SolidColorBrush(Mix(c, away, 0.12));
                d["InkPressed"] = new SolidColorBrush(Mix(c, away, 0.22));
                d["OnInk"] = new SolidColorBrush(on);
            }
            foreach (var (keys, token) in ControlColors)
            {
                if (token == "Accent" || Resources.TryGetResource(token, variant, out _))
                {
                    Resources.TryGetResource(token, variant, out var brush);
                    foreach (var key in keys.Split(' '))
                        d[key] = token == "Accent" ? d["Accent"] : brush;
                }
            }
            Resources.ThemeDictionaries[variant] = d;
            if (Styles.OfType<FluentTheme>().FirstOrDefault()?.Palettes.TryGetValue(variant, out var palette) == true)
                palette.Accent = c;
        }
    }

    private (Color, Color, bool, bool)? _accentShown;
    private static readonly string[] InkTokens = ["Ink", "InkHover", "InkPressed", "OnInk"];

    /// <summary>White or near-black, whichever reads better on <paramref name="c"/>.</summary>
    public static Color On(Color c)
    {
        var dark = Color.FromRgb(0x10, 0x13, 0x18);
        return Contrast(Colors.White, c) >= Contrast(dark, c) ? Colors.White : dark;
    }

    public static Color Mix(Color a, Color b, double t)
        => Color.FromArgb(a.A, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    /// <summary>The colour, darkened or lightened just enough to reach 4.5:1 contrast on <paramref name="back"/>.</summary>
    public static Color Readable(Color c, Color back)
    {
        bool darken = Luminance(back) > 0.5;
        for (double t = 0; t <= 1; t += 0.04)
        {
            var m = Mix(c, darken ? Colors.Black : Colors.White, t);
            if (Contrast(m, back) >= 4.5)
                return m;
        }
        return darken ? Colors.Black : Colors.White;
    }

    public static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public static double Luminance(Color c)
    {
        static double L(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Services.Errors.Install();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Startup(desktop.Args ?? []);
            Theme.Motion.Follow(!OperatingSystem.IsLinux() && Services.SystemMotion.Reduced());
            var shell = new Views.Shell();
            // The setting can change while the app is open; whoever changes it comes back to this window afterwards.
            shell.Activated += async (_, _) => Theme.Motion.Follow(OperatingSystem.IsLinux() ? await Task.Run(Services.SystemMotion.Reduced) : Services.SystemMotion.Reduced());
            desktop.MainWindow = shell;
            shell.Opened += async (_, _) =>
            {
                var updating = shell.StartUpdates();
                await shell.Start(desktop.Args ?? []);
                await updating;
            };
            desktop.Exit += (_, _) => { if (!shell.SystemShutdown) Services.Updater.InstallOnExit(); };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
