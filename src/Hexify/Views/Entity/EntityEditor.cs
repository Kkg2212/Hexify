using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Hexify.Controls;
using Hexify.Services;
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

    private byte[] _clean = [];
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
        _legalityTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(70), DispatcherPriority.Background, (_, _) => { _legalityTimer!.Stop(); _ = AnalyzeAsync(); }) { IsEnabled = false };
        F.Edited += OnEdited;
        _tabs.SelectionChanged += (_, _) => ShowTab();
        _tabs.Id("entity-tabs");
        S.SaveLoaded += OnSaveLoaded;
        S.Reloaded += () => { if (S.Sav is not FakeSaveFile) { if (_builtLanguage != Loc.Language) Rebuild(); F.Refresh(); } };
        S.SlotsChanged += OnSlotsChanged;
        Content = _body;
    }

    // IPKMView
    public PKM Data => Pk;
    public bool Unicode => S.Settings.Display.Unicode;
    public bool HaX => Session.HaX;
    public bool ChangingFields { get; set; }
    public void NotifyWasExported(PKM pk) => _clean = pk.Data.ToArray();
    public void NotifyWritten() { _clean = PreparePKM().Data.ToArray(); F.Refresh(); }

    public bool HasUnappliedChanges => _clean.Length != 0 && Pk.Species != 0 && !PreparePKM().Data.SequenceEqual(_clean);

    public bool EditsComplete
    {
        get
        {
            if (HaX)
                return true;
            if (Pk.Species == 0 || Pk.Species > S.Sav.MaxSpeciesID)
                return false;
            if (Pk.Format >= 3 && Pk is not IAwakened && Pk.EVTotal > EffortValues.Max510)
                return false;
            return Pk is not IAwakened a || a.AwakeningAllValid();
        }
    }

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

    public void PopulateFields(PKM pk, bool focus = true, bool skipConversionCheck = false) => Load(pk, skipConversionCheck, keepTarget: true, markClean: false);

    public async Task<bool> Open(PKM pk, ISlotInfo? from)
    {
        if (from is not null && from.Equals(Target) && HasUnappliedChanges is false && Pk.Data.SequenceEqual(pk.Data))
            return true;
        if (!await ConfirmLeave())
            return false;
        Target = from;
        Load(pk, from is not null, keepTarget: true, markClean: true);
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
        if (S.Settings.Appearance.AutoApply && Target is not null)
            return await Apply();
        var name = GameInfo.Strings.Species[Pk.Species];
        if (Target is null)
            return true; // never came from a slot; nothing to lose that the user could expect to keep
        return await Dialogs.Ask($"Apply your changes to {name}?", $"You edited the Pokémon in {S.Describe(Target)} but haven't applied it yet.", ["Apply", "Discard", "Cancel"]) switch
        {
            0 => await Apply(),
            1 => true,
            _ => false,
        };
    }

    public void SetTarget(ISlotInfo? slot)
    {
        Target = slot;
        TargetChanged?.Invoke();
        F.Refresh();
    }

    public async Task<bool> Apply()
    {
        if (Target is not { } slot)
        {
            Dialogs.Toast("Select a slot first, then apply.", "info", bad: true);
            return false;
        }
        if (!await SlotActions.Set(slot))
            return false;
        Dialogs.Toast($"Applied to {S.Describe(slot)}", "check", "Undo", S.History.Undo);
        return true;
    }

    private void OnSlotsChanged(IReadOnlyList<ISlotInfo> slots, SlotTouchType type)
    {
        // Undo and redo can change the Pokémon that is open here; show the stored version again.
        if (type is SlotTouchType.Undo or SlotTouchType.Redo && Target is { } t && slots.Any(t.Equals))
            Load(t.Read(S.Sav), true, true, true);
        F.Refresh();
    }

    private void OnSaveLoaded()
    {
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
        Rebuild(pk.GetType());
        Load(pk, true, true, true);
        TargetChanged?.Invoke();
    }

    private void Load(PKM pk, bool skipConversion, bool keepTarget, bool markClean)
    {
        if (!skipConversion && !EntityConverter.TryMakePKMCompatible(pk, Pk, out var c, out pk))
        {
            _ = Dialogs.Error("This Pokémon can't move to this game", c.GetDisplayString(pk, Pk.GetType()));
            return;
        }
        Pk = pk.Clone();
        if (!keepTarget)
            Target = null;
        if (!HaX && Pk.CurrentLevel == Experience.MaxLevel)
            Pk.CurrentLevel = Experience.MaxLevel; // clamp overflow experience
        if (_builtFor != Pk.GetType())
            Rebuild(Pk.GetType());
        UpdateStats();
        if (markClean)
            _clean = PreparePKM().Data.ToArray();
        RunLegality();
        F.Refresh();
        LegalityChanged?.Invoke();
    }

    // Editing
    private void OnEdited()
    {
        UpdateStats();
        _legalityTimer.Stop();
        _legalityTimer.Start();
        if (S.Settings.Appearance.AutoApply && Target is not null && EditsComplete)
            AutoApplySoon();
    }

    private DispatcherTimer? _autoTimer;
    private void AutoApplySoon()
    {
        _autoTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(450), DispatcherPriority.Background, async (_, _) =>
        {
            _autoTimer!.Stop();
            if (Target is { } slot && HasUnappliedChanges && EditsComplete)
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
        if (hp > 0 && hp < max && max == Pk.Stat_HPMax)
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
    public void Replace(PKM pk) => F.Set(() => Pk = pk);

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
    }

    private void Rebuild(Type? type = null)
    {
        type ??= Pk.GetType();
        if (Pk.GetType() != type)
            Pk = S.Sav.BlankPKM;
        _builtFor = type;
        _builtLanguage = Loc.Language;
        var selected = SelectedTab;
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
            var page = Ui.Scroll(content.Also(c => c.Margin = new Thickness(16, 4, 16, 18)));
            page.IsVisible = false;
            _pages[key] = page;
            _pageHost.Children.Add(page);
            _tabs.Items.Add(new TabStripItem { Content = Loc.T(tkey, label), Tag = key, FontSize = 12, Padding = new Thickness(2, 0) }.Id($"tab-{key}"));
        }
        _body.Content = Ui.G("*", "Auto,Auto,*,Auto", EntityHeader.Build(this).At(0), _tabs.Pad(14, 2, 14, 8).At(1), _pageHost.At(2), EntityHeader.BuildFooter(this).At(3));
        SelectTab(_pages.ContainsKey(selected) ? selected : "main");
        ShowTab();
    }

    /// <summary>Two-column row: label and field, used by every tab.</summary>
    public Control Row(string tkey, string label, Control field, Func<bool>? visible = null, string? tip = null) => F.Row(Loc.T("Main." + tkey, label), field, visible, tip);

    public static Control Group(string title, params IEnumerable<Control?> rows)
        => Ui.V(8, [Ui.Txt(title, "strong small muted").Pad(0, 8, 0, 0), .. rows]);

    public static Control Group(string title, Button action, params IEnumerable<Control?> rows) => GroupWith(title, action, rows);

    /// <summary>A group with any control, such as several buttons, beside its heading.</summary>
    public static Control GroupWith(string title, Control action, params IEnumerable<Control?> rows)
        => Ui.V(8, [Ui.Row("*,Auto", 8, Ui.Txt(title, "strong small muted"), action).Pad(0, 8, 0, 0), .. rows]);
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
