using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Theme;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Editors;

/// <summary>A save tool such as Trainer Info or the Bag. Fields write straight into the open save.</summary>
public abstract class SaveEditor
{
    protected static Session S => Session.Current;
    public SaveFile Sav { get; } = Session.Current.Sav;
    public Form F { get; } = new();

    /// <summary>Builds the page. Called again after undo, so read everything from the save here.</summary>
    public abstract Control Build();
    public virtual IEnumerable<Control> Actions => [];

    /// <summary>Runs a button's change and refreshes every field.</summary>
    protected void Do(Action change) => F.Set(change);

    /// <summary>Common page layout: cards in columns that don't stretch too wide to read, unless the page should fit the window.</summary>
    protected static Control Page(params IEnumerable<Control?> cards) => Ui.Scroll(Fit.Page(Ui.V(16, cards).Pad(24, 8, 24, 32), 1640));
}

public abstract class SaveEditor<T> : SaveEditor where T : class
{
    /// <summary>The save as the type this tool works on.</summary>
    protected T Data => (T)(object)Sav;
}

/// <summary>One entry of the tools list.</summary>
public sealed record ToolInfo(string Id, string Title, string Icon, string Group, string About, Func<SaveFile, bool> Available, Func<SaveEditor> Create, string? TitleKey = null)
{
    public string DisplayTitle => TitleKey is null ? Title : Loc.T(TitleKey, Title);
}

/// <summary>Hosts a save tool and records everything done on the page as one undo step.</summary>
public sealed class ToolPage : AppPage
{
    private static Session S => Session.Current;
    private readonly ToolInfo _info;
    private SaveEditor _editor = null!;
    private SaveSnapshot _before = null!;
    private bool _edited, _flushing;
    private readonly Button _revert;

    internal bool HasPendingEdits => _edited && ReferenceEquals(_editor.Sav, S.Sav);
    public override string Title => _info.DisplayTitle;
    public override bool ShowsEntity => false;

    public ToolPage(ToolInfo info)
    {
        _info = info;
        this.Cls("tool");
        FontSize = 15;
        _revert = Ui.Btn("Revert page", Revert, "rotate-ccw", "small").Id("tool-revert");
        Rebuild();
        AttachedToVisualTree += (_, _) =>
        {
            S.Reloaded += OnReloaded;
            S.SlotsChanged += OnSlotsChanged;
            S.FlushPage = Flush;
        };
        DetachedFromVisualTree += (_, _) =>
        {
            S.Reloaded -= OnReloaded;
            S.SlotsChanged -= OnSlotsChanged;
            if (S.FlushPage == Flush) S.FlushPage = null;
        };
    }

    public override IEnumerable<Control> Actions => [_revert, .. _editor.Actions];

    private void Rebuild()
    {
        _before = S.History.Capture();
        _edited = false;
        _revert.IsVisible = false;
        _editor = _info.Create();
        _editor.F.Edited += OnEdited;
        try { Content = _editor.Build(); }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or OverflowException or InvalidCastException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            // Values a damaged or hacked save holds can stop a page from being built; the rest of Hexify carries on.
            Errors.Report(ex, show: false);
            Content = Ui.Empty("triangle-alert", "This page can't open with this save", $"Part of the save holds values the game wouldn't write ({ex.Message}). The details are in errors.log.");
        }
        RaiseHeaderChanged();
    }

    private void OnEdited()
    {
        _edited = true;
        Motion.Show(_revert, true);
        S.Touch();
    }

    /// <summary>Turns this page's edits so far into one undo step.</summary>
    private void Flush()
    {
        // Opening another file replaces the session save before navigation detaches this page.
        if (!HasPendingEdits || _flushing)
            return;
        _flushing = true;
        _edited = false;
        _revert.IsVisible = false;
        if (_before.Differs(S.Sav))
        {
            var after = SaveSnapshot.Take(S.Sav, _before);
            S.History.PushSnapshot(Title, _before, after);
            _before = after;
        }
        _flushing = false;
    }

    private void Revert()
    {
        _before.RestoreTo(S.Sav);
        Rebuild();
        S.ReloadAll();
        Dialogs.Toast("Restored this page", "rotate-ccw");
    }

    // A Pokémon can be applied (or undone) while this tool is open. Rebase Revert and
    // the next page edit on the new slot data, so neither can undo a separate action.
    private void OnSlotsChanged(IReadOnlyList<ISlotInfo> slots, SlotTouchType type) => Rebuild();

    private void OnReloaded()
    {
        if (_flushing)
            return;
        // Whatever reloaded the save, edits made here so far stay one undo step.
        Flush();
        Rebuild();
    }

    public override void Leaving()
    {
        Flush();
        base.Leaving();
    }
}
