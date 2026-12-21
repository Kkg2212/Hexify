using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Hexify.Theme;

/// <summary>The theme picture behind the window, darkened so that text on it stays readable. It shows through the sidebar
/// and at the top of the page; everything below the page title sits on solid colour (see Shell's page fade).</summary>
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
