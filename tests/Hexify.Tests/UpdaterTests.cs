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
