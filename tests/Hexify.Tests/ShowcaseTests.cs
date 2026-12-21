using Avalonia.Controls;
using Avalonia.VisualTree;
using Hexify.Services;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Tests;

/// <summary>
/// Screens as people see them with a real-looking save, for the README and for checking the look by eye.
/// Screenshots land in artifacts/shots/showcase-*.png.
/// </summary>
[Trait("Suite", "Showcase")]
public class ShowcaseTests
{
    /// <summary>
    /// A Pokémon X save part-way through the story: four badges, thirty hours, a party in the thirties and a box and a half of
    /// Kalos Pokémon. Every Pokémon comes from a standard encounter, so none of them shows notes. Sample data only.
    /// </summary>
    public static SAV6XY Sample()
    {
        var sav = (SAV6XY)ScreenTests.LoadXY();
        sav.OT = "Serena";
        sav.Gender = 1;
        sav.TID16 = 28143;
        sav.SID16 = 51873;
        sav.Money = 48_620;
        sav.PlayedHours = 31;
        sav.PlayedMinutes = 42;
        sav.PlayedSeconds = 18;
        sav.Badges = 0b1111;

        (ushort Species, byte Level)[] party = [(657, 35), (448, 34), (5, 33), (662, 33), (25, 31), (698, 32)];
        for (int i = 0; i < party.Length; i++)
            sav.SetPartySlotAtIndex(Make(sav, party[i].Species, party[i].Level), i);

        ushort[] caught =
        [
            659, 661, 664, 665, 667, 669, 672, 674, 677, 679, 682, 684, 686, 688, 690, 692, 694, 701, 702, 704,
            707, 708, 710, 714, 263, 280, 447, 133, 129, 54, 16, 206, 359, 610, 296, 307, 41, 66, 92, 209,
        ];
        int slot = 0;
        foreach (var species in caught)
        {
            var pk = Make(sav, species, 0);
            if (pk.Species == 0)
                continue;
            sav.SetBoxSlotAtIndex(pk, slot / sav.BoxSlotCount, slot % sav.BoxSlotCount);
            slot++;
        }
        foreach (var pk in sav.PartyData.Concat(sav.BoxData).Where(p => p.Species != 0))
        {
            sav.SetSeen(pk.Species, true);
            sav.SetCaught(pk.Species, true);
        }
        // Seen in battle along the way, but not caught.
        foreach (ushort species in new ushort[] { 650, 653, 656, 658, 663, 666, 668, 670, 671, 673, 675, 676, 678, 680, 681, 683, 685, 687, 689, 691, 693, 695, 696, 697, 699, 700, 703, 705, 706, 709, 711, 712, 713, 715, 19, 20, 43, 44, 74, 75, 95, 111 })
            sav.SetSeen(species, true);
        // What you'd carry after the fourth gym.
        var bag = sav.Inventory;
        (ushort Item, int Count)[] items = [(4, 12), (3, 8), (2, 3), (79, 4), (78, 2), (229, 1), (234, 1), (17, 6), (26, 5), (27, 3), (28, 2), (155, 7), (158, 2), (151, 4)];
        foreach (var (item, count) in items)
        {
            var pouch = bag.Pouches.First(p => p.CanContain(item));
            var free = Array.FindIndex(pouch.Items, it => it.Count == 0);
            pouch.Items[free].Index = item;
            pouch.Items[free].Count = count;
        }
        bag.CopyTo(sav);
        // Read back as it would be from disk, with its checksums written.
        return (SAV6XY)SaveUtil.GetSaveFile(sav.Write().ToArray())!;
    }

    /// <summary>A Pokémon from its first standard encounter in X, grown to <paramref name="level"/> (0 keeps the encounter's level), with the moves it would know.</summary>
    private static PKM Make(SAV6XY sav, ushort species, byte level)
    {
        var template = sav.BlankPKM;
        template.Species = species;
        // Caught in the wild or given, rather than hatched; and for box Pokémon, caught as they are now.
        var encounter = EncounterMovesetGenerator.GenerateEncounters(template, sav, ReadOnlyMemory<ushort>.Empty, GameVersion.X)
            .Where(e => !e.IsEgg && (level == 0 ? e.Species == species : e.LevelMin <= level))
            .OrderBy(e => e.Species == species ? 0 : 1).FirstOrDefault();
        if (encounter is null)
            return sav.BlankPKM;
        var pk = encounter.ConvertToPKM(sav);
        if (pk.Species != species)
        {
            pk.Species = species; // evolved since it was caught
            pk.RefreshAbility(pk.AbilityNumber >> 1);
            pk.ClearNickname();
        }
        if (level > pk.CurrentLevel)
        {
            pk.EXP = Experience.GetEXP(level, pk.PersonalInfo.EXPGrowth);
            pk.Stat_Level = level;
            var moves = new ushort[4];
            pk.GetMoveSet(moves);
            if (moves[0] != 0)
                pk.SetMoves(moves);
        }
        pk.HealPP();
        pk.ResetPartyStats();
        pk.RefreshChecksum();
        return pk;
    }

    [Fact]
    public Task TheSampleIsPlausibleAndStandard() => Ux.Run(() =>
    {
        var sav = Sample();
        Assert.Equal(6, sav.PartyCount);
        Assert.True(sav.Inventory.Pouches.Sum(p => p.Count) >= 14);
        Assert.InRange(sav.BoxData.Count(p => p.Species != 0), 30, 45);
        foreach (var pk in sav.PartyData.Concat(sav.BoxData).Where(p => p.Species != 0))
        {
            var la = new LegalityAnalysis(pk);
            Assert.True(la.Valid, $"{GameInfo.Strings.Species[pk.Species]} Lv {pk.CurrentLevel}:\n{la.Report()}");
        }
        var again = SaveUtil.GetSaveFile(sav.Write().ToArray())!;
        Assert.True(again.ChecksumsValid, again.ChecksumInfo);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Screens(bool dark) => Ux.Run(async () =>
    {
        var tag = dark ? "dark" : "light";
        var shell = await ScreenTests.Launch(Sample(), dark);
        await Ux.Shot(shell, $"showcase-home-{tag}");
        shell.Navigate("boxes");
        await Ux.Settle(6);
        await Ux.Shot(shell, $"showcase-boxes-{tag}");
        shell.Editor.SelectTab("stats");
        await Ux.Settle(4);
        await Ux.Shot(shell, $"showcase-stats-{tag}");
        shell.Editor.SelectTab("moves");
        await Ux.Settle(4);
        await Ux.Shot(shell, $"showcase-moves-{tag}");
        foreach (var page in new[] { "tools", "tool:trainer", "tool:bag", "tool:pokedex", "settings" })
        {
            shell.Navigate(page);
            await Ux.Settle(6);
            await Ux.Shot(shell, $"showcase-{page.Replace("tool:", "")}-{tag}");
        }
        Assert.False(Session.Current.Sav.State.Edited);
        shell.Close();
    });

    [Fact]
    public Task StartScreenAndAPictureTheme() => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(BlankSaveFile.Get(GameVersion.X, null), dark: false);
        Assert.False(Session.Current.HasRealSave);
        await Ux.Shot(shell, "showcase-start-light");
        Assert.DoesNotContain(shell.GetVisualDescendants().OfType<TextBlock>(), t => t.Text is { } s && s.StartsWith("Welcome", StringComparison.Ordinal));
        shell.Close();

        shell = await ScreenTests.Launch(Sample());
        var a = Session.Current.Settings.Appearance;
        a.Backdrop = "rayquaza";
        shell.ApplyAppearance();
        await shell.AppearanceReady;
        await Ux.Settle(4);
        await Ux.Shot(shell, "showcase-theme-home");
        shell.Navigate("boxes");
        await Ux.Settle(6);
        await Ux.Shot(shell, "showcase-theme-boxes");
        a.Backdrop = "";
        a.Accent = App.GameAccent;
        Session.Current.Settings.Save();
        shell.Close();
    });
}
