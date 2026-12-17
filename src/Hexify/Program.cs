using Avalonia;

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
        .WithInterFont()
        .LogToTrace();
}
