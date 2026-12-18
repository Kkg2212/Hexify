using Avalonia.Threading;

namespace Hexify.Services;

/// <summary>
/// Catches mistakes that would otherwise close Hexify (and lose unsaved changes) or vanish without a word,
/// such as a button whose work runs in the background. Each one is shown, written to a log, and Hexify keeps running.
/// </summary>
public static class Errors
{
    /// <summary>Raised for every error caught here; tests fail on these.</summary>
    public static event Action<Exception>? Reported;

    private static bool _installed;
    private static bool _showing;

    public static string LogPath => Path.Combine(AppPaths.Root, "errors.log");

    /// <summary>Starts catching errors from the interface thread and from work nobody waits for.</summary>
    public static void Install()
    {
        if (_installed)
            return;
        _installed = true;
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            Report(e.Exception);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            Dispatcher.UIThread.Post(() => Report(e.Exception.GetBaseException()));
        };
    }

    /// <summary>Lets a task run on without waiting for it; if it fails, says so.</summary>
    public static void Forget(this Task task)
    {
        if (task.IsCompletedSuccessfully)
            return;
        if (task.IsFaulted)
        {
            Report(task.Exception!.GetBaseException());
            return;
        }
        task.ContinueWith(t => Dispatcher.UIThread.Post(() => Report(t.Exception!.GetBaseException())), CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    private static string? _last;
    private static DateTime _lastTime;

    /// <param name="show">False when the place it happened tells the user already; it is still logged.</param>
    public static void Report(Exception ex, bool show = true)
    {
        if (ex is OperationCanceledException)
            return;
        // The same error again straight away (say, while drawing every frame) is told once.
        var text = ex.ToString();
        if (text == _last && DateTime.UtcNow - _lastTime < TimeSpan.FromSeconds(5))
            return;
        (_last, _lastTime) = (text, DateTime.UtcNow);
        try { File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} Hexify {Updater.Current}\n{text}\n\n"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Reported?.Invoke(ex);
        if (_showing || !show)
            return;
        _showing = true;
        try
        {
            Dialogs.Error("Something went wrong", $"{ex.Message}\n\nHexify is still running and nothing was closed. If this keeps happening, the details below help to fix it.", text)
                .ContinueWith(_ => _showing = false, TaskScheduler.Default);
        }
        catch (Exception)
        {
            // With no window to show it in yet, the log has it.
            _showing = false;
        }
    }
}
