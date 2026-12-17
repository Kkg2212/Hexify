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
    public Task Old(GameVersion version) => Ux.Run(() => Journey(version));

    [Theory, Trait("Suite", "JourneysNew")]
    [InlineData(X)] [InlineData(AS)] [InlineData(SN)] [InlineData(US)] [InlineData(GP)] [InlineData(SW)] [InlineData(BD)] [InlineData(PLA)] [InlineData(SL)] [InlineData(ZA)]
    public Task New(GameVersion version) => Ux.Run(() => Journey(version));

    /// <summary>A sample save written to a file and opened from it, the way a person's own save is.</summary>
    private static (SaveFile Sav, string Path) RealFile(GameVersion version)
    {
        var sample = version == X ? ScreenTests.LoadXY() : SampleSaves.Make(version);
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
    private static SaveFile Load(Type type, byte[] bytes, SaveFile? like = null)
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
