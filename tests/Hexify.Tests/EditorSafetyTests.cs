using Avalonia.Automation;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Tests;

[Trait("Suite", "EditorSafety")]
public class EditorSafetyTests
{
    [Fact]
    public Task DisplayingRoundedCoordinatesDoesNotEditTheSave() => Ux.Run(async () =>
    {
        var form = new Form();
        float value = 12.345678f;
        int edits = 0;
        var number = form.Dec(() => value, v => { value = v; edits++; }, -100, 100, 3);
        await Ux.Settle();
        Assert.Equal("12.346", number.Text);
        Assert.Equal(0, edits);
        Assert.Equal(12.345678f, value);
        number.Text = "-0.25";
        await Ux.Settle();
        Assert.Equal(-0.25f, value);
        Assert.Equal(1, edits);
    });

    [Fact]
    public Task ViewingOutOfRangeDataDoesNotRewriteIt() => Ux.Run(async () =>
    {
        var form = new Form();
        int value = 999;
        var number = form.Num(() => value, (int v) => value = v, 0, 255);
        await Ux.Settle();
        Assert.Equal(999, value);
        number.Text = "300";
        await Ux.Settle();
        Assert.Equal(255, value);
        Assert.Equal("255", number.Text);
    });

    [Fact]
    public Task DamagedSlotHasAccessibleFallback() => Ux.Run(() =>
    {
        var sav = new SAV6XY { Version = GameVersion.X };
        var pk = new PK6 { Species = ushort.MaxValue };
        sav.SetBoxSlotAtIndex(pk, 0, 0, EntityImportSettings.Verbatim);
        var view = new SlotView();
        view.Load(new SlotInfoBox(0, 0, sav), sav);
        Assert.True(view.IsBroken);
        Assert.Contains("damaged", AutomationProperties.GetName(view));
    });

    [Fact]
    public void RecentSavesHonorReducedLimit()
    {
        var startup = new StartupSettings { RecentlyLoaded = ["a", "b", "c", "d"], RecentlyLoadedMaxCount = 2 };
        startup.Remember("c");
        Assert.Equal(["c", "a"], startup.RecentlyLoaded);
    }

    [Fact]
    public void InvalidSettingsAreKeptForRecovery()
    {
        var root = AppPaths.Root;
        var dir = Directory.CreateTempSubdirectory("hexify-settings-");
        try
        {
            AppPaths.Root = dir.FullName;
            const string invalid = """{"Startup":null,"LocalResources":null}""";
            File.WriteAllText(AppPaths.Settings, invalid);
            var defaults = AppSettings.Load();
            Assert.NotNull(defaults.Startup);
            Assert.Equal(invalid, File.ReadAllText(AppPaths.Settings + ".unreadable"));
            defaults.Appearance.Scale = 125;
            defaults.Save();
            Assert.Equal(125, AppSettings.Load().Appearance.Scale);
        }
        finally { AppPaths.Root = root; dir.Delete(true); }
    }
}
