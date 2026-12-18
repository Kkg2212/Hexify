using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Editors;
using Hexify.Services;
using Hexify.Views;
using PKHeX.Core;
using static PKHeX.Core.GameVersion;

namespace Hexify.Tests;

/// <summary>
/// What a person does with a save of each generation, in the real window and with a real file on disk:
/// open it, look through the tools, change things on several pages, edit a Pokémon, save, open the file again
/// and check that everything is there, and use undo along the way.
/// </summary>
public class JourneyTests
{
    [Theory, Trait("Suite", "JourneysOld")]
    [InlineData(RD)] [InlineData(C)] [InlineData(E)] [InlineData(FR)] [InlineData(Pt)] [InlineData(HG)] [InlineData(B)] [InlineData(B2)]
    [InlineData(YW)] [InlineData(GD)] [InlineData(R)] [InlineData(D)] [InlineData(XD)] [InlineData(Stadium)] [InlineData(Stadium2)]
    public Task Old(GameVersion version) => Ux.Run(() => Journey(version));

    [Theory, Trait("Suite", "JourneysNew")]
    [InlineData(X)] [InlineData(AS)] [InlineData(SN)] [InlineData(US)] [InlineData(GP)] [InlineData(SW)] [InlineData(BD)] [InlineData(PLA)] [InlineData(SL)] [InlineData(ZA)]
    public Task New(GameVersion version) => Ux.Run(() => Journey(version));

    /// <summary>A sample save written to a file and opened from it, the way a person's own save is.</summary>
    private static (SaveFile Sav, string Path) RealFile(GameVersion version, Action<SaveFile>? prepare = null)
    {
        var sample = version == X ? ScreenTests.LoadXY() : SampleSaves.Make(version);
        prepare?.Invoke(sample);
        var bytes = sample.Write().ToArray();
        var path = Path.Combine(Directory.CreateTempSubdirectory("hexify-journey-").FullName, $"{version}.sav");
        File.WriteAllBytes(path, bytes);
        var sav = Load(sample.GetType(), bytes, sample);
        Files.SetPath(sav, path);
        return (sav, path);
    }

    /// <summary>
    /// Opens saved bytes. Generated saves lack some of the markers real ones have, so when the file isn't recognised
    /// it is opened as the kind of save it was made from.
    /// </summary>
    internal static SaveFile Load(Type type, byte[] bytes, SaveFile? like = null)
    {
        if (SaveUtil.TryGetSaveFile(bytes.ToArray(), out var found) && found.GetType() == type)
            return found;
        // Red, Blue, Gold, Silver and Crystal need the language and game said out loud.
        if (like is SAV1 one) return new SAV1(bytes.ToArray(), (LanguageID)one.Language, one.Version);
        if (like is SAV2 two) return new SAV2(bytes.ToArray(), (LanguageID)two.Language, two.Version);
        foreach (var ctor in type.GetConstructors())
        {
            var ps = ctor.GetParameters();
            if (ps.Length == 0 || (ps[0].ParameterType != typeof(Memory<byte>) && ps[0].ParameterType != typeof(byte[])) || !ps.Skip(1).All(p => p.HasDefaultValue))
                continue;
            object first = ps[0].ParameterType == typeof(byte[]) ? bytes.ToArray() : new Memory<byte>(bytes.ToArray());
            return (SaveFile)ctor.Invoke([first, .. ps.Skip(1).Select(p => p.DefaultValue)]);
        }
        throw new InvalidOperationException($"{type.Name} can't be opened from bytes");
    }

    private static async Task Journey(GameVersion version)
    {
        var (sav, path) = RealFile(version);
        Assert.True(sav.State.Exportable);
        var shell = await ScreenTests.Launch(sav);
        Dialogs.AutoAnswer = (_, _) => 0;
        try
        {
            var s = Session.Current;

            // All tools lists exactly the tools this game has.
            shell.Navigate("tools");
            await Ux.Settle(2);
            var tools = EditorRegistry.For(sav).ToList();
            Assert.NotEmpty(tools);

            // Change one value on up to three tools. Leaving a page turns its changes into one undo step named after it.
            var edited = new List<ToolInfo>();
            foreach (var tool in tools.Where(t => t.Id is not ("blocks" or "pokedex" or "events")).Take(6))
            {
                shell.Navigate("tool:" + tool.Id);
                await Ux.Settle(2);
                var before = SaveSnapshot.Take(sav);
                if (!await ChangeOneValue(shell))
                    continue;
                if (!before.Differs(sav))
                    continue;
                Assert.True(sav.State.Edited, $"{version} · {tool.Id}: an edit doesn't mark the save as changed");
                shell.Navigate("home");
                await Ux.Settle(1);
                Assert.Equal(tool.DisplayTitle, s.History.UndoLabel);
                edited.Add(tool);
                if (edited.Count == 3)
                    break;
            }

            // Edit a Pokémon in the first empty box slot.
            shell.Navigate("boxes");
            await Ux.Settle(2);
            var index = Enumerable.Range(0, sav.SlotCount).First(i => sav.GetBoxSlotAtIndex(i).Species == 0 && !sav.IsBoxSlotOverwriteProtected(i / sav.BoxSlotCount, i % sav.BoxSlotCount));
            var slot = new SlotInfoBox(index / sav.BoxSlotCount, index % sav.BoxSlotCount, sav);
            await SlotActions.View(slot);
            await Ux.Settle(1);
            var species = version is GP ? (ushort)25 : (ushort)Species.Pikachu;
            shell.Editor.GetVisualDescendants().OfType<Picker>().Single(c => AutomationProperties.GetAutomationId(c) == "species").Choose(species);
            Assert.True(await shell.Editor.Apply());
            Assert.Equal(species, slot.Read(sav).Species);

            // Save to the same file, then open it again as a new save.
            Assert.True(await Files.Save(), $"{version}: saving failed");
            Assert.False(sav.State.Edited);
            var reopened = Load(sav.GetType(), File.ReadAllBytes(path), sav);
            Assert.True(reopened.ChecksumsValid, $"{version}: the saved file has bad checksums: {reopened.ChecksumInfo}");
            Assert.Equal(species, slot.Read(reopened).Species);
            Assert.Equal(sav.Write().ToArray(), reopened.Write().ToArray());

            // Undo walks back through the Pokémon and every tool edit, and redo comes forward again.
            int steps = 0;
            var trail = new List<string>();
            while (s.History.CanUndo && steps++ < 20)
            {
                var label = s.History.UndoLabel;
                s.History.Undo();
                trail.Add($"undo {label} → {slot.Read(sav).Species}");
            }
            Assert.Equal(0, slot.Read(sav).Species);
            Assert.True(steps >= edited.Count + 1, $"{version}: expected at least {edited.Count + 1} undo steps, got {steps}");
            while (s.History.CanRedo)
            {
                var label = s.History.RedoLabel;
                s.History.Redo();
                trail.Add($"redo {label} → {slot.Read(sav).Species}");
            }
            Assert.True(slot.Read(sav).Species == species, $"{version}: redo didn't bring the Pokémon back\n{string.Join('\n', trail)}");

            // Leaving with unsaved changes asks first; choosing Cancel keeps everything.
            Assert.True(sav.State.Edited);
            Dialogs.AutoAnswer = (_, _) => 2;
            Assert.False(await Files.ConfirmLeave());
            Assert.Same(sav, s.Sav);
        }
        finally
        {
            Dialogs.AutoAnswer = null;
            shell.Close();
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    private static Button Button(Control root, string name) => root.GetVisualDescendants().OfType<Button>()
        .First(b => (AutomationProperties.GetName(b) == name || AutomationProperties.GetAutomationId(b) == name) && b.IsEffectivelyVisible);

    private static async Task Click(Control root, string name)
    {
        Button(root, name).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        await Ux.Settle(3);
    }

    /// <summary>A Battle Pass member, read the way the page reads it.</summary>
    private static BK4 Member(SAV4BR sav, int pass, int n)
    {
        var data = sav.BattlePasses[pass].Data.Slice(0x1FC + (BattlePass.PokeSize * n), BattlePass.PokeSize - 4).ToArray();
        PokeCrypto.Decrypt4BE(data);
        return new BK4(data);
    }

    /// <summary>
    /// Battle Revolution: put a boxed Pokémon on a pass, open it from the pass, level it up in the editor,
    /// put it back, save, and find it on the pass in the saved file.
    /// </summary>
    [Fact, Trait("Suite", "JourneysOld")]
    public Task BattlePassTeam() => Ux.Run(async () =>
    {
        var (sav, path) = RealFile(BATREV, s =>
        {
            var pk = (BK4)s.BlankPKM;
            pk.Species = (ushort)Species.Pikachu;
            pk.Language = (int)LanguageID.English;
            pk.ClearNickname();
            pk.CurrentLevel = 20;
            pk.OriginalTrainerName = s.OT;
            pk.ID32 = s.ID32;
            pk.Move1 = (ushort)Move.ThunderShock;
            pk.HealPP();
            pk.RefreshChecksum();
            s.SetBoxSlotAtIndex(pk, 0);
        });
        var br = (SAV4BR)sav;
        var shell = await ScreenTests.Launch(sav);
        var asked = new List<string>();
        Dialogs.AutoAnswer = (title, _) => { asked.Add(title); return 0; };
        try
        {
            await SlotActions.View(new SlotInfoBox(0, 0, sav));
            await Ux.Settle(2);
            Assert.Equal((ushort)Species.Pikachu, shell.Editor.Pk.Species);

            shell.Navigate("tool:br-passes");
            await Ux.Settle(2);
            await Click(shell, "br-custom");
            await Click(shell, "Set member 1");
            Assert.True(Member(br, 0, 0).Species == (ushort)Species.Pikachu, $"member 1 is {Member(br, 0, 0).Species}; asked: {string.Join(" | ", asked)}; pass 0 available {br.BattlePasses[0].Available}");
            Assert.Equal(20, Member(br, 0, 0).CurrentLevel);
            Assert.Contains(shell.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Level 20" && t.IsEffectivelyVisible);

            // Open it from the pass, level it up, and put it back.
            await Click(shell, "Open member 1");
            Assert.Equal((ushort)Species.Pikachu, shell.Editor.Pk.Species);
            shell.Editor.GetVisualDescendants().OfType<NumberBox>().Single(c => AutomationProperties.GetAutomationId(c) == "level").Text = "30";
            await Ux.Settle(2);
            shell.Navigate("tool:br-passes");
            await Ux.Settle(2);
            await Click(shell, "Set member 1");
            Assert.Equal(30, Member(br, 0, 0).CurrentLevel);
            Assert.Contains(shell.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Level 30" && t.IsEffectivelyVisible);
            Assert.Equal(20, sav.GetBoxSlotAtIndex(0).CurrentLevel);

            // Leaving makes one undo step for the page, and the saved file keeps the team.
            shell.Navigate("home");
            await Ux.Settle(1);
            Assert.Equal(EditorRegistry.Find("br-passes")!.DisplayTitle, Session.Current.History.UndoLabel);
            Dialogs.AutoAnswer = (title, _) => { asked.Add(title); return title.StartsWith("Include the Pokémon", StringComparison.Ordinal) ? 1 : 0; };
            Assert.True(await Files.Save());
            var reopened = (SAV4BR)Load(typeof(SAV4BR), File.ReadAllBytes(path), sav);
            Assert.True(reopened.ChecksumsValid, reopened.ChecksumInfo);
            Assert.Equal((ushort)Species.Pikachu, Member(reopened, 0, 0).Species);
            Assert.Equal(30, Member(reopened, 0, 0).CurrentLevel);
            TestContext.Current.SendDiagnosticMessage("asked: " + string.Join(" | ", asked));
        }
        finally
        {
            Dialogs.AutoAnswer = null;
            shell.Close();
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    });

    private static T Field<T>(Control root, string name) where T : Control => root.GetVisualDescendants().OfType<T>()
        .First(c => (AutomationProperties.GetName(c) == name || AutomationProperties.GetAutomationId(c) == name) && c.IsEffectivelyVisible);

    /// <summary>
    /// Mail in Emerald and Platinum: write a letter for the first party Pokémon, sign it, word it, save and reopen;
    /// then delete it and take the letter away from the Pokémon, save and reopen again.
    /// </summary>
    [Theory, Trait("Suite", "JourneysOld")]
    [InlineData(E)] [InlineData(Pt)] [InlineData(B2)]
    public Task MailRoundTrip(GameVersion version) => Ux.Run(async () =>
    {
        int mailItem = version == E ? 122 : 138; // Harbor Mail (Gen 3), Air Mail (Gen 4 and 5)
        var (sav, path) = RealFile(version, s =>
        {
            var pk = s.BlankPKM;
            pk.Species = (ushort)Species.Pikachu;
            pk.Language = (int)LanguageID.English;
            pk.ClearNickname();
            pk.CurrentLevel = 10;
            pk.OriginalTrainerName = s.OT;
            pk.ID32 = s.ID32;
            pk.Move1 = (ushort)Move.ThunderShock;
            pk.HealPP();
            pk.HeldItem = mailItem;
            if (pk is PK3 pk3) pk3.HeldMailID = 0;
            pk.ResetPartyStats();
            pk.RefreshChecksum();
            s.SetPartySlotAtIndex(pk, 0);
        });
        MailDetail Letter(SaveFile x) => x switch
        {
            SAV3 s3 => s3.LargeBlock.GetMail(0),
            SAV4 => new Mail4(((PK4)x.GetPartySlotAtIndex(0)).HeldMail.ToArray()),
            _ => new Mail5(((PK5)x.GetPartySlotAtIndex(0)).HeldMail.ToArray()),
        };
        int Type(int item) => version == E ? item : item - 137; // Gen 4 and 5 store the position in the list
        var shell = await ScreenTests.Launch(sav);
        var asked = new List<string>();
        Dialogs.AutoAnswer = (title, _) => { asked.Add(title); return 0; };
        try
        {
            shell.Navigate("tool:mail");
            await Ux.Settle(2);
            // A Pokémon made outside the game has zeros for its letter; that reads as no letter.
            Assert.DoesNotContain(shell.GetVisualDescendants().OfType<Button>(), b => AutomationProperties.GetAutomationId(b) == "mail-delete" && b.IsEffectivelyVisible);
            Field<Picker>(shell, "mail-type").Choose(Type(mailItem));
            await Ux.Settle(2);
            Assert.Equal(false, Letter(sav).IsEmpty);
            Assert.Equal(sav.OT, Letter(sav).AuthorName);
            Assert.Equal(sav.TID16, Letter(sav).AuthorTID);
            Field<NumberBox>(shell, "Line 1 word 1").Text = "5";
            await Ux.Settle(2);
            Assert.Equal(5, Letter(sav).GetMessage(0, 0));
            // Nothing for the game to object to: the Pokémon holds the letter it points at.
            Assert.DoesNotContain(shell.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Things the game may not accept" && t.IsEffectivelyVisible);

            shell.Navigate("home");
            await Ux.Settle(1);
            Assert.True(await Files.Save());
            var reopened = Load(sav.GetType(), File.ReadAllBytes(path), sav);
            Assert.True(reopened.ChecksumsValid, reopened.ChecksumInfo);
            Assert.Equal(sav.OT, Letter(reopened).AuthorName);
            Assert.Equal(5, Letter(reopened).GetMessage(0, 0));
            Assert.Equal(Type(mailItem), Letter(reopened).MailType);

            // Delete it, taking the letter away from the Pokémon.
            shell.Navigate("tool:mail");
            await Ux.Settle(2);
            await Click(shell, "mail-delete");
            Assert.Contains("Delete this letter?", asked);
            Assert.Equal(true, Letter(sav).IsEmpty);
            Assert.Equal(0, sav.GetPartySlotAtIndex(0).HeldItem);
            Assert.True(sav.GetPartySlotAtIndex(0).ChecksumValid, "taking the letter away broke the Pokémon's checksum");
            shell.Navigate("home");
            await Ux.Settle(1);
            Assert.True(await Files.Save());
            reopened = Load(sav.GetType(), File.ReadAllBytes(path), sav);
            Assert.True(reopened.ChecksumsValid, reopened.ChecksumInfo);
            Assert.Equal(true, Letter(reopened).IsEmpty);
            Assert.Equal(0, reopened.GetPartySlotAtIndex(0).HeldItem);
            Assert.Equal((ushort)Species.Pikachu, reopened.GetPartySlotAtIndex(0).Species);
            if (reopened is SAV3)
                Assert.Equal(-1, ((PK3)reopened.GetPartySlotAtIndex(0)).HeldMailID);

            // Both changes can be undone, back to the letter as first saved.
            Session.Current.History.Undo();
            Assert.Equal(false, Letter(sav).IsEmpty);
            Assert.Equal(mailItem, sav.GetPartySlotAtIndex(0).HeldItem);
        }
        finally
        {
            Dialogs.AutoAnswer = null;
            shell.Close();
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    });

    /// <summary>Legends: Z-A flags: add one by name, find it saved, remove it, find it gone; a full list says so.</summary>
    [Fact, Trait("Suite", "JourneysNew")]
    public Task ZaFlagByName() => Ux.Run(async () =>
    {
        // A generated save has zeros where a real one marks its unused flag spaces.
        var (sav, path) = RealFile(ZA, s => { var flags = ((SAV9ZA)s).Blocks.Flags; for (int i = 0; i < flags.Count; i++) flags.Clear(i); });
        var za = (SAV9ZA)sav;
        Assert.Equal(0, za.Blocks.Flags.CountUsed);
        var shell = await ScreenTests.Launch(sav);
        var asked = new List<string>();
        Dialogs.AutoAnswer = (title, _) => { asked.Add(title); return 0; };
        try
        {
            const string name = "FE_HEXIFY_TEST_FLAG";
            var key = FnvHash.HashFnv1a_64(name);
            shell.Navigate("tool:events");
            await Ux.Settle(2);
            int before = za.Blocks.Flags.CountUsed;
            Field<TextBox>(shell, "za-add-name").Text = name;
            await Click(shell, "za-add");
            Assert.True(za.Blocks.Flags.TryGetValue(key, out var on) && on, $"found {za.Blocks.Flags.TryGetValue(key, out _)}, on {on}, used {before} -> {za.Blocks.Flags.CountUsed}, events {za.Blocks.Event.CountUsed}, items {za.Blocks.FieldItems.CountUsed}, asked {string.Join("|", asked)}, boxes {shell.GetVisualDescendants().OfType<TextBox>().Count(t => AutomationProperties.GetAutomationId(t) == "za-add-name")}");
            Assert.Equal(before + 1, za.Blocks.Flags.CountUsed);
            Assert.Equal("", Field<TextBox>(shell, "za-add-name").Text);
            // Adding it again changes nothing.
            Field<TextBox>(shell, "za-add-name").Text = name;
            await Click(shell, "za-add");
            Assert.Equal(before + 1, za.Blocks.Flags.CountUsed);

            shell.Navigate("home");
            await Ux.Settle(1);
            Assert.True(await Files.Save());
            var reopened = (SAV9ZA)Load(typeof(SAV9ZA), File.ReadAllBytes(path), sav);
            Assert.True(reopened.Blocks.Flags.TryGetValue(key, out on) && on);

            // Remove it again from its row.
            shell.Navigate("tool:events");
            await Ux.Settle(2);
            int row = Enumerable.Range(0, za.Blocks.Flags.CountUsed).First(i => za.Blocks.Flags.GetKey(i) == key);
            var remove = shell.GetVisualDescendants().OfType<Button>().Where(b => AutomationProperties.GetName(b) == "Remove" && b.IsEffectivelyVisible).ToList();
            remove[row].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            await Ux.Settle(2);
            Assert.False(za.Blocks.Flags.TryGetValue(key, out _));
            Assert.Equal(before, za.Blocks.Flags.CountUsed);
            shell.Navigate("home");
            await Ux.Settle(1);
            Assert.True(await Files.Save());
            reopened = (SAV9ZA)Load(typeof(SAV9ZA), File.ReadAllBytes(path), sav);
            Assert.False(reopened.Blocks.Flags.TryGetValue(key, out _));

            // With every space used, adding explains instead of failing.
            shell.Navigate("tool:events");
            await Ux.Settle(2);
            Session.Current.Edit("fill", () => { for (int i = 0; za.Blocks.Flags.CountUsed < za.Blocks.Flags.Count; i++) za.Blocks.Flags.SetValue(FnvHash.HashFnv1a_64($"FILL_{i}"), true); });
            await Ux.Settle(3);
            Field<TextBox>(shell, "za-add-name").Text = "ONE_TOO_MANY";
            await Click(shell, "za-add");
            Assert.Contains("There's no space left", asked);
        }
        finally
        {
            Dialogs.AutoAnswer = null;
            shell.Close();
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    });

    /// <summary>Whatever reloads the save while a tool page has edits, those edits stay one undo step.</summary>
    [Fact, Trait("Suite", "JourneysNew")]
    public Task ReloadKeepsPageEditsUndoable() => Ux.Run(async () =>
    {
        var (sav, path) = RealFile(X);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("tool:trainer");
            await Ux.Settle(2);
            var money = sav.Money == 1234 ? 4321u : 1234u;
            var box = shell.GetVisualDescendants().OfType<NumberBox>().First(n => n.IsEffectivelyVisible && n.Value == sav.Money && n.Max >= money);
            box.Text = money.ToString(System.Globalization.CultureInfo.InvariantCulture);
            await Ux.Settle(1);
            Assert.Equal(money, sav.Money);
            var s = Session.Current;
            Assert.False(s.History.CanUndo);
            s.ReloadAll();
            await Ux.Settle(2);
            Assert.Equal(EditorRegistry.Find("trainer")!.DisplayTitle, s.History.UndoLabel);
            s.History.Undo();
            Assert.NotEqual(money, sav.Money);
        }
        finally
        {
            shell.Close();
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    });

    /// <summary>Gives the first field on the page that can change a new value. False when there is none.</summary>
    private static async Task<bool> ChangeOneValue(Shell shell)
    {
        var page = shell.GetVisualDescendants().OfType<ToolPage>().FirstOrDefault();
        if (page is null)
            return false;
        foreach (var c in page.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled && !c.Classes.Contains("view")).ToList())
        {
            switch (c)
            {
                case NumberBox { IsReadOnly: false } n when n.Max > n.Min: n.Text = (n.Value == n.Min ? Math.Min(n.Max, n.Min + 1) : n.Min).ToString(System.Globalization.CultureInfo.InvariantCulture); break;
                case Switch sw: sw.IsChecked = sw.IsChecked != true; break;
                case CheckBox k: k.IsChecked = k.IsChecked != true; break;
                default: continue;
            }
            await Ux.Settle(1);
            return true;
        }
        return false;
    }
}
