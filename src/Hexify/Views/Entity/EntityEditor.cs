using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Theme;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views.Entity;

/// <summary>
/// The Pokémon editor. Fields write straight into a working copy; Apply puts that copy into the selected slot.
/// The rules for how fields influence each other follow PKHeX's PKMEditor.
/// </summary>
public sealed class EntityEditor : UserControl, IEntityEditor
{
    private static Session S => Session.Current;

    /// <summary>The Pokémon being edited. Never the one stored in the save.</summary>
    public PKM Pk { get; private set; } = new PK6();
    public Form F { get; } = new();
    public LegalityAnalysis Legality { get; private set; } = null!;
    public LegalMoveSource<ComboItem> LegalMoves { get; } = new(new LegalMoveComboSource());
    public ISlotInfo? Target { get; private set; }
    /// <summary>HaX only: keep typed battle stats instead of calculating them.</summary>
    public bool ManualStats { get; set; }

    private byte[] _clean = [], _original = [];
    private bool _imported;
    public bool IsNew => Target is { } t && t.Read(S.Sav).Species == 0;
    public bool IsReadOnly => Target is { } t && !t.CanWriteTo(S.Sav);
    public event Action? DraftChanged;
    public event Action? Opened;
    private Type? _builtFor;
    private string _builtLanguage = "";
    private readonly ContentControl _body = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly TabStrip _tabs = new();
    private readonly Dictionary<string, Control> _pages = [];
    private readonly DispatcherTimer _legalityTimer;
    private int _legalityRun;

    public event Action? LegalityChanged;

    public EntityEditor()
    {
        _legalityTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(70), DispatcherPriority.Background, (_, _) => { _legalityTimer!.Stop(); AnalyzeAsync().Forget(); }) { IsEnabled = false };
        F.Edited += OnEdited;
        F.ReadOnly = () => IsReadOnly;
        FontSize = 15;
        this.Cls("editor");
        _tabs.SelectionChanged += (_, _) => ShowTab();
        _tabs.Id("entity-tabs");
        S.SaveLoaded += OnSaveLoaded;
        S.Reloaded += () =>
        {
            if (S.Sav is FakeSaveFile) return;
            if (_builtLanguage != Loc.UiLanguage)
            {
                LegalMoves.ChangeMoveSource(GameInfo.FilteredSources.Moves);
                LegalMoves.Display.ReloadMoves(LegalMoves.Info);
                Rebuild();
            }
            SyncTarget();
            F.Refresh();
        };
        S.SlotsChanged += OnSlotsChanged;
        Content = _body;
    }

    // IPKMView
    public PKM Data => Pk;
    public bool Unicode => S.Settings.Display.Unicode;
    public bool HaX => Session.HaX;
    public bool ChangingFields { get; set; }
    public void NotifyWasExported(PKM pk)
    {
        if (Target is null) { _clean = Contents(pk); F.Refresh(); DraftChanged?.Invoke(); }
    }

    public void NotifyWritten()
    {
        _clean = Contents(PreparePKM());
        RememberTarget();
        F.Refresh();
        DraftChanged?.Invoke();
    }

    private void RememberTarget() => _original = Target is { } t ? Contents(t.Read(S.Sav)) : [];

    /// <summary>
    /// Everything that is stored for a Pokémon, to tell whether it changed. Generations 1 and 2 keep the nickname and the
    /// trainer's name (and whether it's an egg) beside the rest, so <see cref="PKM.Data"/> alone would miss them.
    /// </summary>
    private static byte[] Contents(PKM pk) => pk is GBPKML gb
        ? [.. gb.Data, .. gb.NicknameTrash, .. gb.OriginalTrainerTrash, gb.IsEgg ? (byte)1 : (byte)0]
        : pk.Data.ToArray();

    public bool MatchesOriginal(ISlotInfo slot) => Target is { } t && Session.SameSlot(slot, t) && Contents(slot.Read(S.Sav)).AsSpan().SequenceEqual(_original);

    public bool HasUnappliedChanges => _clean.Length != 0 && Pk.Species != 0 && !Contents(PreparePKM()).AsSpan().SequenceEqual(_clean);

    // Non-standard spreads are informational. Only require a representable species.
    public bool EditsComplete => Pk.Species != 0 && (HaX || Pk.Species <= S.Sav.MaxSpeciesID);

    /// <summary>A finished copy of the edited Pokémon, with checksums and derived data brought up to date.</summary>
    public PKM PreparePKM(bool click = true)
    {
        var pk = Pk.Clone();
        if (!HaX)
            pk.Stat_Level = pk.CurrentLevel;
        if (pk.Format >= 6 && PIDVerifier.GetTransferEC(pk, out var ec))
            pk.EncryptionConstant = ec;
        if (pk is PK6 or PK7)
            pk.Data[0xFE..].Clear(); // unused party bytes
        if (pk is PB7 { Stat_CP: 0 } lgpe)
            lgpe.ResetCP();
        pk.FixMoves();
        if (pk.Format >= 6)
            pk.FixRelearnMoves();
        if (S.Settings.SlotWrite is { WriteVerbatim: false, SetUpdatePKM: true })
            FixMemories(pk);
        pk.RefreshChecksum();
        return pk;
    }

    private static void FixMemories(PKM pk)
    {
        switch (pk)
        {
            case PK6 p: p.FixMemories(); break;
            case PK7 p: p.FixMemories(); break;
            case PB7 p: p.FixMemories(); break;
            case PK8 p: p.FixMemories(); break;
            case PB8 p: p.FixMemories(); break;
            case PA8 p: p.FixMemories(); break;
            case PK9 p: p.FixMemories(); break;
            case PA9 p: p.FixMemories(); break;
        }
    }

    public void PopulateFields(PKM pk, bool focus = true, bool skipConversionCheck = false)
    {
        LeaveReadOnlySlot();
        Load(pk, skipConversionCheck, keepTarget: true, markClean: false);
    }

    /// <summary>An import or a fresh start can't go into a read-only slot, so it becomes a draft for the next empty slot chosen.</summary>
    private void LeaveReadOnlySlot()
    {
        if (!IsReadOnly) return;
        SetTarget(null);
        _imported = true;
    }

    public async Task<bool> Open(PKM pk, ISlotInfo? from)
    {
        if (from is not null && MatchesOriginal(from))
        {
            Opened?.Invoke();
            return true;
        }
        // A file or a standalone creation can still be placed in the first empty slot chosen.
        bool place = from is not null && pk.Species == 0 && Target is null && (_imported || HasUnappliedChanges);
        if (!place && !await ConfirmLeave())
            return false;
        _autoTimer?.Stop();
        Target = from;
        RememberTarget();
        _imported = from is null;
        if (place)
        {
            _clean = _original;
            F.Refresh();
        }
        else
        {
            if (from is not null) pk = from.Read(S.Sav);
            Load(pk, from is not null, keepTarget: true, markClean: true);
        }
        Opened?.Invoke();
        DraftChanged?.Invoke();
        S.Slots.Get(from ?? NoSlot);
        TargetChanged?.Invoke();
        return true;
    }

    private static readonly ISlotInfo NoSlot = new SlotInfoParty(0);
    public event Action? TargetChanged;

    private async Task<bool> ConfirmLeave()
    {
        if (!HasUnappliedChanges)
            return true;
        _autoTimer?.Stop();
        // The slot can become locked while a draft is open. Never offer to apply what can't be written.
        if (IsReadOnly)
            return await Dialogs.Confirm($"Discard changes to {GameInfo.Strings.Species[Pk.Species]}?", $"{S.Describe(Target!)} is read-only, so your changes can't be applied.", "Discard", danger: true);
        // Auto-apply must not trap the user when the party would become all eggs,
        // or when they decline a replacement or compatibility prompt.
        if (CanAutoApply() && await Apply())
            return true;
        var name = GameInfo.Strings.Species[Pk.Species];
        if (Target is null)
            return await Dialogs.Confirm($"Discard changes to {name}?", "This Pokémon has not been placed in a slot.", "Discard", danger: true);
        return await Dialogs.Ask($"Apply your changes to {name}?", $"You edited the Pokémon in {S.Describe(Target)} but haven't applied it yet.", ["Apply", "Discard", "Cancel"]) switch
        {
            0 => await Apply(),
            1 => true,
            _ => false,
        };
    }

    public void SetTarget(ISlotInfo? slot)
    {
        _autoTimer?.Stop();
        Target = slot;
        _imported = false;
        RememberTarget();
        TargetChanged?.Invoke();
        F.Refresh();
    }

    public async Task<bool> Apply()
    {
        if (Target is not { } slot)
        {
            Dialogs.Toast("Select a slot first, then apply", "info", bad: true);
            return false;
        }
        if (!HasUnappliedChanges && MatchesOriginal(slot) && !IsNew) return true;
        if (!await SlotActions.Set(slot))
            return false;
        Dialogs.Toast($"Applied to {S.Describe(slot)}", "check", "Undo", S.History.UndoCurrent());
        return true;
    }

    private void OnSlotsChanged(IReadOnlyList<ISlotInfo> slots, SlotTouchType type)
    {
        if (Target is { } t && (slots.Any(s => Session.SameSlot(t, s)) || t is SlotInfoParty && slots.Any(s => s is SlotInfoParty)))
        {
            if (type is SlotTouchType.Undo or SlotTouchType.Redo && t is SlotInfoParty &&
                HasUnappliedChanges && !MatchesOriginal(t))
                FollowRestoredPartyMember();
            SyncTarget();
        }
        F.Refresh();
    }

    // A party undo restores the entire party. Follow the exact original when
    // it moved, but never guess between identical copies.
    private void FollowRestoredPartyMember()
    {
        var sav = S.Sav;
        SlotInfoParty? match = null;
        for (int i = 0; i < Math.Min(6, sav.PartyCount); i++)
        {
            var member = sav.GetPartySlotAtIndex(i);
            if (member.Species == 0 || !Contents(member).AsSpan().SequenceEqual(_original)) continue;
            if (match is not null) return;
            match = new SlotInfoParty(i);
        }
        if (match is not null) SetTarget(match);
    }

    private void SyncTarget()
    {
        if (Target is not { } t || MatchesOriginal(t)) return;
        _autoTimer?.Stop();
        if (!HasUnappliedChanges) ReloadTarget();
    }

    public void ReloadTarget()
    {
        if (Target is not { } t) return;
        _autoTimer?.Stop();
        RememberTarget();
        Load(t.Read(S.Sav), true, true, true);
        TargetChanged?.Invoke();
        DraftChanged?.Invoke();
    }

    private void OnSaveLoaded()
    {
        _autoTimer?.Stop();
        _imported = false;
        Target = null;
        LegalMoves.ChangeMoveSource(GameInfo.FilteredSources.Moves);
        var pk = S.Sav.LoadTemplate(S.Settings.LocalResources.GetTemplatePath());
        if (pk.Species == 0 || pk.Data.SequenceEqual(S.Sav.BlankPKM.Data))
            EntityTemplates.TemplateFields(pk, S.Sav);
        // Open on the first party member when there is one; it is what people look at first.
        if (S.Sav is { HasParty: true, PartyCount: > 0 } && S.HasRealSave)
        {
            Target = new SlotInfoParty(0);
            pk = Target.Read(S.Sav);
        }
        RememberTarget();
        Rebuild(pk.GetType());
        Load(pk, true, true, true);
        TargetChanged?.Invoke();
    }

    private void Load(PKM pk, bool skipConversion, bool keepTarget, bool markClean)
    {
        if (!skipConversion && !EntityConverter.TryMakePKMCompatible(pk, Pk, out var c, out pk))
        {
            Dialogs.Error("This Pokémon can't move to this game", c.GetDisplayString(pk, Pk.GetType())).Forget();
            return;
        }
        Pk = pk.Species == 0 ? S.Sav.BlankPKM : pk.Clone();
        if (Pk.Species == 0)
        {
            // TemplateFields also picks a default species. Leave that choice to the user.
            EntityTemplates.TemplateFields(Pk, S.Sav);
            Pk.Species = 0;
            Pk.Nickname = "";
            Pk.IsNicknamed = false;
            SelectTab("main");
            if (_pages.GetValueOrDefault("main") is ScrollViewer scroll) scroll.ScrollToHome();
        }
        if (!keepTarget)
            Target = null;
        if (!HaX && Pk.CurrentLevel == Experience.MaxLevel)
            Pk.CurrentLevel = Experience.MaxLevel; // clamp overflow experience
        if (_builtFor != Pk.GetType())
            Rebuild(Pk.GetType());
        UpdateStats();
        if (markClean)
            _clean = Contents(PreparePKM());
        RunLegality();
        F.Refresh();
        LegalityChanged?.Invoke();
        DraftChanged?.Invoke();
    }

    // Editing
    private void OnEdited()
    {
        UpdateStats();
        _legalityTimer.Stop();
        _legalityTimer.Start();
        DraftChanged?.Invoke();
        if (S.Settings.Appearance.AutoApply && Target is not null && !IsNew && EditsComplete)
            AutoApplySoon();
    }

    private bool CanAutoApply() => S.Settings.Appearance.AutoApply && Target is { } slot &&
        EditsComplete && !IsReadOnly && MatchesOriginal(slot) && slot.Read(S.Sav).Species == Pk.Species &&
        slot.CanWriteTo(S.Sav, Pk) == WriteBlockedMessage.None;

    private DispatcherTimer? _autoTimer;
    private void AutoApplySoon()
    {
        _autoTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(450), DispatcherPriority.Background, async (_, _) =>
        {
            _autoTimer!.Stop();
            if (Target is { } slot && !Dialogs.AnyOpen && HasUnappliedChanges && CanAutoApply())
                await SlotActions.Set(slot);
        });
        _autoTimer.Stop();
        _autoTimer.Start();
    }

    /// <summary>Recalculates battle stats from species, level, IVs, EVs and nature.</summary>
    public void UpdateStats()
    {
        if (ManualStats && Pk.Stat_ATK != 0)
            return;
        var hp = Pk.Stat_HPCurrent;
        var max = Pk.Stat_HPMax;
        Span<ushort> stats = stackalloc ushort[6];
        Pk.LoadStats(S.Sav.Personal.GetFormEntry(Pk.Species, Pk.Form), stats);
        Pk.SetStats(stats);
        // Keep the health of a hurt party member while its maximum stays the same.
        if (hp >= 0 && hp < max && max == Pk.Stat_HPMax)
            Pk.Stat_HPCurrent = hp;
    }

    private void RunLegality()
    {
        _legalityRun++;
        Legality = Analyze(PreparePKM());
        LegalMoves.ReloadMoves(Legality);
    }

    private LegalityAnalysis Analyze(PKM pk) => new(pk, S.Sav.Personal, Target?.Type ?? StorageSlotType.None);

    private async Task AnalyzeAsync()
    {
        var run = ++_legalityRun;
        var pk = PreparePKM();
        var la = await Task.Run(() => Analyze(pk));
        if (run != _legalityRun)
            return; // a newer edit is already being checked
        Legality = la;
        LegalMoves.ReloadMoves(la);
        F.Refresh();
        LegalityChanged?.Invoke();
    }

    /// <summary>Checks legality right now, for actions that need a current answer.</summary>
    public LegalityAnalysis CheckNow()
    {
        _legalityTimer.Stop();
        RunLegality();
        LegalityChanged?.Invoke();
        return Legality;
    }

    /// <summary>Applies a change made outside a field (suggestions, sheets), then refreshes.</summary>
    public void Change(Action<PKM> edit) => F.Set(() => edit(Pk));

    /// <summary>Replaces the whole Pokémon, keeping the target slot, e.g. after undoing edits.</summary>
    public void Replace(PKM pk)
    {
        LeaveReadOnlySlot();
        F.Set(() => Pk = pk);
    }

    // Layout
    private static readonly (string Key, string TKey, string Label)[] Tabs =
    [
        ("main", "Main.Tab_Main", "Main"), ("met", "Main.Tab_Met", "Met"), ("stats", "Main.Tab_Stats", "Stats"), ("moves", "Main.Tab_Moves", "Moves"),
        ("cosmetic", "Main.Tab_Cosmetic", "Cosmetic"), ("ot", "Main.Tab_OTMisc", "OT/Misc"), ("legality", "Main.mnuLegality", "Legality"),
    ];

    public void SelectTab(string key)
    {
        for (int i = 0; i < _tabs.ItemCount; i++)
        {
            if (_tabs.Items[i] is TabStripItem { Tag: string k } && k == key)
                _tabs.SelectedIndex = i;
        }
    }

    public string SelectedTab => _tabs.SelectedItem is TabStripItem { Tag: string k } ? k : "main";
    private readonly Panel _pageHost = new();

    private void ShowTab()
    {
        var key = SelectedTab;
        foreach (var (k, page) in _pages)
            page.IsVisible = k == key;
        // Slides from the side of the tab that was chosen; a rebuilt editor just shows its tab again.
        int at = _tabs.SelectedIndex;
        if (_shownTab >= 0 && at >= 0 && at != _shownTab && _pages.TryGetValue(key, out var shown))
            Motion.Enter(shown, MotionPart.Pages, at > _shownTab ? 18 : -18, 0, 200);
        _shownTab = at;
    }

    private int _shownTab = -1;

    private void Rebuild(Type? type = null)
    {
        type ??= Pk.GetType();
        if (Pk.GetType() != type)
            Pk = S.Sav.BlankPKM;
        _builtFor = type;
        _builtLanguage = Loc.UiLanguage;
        var selected = SelectedTab;
        _shownTab = -1;
        F.Clear();
        _pages.Clear();
        _tabs.Items.Clear();
        _pageHost.Children.Clear();
        (_body.Content as Panel)?.Children.Clear(); // the tabs and page host are reused, so free them from the old layout

        var format = Pk.Format;
        foreach (var (key, tkey, label) in Tabs)
        {
            if (key == "met" && format == 1 || key == "cosmetic" && format <= 2)
                continue;
            if (key == "legality" && HaX)
                continue;
            Control content = key switch
            {
                "main" => MainTab.Build(this),
                "met" => MetTab.Build(this),
                "stats" => StatsTab.Build(this),
                "moves" => MovesTab.Build(this),
                "cosmetic" => CosmeticTab.Build(this),
                "ot" => OtTab.Build(this),
                _ => LegalityView.BuildTab(this),
            };
            if (key != "legality") // the notes only show text
                F.Track(content, c => c.IsEnabled = !IsReadOnly);
            var page = Ui.Scroll(content.Also(c => c.Margin = new Thickness(16, 4, 16, 18)));
            page.IsVisible = false;
            _pages[key] = page;
            _pageHost.Children.Add(page);
            var title = key == "legality" ? Loc.Text("Notes") : Loc.T(tkey, label);
            if (key == "cosmetic" && Loc.Language == "en") title = Loc.Text("Looks");
            var caption = new Viewbox
            {
                StretchDirection = Avalonia.Media.StretchDirection.DownOnly,
                Child = Ui.Txt(title).Also(t => t.FontSize = 14),
            };
            _tabs.Items.Add(new TabStripItem { Content = caption, Tag = key, Padding = new Thickness(3, 0) }
                .Named(title).Tip(title).Id($"tab-{key}"));
        }
        F.Track(_tabs, t => t.IsVisible = Pk.Species != 0);
        F.Track(this, e => e.Classes.Set("readonly", IsReadOnly));
        _body.Content = Ui.G("*", "Auto,Auto,Auto,*,Auto", EntityHeader.Build(this).At(0), _tabs.Pad(14, 2, 14, 8).At(1), EntityHeader.BuildReadOnlyNote(this).At(2), _pageHost.At(3), EntityHeader.BuildFooter(this).At(4));
        SelectTab(_pages.ContainsKey(selected) ? selected : "main");
        ShowTab();
    }

    /// <summary>Two-column row: label and field, used by every tab.</summary>
    public Control Row(string tkey, string label, Control field, Func<bool>? visible = null, string? tip = null) => F.Row(Loc.T("Main." + tkey, label), field, visible, tip);

    public static Control Group(string title, params IEnumerable<Control?> rows)
        => Ui.V(8, [Ui.Txt(title, "h3").Pad(0, 8, 0, 0), .. rows]);

    public static Control Group(string title, Button action, params IEnumerable<Control?> rows) => GroupWith(title, action, rows);

    /// <summary>A group with any control, such as several buttons, beside its heading.</summary>
    public static Control GroupWith(string title, Control action, params IEnumerable<Control?> rows)
        => Ui.V(8, [Ui.Row("*,Auto", 8, Ui.Txt(title, "h3"), action).Pad(0, 8, 0, 0), .. rows]);
}

file static class EntityFixes
{
    public static void FixRelearnMoves(this PKM pk)
    {
        switch (pk)
        {
            case G6PKM p: p.FixRelearn(); break;
            case G8PKM p: p.FixRelearn(); break;
            case PA8 p: p.FixRelearn(); break;
            case PK9 p: p.FixRelearn(); break;
            case PA9 p: p.FixRelearn(); break;
        }
    }
}
