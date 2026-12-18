using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Hexify.Controls;
using Hexify.Services;

namespace Hexify.Tests;

/// <summary>A mistake in a button must show a message and leave Hexify running, not close it or do nothing.</summary>
[Trait("Suite", "SessionSafety")]
public class ErrorTests
{
    private static async Task<List<(string Title, string Message)>> Catch(Func<Task> action)
    {
        var shown = new List<(string, string)>();
        var reported = new List<Exception>();
        void Add(Exception e) => reported.Add(e);
        Dialogs.AutoAnswer = (title, message) => { shown.Add((title, message)); return 0; };
        Errors.Reported += Add;
        try
        {
            await action();
            await Ux.Settle(3);
            await Task.Delay(50);
            await Ux.Settle(3);
        }
        finally
        {
            Errors.Reported -= Add;
            Dialogs.AutoAnswer = null;
            // These errors are the point of the test, not a failure of it.
            ((List<Exception>)typeof(Ux).GetField("Caught", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!).Clear();
        }
        Assert.NotEmpty(reported);
        return shown;
    }

    [Fact]
    public Task ButtonThatFailsShowsTheError() => Ux.Run(async () =>
    {
        var window = Ux.Show(new ContentControl(), 400, 300);
        try
        {
            var button = Ui.Btn("Broken", () => throw new InvalidOperationException("the broken button"));
            ((ContentControl)window.Content!).Content = button;
            await Ux.Settle();
            // A real click arrives as queued input, so it goes through the same queue.
            var shown = await Catch(() => { Dispatcher.UIThread.Post(() => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))); return Task.CompletedTask; });
            Assert.Contains(shown, d => d.Title == "Something went wrong" && d.Message.Contains("the broken button"));
            Assert.True(window.IsVisible);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task WorkThatFailsLaterShowsTheError() => Ux.Run(async () =>
    {
        static async Task Later() { await Task.Delay(10); throw new IOException("the slow failure"); }
        var shown = await Catch(() => { Later().Forget(); return Task.CompletedTask; });
        Assert.Contains(shown, d => d.Message.Contains("the slow failure"));
        Assert.True(File.Exists(Errors.LogPath));
        Assert.Contains("the slow failure", File.ReadAllText(Errors.LogPath));
    });

    [Fact]
    public Task QueuedWorkThatFailsShowsTheError() => Ux.Run(async () =>
    {
        var shown = await Catch(() => { Dispatcher.UIThread.Post(() => throw new FormatException("the queued failure")); return Task.CompletedTask; });
        Assert.Contains(shown, d => d.Message.Contains("the queued failure"));
    });
}
