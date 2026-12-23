using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Hexify.Controls;

/// <summary>
/// "Fit to window": the interface grows with the window and pages use all of it. The window sets <see cref="OnProperty"/> once,
/// everything inside inherits it, and pages made with <see cref="Page{T}"/> drop their widest readable width while it is on.
/// </summary>
public static class Fit
{
    /// <summary>The window size at which nothing needs enlarging.</summary>
    private const double BaseWidth = 1600, BaseHeight = 950, Largest = 3;

    public static readonly AttachedProperty<bool> OnProperty = AvaloniaProperty.RegisterAttached<Layoutable, bool>("On", typeof(Fit), inherits: true);
    private static readonly AttachedProperty<double> CapProperty = AvaloniaProperty.RegisterAttached<Layoutable, double>("Cap", typeof(Fit), double.NaN);

    static Fit()
    {
        // Menus, drop-downs and tooltips are windows of their own: let them be as large as what they belong to.
        Popup.ChildProperty.Changed.AddClassHandler<Popup>((p, _) => p.InheritsTransform = true);
        OnProperty.Changed.AddClassHandler<Layoutable>((c, _) => Apply(c));
        CapProperty.Changed.AddClassHandler<Layoutable>((c, _) => Apply(c));
    }

    /// <summary>How much to enlarge the interface in a window of this size. Never less than 1: small windows reflow instead.</summary>
    public static double Factor(Size window) => Math.Clamp(Math.Floor(Math.Min(window.Width / BaseWidth, window.Height / BaseHeight) * 100) / 100, 1, Largest);

    /// <summary>The contents of a page: at most <paramref name="widest"/> wide on the left, or the whole width with "Fit to window".</summary>
    public static T Page<T>(T content, double widest) where T : Layoutable
    {
        content.SetValue(CapProperty, widest);
        return content;
    }

    private static void Apply(Layoutable c)
    {
        var cap = c.GetValue(CapProperty);
        if (double.IsNaN(cap))
            return;
        bool on = c.GetValue(OnProperty);
        c.MaxWidth = on ? double.PositiveInfinity : cap;
        c.HorizontalAlignment = on ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
    }
}
