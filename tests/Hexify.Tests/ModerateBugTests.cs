using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Editors.Common;
using Hexify.Services;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Tests;

/// <summary>Edits that used to be dropped, undone only partly, or stored as something else. Several suites, so that they run side by side.</summary>
public class ModerateBugTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("hexify-moderate-");
    private string At(string name) => Path.Combine(_directory.FullName, name);
    public void Dispose() => _directory.Delete(true);

    private static PKM Make(SaveFile sav, ushort species, byte level = 20)
    {
        var pk = sav.BlankPKM;
        (pk.Species, pk.CurrentLevel, pk.OriginalTrainerName, pk.Language, pk.Version) = (species, level, sav.OT, Math.Max(sav.Language, 2), sav.Version);
        pk.ID32 = sav.ID32;
        pk.SetDefaultNickname();
        pk.ResetPartyStats();
        pk.RefreshChecksum();
        return pk;
    }

    private static ushort[] Party(SaveFile sav) => [.. sav.PartyData.Select(p => p.Species)];
    /// <summary>The save as the game would find it. Written from a copy, because writing refreshes the open save's checksums.</summary>
    private static SaveFile Reopen(SaveFile sav) { var copy = SaveSnapshot.Copy(sav); return JourneyTests.Load(sav.GetType(), copy.Write().ToArray(), sav); }
    private static SAV7b Saved(SAV7b sav) => new(Files.ExportData(sav, BinaryExportSetting.None, out _));
    private static T Find<T>(Visual root, string id) where T : Control => root.GetVisualDescendants().OfType<T>().First(c => AutomationProperties.GetAutomationId(c) == id);
    private static T Named<T>(Visual root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().First(c => AutomationProperties.GetName(c) == name);
    private static bool HasVisible(Visual root, string id) => root.GetVisualDescendants().OfType<Control>().Any(c => AutomationProperties.GetAutomationId(c) == id && c.IsEffectivelyVisible);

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
            Session.Current.Settings.Privacy.HideSecretDetails = false;
            Dialogs.AutoAnswer = (_, _) => 1;
            shell.Close();
            Dialogs.AutoAnswer = null;
        }
    }

    private static async Task<string> Batch(Shell shell, string text, bool party)
    {
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        shell.Navigate("batch");
        await Ux.Settle();
        var page = shell.GetVisualDescendants().OfType<BatchPage>().First();
        Find<TextBox>(shell, "batch-text").Text = text;
        typeof(BatchPage).GetMethod("Run", Private)!.Invoke(page, [!party]);
        return ((TextBlock)typeof(BatchPage).GetField("_result", Private)!.GetValue(page)!).Text ?? "";
    }

    private static void InCulture(string name, Action test)
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
        try { test(); }
        finally { CultureInfo.CurrentCulture = old; }
    }

    // 1. Names in Generations 1 and 2

    [Trait("Suite", "FixEditor")]
    [Theory]
    [InlineData(GameVersion.RD, LanguageID.English, "SPARKY", "ASH")]
    [InlineData(GameVersion.C, LanguageID.English, "SPARKY", "ASH")]
    [InlineData(GameVersion.RD, LanguageID.Japanese, "ピカ", "サトシ")]
    [InlineData(GameVersion.C, LanguageID.Japanese, "ピカ", "サトシ")]
    public Task GameBoyNamesAreStored(GameVersion game, LanguageID language, string nickname, string trainer) => Ux.Run(async () =>
    {
        SaveFile sav = game == GameVersion.C ? new SAV2(language, game) : new SAV1(language, game);
        sav.OT = language == LanguageID.Japanese ? "ヘクサ" : "HEX";
        sav.SetPartySlotAtIndex(Make(sav, 25), 0);
        sav.SetBoxSlotAtIndex(Make(sav, 4), 0, 0);
        sav = Reopen(sav);
        await InShell(sav, async shell =>
        {
            foreach (var slot in (ISlotInfo[])[new SlotInfoParty(0), new SlotInfoBox(0, 0, sav)])
            {
                await SlotActions.View(slot);
                Assert.False(shell.Editor.HasUnappliedChanges);
                var before = slot.Read(sav);
                shell.Editor.Change(pk => { pk.Nickname = nickname; pk.IsNicknamed = true; });
                Assert.True(shell.Editor.HasUnappliedChanges);
                Assert.True(await shell.Editor.Apply());
                Assert.Equal(nickname, slot.Read(sav).Nickname);
                shell.Editor.Change(pk => pk.OriginalTrainerName = trainer);
                Assert.True(shell.Editor.HasUnappliedChanges);
                Assert.True(await SlotActions.Set(slot));
                Assert.False(shell.Editor.HasUnappliedChanges);

                var saved = slot.Read(Reopen(sav));
                Assert.Equal((nickname, trainer), (saved.Nickname, saved.OriginalTrainerName));
                Session.Current.History.Undo();
                Assert.Equal((nickname, before.OriginalTrainerName), (slot.Read(sav).Nickname, slot.Read(sav).OriginalTrainerName));
                Session.Current.History.Undo();
                Assert.Equal(before.Nickname, slot.Read(sav).Nickname);
                Session.Current.History.Redo();
                Session.Current.History.Redo();
                Assert.Equal((nickname, trainer), (slot.Read(sav).Nickname, slot.Read(sav).OriginalTrainerName));
            }
        });
    });

    // 2. Let's Go, and other games that keep references to box slots

    private static SAV7b LetsGo()
    {
        var sav = (SAV7b)SampleSaves.Make(GameVersion.GP);
        for (int i = 0; i < 40; i++) sav.SetBoxSlotAtIndex(Make(sav, (ushort)(i + 1), (byte)(60 - i)), i);
        var header = sav.Blocks.BlockInfo[(int)BelugaBlockIndex.PokeListHeader].Offset;
        ReadOnlySpan<ushort> pointers = [3, 30, 5, 1001, 1001, 1001, 7, 40];
        for (int i = 0; i < pointers.Length; i++)
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(sav.Data[(header + 2 * i)..], pointers[i]);
        return new SAV7b(sav.Data.ToArray());
    }

    [Trait("Suite", "FixUndo")]
    [Theory]
    [InlineData(BoxManipType.SortSpeciesReverse, true)]
    [InlineData(BoxManipType.SortSpeciesReverse, false)]
    [InlineData(BoxManipType.SortLevel, true)]
    public Task UndoingALetsGoSortKeepsThePartyMembers(BoxManipType type, bool all) => Ux.Run(async () =>
    {
        var sav = LetsGo();
        await InShell(sav, async shell =>
        {
            sav.CurrentBox = 0;
            var before = SaveSnapshot.Take(sav);
            shell.Navigate("boxes");
            await Ux.Settle();
            var tool = BoxManipUtil.ManipCategories.SelectMany(c => c).First(m => m.Type == type && m.Usable(sav));
            await shell.GetVisualDescendants().OfType<BoxesPage>().First().Organize(tool, "Sort", all);
            Assert.True(before.Differs(sav));
            Check();
            Session.Current.History.Undo();
            Assert.False(before.Differs(sav));
            Check();
            Session.Current.History.Redo();
            Check();
        });

        void Check()
        {
            Assert.Equal([4, 31, 6], Party(sav));
            Assert.Equal(8, sav.GetBoxSlotAtIndex(sav.Storage.StarterIndex).Species);
            var saved = Saved(sav);
            Assert.Equal([4, 31, 6], Party(saved));
            Assert.Equal(8, saved.GetBoxSlotAtIndex(saved.Storage.StarterIndex).Species);
        }
    });

    [Trait("Suite", "FixUndo")]
    [Fact]
    public void UndoingALetsGoMoveKeepsThePartyMembers()
    {
        var sav = LetsGo();
        var session = new Session();
        session.Open(sav);
        var before = SaveSnapshot.Take(sav);
        Assert.True(session.Swap(new SlotInfoBox(0, 3, sav), new SlotInfoBox(0, 20, sav)));
        Assert.Equal([4, 31, 6], Party(sav));
        session.History.Undo();
        Assert.False(before.Differs(sav));
        Assert.Equal([4, 31, 6], Party(Saved(sav)));
        session.History.Redo();
        Assert.Equal([4, 31, 6], Party(sav));
        Assert.Equal(21, sav.GetBoxSlotAtIndex(0, 3).Species);
        Assert.Equal([4, 31, 6], Party(Saved(sav)));
    }

    [Trait("Suite", "FixUndo")]
    [Theory]
    [InlineData(GameVersion.SN)]
    [InlineData(GameVersion.US)]
    [InlineData(GameVersion.BD)]
    public void UndoingAMoveKeepsBattleTeams(GameVersion game)
    {
        var sav = SampleSaves.Make(game);
        for (int i = 0; i < 6; i++) sav.SetBoxSlotAtIndex(Make(sav, (ushort)(9 - i)), 0, i);
        var teams = sav is SAV7 seven ? seven.BoxLayout.TeamSlots : ((SAV8BS)sav).BoxLayout.TeamSlots;
        teams[0] = 2; // team 1 starts with the third Pokémon
        var session = new Session();
        session.Open(sav);
        Assert.True(session.Edit("Rearrange", () => sav.SwapBoxSlots(2, 65)));
        Assert.Equal(7, sav.GetBoxSlotAtIndex(teams[0]).Species);
        var sorted = teams[0];
        Assert.NotEqual(2, sorted);
        session.History.Undo();
        Assert.Equal(2, teams[0]);
        Assert.Equal(7, sav.GetBoxSlotAtIndex(2).Species);
        session.History.Redo();
        Assert.Equal(sorted, teams[0]);
        // The same by dragging one slot onto another.
        Assert.True(session.Swap(new SlotInfoBox(sorted / 30, sorted % 30, sav), new SlotInfoBox(1, 1, sav)));
        Assert.Equal(31, teams[0]);
        session.History.Undo();
        Assert.Equal(sorted, teams[0]);
        session.History.Redo();
        Assert.Equal(31, teams[0]);
        Assert.Equal(7, sav.GetBoxSlotAtIndex(31).Species);
    }

    // 3. The Pokédex and records

    public static TheoryData<GameVersion> DexGames => [GameVersion.RD, GameVersion.C, GameVersion.E, GameVersion.FR, GameVersion.D, GameVersion.HG, GameVersion.W, GameVersion.B2, GameVersion.X, GameVersion.OR,
        GameVersion.SN, GameVersion.UM, GameVersion.GP, GameVersion.SW, GameVersion.BD, GameVersion.PLA, GameVersion.SL, GameVersion.ZA];

    [Trait("Suite", "FixUndo")]
    [Theory, MemberData(nameof(DexGames))]
    public void UndoingAPokemonRestoresThePokedexToo(GameVersion game)
    {
        var sav = SampleSaves.Make(game);
        var session = new Session();
        session.Open(sav);
        const ushort species = 133;
        var first = SaveSnapshot.Take(sav);
        bool had = sav.GetCaught(species);
        var slot = new SlotInfoBox(0, 4, sav);
        Assert.True(session.Write(slot, Make(sav, species)));
        var added = SaveSnapshot.Take(sav);
        bool caught = sav.GetCaught(species);
        if (game is not (GameVersion.PLA or GameVersion.ZA)) Assert.True(caught); // these register from a task list instead
        Assert.True(session.Delete(slot));
        Assert.Equal(caught, sav.GetCaught(species));
        // A whole-save edit in between doesn't get in the way.
        Assert.True(session.Edit("Name", () => sav.OT = sav.OT == "A" ? "B" : "A"));
        session.History.Undo();
        session.History.Undo();
        Assert.False(added.Differs(sav));
        session.History.Undo();
        Assert.False(first.Differs(sav));
        Assert.Equal(had, sav.GetCaught(species));
        session.History.Redo();
        Assert.False(added.Differs(sav));
        Assert.Equal(caught, Reopen(sav).GetCaught(species));
        session.History.Undo();
        Assert.Equal(had, Reopen(sav).GetCaught(species));
    }

    // 4. The open box

    [Trait("Suite", "FixEditor")]
    [Fact]
    public Task TheBoxShownFollowsUndoAndRedo() => Ux.Run(async () =>
    {
        var sav = ScreenTests.LoadXY();
        await InShell(sav, async shell =>
        {
            sav.CurrentBox = 2;
            shell.Navigate("boxes");
            await Ux.Settle();
            var page = shell.GetVisualDescendants().OfType<BoxesPage>().First();
            Assert.Equal(2, page.CurrentBox);
            Session.Current.Edit("Open another box", () => sav.CurrentBox = 5);
            await Ux.Settle();
            Assert.Equal((5, 5), (page.CurrentBox, sav.CurrentBox));
            Session.Current.History.Undo();
            await Ux.Settle();
            Assert.Equal((2, 2), (page.CurrentBox, sav.CurrentBox));
            Session.Current.History.Redo();
            await Ux.Settle();
            Assert.Equal((5, 5), (page.CurrentBox, sav.CurrentBox));
            // Undoing something else in the same box doesn't move the page.
            Session.Current.Write(new SlotInfoBox(5, 0, sav), Make(sav, 25));
            Session.Current.History.Undo();
            await Ux.Settle();
            Assert.Equal((5, 5), (page.CurrentBox, sav.CurrentBox));
        });
    });

    // 5 and 6. Files

    [Trait("Suite", "FixFiles")]
    [Fact]
    public Task ReopeningTheFileThatWasJustSavedShowsWhatWasSaved() => Ux.Run(async () =>
    {
        var path = At("main");
        File.WriteAllBytes(path, ScreenTests.LoadXY().Write().ToArray());
        await InShell(ScreenTests.LoadXY(), async _ =>
        {
            Assert.True(await Files.OpenPath(path));
            for (uint money = 4321; money < 4323; money++)
            {
                Session.Current.Edit("Money", () => Session.Current.Sav.Money = money);
                Assert.True(await Files.OpenPath(path)); // the question about unsaved changes is answered with "Save"
                Assert.Equal(money, Session.Current.Sav.Money);
                Assert.False(Session.Current.Sav.State.Edited);
                Assert.Equal(path, Session.Current.Sav.Metadata.FilePath);
            }
            // The next save knows this file, so it doesn't ask about a change made elsewhere.
            Session.Current.Edit("Money", () => Session.Current.Sav.Money = 9);
            Assert.True(await Files.Save());
            Assert.Equal(9u, Assert.IsType<SAV6XY>(SaveUtil.GetSaveFile(File.ReadAllBytes(path))).Money);
        });
    });

    private byte[] Dsv(out int size)
    {
        var raw = SampleSaves.Make(GameVersion.HG).Write().ToArray();
        size = raw.Length;
        // What the game itself writes at the end of the block, and saves are recognised by.
        var end = raw.AsSpan(0x40000 + SAV4HGSS.GeneralSize - 0xC);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(end, SAV4HGSS.GeneralSize);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(end[4..], SAV4.MAGIC_JAPAN_INTL);
        var footer = new byte[0x7A];
        "|<--Snip above here to create a raw sav by excluding this DeSmuME savedata footer:"u8[..0x52].CopyTo(footer);
        "|-DESMUME SAVE-|"u8.CopyTo(footer.AsSpan(footer.Length - 16));
        return [.. raw, .. footer];
    }

    [Trait("Suite", "FixFiles")]
    [Theory]
    [InlineData("game.dsv", "game.sav")]
    [InlineData("GAME.DSV", "GAME.SAV")]
    public Task AConvertedSaveStaysConverted(string from, string to) => Ux.Run(async () =>
    {
        var file = Dsv(out var size);
        File.WriteAllBytes(At(from), file);
        await InShell(SampleSaves.Make(GameVersion.HG), async _ =>
        {
            Assert.True(await Files.OpenPath(At(from)));
            Assert.True(Session.Current.Sav.Metadata.HasFooter);
            Assert.True(await Files.Write(At(from)));
            Assert.Equal(file.Length, new FileInfo(At(from)).Length);
            for (int again = 0; again < 3; again++)
            {
                Session.Current.Edit("Money", () => Session.Current.Sav.Money = (uint)(100 + again));
                Assert.True(await Files.Write(At(to)));
                Assert.Equal(size, new FileInfo(At(to)).Length);
            }
            Assert.Equal(102u, SaveUtil.GetSaveFile(File.ReadAllBytes(At(to)))!.Money);
            // Back to the emulator's own type it goes back in.
            Assert.True(await Files.Write(At("again.dsv")));
            Assert.Equal(file.Length, new FileInfo(At("again.dsv")).Length);
        });
    });

    [Trait("Suite", "FixFiles")]
    [Fact]
    public Task ASavThatCameWithAFooterKeepsIt() => Ux.Run(async () =>
    {
        var file = Dsv(out _);
        File.WriteAllBytes(At("renamed.sav"), file);
        await InShell(SampleSaves.Make(GameVersion.HG), async _ =>
        {
            Assert.True(await Files.OpenPath(At("renamed.sav")));
            for (int again = 0; again < 2; again++) Assert.True(await Files.Write(At("renamed.sav")));
            Assert.Equal(file.Length, new FileInfo(At("renamed.sav")).Length);
        });
    });

    // 7. Exports

    [Trait("Suite", "FixFiles")]
    [Theory]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.C)]
    [InlineData(GameVersion.SW)]
    public void IdenticalPokemonGetTheirOwnFiles(GameVersion game)
    {
        var sav = SampleSaves.Make(game);
        for (int b = 0; b < sav.BoxCount; b++) for (int i = 0; i < sav.BoxSlotCount; i++) sav.SetBoxSlotAtIndex(sav.BlankPKM, b, i);
        var twin = Make(sav, 25);
        foreach (var i in (int[])[0, 1, 4]) sav.SetBoxSlotAtIndex(twin, 0, i);
        sav.SetBoxSlotAtIndex(twin, 1, 0);
        sav.SetBoxSlotAtIndex(Make(sav, 4), 1, 1);
        foreach (var folders in Enum.GetValues<BoxExportFolderMode>())
            foreach (var prefix in Enum.GetValues<BoxExportIndexPrefix>())
            {
                var target = At($"{folders}-{prefix}");
                var settings = new BoxExportSettings { Scope = BoxExportScope.All, FolderCreation = folders, FileIndexPrefix = prefix, EmptySlots = BoxExportEmptySlots.Skip };
                for (int again = 0; again < 2; again++) // exporting again replaces the same files
                {
                    Assert.Equal(5, BoxFiles.Export(sav, target, EntityFileNamer.AvailableNamers[0], settings));
                    var files = Directory.GetFiles(target, "*", SearchOption.AllDirectories);
                    Assert.Equal(5, files.Length);
                    Assert.Equal(4, files.Count(f => EntityFormat.GetFromBytes(File.ReadAllBytes(f), sav.Context)?.Species == 25));
                }
                // Unique names are the ones PKHeX gives.
                var engine = At($"{folders}-{prefix}-engine");
                BoxExport.Export(sav, engine, EntityFileNamer.AvailableNamers[0], settings);
                foreach (var f in Directory.GetFiles(engine, "*", SearchOption.AllDirectories))
                    Assert.Equal(File.ReadAllBytes(f), File.ReadAllBytes(Path.Combine(target, Path.GetRelativePath(engine, f))));
            }
    }

    // 8 and 9. Trainer IDs

    [Trait("Suite", "FixEditor")]
    [Fact]
    public Task TrainerIdsFollowTheGameOfOrigin() => Ux.Run(async () =>
    {
        var sav = SampleSaves.Make(GameVersion.US);
        await InShell(sav, async shell =>
        {
            var pk = Make(sav, 25);
            (pk.TID16, pk.SID16) = (123, 45678);
            foreach (var (version, six) in ((GameVersion, bool)[])[(GameVersion.US, true), (GameVersion.X, false), (GameVersion.RD, false), (GameVersion.SN, true)])
            {
                // Both ways: opened with that origin, and changed to it while open.
                shell.Editor.Change(p => p.Version = version);
                Assert.True(await shell.Editor.Open(pk.Clone().Also(p => p.Version = version), null));
                shell.Editor.SelectTab("ot");
                await Ux.Settle();
                Check(six);
                shell.Editor.Change(p => p.Version = six ? GameVersion.Y : GameVersion.UM);
                Check(!six);
                shell.Editor.Change(p => p.Version = version);
                Check(six);
            }

            void Check(bool six)
            {
                var (tid, sid) = (Find<NumberBox>(shell, "tid"), Find<NumberBox>(shell, "sid"));
                var p = shell.Editor.Pk;
                Assert.Equal(six ? p.TrainerTID7.ToString("D6") : "00123", tid.Text);
                Assert.Equal(six ? p.TrainerSID7.ToString("D4") : "45678", sid.Text);
                Assert.Equal(six ? 999_999 : 65535, tid.Max);
                var card = PreviewCard.Build(p, StorageSlotType.Box);
                Assert.Contains($"({tid.Text})", string.Join('\n', Texts(card)));
            }
        });
    });

    private static IEnumerable<string> Texts(Control root) => new[] { root }.Concat(Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(root).OfType<Control>())
        .Select(c => c switch { TextBox b => b.Text, SelectableTextBlock s => s.Text, TextBlock t => t.Text, _ => null }).OfType<string>();

    [Trait("Suite", "FixEditor")]
    [Fact]
    public Task ImpossibleTrainerIdsAreRefused() => Ux.Run(async () =>
    {
        var sav = SampleSaves.Make(GameVersion.US);
        await InShell(sav, async shell =>
        {
            Assert.True(await shell.Editor.Open(Make(sav, 25).Also(p => p.SetTrainerID7(4294, 967295)), null));
            shell.Editor.SelectTab("ot");
            await Ux.Settle();
            var (tid, sid) = (Find<NumberBox>(shell, "tid"), Find<NumberBox>(shell, "sid"));
            Assert.Equal(uint.MaxValue, shell.Editor.Pk.ID32);
            tid.Text = "967296";
            Assert.Equal(uint.MaxValue, shell.Editor.Pk.ID32);
            Assert.Equal("967295", tid.Text);
            sid.Text = "4293";
            tid.Text = "999999";
            Assert.Equal(4293999999, shell.Editor.Pk.ID32);
            sid.Text = "4294";
            Assert.Equal(4293999999, shell.Editor.Pk.ID32);
            Assert.Equal("4293", sid.Text);
            tid.Text = "5";
            sid.Text = "4294";
            Assert.Equal(4294000005, shell.Editor.Pk.ID32);
        });
    });

    [Trait("Suite", "FixTools")]
    [Fact]
    public Task BatchEditsRefuseImpossibleTrainerIds() => Ux.Run(async () =>
    {
        var sav = SampleSaves.Make(GameVersion.US);
        sav.SetPartySlotAtIndex(Make(sav, 25).Also(p => p.SetTrainerID7(4294, 5)), 0);
        await InShell(sav, async shell =>
        {
            var before = SaveSnapshot.Take(sav);
            foreach (var line in (string[])[".DisplayTID=999999", ".TrainerTID7=1000000", ".DisplaySID=4295", ".TrainerTID7=4294967295", "+DisplayTID=999999", "+TrainerSID7=1", "-DisplayTID=6"])
            {
                Assert.EndsWith("Nothing was changed.", await Batch(shell, line, true));
                Assert.False(before.Differs(sav));
                Assert.False(Session.Current.History.CanUndo);
            }
            await Batch(shell, ".DisplaySID=1234\n.DisplayTID=999999", true);
            Assert.Equal(1234999999u, Reopen(sav).GetPartySlotAtIndex(0).ID32);
            Session.Current.History.Undo();
            Assert.False(before.Differs(sav));
        });
    });

    // 10. Mystery Gifts

    [Trait("Suite", "FixItems")]
    [Theory]
    [InlineData(GameVersion.D)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.W)]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.UM)]
    [InlineData(GameVersion.GP)]
    public Task AddingAGiftKeepsAndShowsReceivedNumbers(GameVersion game) => Ux.Run(async () =>
    {
        var sav = SampleSaves.Make(game);
        IMysteryGiftFlags Flags(SaveFile s) => (IMysteryGiftFlags)((IMysteryGiftStorageProvider)s).MysteryGiftStorage;
        int[] Received(SaveFile s) { var c = SaveSnapshot.Copy(s); var f = Flags(c); return [.. Enumerable.Range(0, f.MysteryGiftReceivedFlagMax).Where(f.GetMysteryGiftReceivedFlag)]; }
        var live = Flags(sav);
        foreach (var i in (int[])[7, 1033]) live.SetMysteryGiftReceivedFlag(i, true);
        if (live is MysteryBlock5 five)
        {
            for (int i = 0; i < 12; i++) five.SetMysteryGift(i, new PGF());
            five.EndAccess();
        }
        if (sav is SAV7b gg) gg.Blocks.GiftRecords.SetMysteryGift(0, new WR7 { CardID = 9, Species = 151 });
        foreach (var i in (int[])[55, 56]) live.SetMysteryGiftReceivedFlag(i, false);
        (live as MysteryBlock5)?.EndAccess();
        var had = Received(sav);
        await InShell(sav, async shell =>
        {
            shell.Navigate("tool:gifts");
            await Ux.Settle();
            string Shown() => Find<TextBlock>(shell, "gift-received").Text!;
            void Press(string id, int number)
            {
                Named<NumberBox>(shell, "Card number").Text = number.ToString();
                Find<Button>(shell, id).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            }
            Assert.Contains("1033", Shown());
            var before = SaveSnapshot.Take(sav);
            Press("gift-received-add", 55);
            Assert.Equal([.. had.Append(55).Order()], Received(sav));
            Assert.Contains("0055", Shown());
            Press("gift-received-remove", 55);
            Assert.False(before.Differs(sav)); // nothing around the flags changed either
            Assert.DoesNotContain("0055", Shown());
            if (sav is SAV7b) return; // keeps records of gifts, not cards

            // A card imported on this page counts at once, and the next number added by hand doesn't undo that.
            var first = ((IMysteryGiftStorageProvider)SaveSnapshot.Copy(sav)).MysteryGiftStorage.GetMysteryGift(0);
            var gift = EncounterEvent.GetAllEvents(false).OfType<DataMysteryGift>().First(g => g.CardID is > 0 and < 2048 && !had.Contains(g.CardID) && g.Generation == sav.Generation && g.IsCardCompatible(sav, out _));
            const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var page = shell.GetVisualDescendants().OfType<Hexify.Editors.ToolPage>().First();
            var editor = typeof(Hexify.Editors.ToolPage).GetField("_editor", Private)!.GetValue(page);
            int slot = sav is SAV4 ? 8 : 0; // Generation 4 keeps whole cards after the plain gifts inside them
            Assert.True(await (Task<bool>)typeof(GiftsEditor).GetMethod("Place", Private)!.Invoke(editor, [gift, slot])!);
            var number = Enumerable.Range(0, ((IMysteryGiftStorageProvider)sav).MysteryGiftStorage.GiftCountMax).Any(i => ((IMysteryGiftStorageProvider)SaveSnapshot.Copy(sav)).MysteryGiftStorage.GetMysteryGift(i).CardID == gift.CardID);
            int[] expected = number ? [gift.CardID] : []; // the plain gift inside a card has no number
            Assert.Equal([.. had.Concat(expected).Order()], Received(sav));
            Assert.All(expected, n => Assert.Contains(n.ToString("0000"), Shown()));
            Press("gift-received-add", 56);
            Assert.Equal([.. had.Concat(expected).Append(56).Order()], Received(sav));
            Assert.Equal([.. had.Concat(expected).Append(56).Order()], Received(Reopen(sav)));
            shell.Navigate("home");
            await Ux.Settle();
            Session.Current.History.Undo();
            Assert.False(before.Differs(sav));
        });
    });

    // Colosseum has no blank save to build a whole one from, so this checks the Pokédex part on its own.
    [Trait("Suite", "FixUndo")]
    [Fact]
    public void ColosseumsPokedexCanBePutBack()
    {
        var sav = (SAV3Colosseum)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(SAV3Colosseum));
        var field = typeof(SAV3Colosseum).GetField("StrategyMemo", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var memo = new StrategyMemo();
        field.SetValue(sav, memo);
        var empty = PokedexMemo.Read(sav)!;
        memo.GetEntry(25).Seen = true;
        memo.SetEntry(new StrategyMemoEntry(false) { Species = 25, Seen = true, Owned = true });
        var seen = PokedexMemo.Read(sav)!;
        Assert.NotEqual(empty, seen);
        PokedexMemo.Restore(sav, empty);
        Assert.Equal(empty, PokedexMemo.Read(sav));
        PokedexMemo.Restore(sav, seen);
        Assert.Equal(seen, PokedexMemo.Read(sav));
        Assert.True(memo.GetEntry(25).Owned);
    }

    // 11 and 12. The bag

    [Trait("Suite", "FixItems")]
    [Fact]
    public Task AddingAnItemAgainRaisesItsCount() => Ux.Run(async () =>
    {
        var sav = SampleSaves.Make(GameVersion.X);
        int Count(SaveFile s, int item) => s.Inventory.Pouches.First(p => p.Type == InventoryType.Items).Items.Where(i => i.Index == item).Sum(i => i.Count);
        await InShell(sav, async shell =>
        {
            shell.Navigate("tool:bag");
            await Ux.Settle();
            Find<Button>(shell, "pocket-Items").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await Ux.Settle();
            var add = Find<Picker>(shell, "bag-add");
            var item = add.Items.First(i => Count(sav, i.Value) == 0).Value;
            var name = GameInfo.Strings.Item[item];
            void Add(int n) { Named<NumberBox>(shell, "How many").Text = n.ToString(); Choose(Find<Picker>(shell, "bag-add"), item); }
            // A page's edits are one undo step, so leave it to start the next one.
            async Task Leave() { shell.Navigate("home"); await Ux.Settle(); shell.Navigate("tool:bag"); await Ux.Settle(); }
            Add(30);
            Assert.Equal(30, Count(sav, item));
            Add(12);
            Assert.Equal(42, Count(sav, item));
            Assert.Contains("42", Dialogs.LastToast);
            await Leave();
            Add(990);
            Assert.Equal(999, Count(sav, item));
            Add(5);
            Assert.Equal(999, Count(Reopen(sav), item));
            await Leave();
            Session.Current.History.Undo();
            Assert.Equal(42, Count(sav, item));
            await Ux.Settle();

            // An empty field is only a number that isn't finished.
            var box = Named<NumberBox>(shell, $"{name} count");
            box.Focus();
            box.Text = "";
            Assert.Equal(42, Count(sav, item));
            Assert.DoesNotContain("invalid", box.Classes);
            box.Text = "7";
            Assert.Equal(7, Count(sav, item));
            await Ux.Settle();
            box = Named<NumberBox>(shell, $"{name} count");
            box.Focus();
            box.Text = "";
            Find<Picker>(shell, "bag-add").Focus();
            await Ux.Settle();
            Assert.Equal("7", Named<NumberBox>(shell, $"{name} count").Text);
            Assert.Equal(7, Count(Reopen(sav), item));
            await Leave();
            Named<NumberBox>(shell, $"{name} count").Text = "0"; // on purpose
            Assert.Equal(0, Count(sav, item));
            await Leave();
            Session.Current.History.Undo();
            Assert.Equal(7, Count(sav, item));
        });
    });

    private static void Choose(Picker picker, int value)
        => ((Action<int>?)typeof(Picker).GetField("Edited", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(picker))!.Invoke(value);

    // 13. Undo after an import that did nothing

    private sealed record Group(params PKM[] Pokemon) : IPokeGroup { public IEnumerable<PKM> Contents => Pokemon; }

    [Trait("Suite", "FixFiles")]
    [Fact]
    public Task AnImportThatDidNothingOffersNoUndo() => Ux.Run(async () =>
    {
        var sav = ScreenTests.LoadXY();
        await InShell(sav, async shell =>
        {
            Session.Current.Edit("Money", () => sav.Money = 777);
            var before = SaveSnapshot.Take(sav);
            var open = typeof(Files).GetMethod("OpenGroup", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            Task Import(params PKM[] all) => (Task)open.Invoke(null, [new Group(all)])!;
            bool OffersUndo() => Dialogs.ToastLayer!.GetVisualDescendants().OfType<Button>().Any(b => b.IsEffectivelyVisible && b.Content as string == "Undo" || b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Undo"));
            foreach (var group in (PKM[][])[[], [new PK9 { Species = (ushort)Species.Sprigatito }]])
            {
                Dialogs.ClearToast();
                await Ux.Settle();
                await Import(group);
                await Ux.Settle();
                Assert.False(OffersUndo());
                Assert.False(before.Differs(sav));
                Assert.Equal("Money", Session.Current.History.UndoLabel);
            }
            await Import(Make(sav, 25));
            await Ux.Settle();
            Assert.True(OffersUndo());
            Assert.True(before.Differs(sav));
            Session.Current.History.Undo();
            Assert.False(before.Differs(sav));
            Assert.Equal(777u, sav.Money);
        });
    });

    // 14. Stats after a batch change

    [Trait("Suite", "FixTools")]
    [Theory]
    [InlineData(GameVersion.C)]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.SW)]
    [InlineData(GameVersion.PLA)]
    public Task BatchLevelChangesRecalculateStats(GameVersion game) => Ux.Run(async () =>
    {
        var sav = SampleSaves.Make(game);
        for (int i = sav.PartyCount - 1; i > 0; i--) sav.DeletePartySlot(i);
        sav.SetPartySlotAtIndex(Make(sav, 25).Also(p => { p.Stat_HPCurrent -= 5; p.Status_Condition = 8; }), 0);
        sav.SetPartySlotAtIndex(Make(sav, 133).Also(p => p.Stat_HPCurrent = 0), 1);
        await InShell(sav, async shell =>
        {
            var before = SaveSnapshot.Take(sav);
            await Batch(shell, ".CurrentLevel=60", true);
            foreach (var s in (SaveFile[])[sav, Reopen(sav)])
            {
                var (hurt, fainted) = (s.GetPartySlotAtIndex(0), s.GetPartySlotAtIndex(1));
                foreach (var pk in (PKM[])[hurt, fainted])
                {
                    var stats = pk.GetStats(pk.PersonalInfo);
                    Assert.Equal((60, 60), (pk.CurrentLevel, pk.Stat_Level));
                    Assert.Equal([stats[0], stats[1], stats[2], stats[3], stats[4], stats[5]], (int[])[pk.Stat_HPMax, pk.Stat_ATK, pk.Stat_DEF, pk.Stat_SPE, pk.Stat_SPA, pk.Stat_SPD]);
                }
                Assert.Equal((hurt.Stat_HPMax - 5, 8), (hurt.Stat_HPCurrent, hurt.Status_Condition));
                Assert.Equal(0, fainted.Stat_HPCurrent);
            }
            Session.Current.History.Undo();
            Assert.False(before.Differs(sav));

            // Changes that have nothing to do with stats leave them alone, and chosen stats stay.
            await Batch(shell, ".Move1_PP=3", true);
            Assert.Equal(20, sav.GetPartySlotAtIndex(0).Stat_Level);
            await Batch(shell, ".CurrentLevel=70\n.Stat_ATK=123", true);
            Assert.Equal(123, sav.GetPartySlotAtIndex(0).Stat_ATK);
            Assert.Equal(sav.GetPartySlotAtIndex(0).GetStats(sav.GetPartySlotAtIndex(0).PersonalInfo)[2], sav.GetPartySlotAtIndex(0).Stat_DEF);
        });
    });

    [Trait("Suite", "FixTools")]
    [Fact]
    public Task BatchTrainingRecalculatesLetsGoStatsAndPower() => Ux.Run(async () =>
    {
        var sav = LetsGo();
        await InShell(sav, async shell =>
        {
            await Batch(shell, ".CurrentLevel=77\n.AV_ATK=50", false);
            foreach (var index in (int[])[3, 12])
            {
                var pk = (PB7)Saved(sav).GetBoxSlotAtIndex(index);
                Assert.Equal<(int, int, int)>((77, pk.GetStats(pk.PersonalInfo)[1], pk.CalcCP), (pk.Stat_Level, pk.Stat_ATK, pk.Stat_CP));
            }
        });
    });

    // 15. Privacy

    [Trait("Suite", "FixEditor")]
    [Fact]
    public Task HiddenDetailsAreHiddenEverywhere() => Ux.Run(async () =>
    {
        var sav = SampleSaves.Make(GameVersion.X);
        (sav.TID16, sav.SID16) = (54321, 12345);
        var pk = Make(sav, 25);
        (pk.PID, pk.EncryptionConstant) = (0xCAFEBABE, 0xFEEDF00D);
        sav.SetPartySlotAtIndex(pk, 0);
        await InShell(sav, async shell =>
        {
            await SlotActions.View(new SlotInfoParty(0));
            shell.Editor.SelectTab("ot");
            await Ux.Settle();
            Assert.True(HasVisible(shell.Editor, "tid"));
            foreach (var hide in (bool[])[true, false, true])
            {
                Session.Current.Settings.Privacy.HideSecretDetails = hide;
                Session.Current.ReloadAll();
                shell.Navigate("boxes"); // the editor isn't beside every page
                shell.Editor.SelectTab("ot");
                await Ux.Settle();
                Assert.Equal(!hide, HasVisible(shell.Editor, "tid"));
                Assert.Equal(!hide, HasVisible(shell.Editor, "sid"));
                Assert.Equal(!hide, Visible(shell.Editor).Contains("Identifiers"));
                Assert.Equal(!hide, Texts(PreviewCard.Build(pk, StorageSlotType.Party)).Any(t => t.Contains("54321")));
                foreach (var page in (string[])["home", "tool:trainer", "tool:halloffame", "tool:blocks"])
                {
                    shell.Navigate(page);
                    await Ux.Settle();
                    if (hide) Assert.DoesNotContain(Visible(shell), t => t.Contains("54321") || t.Contains("CAFEBABE") || t.Contains("FEEDF00D"));
                }
            }
            var gift = EncounterEvent.MGDB_G6.First(g => g.IsEntity && !g.IsEgg && g.TID16 != 0);
            Assert.DoesNotContain(Privacy.Describe(gift), l => l.Contains($"{gift.TID16:D5}/"));
            Session.Current.Settings.Privacy.HideSecretDetails = false;
            Assert.Contains(Privacy.Describe(gift), l => l.Contains($"{gift.TID16:D5}/"));
        });

        static List<string> Visible(Visual root) => [.. root.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).Select(c => c switch { TextBox b => b.Text, SelectableTextBlock s => s.Text, TextBlock t => t.Text, _ => null }).OfType<string>()];
    });

    [Trait("Suite", "FixEditor")]
    [Fact]
    public Task HiddenDetailsStayOutOfReports() => Ux.Run(async () =>
    {
        await InShell(SampleSaves.Make(GameVersion.E), _ =>
        {
            var loc = EncounterDisplayLocalization.Get(Loc.Language);
            string[] secret = [string.Format(loc.Format, loc.OriginSeed, "1234ABCD"), string.Format(loc.FrameInitial, "00001234", 5), string.Format(loc.FrameNewGame, "0000ABCD", 9), "2009-03-14 @ 10:11:12 - 700", " TID16 = 1234", " PID = 5"];
            string[] open = [string.Format(loc.Format, loc.Location, "Route 101"), string.Format(loc.Format, loc.PIDType, "Method_1"), " Species = 25", "Invalid: something"];
            string[] all = [.. secret, .. open];
            Assert.Equal(all, Privacy.Clean(all));
            Session.Current.Settings.Privacy.HideSecretDetails = true;
            Assert.Equal(open, Privacy.Clean(all));
            Assert.Equal(string.Join(Environment.NewLine, open), Privacy.Clean(string.Join('\n', all)));
            foreach (var name in (string[])["TID16", "DisplaySID", "TrainerTID7", "PID", "EC", "EncryptionConstant", "ID32", "PSV", "GameSyncID", "Tracker", "GroupSeed", "RNGSeed1", "DexPIDSpinda"]) Assert.True(Privacy.IsSecret(name), name);
            foreach (var name in (string[])["Species", "CardID", "Seeds", "HideSecretDetails", "PIDType", "IsShiny", "Level", "ZoneID", "OT"]) Assert.False(Privacy.IsSecret(name), name);
            return Task.CompletedTask;
        });
    });

    // 16. Decimal numbers

    [Trait("Suite", "FixTools")]
    [Theory]
    [InlineData("en-US", "1.5", 1.5)]
    [InlineData("en-US", "1,5", 1.5)]
    [InlineData("en-US", "1,234", 1234.0)]
    [InlineData("en-US", "1,234.5", 1234.5)]
    [InlineData("en-US", "0,125", 0.125)]
    [InlineData("de-DE", "1,5", 1.5)]
    [InlineData("de-DE", "1.5", 1.5)]
    [InlineData("de-DE", "1,234", 1.234)]
    [InlineData("de-DE", "1.234,5", 1234.5)]
    [InlineData("de-DE", "-0,75", -0.75)]
    [InlineData("fr-FR", "1\u202F234,5", 1234.5)]
    [InlineData("fr-FR", "1 234,5", 1234.5)]
    [InlineData("de-CH", "1'234.5", 1234.5)]
    [InlineData("ar-EG", "1٫5", 1.5)]
    [InlineData("en-US", "1,", 1.0)]
    [InlineData("en-US", "12,34,5", null)]
    [InlineData("en-US", "1.2.3", null)]
    [InlineData("en-US", "abc", null)]
    public void DecimalsKeepTheirSize(string culture, string text, double? expected) => InCulture(culture, () =>
    {
        Assert.Equal(expected is not null, NumberBox.TryParseNumber(text, true, CultureInfo.CurrentCulture, out var value));
        if (expected is { } e) Assert.Equal((decimal)e, value);
    });

    [Trait("Suite", "FixTools")]
    [Theory]
    [InlineData("1,234", 1234)]
    [InlineData("1.234", 1234)]
    [InlineData("1 234 567", 1234567)]
    [InlineData("-12", -12)]
    [InlineData("1,5", null)]
    [InlineData("1.5", null)]
    [InlineData("1,234.5", null)]
    public void WholeNumbersNeverSwallowASeparator(string text, int? expected)
    {
        foreach (var culture in (string[])["en-US", "de-DE", "fr-FR"])
        {
            Assert.Equal(expected is not null, NumberBox.TryParseNumber(text, false, CultureInfo.GetCultureInfo(culture), out var value));
            if (expected is { } e) Assert.Equal(e, value);
        }
    }

    [Trait("Suite", "FixTools")]
    [Fact]
    public Task DecimalFieldsAndBatchValuesWorkInEveryRegion() => Ux.Run(() =>
    {
        var sav = SampleSaves.Make(GameVersion.PLA);
        foreach (var culture in (string[])["en-US", "de-DE", "fr-FR"])
            InCulture(culture, () =>
            {
                foreach (var typed in (string[])["1.5", "1,5"])
                {
                    float stored = 0;
                    var box = new Form().Dec(() => stored, v => stored = v, 0, 100);
                    box.Text = typed;
                    Assert.Equal(1.5f, stored);

                    var pk = (PA8)Make(sav, 25);
                    var set = BatchScript.Parse($".HeightAbsolute={typed}\n+WeightAbsolute={typed}", sav)[0];
                    pk.WeightAbsolute = 2;
                    pk.RefreshChecksum();
                    Assert.True(new EntityBatchProcessor().Process(pk, set.Filters, set.Instructions));
                    Assert.Equal((1.5f, 3.5f), (pk.HeightAbsolute, pk.WeightAbsolute));
                    var filter = BatchScript.Parse($"=HeightAbsolute={typed}\n.CurrentLevel=5", sav)[0];
                    Assert.True(new EntityBatchProcessor().Process(pk, filter.Filters, filter.Instructions));
                }
                Assert.Throws<FormatException>(() => BatchScript.Parse(".HeightAbsolute=1.2.3", sav));
            });
    });

    // Remaining risks from the previous round

    [Trait("Suite", "FixItems")]
    [Fact]
    public Task LetsGoDeleteUntrainedKeepsTrainedPokemon() => Ux.Run(async () =>
    {
        var sav = LetsGo();
        foreach (var (index, train) in ((int, Action<PB7>)[])[(10, p => p.AV_HP = 1), (11, p => p.AV_SPE = 200), (12, p => p.EV_ATK = 4)])
        {
            var pk = (PB7)sav.GetBoxSlotAtIndex(index);
            train(pk);
            sav.SetBoxSlotAtIndex(pk, index);
        }
        await InShell(sav, async shell =>
        {
            var before = SaveSnapshot.Take(sav);
            shell.Navigate("boxes");
            await Ux.Settle();
            var tool = BoxManipUtil.ManipCategories.SelectMany(c => c).First(m => m.Type == BoxManipType.DeleteUntrained && m.Usable(sav));
            await shell.GetVisualDescendants().OfType<BoxesPage>().First().Organize(tool, "Delete", true);
            ushort[] kept = [4, 6, 8, 11, 12, 13, 31];
            Assert.Equal(kept, sav.BoxData.Select(p => p.Species).Where(s => s != 0).Order());
            Assert.Equal(kept, Saved(sav).BoxData.Select(p => p.Species).Where(s => s != 0).Order());
            Assert.Equal([4, 31, 6], Party(sav));
            Session.Current.History.Undo();
            Assert.False(before.Differs(sav));
        });
    });

    [Trait("Suite", "FixFiles")]
    [Fact]
    public Task FolderImportRepairsAWrongChecksumButNotDamage() => Ux.Run(async () =>
    {
        var sav = SampleSaves.Make(GameVersion.X);
        byte[] File6(ushort species, Action<byte[]> change)
        {
            var pk = Make(sav, species);
            pk.Move1 = 33;
            pk.RefreshChecksum();
            var data = new byte[pk.SIZE_PARTY];
            pk.WriteDecryptedDataParty(data);
            change(data);
            return data;
        }
        File.WriteAllBytes(At("a good.pk6"), File6(1, _ => { }));
        File.WriteAllBytes(At("b checksum.pk6"), File6(4, d => d[6] ^= 0x5A));
        File.WriteAllBytes(At("c damaged.pk6"), File6(7, d => d.AsSpan(0x40, 0x60).Fill(0xE7)));
        await InShell(sav, async _ =>
        {
            sav.CurrentBox = 0;
            var before = SaveSnapshot.Take(sav);
            await Files.LoadBoxes(_directory.FullName);
            var species = sav.BoxData.Where(p => p.Species != 0).ToList();
            Assert.Equal([1, 4], species.Select(p => p.Species));
            Assert.All(species, p => Assert.True(p.ChecksumValid));
            Session.Current.History.Undo();
            Assert.False(before.Differs(sav));
        }, title => title.StartsWith("Import every", StringComparison.Ordinal) ? 1 : 0);
    });
}
