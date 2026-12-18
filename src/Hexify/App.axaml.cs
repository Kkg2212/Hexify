using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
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
        SetAccent("Cobalt");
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

    public static readonly (string Name, uint Light, uint Dark)[] Accents =
    [
        ("Cobalt", 0xFF2F62EA, 0xFF5B8CFF),
        ("Teal", 0xFF0B7F7B, 0xFF2FC7BD),
        ("Violet", 0xFF6A45DB, 0xFF9B7CFF),
        ("Amber", 0xFFA65F00, 0xFFF0AD3C),
        ("Rose", 0xFFC22B5E, 0xFFFF7BA3),
        ("Graphite", 0xFF3E4756, 0xFFA7B1C2),
    ];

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

    /// <summary>Dark colours that let a picture theme show through. Menus, tooltips and dialogs stay solid.</summary>
    private static readonly (string Key, uint Color)[] GlassTokens =
    [
        ("Bg", 0x00000000), ("SidebarBg", 0x990E1013), ("Surface", 0xA816191E), ("Control", 0x1FFFFFFF), ("Field", 0x4D000000),
        ("Hover", 0x1AFFFFFF), ("Pressed", 0x2BFFFFFF), ("Line", 0x24FFFFFF), ("LineStrong", 0x3DFFFFFF), ("Faint", 0xFF8C96A8),
        ("SlotBg", 0x660B0D10), ("SlotLine", 0x33FFFFFF), ("DialogBg", 0xF5181B21),
    ];

    /// <summary>Whether the glass colours are in use. Picture themes are always dark.</summary>
    public bool GlassOn { get; private set; }

    /// <summary>Switches the dark colours to their see-through versions for a picture theme, or back. Call <see cref="SetAccent"/> after it.</summary>
    public void SetGlass(bool on)
    {
        GlassOn = on;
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
        var (_, light, dark) = Accents.FirstOrDefault(a => a.Name == name, Accents[0]);
        foreach (var (variant, value) in new[] { (ThemeVariant.Light, light), (ThemeVariant.Dark, dark) })
        {
            var c = Color.FromUInt32(value);
            var d = Resources.ThemeDictionaries.TryGetValue(variant, out var existing) ? (Avalonia.Controls.ResourceDictionary)existing : [];
            d["Accent"] = new SolidColorBrush(c);
            d["AccentText"] = new SolidColorBrush(c);
            d["AccentHover"] = new SolidColorBrush(Mix(c, variant == ThemeVariant.Light ? Colors.Black : Colors.White, 0.12));
            d["AccentPressed"] = new SolidColorBrush(Mix(c, Colors.Black, 0.18));
            d["AccentSoft"] = new SolidColorBrush(Color.FromArgb(variant == ThemeVariant.Light ? (byte)0x1C : (byte)0x2E, c.R, c.G, c.B));
            d["FocusRing"] = new BoxShadows(new BoxShadow { Spread = 3, Color = Color.FromArgb(variant == ThemeVariant.Light ? (byte)0x2E : (byte)0x47, c.R, c.G, c.B) });
            d["OnAccent"] = new SolidColorBrush(Luminance(c) > 0.42 ? Color.FromRgb(0x10, 0x13, 0x18) : Colors.White);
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

    private static Color Mix(Color a, Color b, double t)
        => Color.FromArgb(a.A, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static double Luminance(Color c)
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
            var shell = new Views.Shell();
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
