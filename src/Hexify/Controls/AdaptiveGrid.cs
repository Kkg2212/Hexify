using Avalonia;
using Avalonia.Controls;

namespace Hexify.Controls;

/// <summary>Reflow cards at their readable width without rebuilding fields or losing focus.</summary>
public sealed class AdaptiveGrid(double minimum, int maxColumns, double gap = 12, bool balance = false, bool even = false, bool aligned = false) : Panel
{
    /// <param name="balance">Puts each card in the shortest column.</param>
    /// <param name="even">Gives all cards in a row the height of the tallest one.</param>
    /// <param name="aligned">Keeps empty columns, so several grids under each other line up.</param>
    public static AdaptiveGrid Create(double minimum, int maxColumns, IEnumerable<Control?> children, double gap = 12, bool balance = false, bool even = false, bool aligned = false)
    {
        var panel = new AdaptiveGrid(minimum, maxColumns, gap, balance, even, aligned);
        foreach (var child in children.OfType<Control>()) panel.Children.Add(child);
        return panel;
    }

    private double Layout(double width, bool measure)
    {
        if (Children.Count == 0) return 0;
        int columns = Math.Clamp((int)((width + gap) / (minimum + gap)), 1, aligned ? maxColumns : Math.Min(maxColumns, Children.Count));
        var cell = Math.Max(0, (width - gap * (columns - 1)) / columns);
        var heights = new double[columns];
        var shown = Children.Where(c => c.IsVisible).ToList();
        int i = 0;
        foreach (var child in shown)
        {
            int row = i / columns;
            int column = balance ? Array.IndexOf(heights, heights.Min()) : i++ % columns;
            if (column == 0 && !balance) Array.Fill(heights, heights.Max());
            if (measure) child.Measure(new Size(cell, double.PositiveInfinity));
            else child.Arrange(new Rect(column * (cell + gap), heights[column], cell, even && !balance ? shown.Skip(row * columns).Take(columns).Max(c => c.DesiredSize.Height) : child.DesiredSize.Height));
            heights[column] += child.DesiredSize.Height + gap;
        }
        return Math.Max(0, heights.Max() - gap);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : minimum;
        return new Size(width, Layout(width, true));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Layout(finalSize.Width, false);
        return finalSize;
    }
}
