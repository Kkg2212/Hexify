using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Hexify.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]
[assembly: AvaloniaTestIsolation(AvaloniaTestIsolationLevel.PerAssembly)]
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)] // the UI has one thread; suites run side by side as separate processes

namespace Hexify.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHarfBuzz()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false, OverlayPopups = true })
        .WithHexifyFonts();
}

/// <summary>Runs test code on the UI thread and takes Retina-scale screenshots.</summary>
public static class Ux
{
    // Keep tests away from the real settings and backups.
    private static readonly string Home = Services.AppPaths.Root = Directory.CreateTempSubdirectory("hexify-tests-").FullName;
    private static readonly bool Quiet = Services.Cries.Silent = true;
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(Ux).Assembly);
    public static string Root { get; } = FindRoot();
    public static string Shots { get; } = Directory.CreateDirectory(Path.Combine(Environment.GetEnvironmentVariable("HEXIFY_ARTIFACTS") ?? Path.Combine(Root, "artifacts"), "shots")).FullName;

    private static string FindRoot([CallerFilePath] string path = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", ".."));

    // Errors Hexify catches and shows (instead of closing or ignoring them) fail the test that caused them.
    private static readonly List<Exception> Caught = Watch();
    private static List<Exception> Watch()
    {
        // The app installs the catching itself, on the interface thread.
        var list = new List<Exception>();
        Services.Errors.Reported += list.Add;
        return list;
    }

    private static void Check()
    {
        if (Caught.Count == 0)
            return;
        var all = string.Join("\n\n", Caught);
        int n = Caught.Count;
        Caught.Clear();
        throw new Xunit.Sdk.XunitException($"Hexify reported {n} error(s):\n{all}");
    }

    public static Task Run(Func<Task> action) => Session.Dispatch(async () => { Caught.Clear(); await action(); Dispatcher.UIThread.RunJobs(); Check(); return true; }, CancellationToken.None);
    public static Task Run(Action action) => Session.Dispatch(() => { Caught.Clear(); action(); Dispatcher.UIThread.RunJobs(); Check(); }, CancellationToken.None);

    /// <summary>Lets queued layout, data loading and rendering finish.</summary>
    public static async Task Settle(int rounds = 3)
    {
        for (int i = 0; i < rounds; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            await Task.Delay(15);
        }
        Dispatcher.UIThread.RunJobs();
    }

    public static Window Show(Control content, double width = 1440, double height = 900, bool dark = true)
    {
        Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var w = content as Window ?? new Window { Content = content };
        w.Width = width; w.Height = height;
        w.Show();
        return w;
    }

    public static async Task<string> Shot(TopLevel window, string name, double scale = 2)
    {
        window.SetRenderScaling(scale);
        await Settle();
        using Bitmap? frame = window.CaptureRenderedFrame();
        var path = Path.Combine(Shots, name + ".png");
        using (var file = File.Create(path))
            frame!.Save(file, new PngBitmapEncoderOptions());
        return path;
    }
}
