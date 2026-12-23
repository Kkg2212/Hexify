using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hexify.Services;

namespace Hexify.Theme;

/// <summary>The groups of animations that can be turned off on their own in Settings.</summary>
public enum MotionPart { Pages, Popups, Controls, Slots }

/// <summary>
/// Every animation in the app. Things that appear or slide run on the render thread, so they stay smooth while a page is
/// still being filled; hover and press changes are ordinary transitions, kept in resources that the templates point at.
/// <para>
/// The rules, the same everywhere: things arrive fast and settle gently, and leave a little quicker than they came, the way
/// they came. A new movement picks up where the last one was. What the keyboard opens only fades, and quickly, because it is
/// asked for again and again. With "reduce motion" on in the system, nothing travels and fades stay.
/// </para>
/// </summary>
public static class Motion
{
    private static AppearanceSettings A => Session.Current.Settings.Appearance;

    /// <summary>Starts at full speed and settles gently. A new one each time: an easing remembers its last step, and these run on two threads.</summary>
    public static Easing Settle => new SplineEasing(0.23, 1, 0.32, 1);
    /// <summary>For things that go from one place on screen to another.</summary>
    public static Easing Glide => new SplineEasing(0.2, 0, 0, 1);

    public static bool On(MotionPart part) => !A.ReduceMotion && part switch
    {
        MotionPart.Pages => A.AnimatePages,
        MotionPart.Popups => A.AnimatePopups,
        MotionPart.Controls => A.AnimateControls,
        _ => A.AnimateSlots,
    };

    /// <summary>The system asks apps for less motion: things fade but don't travel or grow.</summary>
    public static bool Calm { get; private set; }

    /// <summary>Whether things may travel or change size, not just fade.</summary>
    public static bool Moves(MotionPart part) => On(part) && !Calm;

    /// <summary>The last thing the user did was press a key.</summary>
    public static bool Keyboard { get; private set; }

    /// <summary>A length in milliseconds at the chosen speed.</summary>
    public static TimeSpan Time(double ms) => TimeSpan.FromMilliseconds(ms * A.AnimationSpeed switch { AnimationSpeed.Quick => 0.6, AnimationSpeed.Relaxed => 1.6, _ => 1 });

    /// <summary>How many entrances and exits have been started. For tests.</summary>
    public static int Started { get; private set; }

    private static bool _installed;
    private static (bool, bool, AnimationSpeed)? _shown;

    /// <summary>Updates the transitions the control templates use. Call after the settings change.</summary>
    public static void Apply(Application app)
    {
        Install();
        bool on = On(MotionPart.Controls), moves = Moves(MotionPart.Controls);
        var r = app.Resources;
        if (_shown == (on, moves, A.AnimationSpeed) && r.ContainsKey("MotionButton"))
            return;
        _shown = (on, moves, A.AnimationSpeed);
        r["MotionButton"] = Set(on, Fade(Border.BackgroundProperty, 110), Fade(Border.BorderBrushProperty, 110), moves ? Move(130, Settle) : null);
        r["MotionFill"] = Set(on, Fade(Border.BackgroundProperty, 140));
        r["MotionRow"] = Set(on, Fade(Border.BackgroundProperty, 70)); // the pointer crosses many rows on its way to one
        r["MotionEdge"] = Set(on, Fade(Border.BorderBrushProperty, 110));
        r["MotionThumb"] = Set(moves, Move(200, Glide), Size(Avalonia.Layout.Layoutable.WidthProperty, 200));
        r["MotionDim"] = Set(on, Size(Visual.OpacityProperty, 140));
        r["MotionMark"] = Set(on, Size(Visual.OpacityProperty, 110), moves ? Move(160, Settle) : null);
        r["MotionDot"] = Set(on, Fade(Avalonia.Controls.Shapes.Shape.FillProperty, 200));
        r["MotionValue"] = Set(moves, Size(RangeBase.ValueProperty, 240));
        r["PressScale"] = TransformOperations.Parse(moves ? "scale(0.97)" : "scale(1)");
        r["PressScaleWide"] = TransformOperations.Parse(moves ? "scale(0.988)" : "scale(1)"); // the same few pixels on a button as wide as a list
        r["MarkOff"] = TransformOperations.Parse(moves ? "scale(0.7)" : "scale(1)");
    }

    /// <summary>
    /// The set of transitions a part of a template uses, by its resource name. It is put on once the part is on screen, so a switch
    /// that is on, or a button that is off, is simply shown that way when a page opens instead of changing in front of the user.
    /// </summary>
    public static readonly AttachedProperty<string?> KindProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Kind", typeof(Motion));
    public static string? GetKind(Control c) => c.GetValue(KindProperty);
    public static void SetKind(Control c, string? value) => c.SetValue(KindProperty, value);

    static Motion() => KindProperty.Changed.AddClassHandler<Control>((c, e) =>
    {
        if (e.NewValue is not string) return;
        c.Loaded -= Ready;
        if (c.IsLoaded) Ready(c, null!);
        else c.Loaded += Ready;
    });

    private static void Ready(object? sender, RoutedEventArgs e)
    {
        var c = (Control)sender!;
        c.Loaded -= Ready;
        if (GetKind(c) is { } key) c[!Animatable.TransitionsProperty] = new DynamicResourceExtension(key);
    }

    private static Transitions Set(bool on, params ITransition?[] all)
    {
        var t = new Transitions();
        if (on) t.AddRange(all.OfType<ITransition>());
        return t;
    }

    private static BrushTransition Fade(AvaloniaProperty p, double ms) => new() { Property = p, Duration = Time(ms), Easing = Settle };
    private static TransformOperationsTransition Move(double ms, Easing ease) => new() { Property = Visual.RenderTransformProperty, Duration = Time(ms), Easing = ease };
    private static DoubleTransition Size(AvaloniaProperty p, double ms) => new() { Property = p, Duration = Time(ms), Easing = Settle };

    private static void Install()
    {
        if (_installed)
            return;
        _installed = true;
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>((_, _) => Keyboard = true, RoutingStrategies.Tunnel, true);
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((_, _) => Keyboard = false, RoutingStrategies.Tunnel, true);
        InputElement.PointerWheelChangedEvent.AddClassHandler<TopLevel>((_, _) => Keyboard = false, RoutingStrategies.Tunnel, true);
        // Menus, sub-menus, drop-downs, calendars and tooltips are all pop-ups: one place gives them all the same entrance.
        Popup.ChildProperty.Changed.AddClassHandler<Popup>((_, e) =>
        {
            if (e.OldValue is Control old) old.AttachedToVisualTree -= PopupShown;
            if (e.NewValue is Control now) now.AttachedToVisualTree += PopupShown;
        });
        SelectingItemsControl.SelectionChangedEvent.AddClassHandler<TabStrip>((t, e) => { if (ReferenceEquals(e.Source, t)) SlidePill(t, e); });
        Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((p, e) =>
        {
            if (e.NewValue is true) FromBelow(p);
            else if (p.Child is ToolTip) _tipClosed = Environment.TickCount64;
        });
    }

    /// <summary>Follows the system's own setting. Says whether it changed.</summary>
    public static bool Follow(bool calm)
    {
        if (Calm == calm)
            return false;
        Calm = calm;
        if (Application.Current is { } app)
            Apply(app);
        return true;
    }

    // Pop-ups

    private static long _tipClosed = -10_000;

    private static void PopupShown(object? sender, VisualTreeAttachmentEventArgs e)
    {
        var c = (Control)sender!;
        if (c is ToolTip)
        {
            // Moving from one button to the next, the following hints are simply there.
            if (Environment.TickCount64 - _tipClosed > 350) Enter(c, MotionPart.Popups, 0, 0, 110);
        }
        else if (Drops(c.Parent as Popup)) Enter(c, MotionPart.Popups, 0, -5, 150);
        else Enter(c, MotionPart.Popups, 0, 0, 90); // a menu under the pointer is already in its place
    }

    private static bool Drops(Popup? p) => p is not null && p.Placement != PlacementMode.Pointer && p.TemplatedParent is not MenuItem;

    /// <summary>A list that opened above its field, for lack of room below, comes up from it instead of down.</summary>
    private static void FromBelow(Popup p)
    {
        if (p.Child is not { } c || c is ToolTip || !Drops(p) || !Moves(MotionPart.Popups) || Keyboard || c.Bounds.Height <= 0 || TopLevel.GetTopLevel(c) is not PopupRoot)
            return;
        // Its lower edge meets the field. A window that doesn't know its place yet is taken to be below, where nearly all of them are.
        if ((p.PlacementTarget ?? p.FindLogicalAncestorOfType<Control>()) is { } target && target.IsAttachedToVisualTree()
            && Math.Abs(c.PointToScreen(new Point(0, c.Bounds.Height)).Y - target.PointToScreen(default).Y) <= 12 * (TopLevel.GetTopLevel(target)?.RenderScaling ?? 1))
            Start(c, 0, new Vector3D(0, 5, 0), 1, default, Time(150));
    }

    // Arriving and leaving

    /// <summary>What a control is doing right now.</summary>
    private sealed class Run { public long Until; public int Turn; public Action? Gone; public bool HitTest; }
    private static readonly ConditionalWeakTable<Control, Run> Runs = [];

    /// <summary>Whether a control is still arriving or leaving.</summary>
    public static bool Busy(Control c) => Runs.TryGetValue(c, out var r) && Environment.TickCount64 < r.Until;

    /// <summary>Fades a control in while it slides to its place from <paramref name="x"/>, <paramref name="y"/>. One that was on its way out turns around where it is.</summary>
    public static void Enter(Control c, MotionPart part, double x, double y, double ms = 220)
    {
        bool turns = Busy(c), left = Stay(c);
        if (!On(part))
        {
            if (left) Reset(c);
            return;
        }
        if (Keyboard && part != MotionPart.Slots) // slots move to show what changed, whichever way it was asked for
            (x, y, ms) = (0, 0, Math.Min(ms, 110));
        if (Calm) (x, y) = (0, 0);
        if (ElementComposition.GetElementVisual(c) is not null)
        {
            Start(c, turns ? null : 0, turns ? null : new Vector3D(x, y, 0), 1, default, Time(ms));
            return;
        }
        // Not on screen yet: start with its first frame, so it never shows at full strength before.
        void Attached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            c.AttachedToVisualTree -= Attached;
            Start(c, 0, new Vector3D(x, y, 0), 1, default, Time(ms));
        }
        c.AttachedToVisualTree += Attached;
    }

    /// <summary>Fades a control out towards <paramref name="x"/>, <paramref name="y"/>, then runs <paramref name="done"/>. Without animations that is at once.</summary>
    public static void Leave(Control c, MotionPart part, double x, double y, Action done, double ms = 130)
    {
        Stay(c);
        if (!On(part) || !c.IsEffectivelyVisible || ElementComposition.GetElementVisual(c) is null)
        {
            done();
            return;
        }
        if (Keyboard && part != MotionPart.Slots)
            (x, y, ms) = (0, 0, Math.Min(ms, 90));
        if (Calm) (x, y) = (0, 0);
        var run = Start(c, null, null, 0, new Vector3D(x, y, 0), Time(ms));
        (run.Gone, run.HitTest) = (done, c.IsHitTestVisible);
        c.IsHitTestVisible = false;
        int turn = run.Turn;
        DispatcherTimer.RunOnce(() =>
        {
            if (run.Turn != turn || run.Gone is null)
                return; // it came back meanwhile
            Stay(c);
            done();
            Reset(c);
        }, Time(ms));
    }

    /// <summary>Calls off a departure. Says whether there was one.</summary>
    private static bool Stay(Control c)
    {
        if (!Runs.TryGetValue(c, out var run) || run.Gone is null)
            return false;
        run.Gone = null;
        c.IsHitTestVisible = run.HitTest;
        return true;
    }

    /// <summary>Shows or hides a control that is part of a page, fading it in when that happens in front of the user.</summary>
    public static void Show(Control c, bool visible)
    {
        if (c.IsVisible == visible)
            return;
        c.IsVisible = visible;
        if (visible && c.IsLoaded && c.IsEffectivelyVisible && On(MotionPart.Controls) && c.Parent is not Control { IsLoaded: false })
            Enter(c, MotionPart.Controls, 0, 0, 160);
    }

    /// <summary>
    /// Changes what a control shows and lets the old look fade away over the new one, sliding by <paramref name="x"/>, <paramref name="y"/>.
    /// The old look is only a picture, so there is never a second set of controls on the page.
    /// </summary>
    public static void Swap(Control c, MotionPart part, Action change, double x = 0, double y = 0, double ms = 160)
    {
        var ghost = On(part) && !Busy(c) && c.IsEffectivelyVisible ? Picture(c) : null;
        change();
        if (ghost is null || c.GetVisualParent() is not { } host || AdornerLayer.GetAdornerLayer(host) is not { } layer)
        {
            (ghost?.Source as IDisposable)?.Dispose();
            return;
        }
        (ghost.HorizontalAlignment, ghost.VerticalAlignment) = (Avalonia.Layout.HorizontalAlignment.Left, Avalonia.Layout.VerticalAlignment.Top);
        ghost.Margin = new Thickness(c.Bounds.X, c.Bounds.Y, 0, 0);
        AdornerLayer.SetAdornedElement(ghost, host);
        layer.Children.Add(ghost);
        void Remove()
        {
            host.DetachedFromVisualTree -= Left;
            layer.Children.Remove(ghost);
            (ghost.Source as IDisposable)?.Dispose();
            ghost.Source = null;
        }
        void Left(object? sender, VisualTreeAttachmentEventArgs e) { Stay(ghost); Remove(); }
        host.DetachedFromVisualTree += Left;
        Leave(ghost, part, x, y, Remove, ms);
    }

    /// <summary>A picture of how a control looks now, the same size, that takes no input. Null when there is nothing to see.</summary>
    public static Image? Picture(Control c)
    {
        if (TopLevel.GetTopLevel(c) is not { } top || c.Bounds.Width < 1 || c.Bounds.Height < 1)
            return null;
        var scale = top.RenderScaling * (c.TransformToVisual(top)?.M11 ?? 1); // sharp when the interface is zoomed too
        var picture = new RenderTargetBitmap(PixelSize.FromSize(c.Bounds.Size, scale), new Vector(96 * scale, 96 * scale));
        picture.Render(c);
        return new Image { Source = new Shot(picture), Width = c.Bounds.Width, Height = c.Bounds.Height, Stretch = Stretch.Fill, IsHitTestVisible = false, Focusable = false };
    }

    /// <summary>Avalonia measures a bitmap in points but cuts it in pixels, which enlarges one made for a sharp screen. This one is all pixels.</summary>
    private sealed class Shot(RenderTargetBitmap bitmap) : IImage, IDisposable
    {
        public Size Size { get; } = new(bitmap.PixelSize.Width, bitmap.PixelSize.Height);
        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect) => context.DrawImage(bitmap, sourceRect, destRect);
        public void Dispose() => bitmap.Dispose();
    }

    // Tabs

    private sealed class Pill
    {
        public double From, To, Length;
        public long Since;
        /// <summary>Where the pill is on screen, also halfway.</summary>
        public double Now => Length <= 0 ? To : From + (To - From) * Glide.Ease(Math.Clamp((Environment.TickCount64 - Since) / Length, 0, 1));
    }

    private static readonly ConditionalWeakTable<TabStrip, Pill> Pills = [];

    /// <summary>Moves the raised pill from the tab that was selected to the one that is.</summary>
    private static void SlidePill(TabStrip t, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 0 || e.RemovedItems.Count == 0 || !t.IsLoaded
            || t.ContainerFromItem(e.AddedItems[0]!) is not { IsLoaded: true } now || t.ContainerFromItem(e.RemovedItems[0]!) is not { } old)
            return;
        var pill = Pills.GetOrCreateValue(t);
        double from = Environment.TickCount64 - pill.Since < pill.Length ? pill.Now : old.Bounds.X;
        pill.Length = 0;
        if (!Moves(MotionPart.Controls) || Keyboard || now.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "Pill") is not { } mark
            || ElementComposition.GetElementVisual(mark) is not { } visual)
            return;
        Started++;
        var time = Time(200);
        (pill.From, pill.To, pill.Since, pill.Length) = (from, now.Bounds.X, Environment.TickCount64, time.TotalMilliseconds);
        Slide(visual, new Vector3D(from - now.Bounds.X, 0, 0), default, time, Glide);
    }

    private static Run Start(Control c, float? fromOpacity, Vector3D? from, float toOpacity, Vector3D to, TimeSpan time)
    {
        var run = Runs.GetOrCreateValue(c);
        run.Turn++;
        if (ElementComposition.GetElementVisual(c) is not { } visual)
            return run;
        Started++;
        run.Until = Environment.TickCount64 + (long)time.TotalMilliseconds;
        var ease = Settle;
        var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
        fade.Duration = time;
        // Without a first key frame it carries on from what is on screen.
        if (fromOpacity is { } o) fade.InsertKeyFrame(0, o, ease);
        fade.InsertKeyFrame(1, toOpacity * (float)c.Opacity, ease);
        visual.StartAnimation("Opacity", fade);
        if (from != to)
            Slide(visual, from, to, time, ease);
        return run;
    }

    private static void Slide(CompositionVisual visual, Vector3D? from, Vector3D to, TimeSpan time, Easing ease)
    {
        var slide = visual.Compositor.CreateVector3DKeyFrameAnimation();
        slide.Duration = time;
        if (from is { } f) slide.InsertKeyFrame(0, f, ease);
        slide.InsertKeyFrame(1, to, ease);
        visual.StartAnimation("Translation", slide);
    }

    /// <summary>Back to normal after leaving. The render thread keeps an animation's last value until it is given another one.</summary>
    private static void Reset(Control c)
    {
        if (ElementComposition.GetElementVisual(c) is not { } visual)
            return;
        visual.Opacity = 0.5f;
        visual.Opacity = (float)c.Opacity;
        visual.Translation = new Vector3D(0, 1, 0);
        visual.Translation = default;
    }
}
