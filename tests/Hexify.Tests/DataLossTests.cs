using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Hexify.Services;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Tests;

/// <summary>Ways Hexify used to lose or damage Pokémon and save files. Each test ends by undoing, or by saving and reopening. Several suites, so that they run side by side.</summary>
public class DataLossTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("hexify-dataloss-");
    private string At(string name) => Path.Combine(_directory.FullName, name);
    public void Dispose() => _directory.Delete(true);

    private static PKM Make(SaveFile sav, ushort species, byte level = 20)
    {
        var pk = sav.BlankPKM;
        (pk.Species, pk.CurrentLevel, pk.OriginalTrainerName, pk.Language, pk.Version) = (species, level, sav.OT, Math.Max(sav.Language, 2), sav.Version);
        pk.SetDefaultNickname();
        pk.ResetPartyStats();
        pk.RefreshChecksum();
        return pk;
    }

    private static ushort[] Party(SaveFile sav) => [.. sav.PartyData.Select(p => p.Species)];
    private static ushort[] Box(SaveFile sav, int count = 6) => [.. Enumerable.Range(0, count).Select(i => sav.GetBoxSlotAtIndex(i).Species)];
    private static SaveFile Reopen(SaveFile sav) => JourneyTests.Load(sav.GetType(), sav.Write().ToArray(), sav);

    private static async Task InShell(SaveFile sav, Func<Shell, Task> test, Func<string, int>? answer = null)
    {
        var shell = await ScreenTests.Launch(sav);
        try
        {
            Dialogs.AutoAnswer = (title, _) => answer?.Invoke(title) ?? 0;
            await test(shell);
        }
        finally
        {
            Dialogs.AutoAnswer = (_, _) => 1;
            shell.Close();
            Dialogs.AutoAnswer = null;
        }
    }

    private static T Find<T>(Shell shell, string id) where T : Control => shell.GetVisualDescendants().OfType<T>().First(c => Avalonia.Automation.AutomationProperties.GetAutomationId(c) == id);

    private static async Task<string> Batch(Shell shell, string text, bool party = false)
    {
        shell.Navigate("batch");
        await Ux.Settle();
        var page = shell.GetVisualDescendants().OfType<BatchPage>().First();
        Find<TextBox>(shell, "batch-text").Text = text;
        typeof(BatchPage).GetMethod("Run", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(page, [!party]);
        return ((TextBlock)typeof(BatchPage).GetField("_result", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(page)!).Text ?? "";
    }

    private static async Task Organize(Shell shell, BoxManipType type, bool all = true)
    {
        shell.Navigate("boxes");
        await Ux.Settle();
        var page = shell.GetVisualDescendants().OfType<BoxesPage>().First();
        var tool = BoxManipUtil.ManipCategories.SelectMany(c => c).First(m => m.Type == type && m.Usable(Session.Current.Sav));
        await page.Organize(tool, type.ToString(), all);
    }

    // 1. Undo in Generations 1 and 2

    public static TheoryData<GameVersion, LanguageID> GameBoy => new()
    {
        { GameVersion.RD, LanguageID.English }, { GameVersion.YW, LanguageID.English }, { GameVersion.RD, LanguageID.Japanese },
        { GameVersion.GD, LanguageID.English }, { GameVersion.C, LanguageID.English }, { GameVersion.C, LanguageID.Japanese },
    };

    private static SaveFile GameBoySave(GameVersion game, LanguageID language)
    {
        SaveFile blank = game is GameVersion.GD or GameVersion.C ? new SAV2(language, game) : new SAV1(language, game);
        blank.OT = language == LanguageID.Japanese ? "ヘクサ" : "HEX";
        blank.SetPartySlotAtIndex(Make(blank, 25), 0);
        blank.SetPartySlotAtIndex(Make(blank, 1), 1);
        blank.SetBoxSlotAtIndex(Make(blank, 4), 0, 0);
        blank.SetBoxSlotAtIndex(Make(blank, 7), 1, 0);
        return Reopen(blank);
    }

    [Trait("Suite", "LossUndo")]
    [Theory, MemberData(nameof(GameBoy))]
    public void GameBoyEditsAreSeenUndoneAndRedone(GameVersion game, LanguageID language)
    {
        var sav = GameBoySave(game, language);
        var session = new Session();
        session.Open(sav);
        var original = Reopen(sav).Write().ToArray();

        Assert.True(session.Edit("Party level", () => { var pk = sav.GetPartySlotAtIndex(0); pk.CurrentLevel = 50; sav.SetPartySlotAtIndex(pk, 0); }));
        Assert.True(sav.State.Edited);
        // A gap in a box stays where it is: undo must not pack the live slots.
        Assert.True(session.Edit("Box", () => sav.SetBoxSlotAtIndex(Make(sav, 10), 0, 3)));
        Assert.True(session.Edit("Daycare", () => ((IDaycareStorage)sav).GetDaycareSlot(0).Span[5] ^= 0x11));
        Assert.False(session.Edit("Nothing", () => { }));
        var daycare = ((IDaycareStorage)sav).GetDaycareSlot(0).ToArray();

        session.History.Undo();
        Assert.NotEqual(daycare, ((IDaycareStorage)sav).GetDaycareSlot(0).ToArray());
        Assert.Equal([4, 0, 0, 10], Box(sav, 4));
        session.History.Undo();
        Assert.Equal([4, 0, 0, 0], Box(sav, 4));
        Assert.Equal(50, sav.GetPartySlotAtIndex(0).CurrentLevel);
        session.History.Undo();
        Assert.Equal(20, sav.GetPartySlotAtIndex(0).CurrentLevel);
        Assert.False(session.History.CanUndo);
        Assert.Equal(original, Reopen(sav).Write().ToArray());

        for (int i = 0; i < 3; i++) session.History.Redo();
        Assert.Equal(daycare, ((IDaycareStorage)sav).GetDaycareSlot(0).ToArray());
        Assert.Equal([4, 0, 0, 10], Box(sav, 4));
        var saved = Reopen(sav);
        Assert.True(saved.ChecksumsValid);
        Assert.Equal(50, saved.GetPartySlotAtIndex(0).CurrentLevel);
        Assert.Equal([25, 1], Party(saved));
        Assert.Equal([4, 10, 0, 0], Box(saved, 4)); // the game's own lists have no gaps
        Assert.Equal(7, saved.GetBoxSlotAtIndex(1, 0).Species);
    }

    [Trait("Suite", "LossUndo")]
    [Theory, MemberData(nameof(GameBoy))]
    public void GameBoySnapshotsLeaveTheSaveAloneAndSurviveSaving(GameVersion game, LanguageID language)
    {
        var sav = GameBoySave(game, language);
        var session = new Session();
        session.Open(sav);
        sav.SetBoxSlotAtIndex(Make(sav, 10), 0, 3);
        var data = sav.Data.ToArray();
        SaveSnapshot.Take(sav);
        Assert.Equal(data, sav.Data.ToArray());

        // Slot edits, whole-save edits and writing the file share one timeline.
        Assert.True(session.Edit("Party", () => { var pk = sav.GetPartySlotAtIndex(1); pk.CurrentLevel = 33; sav.SetPartySlotAtIndex(pk, 1); }));
        Assert.True(session.Delete(new SlotInfoParty(0)));
        sav.Write();
        Assert.True(session.Edit("Box", () => sav.ClearBoxes()));
        Assert.Equal([0, 0, 0, 0], Box(sav, 4));
        session.History.Undo();
        Assert.Equal([4, 0, 0, 10], Box(sav, 4));
        session.History.Undo();
        Assert.Equal([25, 1], Party(sav));
        Assert.Equal(33, sav.GetPartySlotAtIndex(1).CurrentLevel);
        session.History.Undo();
        Assert.Equal(20, sav.GetPartySlotAtIndex(1).CurrentLevel);

        Assert.Throws<InvalidDataException>(() => session.Edit("Broken", () => { sav.ClearBoxes(); throw new InvalidDataException(); }));
        Assert.Equal([4, 0, 0, 10], Box(sav, 4));
    }

    // 2. Folder import

    [Trait("Suite", "LossFolders")]
    [Theory]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.C)]
    [InlineData(GameVersion.GP)]
    public Task FolderImportWithNothingUsableKeepsEveryBox(GameVersion game) => Ux.Run(async () =>
    {
        var sav = SampleSaves.Make(game);
        sav.SetBoxSlotAtIndex(Make(sav, 1), 0, 2);
        sav.SetBoxSlotAtIndex(Make(sav, 4), sav.BoxCount - 1, 1);
        var empty = Directory.CreateDirectory(At("empty")).FullName;
        var invalid = Directory.CreateDirectory(At("invalid")).FullName;
        File.WriteAllText(Path.Combine(invalid, "notes.txt"), "This is not a Pokémon file, just some text of a plausible size.");
        File.WriteAllBytes(Path.Combine(invalid, "zero.pk6"), new byte[260]);
        File.WriteAllBytes(Path.Combine(invalid, "short.pk6"), [1, 2, 3]);
        // A real file for a game this one can't receive from, and one whose contents were damaged.
        File.WriteAllBytes(Path.Combine(invalid, "newer.pk9"), Decrypted(new PK9 { Species = (ushort)Species.Sprigatito }));
        var damaged = Decrypted(new PK6 { Species = 25 });
        damaged[0x20] ^= 0xFF;
        File.WriteAllBytes(Path.Combine(invalid, "damaged.pk6"), damaged);
        await InShell(sav, async _ =>
        {
            sav.CurrentBox = 0;
            var before = SaveSnapshot.Take(sav);
            foreach (var folder in (string[])[empty, invalid])
                for (int again = 0; again < 2; again++)
                {
                    await Files.LoadBoxes(folder);
                    Assert.False(before.Differs(sav));
                    Assert.False(Session.Current.History.CanUndo);
                    Assert.False(sav.State.Edited);
                }
        }, title => title.StartsWith("Import every", StringComparison.Ordinal) ? 1 : 0);
    });

    private static byte[] Decrypted(PKM pk)
    {
        pk.RefreshChecksum();
        var data = new byte[pk.SIZE_PARTY];
        pk.WriteDecryptedDataParty(data);
        return data;
    }

    [Trait("Suite", "LossFolders")]
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task FolderImportStillClearsOrAddsAndCanBeUndone(bool clear) => Ux.Run(async () =>
    {
        var sav = ScreenTests.LoadXY();
        sav.SetBoxSlotAtIndex(Make(sav, 1), 0, 0);
        sav.SetBoxSlotAtIndex(Make(sav, 4), 1, 0);
        sav.SetBoxSlotAtIndex(Make(sav, 7), 2, 0);
        sav.CurrentBox = 1;
        File.WriteAllBytes(At("a.pk6"), Decrypted(Make(sav, 150)));
        File.WriteAllText(At("b.txt"), "skipped");
        await InShell(sav, async _ =>
        {
            var before = SaveSnapshot.Take(sav);
            await Files.LoadBoxes(_directory.FullName);
            Assert.Equal(1, sav.GetBoxSlotAtIndex(0, 0).Species); // earlier boxes are never touched
            Assert.Equal(clear ? 150 : 4, sav.GetBoxSlotAtIndex(1, 0).Species);
            Assert.Equal(clear ? 0 : 150, sav.GetBoxSlotAtIndex(1, 1).Species);
            Assert.Equal(clear ? 0 : 7, sav.GetBoxSlotAtIndex(2, 0).Species);
            var saved = Reopen(sav);
            Assert.True(saved.ChecksumsValid);
            Assert.Equal(clear ? 150 : 4, saved.GetBoxSlotAtIndex(1, 0).Species);
            Session.Current.History.Undo();
            Assert.False(before.Differs(sav));
            Session.Current.History.Redo();
            Assert.Equal(clear ? 0 : 7, sav.GetBoxSlotAtIndex(2, 0).Species);
        }, title => title.StartsWith("Import every", StringComparison.Ordinal) && clear ? 1 : 0);
    });

    [Trait("Suite", "LossFolders")]
    [Fact]
    public Task FolderImportIntoFullBoxesChangesNothing() => Ux.Run(async () =>
    {
        var sav = ScreenTests.LoadXY();
        for (int i = 0; i < sav.SlotCount; i++) sav.SetBoxSlotAtIndex(Make(sav, 1), i);
        File.WriteAllBytes(At("a.pk6"), Decrypted(Make(sav, 150)));
        await InShell(sav, async _ =>
        {
            var before = SaveSnapshot.Take(sav);
            await Files.LoadBoxes(_directory.FullName);
            Assert.False(before.Differs(sav));
            Assert.False(Session.Current.History.CanUndo);
        });
    });

    [Trait("Suite", "LossFolders")]
    [Theory, MemberData(nameof(EveryFormat))]
    public Task FolderImportAcceptsEveryGamesOwnFiles(GameVersion game) => Ux.Run(async () =>
    {
        var sav = SampleSaves.Make(game);
        var pk = Make(sav, 25);
        File.WriteAllBytes(At("one." + pk.Extension), Decrypted(pk));
        await InShell(sav, async _ =>
        {
            sav.CurrentBox = 0;
            int before = sav.BoxData.Count(p => p.Species != 0);
            await Files.LoadBoxes(_directory.FullName);
            Assert.Equal(before + 1, sav.BoxData.Count(p => p.Species != 0));
            Session.Current.History.Undo();
            Assert.Equal(before, sav.BoxData.Count(p => p.Species != 0));
        });
    });

    // 3. Batch filters

    private static readonly string[] BadLines =
    [
        "=Species25\n.CurrentLevel=50", // no second =
        "Species=25\n.CurrentLevel=50", // no prefix
        "=Species\n.CurrentLevel=50",
        "=Species=\n.CurrentLevel=50",
        "==Species=25\n.CurrentLevel=50",
        ">=CurrentLevel=5\n.CurrentLevel=50",
        "=Species=25=26\n.CurrentLevel=50",
        "=Specis=25\n.CurrentLevel=50", // misspelt property
        "!Species=Pikachuu\n.CurrentLevel=50", // misspelt value
        "!Species=70000\n.CurrentLevel=50",
        "!Legal=maybe\n.CurrentLevel=50",
        "!ObjectType=PK66\n.CurrentLevel=50",
        "=MetDate=yesterday\n.CurrentLevel=50",
        "=Species=25\n;\n.CurrentLevel=50", // the filter is in a set of its own
        ".CurrentLevel=50\n=Species25",
        ".CurrentLevel=50\n;\nSpecies=25\n.CurrentLevel=60", // a bad second set stops the first
        ".CurrentLevel",
    ];

    [Trait("Suite", "LossBatch")]
    [Fact]
    public Task BadBatchLinesChangeNobody() => Ux.Run(async () =>
    {
        var sav = ScreenTests.LoadXY();
        sav.SetBoxSlotAtIndex(Make(sav, 25), 0, 0);
        sav.SetBoxSlotAtIndex(Make(sav, 1), 0, 1);
        await InShell(sav, async shell =>
        {
            var before = SaveSnapshot.Take(sav);
            foreach (var text in BadLines)
                foreach (var party in (bool[])[false, true])
                {
                    var result = await Batch(shell, text, party);
                    Assert.True(result.EndsWith("Nothing was changed.", StringComparison.Ordinal), $"{text}\n{result}");
                    Assert.False(before.Differs(sav), text);
                    Assert.False(Session.Current.History.CanUndo, text);
                }
        });
    });

    private static readonly (string Text, int Pikachu, int Bulbasaur)[] GoodLines =
    [
        ("=Species=25\n.CurrentLevel=50", 50, 20),
        ("  =Species=25\r\n\r\n.CurrentLevel=50\r\n", 50, 20),
        ("=Species=Pikachu\n.CurrentLevel=50", 50, 20),
        ("!Species=25\n.CurrentLevel=50", 20, 50),
        ("≥Species=25\n.CurrentLevel=50", 50, 20),
        ("=ObjectType=PK6\n=IsEgg=False\n.CurrentLevel=50", 50, 50),
        ("=PersonalType1=12\n.CurrentLevel=50", 50, 20),
        ("# a note\n// another\n=Species=25\n.CurrentLevel=50\n;\n=Species=1\n.CurrentLevel=60", 50, 60),
        ("=Species=*Species\n.CurrentLevel=50", 50, 50),
        ("=MetDate=20200101\n.CurrentLevel=50", 20, 20), // neither has a date, which used to count as a match
        ("=Legal=False\n.CurrentLevel=50", 50, 50),
        (".CurrentLevel=50", 50, 50),
    ];

    [Trait("Suite", "LossBatch")]
    [Fact]
    public Task GoodBatchFiltersStillChooseWhoChanges() => Ux.Run(async () =>
    {
        var sav = ScreenTests.LoadXY();
        sav.SetBoxSlotAtIndex(Make(sav, 25), 0, 0);
        sav.SetBoxSlotAtIndex(Make(sav, 1), 0, 1);
        await InShell(sav, async shell =>
        {
            var before = SaveSnapshot.Take(sav);
            foreach (var (text, pikachu, bulbasaur) in GoodLines)
            {
                var result = await Batch(shell, text);
                var levels = $"{sav.GetBoxSlotAtIndex(0, 0).CurrentLevel} {sav.GetBoxSlotAtIndex(0, 1).CurrentLevel}";
                Assert.True(levels == $"{pikachu} {bulbasaur}", $"{text}\n{levels}\n{result}");
                Assert.Equal((pikachu, bulbasaur) != (20, 20), Session.Current.History.CanUndo);
                Assert.Equal(levels, $"{SaveSnapshot.Copy(sav).GetBoxSlotAtIndex(0, 0).CurrentLevel} {SaveSnapshot.Copy(sav).GetBoxSlotAtIndex(0, 1).CurrentLevel}");
                if (Session.Current.History.CanUndo) Session.Current.History.Undo();
                Assert.False(before.Differs(sav), text);
            }
            await Batch(shell, "=Species=25\n.CurrentLevel=50");
            Assert.Equal(50, Reopen(sav).GetBoxSlotAtIndex(0, 0).CurrentLevel);
            Assert.Equal(20, Reopen(sav).GetBoxSlotAtIndex(0, 1).CurrentLevel);
        });
    });

    // The stricter reader must not turn away a filter that works, in any game.
    [Trait("Suite", "LossBatch")]
    [Theory, MemberData(nameof(EveryFormat))]
    public void EveryPlainPropertyCanStillBeFiltered(GameVersion game)
    {
        var sav = SampleSaves.Make(game);
        var pk = Make(sav, 25);
        int count = 0;
        foreach (var name in EntityBatchEditor.Instance.Properties[EntityBatchEditor.Instance.Types.ToList().IndexOf(sav.PKMType) + 1])
        {
            if (!EntityBatchEditor.Instance.TryGetHasProperty(pk, name, out var pi) || !pi.CanRead) continue;
            var type = pi.PropertyType;
            if (type.IsByRefLike || !(type.IsPrimitive || type.IsEnum || type == typeof(string)) || pi.GetValue(pk) is not { } value || value is char || $"{value}".Contains('=')) continue;
            var set = Assert.Single(BatchScript.Parse($"={name}={(type.IsEnum ? Convert.ToInt64(value) : value)}\n.CurrentLevel=50", sav));
            Assert.True(BatchScript.CanCompare(set, pk));
            Assert.True(EntityBatchEditor.Instance.IsFilterMatch(set.Filters, pk), name);
            count++;
        }
        Assert.True(count > 40, $"{count} properties");
    }

    public static TheoryData<GameVersion> EveryFormat => [GameVersion.RD, GameVersion.C, GameVersion.Stadium2, GameVersion.E, GameVersion.XD, GameVersion.Pt, GameVersion.BATREV, GameVersion.W2,
        GameVersion.X, GameVersion.US, GameVersion.GP, GameVersion.SW, GameVersion.BD, GameVersion.PLA, GameVersion.SL, GameVersion.ZA];

    // 4. Batch edits of the party

    public static TheoryData<GameVersion> PartyGames => [GameVersion.C, GameVersion.E, GameVersion.Pt, GameVersion.W2, GameVersion.X, GameVersion.US, GameVersion.SW, GameVersion.BD, GameVersion.SL];

    [Trait("Suite", "LossParty")]
    [Theory, MemberData(nameof(PartyGames))]
    public Task BatchEditsNeverBreakTheParty(GameVersion game) => Ux.Run(async () =>
    {
        var sav = game == GameVersion.C ? GameBoySave(game, LanguageID.English) : SampleSaves.Make(game);
        ushort[] team = [25, 1, 4];
        for (int i = 0; i < team.Length; i++) sav.SetPartySlotAtIndex(Make(sav, team[i]), i);
        await InShell(sav, async shell =>
        {
            var before = SaveSnapshot.Take(sav);
            string[] bad = [".Species=0", "=Species=25\n.Species=0", "=Species=1\n.Species=0", ".IsEgg=true", "=Species=1\n.CurrentLevel=40\n;\n=Species=4\n.Species=0"];
            foreach (var text in bad)
            {
                Assert.EndsWith("Nothing was changed.", await Batch(shell, text, party: true));
                Assert.False(before.Differs(sav), text);
                Assert.Equal(team, Party(sav));
                Assert.False(Session.Current.History.CanUndo);
            }
            // One egg is fine as long as someone else can battle.
            await Batch(shell, "=Species=1\n.IsEgg=true", party: true);
            Assert.Equal([false, true, false], sav.PartyData.Select(p => p.IsEgg));
            await Batch(shell, ".CurrentLevel=44", party: true);
            var saved = Reopen(sav);
            Assert.Equal(3, saved.PartyCount);
            Assert.Equal(team, Party(saved));
            Assert.All(saved.PartyData, p => Assert.Equal(44, p.CurrentLevel));
            Session.Current.History.Undo();
            Session.Current.History.Undo();
            Assert.False(before.Differs(sav));
        });
    });

    // 5. Let's Go

    /// <summary>A Let's Go save with a party of three spread over two boxes, a partner, and others around them.</summary>
    private static SAV7b LetsGo()
    {
        var sav = (SAV7b)SampleSaves.Make(GameVersion.GP);
        for (int i = 0; i < 40; i++) sav.SetBoxSlotAtIndex(Make(sav, (ushort)(i + 1)), i);
        var header = sav.Blocks.BlockInfo[(int)BelugaBlockIndex.PokeListHeader].Offset;
        ReadOnlySpan<ushort> pointers = [3, 30, 5, 1001, 1001, 1001, 7, 40];
        for (int i = 0; i < pointers.Length; i++)
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(sav.Data[(header + 2 * i)..], pointers[i]);
        var loaded = new SAV7b(sav.Data.ToArray());
        Assert.Equal([4, 31, 6], Party(loaded));
        Assert.Equal(7, loaded.Storage.StarterIndex);
        return loaded;
    }

    private async Task CheckLetsGo(SAV7b sav, SaveSnapshot before, int remaining)
    {
        Assert.Equal([4, 31, 6], Party(sav));
        Assert.Equal(8, sav.GetBoxSlotAtIndex(sav.Storage.StarterIndex).Species);
        Assert.Equal(remaining, sav.BoxData.Count(p => p.Species != 0));
        var path = At($"{Guid.NewGuid():N}.bin");
        var live = SaveSnapshot.Take(sav);
        Assert.True(await Files.Write(path));
        var saved = new SAV7b(File.ReadAllBytes(path));
        Assert.True(saved.ChecksumsValid);
        Assert.Equal([4, 31, 6], Party(saved));
        Assert.Equal(8, saved.GetBoxSlotAtIndex(saved.Storage.StarterIndex).Species);
        Assert.Equal(remaining, saved.BoxData.Count(p => p.Species != 0));
        Session.Current.History.Undo();
        Assert.False(before.Differs(sav));
        Assert.Equal([4, 31, 6], Party(sav));
        Session.Current.History.Redo();
        Assert.Equal([4, 31, 6], Party(sav));
        Assert.Equal(remaining, sav.BoxData.Count(p => p.Species != 0));
    }

    [Trait("Suite", "LossLetsGo")]
    [Theory]
    [InlineData(BoxManipType.DeleteAll, true, 4)]
    [InlineData(BoxManipType.DeleteAll, false, 18)] // the first box: 25 less two party members and the partner
    [InlineData(BoxManipType.DeleteItemless, true, 4)]
    [InlineData(BoxManipType.DeleteIllegal, true, 4)]
    public Task LetsGoBulkDeletesKeepThePartyAndPartner(BoxManipType type, bool all, int remaining) => Ux.Run(async () =>
    {
        var sav = LetsGo();
        await InShell(sav, async shell =>
        {
            sav.CurrentBox = 0;
            var before = SaveSnapshot.Take(sav);
            await Organize(shell, type, all);
            await CheckLetsGo(sav, before, remaining);
        });
    });

    [Trait("Suite", "LossLetsGo")]
    [Fact]
    public Task LetsGoClonesAreDeletedWithoutThePartyMember() => Ux.Run(async () =>
    {
        var sav = LetsGo();
        sav.SetBoxSlotAtIndex(sav.GetBoxSlotAtIndex(5), 4, EntityImportSettings.Verbatim); // before the party member
        sav.SetBoxSlotAtIndex(sav.GetBoxSlotAtIndex(3), 20, EntityImportSettings.Verbatim); // after it
        await InShell(sav, async shell =>
        {
            var before = SaveSnapshot.Take(sav);
            await Organize(shell, BoxManipType.DeleteClones);
            Assert.Equal(0, sav.GetBoxSlotAtIndex(20).Species);
            await CheckLetsGo(sav, before, 39);
        });
    });

    [Trait("Suite", "LossLetsGo")]
    [Fact]
    public Task LetsGoFolderImportKeepsThePartyAndPartner() => Ux.Run(async () =>
    {
        var sav = LetsGo();
        File.WriteAllBytes(At("mew.pb7"), Decrypted(Make(sav, 151)));
        await InShell(sav, async _ =>
        {
            sav.CurrentBox = 0;
            var before = SaveSnapshot.Take(sav);
            await Files.LoadBoxes(_directory.FullName);
            Assert.Equal(151, sav.GetBoxSlotAtIndex(0).Species);
            await CheckLetsGo(sav, before, 5);
        }, title => title.StartsWith("Import every", StringComparison.Ordinal) ? 1 : 0);
    });

    [Trait("Suite", "LossLetsGo")]
    [Fact]
    public Task LetsGoSortingIsUndoneTogetherWithItsParty() => Ux.Run(async () =>
    {
        var sav = LetsGo();
        await InShell(sav, async shell =>
        {
            var before = SaveSnapshot.Take(sav);
            await Organize(shell, BoxManipType.SortSpeciesReverse);
            await CheckLetsGo(sav, before, 40);
        });
    });

    [Trait("Suite", "LossLetsGo")]
    [Fact]
    public Task LetsGoBatchEditsCantEmptyAPartySlot() => Ux.Run(async () =>
    {
        var sav = LetsGo();
        await InShell(sav, async shell =>
        {
            var before = SaveSnapshot.Take(sav);
            Assert.EndsWith("Nothing was changed.", await Batch(shell, "=Species=31\n.Species=0"));
            Assert.False(before.Differs(sav));
            await Batch(shell, "=Species=32\n.Species=0"); // not in the party
            Assert.Equal(0, sav.GetBoxSlotAtIndex(31).Species);
            Session.Current.History.Undo();
            Assert.False(before.Differs(sav));
        });
    });

    // 6. Legends: Arceus

    [Trait("Suite", "LossLetsGo")]
    [Fact]
    public Task LegendsDeleteUntrainedOnlyRemovesTheUntrained() => Ux.Run(async () =>
    {
        var sav = (SAV8LA)SampleSaves.Make(GameVersion.PLA);
        Action<PA8>[] training = [_ => { }, p => p.GV_HP = 1, p => p.GV_SPE = 9, p => { p.SetSuggestedGanbaruValues(p); p.GV_ATK--; }, p => p.SetSuggestedGanbaruValues(p), p => p.EV_ATK = 4];
        for (int i = 0; i < training.Length; i++)
        {
            var pk = (PA8)Make(sav, (ushort)(i + 1));
            training[i](pk);
            sav.SetBoxSlotAtIndex(pk, 0, i);
        }
        await InShell(sav, async shell =>
        {
            var before = SaveSnapshot.Take(sav);
            await Organize(shell, BoxManipType.DeleteUntrained);
            Assert.Equal([0, 2, 3, 4, 5, 6], Box(sav));
            Assert.Equal([0, 2, 3, 4, 5, 6], Box(Reopen(sav)));
            Session.Current.History.Undo();
            Assert.False(before.Differs(sav));
            Session.Current.History.Redo();
            Assert.Equal([0, 2, 3, 4, 5, 6], Box(sav));
        });
    });

    // 7. ZIP archives

    private string Archive(string name, byte[] save, string entry = "main")
    {
        using var zip = ZipFile.Open(At(name), ZipArchiveMode.Create);
        using (var main = zip.CreateEntry(entry).Open()) main.Write(save);
        using (var note = new StreamWriter(zip.CreateEntry("photos/note.txt").Open())) note.Write("keep me");
        return At(name);
    }

    private static void CheckArchive(string path, uint money)
    {
        using var zip = ZipFile.OpenRead(path);
        using (var note = new StreamReader(zip.GetEntry("photos/note.txt")!.Open())) Assert.Equal("keep me", note.ReadToEnd());
        var saved = Assert.IsType<SAV6XY>(SaveUtil.GetSaveFile(File.ReadAllBytes(path)));
        Assert.True(saved.ChecksumsValid);
        Assert.Equal(money, saved.Money);
    }

    [Trait("Suite", "LossFiles")]
    [Theory]
    [InlineData("game.sav")]
    [InlineData("main")]
    [InlineData("game.dat")]
    [InlineData("game.ZIP")]
    public Task SavingIntoARenamedArchiveKeepsItAnArchive(string name) => Ux.Run(async () =>
    {
        var path = Archive(name, ScreenTests.LoadXY().Write().ToArray());
        await InShell(ScreenTests.LoadXY(), async _ =>
        {
            Assert.True(await Files.OpenPath(path));
            var sav = Session.Current.Sav;
            Assert.Equal(path, sav.Metadata.FilePath);
            for (uint money = 1111; money < 1113; money++) // twice: the second save starts from the first
            {
                Session.Current.Edit("Money", () => sav.Money = money);
                Assert.True(await Files.Save());
                CheckArchive(path, money);
            }
            // A copy without the .zip name is still a plain save, and a .zip copy is still an archive.
            Assert.True(await Files.Write(At("plain.sav")));
            Assert.Equal(1112u, Assert.IsType<SAV6XY>(SaveUtil.GetSaveFile(File.ReadAllBytes(At("plain.sav")))).Money);
            Assert.False(SaveWriter.IsArchive(At("plain.sav")));
            Assert.True(await Files.Write(At("copy.zip")));
            Assert.True(SaveWriter.IsArchive(At("copy.zip")));
        });
    });

    [Trait("Suite", "LossFiles")]
    [Fact]
    public Task ARawSaveNeverReplacesSomeoneElsesArchive() => Ux.Run(async () =>
    {
        var sav = ScreenTests.LoadXY();
        var raw = At("raw.sav");
        File.WriteAllBytes(raw, sav.Write().ToArray());
        var other = Archive("other.sav", sav.Write().ToArray());
        using (var zip = ZipFile.Open(At("photos.bin"), ZipArchiveMode.Create))
        using (var picture = zip.CreateEntry("holiday.jpg").Open()) picture.Write([1, 2, 3]);
        var photos = File.ReadAllBytes(At("photos.bin"));
        await InShell(sav, async _ =>
        {
            Assert.True(await Files.OpenPath(raw));
            sav = (SAV6XY)Session.Current.Sav;
            Session.Current.Edit("Money", () => sav.Money = 2222);
            Assert.False(await Files.Write(At("photos.bin"))); // no save in there to update
            Assert.Equal(photos, File.ReadAllBytes(At("photos.bin")));
            Assert.True(sav.State.Edited);
            Assert.True(await Files.Write(other));
            CheckArchive(other, 2222);
            Assert.Empty(_directory.GetFiles("*.tmp"));
        });
    });

    // 8. Backups

    [Trait("Suite", "LossFiles")]
    [Theory]
    [InlineData("main.bak")]
    [InlineData("main.BAK")]
    [InlineData("main [Hexify].Bak")]
    public Task SavingAnOpenedBackupNeverReplacesIt(string name) => Ux.Run(async () =>
    {
        var bytes = ScreenTests.LoadXY().Write().ToArray();
        File.WriteAllBytes(At(name), bytes);
        await InShell(ScreenTests.LoadXY(), async _ =>
        {
            Assert.True(await Files.OpenPath(At(name)));
            var sav = Session.Current.Sav;
            Session.Current.Edit("Money", () => sav.Money ^= 1);
            // Saving asks for another file instead. With no picker in this test, nothing is written.
            var top = Files.Top;
            Files.Top = null;
            try { Assert.False(await Files.Save()); }
            finally { Files.Top = top; }
            Assert.Equal(bytes, File.ReadAllBytes(At(name)));
            Assert.True(sav.State.Edited);
            Assert.True(await Files.Write(At("main")));
            Assert.True(Files.IsBackup(At(name)));
            Assert.False(Files.IsBackup(At("main")));
            Assert.Equal(sav.Money, SaveUtil.GetSaveFile(File.ReadAllBytes(At("main")))!.Money);
            Assert.Equal(bytes, File.ReadAllBytes(At(name)));
        });
    });

    [Trait("Suite", "LossFiles")]
    [Theory]
    [InlineData("POKEMON.BAK", "POKEMON")]
    [InlineData("crystal.sav.BAK", "crystal.sav")]
    [InlineData("crystal.sav", "crystal.sav")]
    public void ACopyOfABackupIsOfferedAnotherName(string file, string expected)
    {
        var sav = new SAV6XY(ScreenTests.LoadXY().Write().ToArray());
        Files.SetPath(sav, At(file));
        Assert.Equal(expected, Files.CopyName(sav));
    }
}
