using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hexify.Controls;

namespace Hexify.Theme;

/// <summary>The theme picture behind the whole window, darkened so that text on it stays readable.</summary>
public sealed class BackdropView : Control
{
    private BackdropImages? _images;

    public BackdropView()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public BackdropImages? Images
    {
        get => _images;
        set { _images = value; InvalidateVisual(); }
    }

    /// <summary>Where the picture lies, in this control's coordinates: it covers the window and keeps its focus point in view.</summary>
    public Rect Placement => _images is { } i ? Place(Bounds.Size, i.Sharp.PixelSize, i.Focus) : default;

    public static Rect Place(Size area, PixelSize image, Point focus)
    {
        if (image.Width <= 0 || image.Height <= 0 || area.Width <= 0 || area.Height <= 0)
            return default;
        double s = Math.Max(area.Width / image.Width, area.Height / image.Height);
        double w = image.Width * s, h = image.Height * s;
        return new Rect((area.Width - w) * focus.X, (area.Height - h) * focus.Y, w, h);
    }

    public override void Render(DrawingContext g)
    {
        if (_images is not { } i)
            return;
        var area = new Rect(Bounds.Size);
        using (g.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            g.DrawImage(i.Sharp, new Rect(0, 0, i.Sharp.PixelSize.Width, i.Sharp.PixelSize.Height), Placement);
        g.FillRectangle(new SolidColorBrush(Color.FromArgb((byte)Math.Round(i.Dim * 255), 0, 0, 0)), area);
        // A little more shade at the top, where the page title sits on the picture.
        var top = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(0x59, 0, 0, 0), 0), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1) },
        };
        g.FillRectangle(top, new Rect(0, 0, area.Width, Math.Min(area.Height, 150)));
    }
}

/// <summary>
/// Frosted glass. Sections, panels and sheets get class "glass" and a brush of the blurred picture (see Styles.axaml); panes
/// (the sidebar and the Pokémon editor) get it as their background. Each brush is lined up with the picture behind the
/// window after every layout pass and scroll, so the glass shows what lies behind it.
/// </summary>
public static class Glass
{
    public static readonly AttachedProperty<IBrush?> BrushProperty = AvaloniaProperty.RegisterAttached<Control, IBrush?>("Brush", typeof(Glass));
    public static IBrush? GetBrush(Control c) => c.GetValue(BrushProperty);
    public static void SetBrush(Control c, IBrush? value) => c.SetValue(BrushProperty, value);

    /// <summary>The colour token a pane uses when there is no glass.</summary>
    private static readonly AttachedProperty<string?> PaneProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Pane", typeof(Glass));

    private sealed record Entry(ImageBrush Brush, bool Pane);

    private static readonly Dictionary<Control, Entry> Live = new(ReferenceEqualityComparer.Instance);
    private static BackdropView? _host;
    private static BackdropImages? _images;
    private static bool _installed;

    /// <summary>How many controls show glass now. For tests.</summary>
    public static int Count => Live.Count;
    public static bool Active => _images?.Card is not null;
    internal static bool Tracks(Control c) => Live.ContainsKey(c);

    /// <summary>Marks a border as a pane: it shows the heavier glass, and <paramref name="token"/> again when there is none.</summary>
    public static T Pane<T>(T border, string token) where T : Border
    {
        border.SetValue(PaneProperty, token);
        return border;
    }

    /// <summary>Starts watching for cards as they appear.</summary>
    public static void Install()
    {
        if (_installed)
            return;
        _installed = true;
        Control.LoadedEvent.AddClassHandler<Border>((c, _) => Attach(c));
        Control.LoadedEvent.AddClassHandler<Button>((c, _) => Attach(c));
        Control.UnloadedEvent.AddClassHandler<Border>((c, _) => Release(c));
        Control.UnloadedEvent.AddClassHandler<Button>((c, _) => Release(c));
        // Sliding and other transform animations move cards without a layout pass.
        Visual.RenderTransformProperty.Changed.AddClassHandler<Visual>((_, _) => Queue());
    }

    private static bool _queued;

    /// <summary>Lines the glass up once the current changes are done, at most once per frame.</summary>
    private static void Queue()
    {
        if (_queued || Live.Count == 0)
            return;
        _queued = true;
        Dispatcher.UIThread.Post(() => { _queued = false; Align(); }, DispatcherPriority.Render);
    }

    /// <summary>Shows a theme behind <paramref name="host"/>'s window, or none. The caller owns the images.</summary>
    public static void Show(BackdropView host, BackdropImages? images)
    {
        Install();
        if (_host is not null && !ReferenceEquals(_host, host))
            Leave(_host);
        _host = host;
        _images = images;
        host.Images = images;
        foreach (var c in Live.Keys.ToList())
            Release(c);
        if (Active && TopLevel.GetTopLevel(host) is { } root)
        {
            foreach (var c in root.GetVisualDescendants().OfType<Control>().ToList())
                Attach(c);
        }
        Align();
    }

    /// <summary>Stops using a window that is closing.</summary>
    public static void Leave(BackdropView host)
    {
        if (!ReferenceEquals(_host, host))
            return;
        foreach (var c in Live.Keys.ToList())
            Release(c);
        host.Images = null;
        _host = null;
        _images = null;
    }

    private static void Attach(Control c)
    {
        if (!Active || _host is null || Live.ContainsKey(c))
            return;
        bool pane = c.GetValue(PaneProperty) is not null;
        if (!pane && !(c is Border && (c.Classes.Contains("card") || c.Classes.Contains("panel") || c.Classes.Contains("sheet"))))
            return;
        if (!ReferenceEquals(TopLevel.GetTopLevel(c), TopLevel.GetTopLevel(_host)) || !pane && InSolid(c))
            return;
        var brush = new ImageBrush(pane ? _images!.Pane : _images!.Card) { Stretch = Stretch.Fill };
        Live[c] = new Entry(brush, pane);
        if (pane)
            ((Border)c).Background = brush;
        else
        {
            SetBrush(c, brush);
            c.Classes.Add("glass");
        }
        Align(c, brush, _host.Placement);
    }

    // Dialogs stay solid: glass inside them would show the page through the dialog.
    private static bool InSolid(Control c) => c.GetVisualAncestors().Any(a => a is StyledElement s && s.Classes.Contains("solid"));

    private static void Release(Control c)
    {
        if (!Live.Remove(c, out var e))
            return;
        if (e.Pane)
            ((Border)c).Res(Border.BackgroundProperty, c.GetValue(PaneProperty)!);
        else
        {
            c.Classes.Remove("glass");
            c.ClearValue(BrushProperty);
        }
    }

    /// <summary>Lines every glass brush up with the picture. Runs after layout and scrolling.</summary>
    public static void Align()
    {
        if (_host is null || Live.Count == 0)
            return;
        var place = _host.Placement;
        foreach (var (c, e) in Live)
            Align(c, e.Brush, place);
    }

    private static void Align(Control c, ImageBrush brush, Rect place)
    {
        if (_host is null || c.TransformToVisual(_host) is not { } m || !m.TryInvert(out var inverse))
            return;
        var rect = new RelativeRect(place.TransformToAABB(inverse), RelativeUnit.Absolute);
        if (brush.DestinationRect != rect)
            brush.DestinationRect = rect;
    }
}
