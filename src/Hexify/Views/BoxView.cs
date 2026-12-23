using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using Hexify.Theme;
using PKHeX.Core;

namespace Hexify.Views;

/// <summary>One box: a grid of slots on its wallpaper. Also used for the party and loose slots.</summary>
public sealed class BoxView : UserControl
{
    private static Session S => Session.Current;
    private readonly SlotGrid _grid;
    private readonly Border _frame;
    private readonly bool _compact;
    private CancellationTokenSource? _checks;

    public int Box { get; private set; } = -1;
    public IReadOnlyList<SlotView> Slots => _grid.Children.OfType<SlotView>().ToList();

    public BoxView(bool compact = false)
    {
        _compact = compact;
        _grid = new SlotGrid { Gap = compact ? 2 : 7, MaxSlotWidth = compact ? 46 : 124 };
        _frame = new Border { Padding = new Thickness(compact ? 4 : 11), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(compact ? 8 : 12), ClipToBounds = true, Child = _grid, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top }.Res(Border.BorderBrushProperty, "Outline");
        Content = _frame;
        DetachedFromVisualTree += (_, _) => _checks?.Cancel();
    }

    public double MaxGridHeight { set { _grid.MaxGridHeight = Math.Max(120, value - (_frame.Padding.Top + _frame.BorderThickness.Top) * 2); _grid.InvalidateMeasure(); } }

    public void ShowBox(int box)
    {
        Box = box;
        var sav = S.Sav;
        var count = sav.BoxSlotCount;
        _grid.Columns = Math.Max(1, count / 5);
        Fill(Enumerable.Range(0, count).Where(i => box * count + i < sav.SlotCount).Select(i => ((ISlotInfo)new SlotInfoBox(box, i, sav), (string?)null)).ToList(), true);
        _frame.Background = new ImageBrush(Wallpaper.Get(sav, box)) { Stretch = Stretch.Fill };
    }

    /// <param name="wide">With "Fit to window", the slots share the whole width.</param>
    public void ShowSlots(IReadOnlyList<(ISlotInfo Slot, string? Caption)> slots, int columns, double maxSlot = 124, bool wide = false)
    {
        _grid.Wide = wide;
        _grid.Columns = columns;
        _grid.MaxSlotWidth = maxSlot;
        _frame.Padding = _frame.BorderThickness = new Thickness(0);
        _frame.ClipToBounds = false;
        _frame.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        Fill(slots, false);
    }

    private void Fill(IReadOnlyList<(ISlotInfo Slot, string? Caption)> slots, bool wallpaper)
    {
        while (_grid.Children.Count > slots.Count)
            _grid.Children.RemoveAt(_grid.Children.Count - 1);
        while (_grid.Children.Count < slots.Count)
            _grid.Children.Add(SlotHost.Attach(new SlotView { OnWallpaper = wallpaper, Compact = _compact }));
        for (int i = 0; i < slots.Count; i++)
        {
            var v = (SlotView)_grid.Children[i];
            v.Caption = slots[i].Caption;
            v.Load(slots[i].Slot, S.Sav);
        }
        UpdateSelection();
        CheckLegality();
    }

    /// <summary>Refreshes only the slots that changed. The party shifts as a whole, so reload it completely.</summary>
    public void ReloadSlots(IReadOnlyList<ISlotInfo> changed)
    {
        bool party = changed.Any(c => c is SlotInfoParty);
        var views = Slots.Where(v => v.Slot is { } s && (changed.Any(s.Equals) || changed.Any(c => SameBox(c, s)) || party && s is SlotInfoParty)).ToList();
        if (views.Count == 0)
            return;
        void Load(SlotView v) => v.Load(v.Slot!, S.Sav);
        if (_compact)
            views.ForEach(Load);
        else if (views.Count > 8) // sorted, cleared or filled: the box changes as a whole
            Motion.Swap(this, MotionPart.Slots, () => views.ForEach(Load));
        else
        {
            foreach (var v in views)
            {
                int before = v.Entity?.Species ?? 0, now = v.Slot!.Read(S.Sav).Species;
                if (now == before) { Load(v); continue; } // edited where it is
                // Whoever leaves fades away where they were, and whoever arrives drops in.
                if (before == 0) Load(v);
                else Motion.Swap(v, MotionPart.Slots, () => Load(v));
                if (now != 0) Motion.Enter(v, MotionPart.Slots, 0, -6, 200);
            }
        }
        UpdateSelection();
        CheckLegality();
    }

    private static bool SameBox(ISlotInfo a, ISlotInfo b) => a is SlotInfoBox x && b is SlotInfoBox y && x.Box == y.Box && x.Slot == y.Slot;

    public void UpdateSelection()
    {
        var target = SlotActions.Editor?.Target;
        foreach (var v in Slots)
            v.IsSelected = target is not null && v.Slot is { } s && (s.Equals(target) || SameBox(s, target));
    }

    /// <summary>Checks every Pokémon shown, off the UI thread, and marks the illegal ones as results arrive.</summary>
    private void CheckLegality()
    {
        _checks?.Cancel();
        if (Session.HaX || !S.Settings.Display.FlagIllegal && S.Settings.Sprite.ShowEncounterColorPKM == StripeMode.None)
            return;
        var work = Slots.Where(v => !v.IsEmpty && !v.IsBroken && v.Slot is not SlotInfoMisc { HideLegality: true }).Select(v => (View: v, Pk: v.Entity!)).ToList();
        if (work.Count == 0)
            return;
        var cts = _checks = new CancellationTokenSource();
        var sav = S.Sav;
        Pending = Task.Run(() => Parallel.ForEach(work, new ParallelOptions { MaxDegreeOfParallelism = 4 }, item =>
        {
            if (cts.IsCancellationRequested)
                return;
            var (legal, tint) = item.View.Analyze(sav);
            Dispatcher.UIThread.Post(() => { if (!cts.IsCancellationRequested) item.View.ApplyLegality(item.Pk, legal, tint); });
        }));
    }

    /// <summary>The running legality pass; tests wait for it.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;
}
