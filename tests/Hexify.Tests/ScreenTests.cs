using System.Buffers.Binary;
using Avalonia.Controls;
using Hexify.Services;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Tests;

/// <summary>Opens the real window and visits screens. Screenshots land in artifacts/shots.</summary>
[Trait("Suite", "Screens")]
public class ScreenTests
{
    /// <summary>The X/Y save from HEXIFY_XY_FIXTURE (a copy!), or a generated one.</summary>
    public static SaveFile LoadXY()
    {
        if (Environment.GetEnvironmentVariable("HEXIFY_XY_FIXTURE") is { Length: > 0 } path)
        {
            var sav = SaveUtil.GetSaveFile(File.ReadAllBytes(path))!;
            sav.Metadata.SetExtraInfo(path);
            return sav;
        }
        var made = new SAV6XY { Version = GameVersion.X, Language = 2, OT = "Hexify", Country = 49, Region = 7, ConsoleRegion = 1, TID16 = 12345, SID16 = 2301 };
        made.SetPartySlotAtIndex(new PK6 { Species = 25, Version = GameVersion.X, Language = 2, EXP = 1000, OriginalTrainerName = "Hexify" }, 0);
        // Include the block directory for the same file detection and export path as an opened save.
        var footer = made.Data[SaveBlockAccessor6XY.BlockMetadataOffset..];
        BinaryPrimitives.WriteUInt32LittleEndian(footer[0x10..], 0x42454546);
        foreach (var block in made.AllBlocks)
        {
            var entry = footer[(0x14 + 8 * (int)block.ID)..];
            BinaryPrimitives.WriteInt32LittleEndian(entry, block.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[4..], (ushort)block.ID);
        }
        return new SAV6XY(made.Write().ToArray());
    }

    public static async Task<Shell> Launch(SaveFile sav, bool dark = true, double width = 1440, double height = 900)
    {
        Session.Reset();
        App.Startup([]);
        Session.Current.Settings.Appearance.Theme = dark ? AppTheme.Dark : AppTheme.Light;
        var shell = new Shell { Width = width, Height = height };
        shell.Show();
        Session.Current.Open(sav);
        shell.Navigate("home");
        await Ux.Settle(5);
        return shell;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task MainScreens(bool dark) => Ux.Run(async () =>
    {
        var shell = await Launch(LoadXY(), dark);
        var tag = dark ? "dark" : "light";
        await Ux.Shot(shell, $"home-{tag}");
        shell.Navigate("boxes");
        await Ux.Settle(6);
        await Ux.Shot(shell, $"boxes-{tag}");
        foreach (var tab in new[] { "main", "met", "stats", "moves", "cosmetic", "ot", "legality" })
        {
            shell.Editor.SelectTab(tab);
            await Ux.Settle(4);
            if (dark || tab is "main" or "stats")
                await Ux.Shot(shell, $"entity-{tab}-{tag}");
        }
        Assert.False(Session.Current.Sav.State.Edited);
        shell.Close();
    });
}
