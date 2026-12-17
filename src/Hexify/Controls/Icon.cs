using System.Collections.Frozen;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Platform;

namespace Hexify.Controls;

/// <summary>Draws one Lucide line icon in the inherited text colour.</summary>
public sealed class Icon : Control
{
    public static readonly StyledProperty<string> NameKeyProperty = AvaloniaProperty.Register<Icon, string>(nameof(NameKey), "");
    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<Icon, double>(nameof(Size), 16);
    public static readonly StyledProperty<double> StrokeProperty = AvaloniaProperty.Register<Icon, double>(nameof(Stroke));
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<Icon>();

    private static readonly Lazy<FrozenDictionary<string, string>> Paths = new(LoadPaths);
    private static readonly Dictionary<string, Geometry> Parsed = [];

    static Icon()
    {
        AffectsRender<Icon>(NameKeyProperty, SizeProperty, StrokeProperty, ForegroundProperty);
        AffectsMeasure<Icon>(SizeProperty);
    }

    public Icon() { }
    public Icon(string name, double size = 16) { NameKey = name; Size = size; }

    public string NameKey { get => GetValue(NameKeyProperty); set => SetValue(NameKeyProperty, value); }
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    /// <summary>Line width on the 24-unit drawing grid, or 0 to follow the size.</summary>
    public double Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    private static FrozenDictionary<string, string> LoadPaths()
    {
        using var s = AssetLoader.Open(new Uri("avares://Hexify/Assets/icons.txt"));
        using var r = new StreamReader(s);
        return r.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('|', 2)).ToFrozenDictionary(p => p[0], p => p[1]);
    }

    public static bool Exists(string name) => Paths.Value.ContainsKey(name);

    public static Geometry? Find(string name)
    {
        if (Parsed.TryGetValue(name, out var g))
            return g;
        if (!Paths.Value.TryGetValue(name, out var d))
            return null;
        return Parsed[name] = Geometry.Parse(d);
    }

    /// <summary>Draws an icon directly, for controls that paint themselves.</summary>
    public static void Draw(DrawingContext ctx, string name, Rect bounds, IBrush brush, double stroke = 2)
    {
        if (Find(name) is not { } g)
            return;
        var scale = bounds.Width / 24;
        using (ctx.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(bounds.X, bounds.Y)))
            ctx.DrawGeometry(null, new Pen(brush, stroke, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), g);
    }

    /// <summary>Line width in pixels grows slower than the icon, so small icons stay crisp beside medium-weight text and large ones stay light.</summary>
    private static double OpticalStroke(double size) => (1.25 + (size - 12) * 0.04) * 24 / size;

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    public override void Render(DrawingContext context)
    {
        if (Foreground is { } brush)
            Draw(context, NameKey, new Rect((Bounds.Width - Size) / 2, (Bounds.Height - Size) / 2, Size, Size), brush, Stroke > 0 ? Stroke : OpticalStroke(Size));
    }
}
