using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Hexify.Services;
using Hexify.Sprites;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Controls;

/// <summary>Adds selection, drag and drop, the context menu and hover cards to slots.</summary>
public static class SlotHost
{
    private static readonly DataFormat<SlotView> SlotFormat = DataFormat.CreateInProcessFormat<SlotView>("hexify.slot");
    private static PointerPressedEventArgs? _press;
    private static Point _pressAt;
    private static bool _dragging;
    /// <summary>A Pokémon is being dragged out of a slot.</summary>
    public static bool Dragging => _dragging;

    private static readonly KeyModifiers Command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    public static SlotView Attach(SlotView v)
    {
        v.PointerPressed += OnPressed;
        v.PointerMoved += OnMoved;
        v.PointerReleased += OnReleased;
        v.KeyDown += OnKey;
        DragDrop.SetAllowDrop(v, !v.ReadOnly);
        DragDrop.AddDragOverHandler(v, OnDragOver);
        DragDrop.AddDragLeaveHandler(v, (s, _) => ((SlotView)s!).IsDropTarget = false);
        DragDrop.AddDropHandler(v, OnDrop);
        ToolTip.SetTip(v, "");
        ToolTip.SetPlacement(v, PlacementMode.RightEdgeAlignedTop);
        ToolTip.SetBetweenShowDelay(v, 100); // the card takes some work, so it isn't made for every slot the pointer passes
        ToolTip.AddToolTipOpeningHandler(v, OnTipOpening);
        return v;
    }

    private static void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        var v = (SlotView)sender!;
        v.Focus();
        var p = e.GetCurrentPoint(v);
        if (p.Properties.IsRightButtonPressed || (p.Properties.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Control)))
        {
            ShowMenu(v);
            e.Handled = true;
            return;
        }
        if (!p.Properties.IsLeftButtonPressed)
            return;
        _press = e;
        _pressAt = p.Position;
    }

    private static async void OnMoved(object? sender, PointerEventArgs e)
    {
        var v = (SlotView)sender!;
        if (_press is not { } press || _dragging || v.IsEmpty || v.Slot is null)
            return;
        var threshold = Math.Max(5, Session.Current.Settings.Advanced.DragStartThreshold);
        var d = e.GetPosition(v) - _pressAt;
        if (Math.Abs(d.X) < threshold && Math.Abs(d.Y) < threshold)
            return;
        _press = null;
        _dragging = true;
        v.IsDragged = true;
        ToolTip.SetIsOpen(v, false);
        try
        {
            var data = new DataTransfer();
            data.Add(DataTransferItem.Create(SlotFormat, v));
            if (TopLevel.GetTopLevel(v)?.StorageProvider is { } storage)
            {
                var path = SlotActions.ExportTemp(v.Entity!, e.KeyModifiers.HasFlag(KeyModifiers.Control));
                if (await storage.TryGetFileFromPathAsync(new Uri(path)) is { } file)
                    data.Add(DataTransferItem.CreateFile(file));
            }
            await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Copy | DragDropEffects.Move);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Dialogs.Toast($"Drag failed: {ex.Message}", "triangle-alert", bad: true);
        }
        finally { _dragging = v.IsDragged = false; }
    }

    private static async void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        var v = (SlotView)sender!;
        if (_press is null || v.Slot is null || e.InitialPressMouseButton != MouseButton.Left)
            return;
        _press = null;
        if (!new Rect(v.Bounds.Size).Contains(e.GetPosition(v)))
            return;
        await Click(v, e.KeyModifiers);
    }

    /// <summary>Click opens, Shift+click writes the editor's Pokémon here, Alt/Option+click deletes.</summary>
    public static Task Click(SlotView v, KeyModifiers keys) => keys switch
    {
        KeyModifiers.Shift when !v.ReadOnly => SlotActions.Set(v.Slot!),
        KeyModifiers.Alt when !v.ReadOnly => SlotActions.Delete(v.Slot!),
        _ => SlotActions.View(v.Slot!),
    };

    private static async void OnKey(object? sender, KeyEventArgs e)
    {
        var v = (SlotView)sender!;
        if (v.Slot is null)
            return;
        switch (e.Key)
        {
            case Key.C when e.KeyModifiers == Command && !v.IsEmpty:
                e.Handled = true;
                SlotActions.Copy(v.Entity!);
                break;
            case Key.V when e.KeyModifiers == Command && !v.ReadOnly:
                e.Handled = true;
                await SlotActions.Paste(v.Slot);
                break;
            case Key.Enter or Key.Space: e.Handled = true; await Click(v, e.KeyModifiers); break;
            case Key.Delete or Key.Back when !v.ReadOnly: e.Handled = true; await SlotActions.Delete(v.Slot); break;
            case Key.Apps: e.Handled = true; ShowMenu(v); break;
            case Key.Left or Key.Right or Key.Up or Key.Down when v.Parent is Panel p: e.Handled = Navigate(p, v, e.Key); break;
        }
    }

    private static bool Navigate(Panel p, SlotView v, Key key)
    {
        var i = p.Children.IndexOf(v);
        var columns = p is SlotGrid g ? g.Columns : 1;
        var next = key switch { Key.Left => i - 1, Key.Right => i + 1, Key.Up => i - columns, _ => i + columns };
        if (next < 0 || next >= p.Children.Count)
            return false;
        return p.Children[next].Focus(NavigationMethod.Directional);
    }

    private static void OnDragOver(object? sender, DragEventArgs e)
    {
        var v = (SlotView)sender!;
        bool internalDrag = e.DataTransfer.Contains(SlotFormat);
        bool ok = v.Slot is not null && (internalDrag || e.DataTransfer.Contains(DataFormat.File)) && v.Slot.CanWriteTo(Session.Current.Sav);
        e.DragEffects = !ok ? DragDropEffects.None : internalDrag && !e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? DragDropEffects.Move : DragDropEffects.Copy;
        v.IsDropTarget = ok;
        e.Handled = true;
    }

    private static async void OnDrop(object? sender, DragEventArgs e)
    {
        var v = (SlotView)sender!;
        v.IsDropTarget = false;
        e.Handled = true;
        if (v.Slot is null)
            return;
        if (e.DataTransfer.TryGetValue(SlotFormat) is { Slot: { } from })
            await SlotActions.Drop(from, v.Slot, e.KeyModifiers);
        else if (Files.LocalPaths(e.DataTransfer.TryGetFiles()) is { Count: > 0 } paths)
            await SlotActions.DropFiles(paths, v.Slot, e.KeyModifiers);
    }

    public static void ShowMenu(SlotView v)
    {
        if (v.Slot is not { } slot)
            return;
        bool write = !v.ReadOnly && slot.CanWriteTo(Session.Current.Sav);
        bool full = !v.IsEmpty;
        var items = new List<Control>();
        if (full)
        {
            items.Add(Ui.Item(write ? "Open in editor" : "View details", () => SlotActions.View(slot).Forget(), write ? "pencil" : "eye"));
            items.Add(Ui.Item("Copy Pokémon", () => SlotActions.Copy(v.Entity!), "copy", new KeyGesture(Key.C, Command)));
        }
        else if (write)
            items.Add(Ui.Item("Add Pokémon", () => SlotActions.View(slot).Forget(), "plus"));
        if (write)
        {
            items.Add(Ui.Item("Paste Pokémon", () => SlotActions.Paste(slot).Forget(), "clipboard-paste", new KeyGesture(Key.V, Command), SlotActions.CanPaste));
            items.Add(Ui.Item("Put editor Pokémon here", () => SlotActions.Set(slot).Forget(), "log-in", new KeyGesture(Key.Enter, KeyModifiers.Shift)));
            items.Add(Ui.Item("Put here without automatic fixes", () => SlotActions.Set(slot, true).Forget(), "binary"));
        }
        if (full)
        {
            items.Add(Ui.Sep());
            items.Add(Ui.Item("View notes", () => LegalityView.ShowReport(v.Entity!, slot.Type).Forget(), "info"));
            items.Add(Ui.Item("Copy as Showdown set", () => Files.CopyShowdown([v.Entity!]).Forget(), "clipboard-copy"));
            items.Add(Ui.Item("Show QR code", () => QrView.Show(v.Entity!).Forget(), "qr-code"));
            items.Add(Ui.Item("Save as file…", () => Files.SavePokemon(v.Entity!).Forget(), "file-down"));
        }
        if (full && write)
        {
            items.Add(Ui.Sep());
            items.Add(Ui.Item("Remove", () => SlotActions.Delete(slot).Forget(), "trash-2", new KeyGesture(Key.Delete)));
        }
        if (items.Count != 0)
            Ui.OpenMenu(v, items, PlacementMode.Pointer);
    }

    private static void OnTipOpening(object? sender, CancelRoutedEventArgs e)
    {
        var v = (SlotView)sender!;
        if (v.IsEmpty && !_dragging && !v.ReadOnly && v.Slot?.CanWriteTo(Session.Current.Sav) == true)
        {
            ToolTip.SetTip(v, $"Add Pokémon to {Session.Current.Describe(v.Slot)}");
            return;
        }
        if (_dragging || v.IsEmpty || v.Entity is null || v.IsBroken || !Session.Current.Settings.Hover.HoverSlotShowPreview)
        {
            e.Cancel = true;
            return;
        }
        ToolTip.SetTip(v, PreviewCard.Build(v.Entity, v.Slot?.Type ?? StorageSlotType.None));
        if (Session.Current.Settings.Hover.HoverSlotPlayCry)
            Cries.Play(v.Entity);
    }
}

/// <summary>Lays slots out in columns with the sprite aspect ratio, growing to fill the width.</summary>
public sealed class SlotGrid : Panel
{
    public int Columns { get; set; } = 6;
    public double Gap { get; set; } = 6;
    public double Aspect { get; set; } = 1.16;
    public double MaxSlotWidth { get; set; } = 118;
    public double MaxGridHeight { get; set; } = double.PositiveInfinity;
    /// <summary>With "Fit to window", slots take the whole width and stay as tall as <see cref="MaxSlotWidth"/> makes them.</summary>
    public bool Wide { get; set; }

    static SlotGrid() => AffectsMeasure<SlotGrid>(Fit.OnProperty);

    private Size Cell(double width)
    {
        var rows = Math.Max(1, (Children.Count + Columns - 1) / Columns);
        bool fit = GetValue(Fit.OnProperty);
        var share = (width - Gap * (Columns - 1)) / Columns;
        if (fit && Wide)
            return new Size(Math.Max(16, Math.Floor(share)), Math.Round(Math.Max(16, Math.Min(MaxSlotWidth, share)) / Aspect));
        // A box that knows how much height there is grows into it.
        var w = fit && double.IsFinite(MaxGridHeight) ? share : Math.Min(MaxSlotWidth, share);
        if (double.IsFinite(MaxGridHeight))
            w = Math.Min(w, (MaxGridHeight - Gap * (rows - 1)) / rows * Aspect);
        w = Math.Max(16, Math.Floor(w));
        return new Size(w, Math.Round(w / Aspect));
    }

    protected override Size MeasureOverride(Size available)
    {
        var cell = Cell(double.IsFinite(available.Width) ? available.Width : MaxSlotWidth * Columns + Gap * (Columns - 1));
        foreach (var c in Children)
            c.Measure(cell);
        var rows = (Children.Count + Columns - 1) / Columns;
        return new Size(cell.Width * Columns + Gap * (Columns - 1), Math.Max(0, cell.Height * rows + Gap * (rows - 1)));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var cell = Cell(final.Width);
        for (int i = 0; i < Children.Count; i++)
            Children[i].Arrange(new Rect((i % Columns) * (cell.Width + Gap), (i / Columns) * (cell.Height + Gap), cell.Width, cell.Height));
        return final;
    }
}
