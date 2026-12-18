using Hexify.Services;
using Hexify.Views.Entity;
using PKHeX.Core;

namespace Hexify.Tests;

[Trait("Suite", "LegacyEditing")]
public class LegacyEditingTests
{
    [Fact]
    public Task ImpossibleSquareUnownKeepsTheDraftAndAllowsAnotherEdit() => Ux.Run(() =>
    {
        // With both IDs zero a square PID has two identical halves. No such
        // PID yields letter E (4), regardless of nature.
        var pk = new PK8 { Species = 201, Form = 4, Version = GameVersion.FR, PID = 1234, Nature = Nature.Adamant };
        var original = pk.Data.ToArray();
        MainTab.MakeShiny(pk, Shiny.AlwaysSquare);
        Assert.True(pk.Data.SequenceEqual(original));
        MainTab.MakeShiny(pk, Shiny.Random);
        Assert.True(pk.IsShiny);
        Assert.Equal(4, EntityPID.GetUnownForm3(pk.PID));
        Assert.Equal((uint)Nature.Adamant, pk.PID % 25);
        Assert.Equal(pk.PID, pk.EncryptionConstant);
    });

    [Fact]
    public Task ImpossibleEventShinyShowsAMessageInsteadOfThrowing() => Ux.Run(() =>
    {
        // Events take the any-pattern route. A gender a gendered species can't
        // have leaves no PID, which must not throw from the editor.
        var pk = new PK8 { Species = 25, Gender = 2, Version = GameVersion.E, PID = 1234, Nature = Nature.Adamant, FatefulEncounter = true };
        var original = pk.Data.ToArray();
        MainTab.MakeShiny(pk, Shiny.AlwaysStar);
        Assert.True(pk.Data.SequenceEqual(original));
        pk.Gender = 1;
        MainTab.MakeShiny(pk, Shiny.AlwaysStar);
        Assert.True(pk.IsShiny);
        Assert.Equal((uint)Nature.Adamant, pk.PID % 25);
    });

    [Fact]
    public void LegacyShinyPidsPreserveNatureGenderAndAbility()
    {
        foreach (var game in new[] { GameVersion.E, GameVersion.HG, GameVersion.B })
        foreach (var pattern in new[] { Shiny.AlwaysSquare, Shiny.AlwaysStar })
        foreach (byte gender in new byte[] { 0, 1 })
        {
            var pk = new PK8 { Species = 25, Gender = gender, Version = game, ID32 = 531672, PID = 65537, Nature = Nature.Jolly };
            Assert.True(pk.TrySetShinyPID(pattern));
            Assert.True(pattern.IsValid(pk));
            Assert.Equal(gender, EntityGender.GetFromPID(pk.Species, pk.PID));
            if (game != GameVersion.B)
                Assert.Equal((uint)Nature.Jolly, pk.PID % 25);
            uint mask = game == GameVersion.B ? 65536u : 1u;
            Assert.Equal(mask, pk.PID & mask);
            Assert.Equal(pk.PID, pk.EncryptionConstant);
        }
    }

    [Fact]
    public void EveryGenThreeUnownLetterCanBeShiny()
    {
        var pk = new PK3 { Species = 201, Version = GameVersion.FR, ID32 = 0x12345678 };
        for (byte i = 0; i < 28; i++)
        {
            pk.Form = i;
            var nature = pk.Nature;
            pk.SetShiny();
            Assert.True(pk.IsShiny);
            Assert.Equal(i, pk.Form);
            Assert.Equal(nature, pk.Nature);
        }
    }

    [Theory]
    [InlineData(GameVersion.C)]
    [InlineData(GameVersion.RD)]
    public Task NonShinyShowdownWithShinyDvsCompletes(GameVersion game) => Ux.Run(async () =>
    {
        var shell = await ScreenTests.Launch(SampleSaves.Make(game));
        try
        {
            Dialogs.AutoAnswer = (_, _) => 0;
            const string set = "Pikachu\nIVs: 10 Atk / 10 Def / 10 SpA / 10 Spe\n- Tackle";
            await Files.ImportShowdown(set);
            var pk = Assert.IsAssignableFrom<GBPKM>(shell.Editor.Pk);
            Assert.False(pk.IsShiny);
            Assert.Equal(0xABAA, pk.DV16);
            await Files.ImportShowdown(set + "\nShiny: Yes");
            Assert.True(shell.Editor.Pk.IsShiny);
        }
        finally
        {
            Dialogs.AutoAnswer = (_, _) => 1;
            shell.Close();
            Dialogs.AutoAnswer = null;
        }
    });

    [Fact]
    public void BatchEditsRejectImpossibleLettersAndPatterns()
    {
        foreach (PKM pk in new PKM[]
        {
            new PK2 { Species = 201 },
            new PK3 { Species = 201, Version = GameVersion.FR },
            new PK8 { Species = 201, Version = GameVersion.FR, Form = 4, PID = 1234 },
        })
        {
            pk.RefreshChecksum();
            string instruction = pk.Format == 8 ? ".PID=$shiny0" : ".Form=99";
            var set = StringInstructionSet.GetBatchSets(instruction.AsSpan()).Single();
            var before = pk.Data.ToArray();
            Assert.False(new EntityBatchProcessor().Process(pk, set.Filters, set.Instructions));
            Assert.True(pk.Data.SequenceEqual(before));
        }
    }
}
