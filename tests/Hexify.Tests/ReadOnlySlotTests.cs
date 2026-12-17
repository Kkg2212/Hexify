using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Tests;

/// <summary>
/// The game manages the daycare, GTS, Battle Box and locked box slots. Their Pokémon can be looked at but not changed,
/// so leaving one must never ask about edits that can't be applied.
/// </summary>
[Trait("Suite", "ReadOnlySlots")]
public class ReadOnlySlotTests
{
    private const ushort Snorlax = 143;
    private static readonly string[] Tabs = ["main", "met", "stats", "moves", "cosmetic", "ot"];

    private static T Find<T>(Control root, string id) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => AutomationProperties.GetAutomationId(c) == id);

    private static PKM Make(SaveFile sav, ushort species)
    {
        var pk = sav.GetPartySlotAtIndex(0);
        pk.Species = species;
        pk.CurrentLevel = 30;
        pk.ClearNickname();
        if (pk.IsShiny) pk.SetUnshiny();
        pk.RefreshChecksum();
        return pk;
    }

    /// <summary>A save with two party members and a Pokémon in the given read-only slot.</summary>
    private static (SAV6XY Sav, SlotInfoMisc Slot) Prepare(StorageSlotType type)
    {
        var sav = (SAV6XY)ScreenTests.LoadXY();
        if (sav.PartyCount < 2) sav.SetPartySlotAtIndex(Make(sav, 7), 1);
        var slot = type == StorageSlotType.Daycare ? new SlotInfoMisc(sav.GetDaycareSlot(0), 0) { Type = type } : sav.GetExtraSlots().First(s => s.Type == type);
        slot.WriteTo(sav, Make(sav, Snorlax), EntityImportSettings.Verbatim);
        if (type == StorageSlotType.Daycare) sav.SetDaycareOccupied(0, true);
        sav = new SAV6XY(sav.Write().ToArray());
        return (sav, type == StorageSlotType.Daycare ? new SlotInfoMisc(sav.GetDaycareSlot(0), 0) { Type = type } : sav.GetExtraSlots().First(s => s.Type == type));
    }

    private static IEnumerable<Control> Usable(Control root) => root.GetVisualDescendants().OfType<Control>()
        .Where(c => c is Button or TextBox { IsReadOnly: false } or Switch or CheckBox or CalendarDatePicker && c.IsEffectivelyVisible && c.IsEffectivelyEnabled && c.TemplatedParent is null);

    [Theory]
    [InlineData(StorageSlotType.Daycare, false)]
    [InlineData(StorageSlotType.Daycare, true)]
    [InlineData(StorageSlotType.GTS, false)]
    [InlineData(StorageSlotType.BattleBox, false)]
    public Task EditsAreRefusedAndLeavingNeverAsks(StorageSlotType type, bool autoApply) => Ux.Run(async () =>
    {
        var (sav, slot) = Prepare(type);
        var before = sav.Data.ToArray();
        var shell = await ScreenTests.Launch(sav);
        var asked = new List<string>();
        Session.Current.Settings.Appearance.AutoApply = autoApply;
        Dialogs.AutoAnswer = (title, _) => { asked.Add(title); return 0; }; // "Apply" is the first button
        try
        {
            shell.Navigate("boxes");
            await SlotActions.View(slot);
            await Ux.Settle();
            Assert.Equal(Snorlax, shell.Editor.Pk.Species);

            // What the report describes: turn on shiny, apply, then pick another party member.
            Find<Switch>(shell.Editor, "shiny-toggle").IsChecked = true;
            await Ux.Settle();
            await shell.Editor.Apply();
            await Ux.Settle(autoApply ? 45 : 3);
            for (int i = 0; i < 3 && shell.Editor.Target is not SlotInfoParty; i++)
                await SlotActions.View(new SlotInfoParty(1));
            Assert.Empty(asked);
            Assert.Equal(new SlotInfoParty(1), shell.Editor.Target);
            Assert.Equal(sav.GetPartySlotAtIndex(1).Species, shell.Editor.Pk.Species);

            // The neighbours stay editable.
            shell.Editor.SelectTab("main");
            await Ux.Settle();
            Assert.True(Find<Picker>(shell.Editor, "nature").IsEffectivelyEnabled);
            Assert.True(before.AsSpan().SequenceEqual(sav.Data));
            Assert.False(sav.State.Edited);
        }
        finally { Dialogs.AutoAnswer = null; Session.Current.Settings.Appearance.AutoApply = false; shell.Close(); }
    });

    [Fact]
    public Task EveryTabCanBeReadButNotChanged() => Ux.Run(async () =>
    {
        var (sav, slot) = Prepare(StorageSlotType.Daycare);
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("boxes");
            await SlotActions.View(slot);
            foreach (var tab in Tabs)
            {
                shell.Editor.SelectTab(tab);
                await Ux.Settle();
                var page = shell.Editor.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.IsEffectivelyVisible && s.Name is null);
                Assert.Empty(Usable(page).Select(c => $"{tab}: {c.GetType().Name} {AutomationProperties.GetName(c)}"));
            }
            // Long pages still scroll with the wheel while their fields are off.
            shell.Editor.SelectTab("main");
            await Ux.Settle();
            var main = shell.Editor.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.IsEffectivelyVisible && s.Name is null);
            var at = main.TranslatePoint(new Point(main.Bounds.Width / 2, main.Bounds.Height / 2), shell)!.Value;
            shell.MouseWheel(at, new Vector(0, -3));
            await Ux.Settle();
            Assert.True(main.Offset.Y > 0);
            foreach (var id in new[] { "entity-apply", "entity-paste", "entity-remove" })
                Assert.False(Find<Button>(shell.Editor, id).IsEffectivelyEnabled);
            Assert.True(Find<Button>(shell.Editor, "entity-copy").IsEffectivelyEnabled);
        }
        finally { shell.Close(); }
    });

    /// <summary>New data can't go into the daycare, so it waits for a slot that can take it.</summary>
    [Fact]
    public Task AnImportBecomesADraftForAnotherSlot() => Ux.Run(async () =>
    {
        var (sav, slot) = Prepare(StorageSlotType.Daycare);
        var stored = slot.Data.ToArray();
        var shell = await ScreenTests.Launch(sav);
        var asked = new List<string>();
        Dialogs.AutoAnswer = (title, _) => { asked.Add(title); return 0; };
        try
        {
            shell.Navigate("boxes");
            var empty = new SlotInfoBox(0, Enumerable.Range(0, 30).First(i => sav.GetBoxSlotAtIndex(0, i).Species == 0), sav);
            await SlotActions.View(slot);
            await Files.ImportShowdown("Eevee\nAbility: Run Away\nLevel: 20\n- Tackle");
            await Ux.Settle();
            Assert.Equal(["Use this set?"], asked);
            Assert.Null(shell.Editor.Target);
            Assert.False(shell.Editor.IsReadOnly);
            Assert.Equal(133, shell.Editor.Pk.Species);
            Assert.True(Find<Picker>(shell.Editor, "nature").IsEffectivelyEnabled);
            await SlotActions.View(empty);
            Assert.True(await shell.Editor.Apply());
            Assert.Equal(133, empty.Read(sav).Species);

            await SlotActions.View(slot);
            asked.Clear();
            var blank = sav.BlankPKM;
            blank.Species = 1;
            shell.Editor.Replace(blank); // "Start from scratch"
            Assert.Null(shell.Editor.Target);
            await SlotActions.View(new SlotInfoParty(0));
            Assert.Equal(["Discard changes to Bulbasaur?"], asked);
            Assert.Equal(new SlotInfoParty(0), shell.Editor.Target);
            Assert.True(stored.AsSpan().SequenceEqual(slot.Data.Span));
        }
        finally { Dialogs.AutoAnswer = null; shell.Close(); }
    });

    /// <summary>A battle team can be locked while one of its members has unapplied edits.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ADraftInASlotThatLocksCanBeDiscarded(bool autoApply) => Ux.Run(async () =>
    {
        var sav = (SAV7)SampleSaves.Make(GameVersion.SN).Clone(); // a copy counts as a real save
        sav.SetBoxSlotAtIndex(Make(sav, Snorlax), 0, 0);
        var shell = await ScreenTests.Launch(sav);
        var asked = new List<string>();
        Dialogs.AutoAnswer = (title, _) => { asked.Add(title); return 0; };
        try
        {
            shell.Navigate("boxes");
            var slot = new SlotInfoBox(0, 0, sav);
            await SlotActions.View(slot);
            shell.Editor.Change(pk => pk.CurrentFriendship ^= 1);
            Assert.True(shell.Editor.HasUnappliedChanges);
            sav.BoxLayout.TeamSlots[0] = 0;
            sav.BoxLayout.SetIsTeamLocked(0, true);
            Assert.False(slot.CanWriteTo(sav));
            Session.Current.Settings.Appearance.AutoApply = autoApply;
            Session.Current.ReloadAll();
            await Ux.Settle();
            Assert.True(shell.Editor.IsReadOnly);

            await Files.SaveAs(); // the headless window cancels the file picker that follows
            Assert.Equal(["Save without the draft?"], asked);
            asked.Clear();
            await SlotActions.View(new SlotInfoParty(0));
            Assert.Equal(["Discard changes to Snorlax?"], asked);
            Assert.Equal(new SlotInfoParty(0), shell.Editor.Target);
        }
        finally { Dialogs.AutoAnswer = null; Session.Current.Settings.Appearance.AutoApply = false; shell.Close(); }
    });

    /// <summary>The daycare card shows its values in every game that has one, and none of them can be changed.</summary>
    [Theory]
    [InlineData(GameVersion.RD)]
    [InlineData(GameVersion.C)]
    [InlineData(GameVersion.E)]
    [InlineData(GameVersion.FR)]
    [InlineData(GameVersion.XD)]
    [InlineData(GameVersion.Pt)]
    [InlineData(GameVersion.HG)]
    [InlineData(GameVersion.B2)]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.AS)]
    [InlineData(GameVersion.US)]
    [InlineData(GameVersion.BD)]
    public Task DaycareCardIsViewOnly(GameVersion version) => Ux.Run(async () =>
    {
        var sav = version == GameVersion.X ? Prepare(StorageSlotType.Daycare).Sav : SampleSaves.Make(version);
        if (!sav.State.Exportable) sav = sav.Clone(); // a copy counts as a real save; blank ones show no daycare
        Assert.True(sav.State.Exportable, $"{version} is still a blank save");
        Assert.True(sav is IDaycareStorage or IDaycareMulti, $"{version} has no daycare");
        var shell = await ScreenTests.Launch(sav);
        try
        {
            shell.Navigate("boxes");
            await Ux.Settle();
            var cards = shell.GetVisualDescendants().OfType<Border>().Where(b => AutomationProperties.GetAutomationId(b) == "daycare").ToList();
            Assert.NotEmpty(cards);
            foreach (var card in cards)
            {
                Assert.Empty(Usable(card).Select(c => $"{version}: {c.GetType().Name} {AutomationProperties.GetName(c)}"));
                Assert.All(card.GetVisualDescendants().OfType<SlotView>(), v => Assert.False(v.Slot!.CanWriteTo(sav)));
                var snapshot = SaveSnapshot.Take(sav);
                foreach (var s in card.GetVisualDescendants().OfType<Switch>()) s.IsChecked = s.IsChecked != true;
                foreach (var t in card.GetVisualDescendants().OfType<TextBox>()) t.Text = "1";
                await Ux.Settle();
                Assert.False(snapshot.Differs(sav));
                Assert.False(sav.State.Edited);
            }
            if (sav is IDaycareStorage d && version == GameVersion.X)
                Assert.Equal(d.IsDaycareOccupied(0), cards[0].GetVisualDescendants().OfType<Switch>().First().IsChecked);
        }
        finally { shell.Close(); }
    });
}
