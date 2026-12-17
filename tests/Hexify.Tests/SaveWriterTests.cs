using System.IO.Compression;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Tests;

[Trait("Suite", "SaveWriter")]
public class SaveWriterTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("hexify-export-");
    private string At(string name) => Path.Combine(_directory.FullName, name);
    public void Dispose() => _directory.Delete(true);

    [Fact]
    public async Task SaveReopensWithoutCreatingBackups()
    {
        var root = AppPaths.Root;
        try
        {
            AppPaths.Root = _directory.FullName;
            var session = Session.Reset();
            var file = At("main");
            var fixture = Environment.GetEnvironmentVariable("HEXIFY_XY_FIXTURE");
            var original = string.IsNullOrEmpty(fixture)
                ? new SAV6XY { Version = GameVersion.X }.Write().ToArray()
                : File.ReadAllBytes(fixture);
            File.WriteAllBytes(file, original);
            var sav = new SAV6XY(original.ToArray());
            sav.Metadata.SetExtraInfo(file);
            session.Open(sav);
            session.Edit("Money", () => sav.Money ^= 1);
            Assert.True(await Files.Write(file));
            Assert.False(sav.State.Edited);
            var folder = session.Settings.LocalResources.GetBackupPath();
            Assert.False(Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any());
            Assert.Empty(_directory.GetFiles("*.tmp"));
            var saved = File.ReadAllBytes(file);
            var reopened = string.IsNullOrEmpty(fixture) ? new SAV6XY(saved) : Assert.IsType<SAV6XY>(SaveUtil.GetSaveFile(saved));
            Assert.Equal(sav.Money, reopened.Money);
            Assert.True(reopened.ChecksumsValid);
        }
        finally { AppPaths.Root = root; Session.Reset(); }
    }

    [Fact]
    public void RefusesToOverwriteNewerContents()
    {
        var file = At("main");
        File.WriteAllText(file, "original");
        var expected = SaveWriter.Fingerprint(file);
        File.WriteAllText(file, "changed externally");
        Assert.Throws<IOException>(() => SaveWriter.Write(file, [1, 2], file, expected));
        Assert.Equal("changed externally", File.ReadAllText(file));
        Assert.Empty(_directory.GetFiles("*.tmp"));
    }

    [Fact]
    public void ZipPreservesCompanionFilesAndHandlesUpperCaseExtension()
    {
        var file = At("game.ZIP");
        var data = new SAV6XY { Version = GameVersion.X }.Write().ToArray();
        SaveWriter.Write(file, data, null, null);
        using (var zip = ZipFile.Open(file, ZipArchiveMode.Update))
        {
            using var note = new StreamWriter(zip.CreateEntry("other.txt").Open());
            note.Write("keep me");
        }
        var expected = SaveWriter.Fingerprint(file);
        data[123] ^= 1;
        SaveWriter.Write(file, data, file, expected);
        using var archive = ZipFile.OpenRead(file);
        using var reader = new StreamReader(archive.GetEntry("other.txt")!.Open());
        Assert.Equal("keep me", reader.ReadToEnd());
        using var buffer = new MemoryStream();
        archive.GetEntry("main")!.Open().CopyTo(buffer);
        Assert.True(buffer.ToArray().AsSpan().SequenceEqual(data));
    }

    [Fact]
    public void InvalidArchiveNeverReplacesDestination()
    {
        var file = At("main.zip");
        File.WriteAllText(file, "corrupt");
        var expected = SaveWriter.Fingerprint(file);
        Assert.Throws<InvalidDataException>(() => SaveWriter.Write(file, [1, 2], file, expected));
        Assert.Equal("corrupt", File.ReadAllText(file));
        Assert.Empty(_directory.GetFiles("*.tmp"));
    }
}
