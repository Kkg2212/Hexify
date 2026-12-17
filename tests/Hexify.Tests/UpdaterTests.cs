using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Hexify.Services;

namespace Hexify.Tests;

/// <summary>The parts of the updater that don't need a packaged app. scripts/test-update.py covers a real update.</summary>
[Trait("Suite", "Updater")]
public class UpdaterTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("hexify-update-");
    public void Dispose() => _directory.Delete(true);

    private string Put(string path, string text)
    {
        var full = Path.Combine(_directory.FullName, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    private static string Release(string tag, string digest) => $$"""
        {"tag_name":"{{tag}}","assets":[
          {"name":"Hexify-2.0.1-source.zip","digest":"sha256:00","browser_download_url":"https://example.com/s"},
          {"name":"Hexify-2.0.1-Windows.zip","digest":{{digest}},"browser_download_url":"https://example.com/w"}]}
        """;

    [Fact]
    public Task TheBarOffersTheUpdateAndNotNowHidesIt() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(ScreenTests.LoadXY());
        Control? Get(string id) => shell.GetVisualDescendants().OfType<Control>().SingleOrDefault(c => AutomationProperties.GetAutomationId(c) == id && c.IsEffectivelyVisible);
        var update = new UpdateInfo(new Version(99, 0, 0), "https://example.com", "x-Windows.zip", "https://example.com/w", "abc");
        try
        {
            Assert.Null(Get("update-bar"));
            Updater.Preview(UpdateStatus.Available, update);
            await Ux.Shot(shell, "update-available");
            Assert.NotNull(Get("update-now"));
            Assert.Null(Get("update")); // the sidebar button is only the way back after "Not now"

            Updater.Preview(UpdateStatus.Downloading, update, percent: 42);
            await Ux.Shot(shell, "update-downloading");
            Assert.NotNull(Get("update-bar"));
            Assert.Null(Get("update-now"));

            Updater.Preview(UpdateStatus.Available, update);
            await Ux.Settle();
            Get("update-later")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Ux.Shot(shell, "update-not-now");
            Assert.Null(Get("update-bar"));
            Assert.NotNull(Get("update"));

            Updater.Preview(UpdateStatus.Failed, update, "Couldn't reach GitHub.");
            await Ux.Settle();
            Assert.Null(Get("update-bar")); // a failed check in the background isn't the user's problem
        }
        finally
        {
            Updater.Preview(UpdateStatus.Idle, null);
            shell.Close();
        }
    });

    [Fact]
    public void ReadsTheRightPackage()
    {
        var u = Updater.Parse(Release("v2.0.1", "\"sha256:abc\""), "-Windows.zip");
        Assert.NotNull(u);
        Assert.Equal((new Version(2, 0, 1), "https://example.com/w", "abc"), (u.Version, u.Url, u.Sha256));
        Assert.Null(Updater.Parse(Release("v2.0.1", "\"sha256:abc\""), "-Mac-Intel.dmg"));
    }

    [Fact]
    public void RefusesPackagesWithoutChecksumOrVersion()
    {
        Assert.Null(Updater.Parse(Release("v2.0.1", "null"), "-Windows.zip"));
        Assert.Null(Updater.Parse(Release("nightly", "\"sha256:abc\""), "-Windows.zip"));
    }

    [Fact]
    public void ReplacingKeepsTheUsersOwnFiles()
    {
        Put("new/Hexify.dll", "new"); Put("new/licenses/a.txt", "new");
        var app = Put("app/Hexify.dll", "old"); var save = Put("app/my save/main", "precious");
        Updater.ReplaceFiles(Path.Combine(_directory.FullName, "new"), Path.Combine(_directory.FullName, "app"));
        Assert.Equal("new", File.ReadAllText(app));
        Assert.Equal("new", File.ReadAllText(Path.Combine(_directory.FullName, "app", "licenses", "a.txt")));
        Assert.Equal("precious", File.ReadAllText(save));
        Assert.False(Directory.Exists(Path.Combine(_directory.FullName, "app", ".update-backup")));
    }

    [Fact]
    public void FailedReplacementPutsTheOldVersionBack()
    {
        foreach (var n in new[] { "a", "b", "c", "d" }) { Put($"new/{n}", "new"); Put($"app/{n}", "old"); }
        Directory.CreateDirectory(Path.Combine(_directory.FullName, "app", "z")); // a folder where the new version has a file
        Put("new/z", "new");
        Assert.ThrowsAny<Exception>(() => Updater.ReplaceFiles(Path.Combine(_directory.FullName, "new"), Path.Combine(_directory.FullName, "app")));
        foreach (var n in new[] { "a", "b", "c", "d" })
            Assert.Equal("old", File.ReadAllText(Path.Combine(_directory.FullName, "app", n)));
    }
}
