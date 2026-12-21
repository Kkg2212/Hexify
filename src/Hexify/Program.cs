using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;

namespace Hexify;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) => args.FirstOrDefault() switch
    {
        Services.Updater.ApplyArgument => Services.Updater.Apply(args[1..]),
        Services.Updater.UpdateNowArgument => Services.Updater.UpdateNow().GetAwaiter().GetResult(),
        _ => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args),
    };

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .WithHexifyFonts()
        .LogToTrace();

    /// <summary>Figtree and JetBrains Mono from Assets/Fonts, as "fonts:Hexify", with Figtree as the default for every window and popup.</summary>
    public static AppBuilder WithHexifyFonts(this AppBuilder builder) => builder
        .ConfigureFonts(fonts => fonts.AddFontCollection(new EmbeddedFontCollection(new Uri("fonts:Hexify"), new Uri("avares://Hexify/Assets/Fonts"))))
        .With(new FontManagerOptions { DefaultFamilyName = "fonts:Hexify#Figtree" });
}
