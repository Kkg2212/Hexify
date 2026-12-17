using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Hexify.Controls;

/// <summary>Six-sided chart for the six stats. Two layers: base stats, and how well trained they are.</summary>
public sealed class HexChart : Control
{
    public double[] Base { get; set; } = new double[6];
    public double[] Trained { get; set; } = new double[6];
    public string[] Labels { get; set; } = ["HP", "Atk", "Def", "Spe", "SpD", "SpA"]; // clockwise from the top

    public HexChart() { Width = 168; Height = 150; }

    private IBrush Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Gray;

    private static Point At(Point c, double r, int i)
    {
        var a = Math.PI / 3 * i - Math.PI / 2;
        return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
    }

    private static StreamGeometry Shape(Point c, double r, double[] v)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        for (int i = 0; i < 6; i++)
        {
            var p = At(c, r * Math.Clamp(v[i], 0.04, 1), i);
            if (i == 0) ctx.BeginFigure(p, true); else ctx.LineTo(p);
        }
        ctx.EndFigure(true);
        return g;
    }

    public override void Render(DrawingContext g)
    {
        var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var r = Math.Min(Bounds.Width, Bounds.Height) / 2 - 17;
        double[] full = [1, 1, 1, 1, 1, 1];
        var line = new Pen(Brush("Line"), 1);
        g.DrawGeometry(Brush("Field"), line, Shape(c, r, full));
        for (int ring = 1; ring < 3; ring++)
            g.DrawGeometry(null, line, Shape(c, r * ring / 3, full));
        for (int i = 0; i < 6; i++)
            g.DrawLine(line, c, At(c, r, i));
        g.DrawGeometry(Brush("AccentSoft"), new Pen(Brush("Accent"), 2, lineJoin: PenLineJoin.Round), Shape(c, r, Base));
        g.DrawGeometry(null, new Pen(Brush("Ok"), 1.6, new DashStyle([3, 2.5], 0), lineJoin: PenLineJoin.Round), Shape(c, r, Trained));
        for (int i = 0; i < 6; i++)
        {
            var t = new FormattedText(Labels[i], System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), weight: FontWeight.Medium), 10.5, Brush("Muted"));
            var p = At(c, r + 10, i);
            g.DrawText(t, new Point(p.X - t.Width / 2 + (i is 1 or 2 ? 5 : i is 4 or 5 ? -5 : 0), p.Y - t.Height / 2));
        }
    }
}
