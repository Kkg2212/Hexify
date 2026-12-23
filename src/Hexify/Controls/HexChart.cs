using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Hexify.Theme;

namespace Hexify.Controls;

/// <summary>Six-sided chart for the six stats. Two layers: base stats, and how well trained they are.</summary>
public sealed class HexChart : Control
{
    public double[] Base { get; private set; } = new double[6];
    public double[] Trained { get; private set; } = new double[6];
    public string[] Labels { get; set; } = ["HP", "Atk", "Def", "Spe", "SpD", "SpA"]; // clockwise from the top

    /// <summary>How far the chart is on its way from the old values to the new ones.</summary>
    private static readonly StyledProperty<double> StepProperty = AvaloniaProperty.Register<HexChart, double>("Step", 1);
    private double[] _baseWas = new double[6], _trainedWas = new double[6];

    static HexChart() => AffectsRender<HexChart>(StepProperty);

    public HexChart()
    {
        Width = 168; Height = 150;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual(); // it looks its colours up while drawing
    }

    /// <summary>Changes the values. The shape grows or shrinks to them from where it is.</summary>
    public void Show(double[] stats, double[] trained)
    {
        if (stats.AsSpan().SequenceEqual(Base) && trained.AsSpan().SequenceEqual(Trained))
            return;
        bool animate = IsLoaded && IsEffectivelyVisible && Motion.Moves(MotionPart.Controls);
        (_baseWas, _trainedWas) = (Between(_baseWas, Base), Between(_trainedWas, Trained));
        (Base, Trained) = (stats, trained);
        Transitions = null;
        SetValue(StepProperty, animate ? 0 : 1);
        if (animate)
        {
            Transitions = [new DoubleTransition { Property = StepProperty, Duration = Motion.Time(260), Easing = Motion.Settle }];
            SetValue(StepProperty, 1);
        }
        InvalidateVisual();
    }

    private double[] Between(double[] was, double[] now)
    {
        var t = GetValue(StepProperty);
        return [.. was.Zip(now, (a, b) => a + (b - a) * t)];
    }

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
        g.DrawGeometry(Brush("AccentSoft"), new Pen(Brush("Accent"), 2, lineJoin: PenLineJoin.Round), Shape(c, r, Between(_baseWas, Base)));
        g.DrawGeometry(null, new Pen(Brush("Ok"), 1.6, new DashStyle([3, 2.5], 0), lineJoin: PenLineJoin.Round), Shape(c, r, Between(_trainedWas, Trained)));
        for (int i = 0; i < 6; i++)
        {
            var t = new FormattedText(Labels[i], System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), weight: FontWeight.Medium), 10.5, Brush("Muted"));
            var p = At(c, r + 10, i);
            g.DrawText(t, new Point(p.X - t.Width / 2 + (i is 1 or 2 ? 5 : i is 4 or 5 ? -5 : 0), p.Y - t.Height / 2));
        }
    }
}
