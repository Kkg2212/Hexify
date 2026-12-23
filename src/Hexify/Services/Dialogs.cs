using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hexify.Controls;
using Hexify.Theme;

namespace Hexify.Services;

/// <summary>In-window dialogs and toasts. The shell provides the layer they appear on.</summary>
public static class Dialogs
{
    public static Panel? Layer { get; set; }
    public static Panel? ToastLayer { get; set; }
    private static readonly LinkedList<Action> OpenDialogs = new();
    public static bool AnyOpen => OpenDialogs.Count != 0;
    /// <summary>Lets tests answer dialogs without clicking. Receives title and message, returns the button index (or null to show normally).</summary>
    public static Func<string, string, int?>? AutoAnswer { get; set; }

    public static void CloseTop()
    {
        if (OpenDialogs.Last is { Value: var close })
            close();
    }

    public static void CloseAll()
    {
        while (OpenDialogs.Last is { Value: var close })
            close();
    }

    /// <summary>Shows any content as a modal card. <paramref name="build"/> receives a function that closes the dialog with a result.</summary>
    public static Task<T?> Show<T>(Func<Action<T?>, Control> build, double width = 440)
    {
        var tcs = new TaskCompletionSource<T?>();
        if (Layer is not { } layer)
        {
            tcs.SetResult(default);
            return tcs.Task;
        }

        Grid root = null!;
        Border card = null!;
        LinkedListNode<Action> entry = null!;
        var previousFocus = TopLevel.GetTopLevel(layer)?.FocusManager?.GetFocusedElement();
        bool closed = false;
        void Close(T? result)
        {
            if (closed)
                return;
            closed = true;
            // It takes no more input while it fades out.
            root.AddHandler(InputElement.KeyDownEvent, (_, e) => e.Handled = true, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            AutomationProperties.SetAutomationId(card, null);
            Motion.Leave(card, MotionPart.Popups, 0, 8, () => { }, 140);
            Motion.Leave(root, MotionPart.Popups, 0, 0, () => layer.Children.Remove(root), 140);
            bool top = OpenDialogs.Last == entry;
            OpenDialogs.Remove(entry);
            if (top) previousFocus?.Focus();
            tcs.TrySetResult(result);
        }

        card = new Border
        {
            Width = width, MaxHeight = Math.Max(300, layer.Bounds.Height - 64), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(10), Padding = new Thickness(24), BorderThickness = new Thickness(1),
            Child = build(Close),
        }.Res(Border.BackgroundProperty, "DialogBg").Res(Border.BorderBrushProperty, "LineStrong").Res(Border.BoxShadowProperty, "ShadowPop").Cls("solid");
        AutomationProperties.SetAutomationId(card, "dialog");
        KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
        var scrim = new Border().Res(Border.BackgroundProperty, "Scrim");
        root = new Grid { Children = { scrim, card } };
        root.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape)
                return;
            e.Handled = true;
            Close(default);
        };
        entry = OpenDialogs.AddLast(() => Close(default));
        Motion.Enter(root, MotionPart.Popups, 0, 0, 160);
        Motion.Enter(card, MotionPart.Popups, 0, 12, 240);
        layer.Children.Add(root);
        Dispatcher.UIThread.Post(() =>
        {
            if (!closed && card.IsKeyboardFocusWithin is false)
                card.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled && c.IsTabStop)?.Focus();
        }, DispatcherPriority.Loaded);
        return tcs.Task;
    }

    /// <summary>A message with buttons. Returns the index of the pressed button, or -1 when dismissed.</summary>
    public static async Task<int> Ask(string title, string message, string[] buttons, int primary = 0, bool danger = false, string? details = null, string? icon = null)
    {
        if (AutoAnswer?.Invoke(title, message) is { } auto)
            return auto;
        var result = await Show<object>(close =>
        {
            var row = Ui.Hz(8).Right();
            for (int i = buttons.Length - 1; i >= 0; i--) // primary action on the right, as on macOS
            {
                var index = i;
                var b = Ui.Btn(buttons[i], () => close(index), null, i == primary ? "primary" : "").Id($"dialog-{i}");
                if (i == primary)
                {
                    b.IsDefault = true;
                    if (danger)
                        b.Cls("destructive");
                }
                row.Children.Add(b);
            }
            Control? body = string.IsNullOrWhiteSpace(message) ? null : new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 19 }.Res(TextBlock.ForegroundProperty, "Muted");
            Control? extra = details is null ? null : new Border
            {
                Padding = new Thickness(10), MaxHeight = 220,
                Child = Ui.Scroll(new SelectableTextBlock { Text = details, TextWrapping = TextWrapping.Wrap, FontSize = 12 }.Also(t => t.Classes.Add("mono"))),
            }.Cls("inset");
            var head = Ui.Hz(10, icon is null ? null : Ui.Ico(icon, 20).Res(Icon.ForegroundProperty, danger ? "Bad" : "Muted"), Ui.Txt(title, "h2 wrap"));
            return Ui.V(14, head, body is null ? null : new ScrollViewer { Content = body, MaxHeight = 320 }, extra, row.Pad(0, 4, 0, 0));
        });
        return result is int n ? n : -1;
    }

    public static Task Alert(string title, string message = "", string? details = null) => Ask(title, message, ["OK"], details: details);
    public static Task Error(string title, string message = "", string? details = null) => Ask(title, message, ["OK"], danger: true, details: details, icon: "triangle-alert");
    public static async Task<bool> Confirm(string title, string message = "", string ok = "Continue", string cancel = "Cancel", bool danger = false)
        => await Ask(title, message, [ok, cancel], danger: danger, icon: danger ? "triangle-alert" : null) == 0;

    /// <summary>Lets the user choose one entry of a list. Returns -1 when cancelled.</summary>
    public static async Task<int> Pick(string title, string message, IReadOnlyList<string> options, int selected = 0)
    {
        if (AutoAnswer?.Invoke(title, message) is { } auto)
            return auto;
        var result = await Show<object>(close =>
        {
            var list = new ListBox { ItemsSource = options, SelectedIndex = selected, MaxHeight = 320 };
            list.DoubleTapped += (_, _) => close(list.SelectedIndex);
            var ok = Ui.Btn("Choose", () => close(list.SelectedIndex), null, "primary"); ok.IsDefault = true;
            return Ui.V(14, Ui.Txt(title, "h2 wrap"), Ui.Txt(message, "muted wrap"), new Border { Child = list }.Cls("inset"), Ui.Hz(8, Ui.Btn("Cancel", () => close(null)), ok).Right());
        });
        return result is int n ? n : -1;
    }

    public static async Task<string?> Input(string title, string message, string initial = "", bool multiline = false)
    {
        return await Show<string>(close =>
        {
            var box = new TextBox { Text = initial };
            if (multiline) { box.Cls("area mono"); box.Height = 220; }
            var ok = Ui.Btn("OK", () => close(box.Text ?? ""), null, "primary"); ok.IsDefault = !multiline;
            Dispatcher.UIThread.Post(() => { box.Focus(); box.SelectAll(); }, DispatcherPriority.Background);
            return Ui.V(14, Ui.Txt(title, "h2 wrap"), message.Length == 0 ? null : Ui.Txt(message, "muted wrap"), box, Ui.Hz(8, Ui.Btn("Cancel", () => close(null)), ok).Right());
        });
    }

    /// <summary>A titled sheet for larger editors; closes with Done or Escape.</summary>
    public static Task Sheet(string title, Control content, double width = 720, string? icon = null, params Control[] actions)
        => Show<object>(close =>
        {
            var done = Ui.Btn("Done", () => close(null), null, "primary").Id("sheet-done");
            var head = Ui.Row("Auto,*,Auto", 10, icon is null ? Ui.Hz(0) : Ui.Ico(icon, 19).Res(Icon.ForegroundProperty, "AccentText"), Ui.Txt(title, "h2"), Ui.IconBtn("x", "Close", () => close(null)));
            var foot = Ui.Row("*,Auto", 8, Ui.Hz(8, actions), done);
            return Ui.G("*", "Auto,*,Auto", head.At(0), content.Also(c => c.Margin = new Thickness(0, 16)).At(1), foot.At(2));
        }, width);

    /// <summary>A short confirmation at the bottom of the window, optionally with one action such as Undo.</summary>
    public static void Toast(string text, string icon = "check", string? action = null, Action? onAction = null, bool bad = false)
    {
        LastToast = text;
        if (ToastLayer is not { } layer)
            return;
        Border toast = null!;
        bool gone = false;
        // Longer messages stay longer, and none leaves while someone is on it.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds((action is null ? 3.2 : 6) + Math.Max(0, text.Length - 60) * 0.03) };
        void Dismiss()
        {
            if (gone)
                return;
            gone = true;
            timer.Stop();
            Motion.Leave(toast, MotionPart.Popups, 0, 8, () => layer.Children.Remove(toast), 150);
        }
        timer.Tick += (_, _) =>
        {
            if (toast.IsPointerOver || toast.IsKeyboardFocusWithin) timer.Interval = TimeSpan.FromSeconds(1.5);
            else Dismiss();
        };
        toast = new Border
        {
            CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 9, action is null ? 14 : 6, 9), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 640,
            Child = Ui.Row("Auto,*,Auto", 9, Ui.Ico(icon, 16).Res(Icon.ForegroundProperty, bad ? "Bad" : "Ok"), Ui.Txt(text, "wrap"), action is null ? null : Ui.Btn(action, () => { if (gone) return; Dismiss(); onAction?.Invoke(); }, null, "link")),
        }.Res(Border.BackgroundProperty, "Raised").Res(Border.BorderBrushProperty, "LineStrong").Res(Border.BoxShadowProperty, "ShadowPop");
        // An old Undo link would act on the newest change, not its own message.
        bool replaces = _toast is not null && layer.Children.Count != 0;
        ClearToast();
        _toast = Dismiss;
        // The next message takes the place of the last one; only the first comes up from the edge.
        Motion.Enter(toast, MotionPart.Popups, 0, replaces ? 0 : 14, 220);
        layer.Children.Add(toast);
        timer.Start();
    }

    private static Action? _toast;

    /// <summary>Takes away the message on screen, for example because its Undo would no longer undo what it says.</summary>
    public static void ClearToast()
    {
        _toast?.Invoke();
        _toast = null;
    }

    public static string? LastToast { get; private set; }
}
