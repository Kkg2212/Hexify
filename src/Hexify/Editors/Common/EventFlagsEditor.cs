using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Editors.Common;

/// <summary>Story flags and values for the games that store them as a plain list (Generations 1 to 7).</summary>
/// <param name="extra">Pages shown before the flags, such as a friendlier view of the same data.</param>
public sealed class EventFlagsEditor<TSave, TWork>(TSave source, GameVersion version, Action? afterEdit = null, params (string Title, Func<Form, Control> Build)[] extra) : SaveEditor
    where TSave : class, IEventFlagArray, IEventWorkArray<TWork> where TWork : unmanaged, IEquatable<TWork>
{
    private static readonly Dictionary<string, int> Tabs = [];

    private static int ToInt(TWork v) => Convert.ToInt32(v);
    private static TWork FromInt(int v) => (TWork)Convert.ChangeType(v, typeof(TWork));
    private static int WorkMax => typeof(TWork) == typeof(byte) ? byte.MaxValue : ushort.MaxValue;

    private void Flag(int i, bool v) { source.SetEventFlag(i, v); afterEdit?.Invoke(); }
    private void Work(int i, int v) { source.SetWork(i, FromInt(v)); afterEdit?.Invoke(); }

    /// <summary>Names for the flags and values. Games nobody has documented get none, and are listed by number.</summary>
    private static EventLabelCollection LabelsFor(TSave source, GameVersion version)
    {
        try { return new EventWorkspace<TSave, TWork>(source, version).Labels; }
        catch (ArgumentOutOfRangeException) { return new EventLabelCollection("none", 0, 0); }
    }

    public override Control Build()
    {
        var labels = LabelsFor(source, version);
        var pages = new List<Control>(extra.Select(e => e.Build(F))) { Flags(labels), Values(labels), Compare() };
        var titles = extra.Select(e => e.Title).Concat(["Flags", "Values", "Compare two saves"]).ToList();
        var tabs = new TabStrip { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        foreach (var t in titles)
            tabs.Items.Add(new TabStripItem { Content = t, MinWidth = 110 });
        var host = new Panel();
        foreach (var p in pages)
            host.Children.Add(p);
        var key = string.Join('|', titles); // the last tab is remembered per kind of page
        void Show() { var tab = Tabs[key] = Math.Max(0, tabs.SelectedIndex); for (int i = 0; i < pages.Count; i++) pages[i].IsVisible = i == tab; }
        tabs.SelectedIndex = Math.Min(Tabs.GetValueOrDefault(key), pages.Count - 1);
        tabs.SelectionChanged += (_, _) => Show();
        Show();
        return Ui.G("*", "Auto,*", tabs.Pad(20, 4, 20, 14).At(0), host.Pad(20, 0, 20, 20).At(1));
    }

    private static Picker GroupFilter<T>(IEnumerable<T> items, Func<T, NamedEventType> type, Action<NamedEventType?> changed)
    {
        var groups = items.Select(type).Distinct().Order().ToList();
        var pick = new Picker { Items = [new("Every kind", -1), .. groups.Select(g => new ComboItem(Loc.Enum(g), (int)g))], Value = -1, Width = 190 };
        pick.Edited += v => changed(v < 0 ? null : (NamedEventType)v);
        return pick;
    }

    private Control Flags(EventLabelCollection labels)
    {
        var named = labels.Flag.ToDictionary(f => f.Index);
        NamedEventType? kind = null;
        bool unnamed = labels.Flag.Count == 0;
        IReadOnlyList<FlagItem> Items()
        {
            var list = labels.Flag.Where(f => kind is null || f.Type == kind).Select(f => new FlagItem(f.Index, f.Name, null, Mark.None, f.Index.ToString())).ToList();
            if (unnamed && kind is null)
                list.AddRange(Enumerable.Range(0, source.EventFlagCount).Where(i => !named.ContainsKey(i)).Select(i => new FlagItem(i, $"Flag {i}", null, Mark.None, i.ToString())));
            return list;
        }
        var items = Items();
        var group = GroupFilter(labels.Flag, f => f.Type, g => { kind = g; items = Items(); F.Refresh(); });
        var more = new Switch { Content = "Include unnamed", IsChecked = unnamed };
        more.IsCheckedChanged += (_, _) => { unnamed = more.IsChecked == true; items = Items(); F.Refresh(); };
        var list = Lists.Flags(F, () => items, source.GetEventFlag, Flag, double.NaN, group, more);
        return labels.Flag.Count != 0 ? list : Ui.G("*", "Auto,*", Ui.Txt("Nobody has documented this game's flags yet, so they are listed by number.", "warn wrap").Pad(0, 0, 0, 10).At(0), list.At(1));
    }

    private sealed record Entry(int Index, string Name, NamedEventType? Type, IReadOnlyList<NamedEventConst> Options);

    private Control Values(EventLabelCollection labels)
    {
        var named = labels.Work.Select(w => new Entry(w.Index, w.Name, w.Type, w.PredefinedValues)).ToList();
        var known = named.Select(n => n.Index).ToHashSet();
        var rest = Enumerable.Range(0, source.EventWorkCount).Where(i => !known.Contains(i)).Select(i => new Entry(i, $"Value {i}", null, [])).ToList();
        NamedEventType? kind = null;
        bool unnamed = named.Count == 0;
        var search = new TextBox { PlaceholderText = "Filter" };
        IReadOnlyList<Entry> shown = [];
        void Update()
        {
            var q = Picker.Fold(search.Text ?? "");
            IEnumerable<Entry> all = unnamed && kind is null ? [.. named, .. rest] : named;
            shown = [.. all.Where(e => (kind is null || e.Type == kind) && (q.Length == 0 || Picker.Fold(e.Name).Contains(q) || e.Index.ToString() == q))];
            F.Refresh();
        }
        search.TextChanged += (_, _) => Update();
        var more = new Switch { Content = "Include unnamed", IsChecked = unnamed };
        more.IsCheckedChanged += (_, _) => { unnamed = more.IsChecked == true; Update(); };
        Update();
        var bar = Ui.Row("*,Auto,Auto", 8, search, GroupFilter(labels.Work, w => w.Type, g => { kind = g; Update(); }), more);
        var table = Lists.Table<Entry>(F, () => shown, double.NaN,
            new("No.", "52", (_, e) => Ui.Txt(e.Index.ToString(), "faint num")),
            new("Name", "*", (_, e) => Ui.Txt(e.Name).Also(t => t.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis)),
            new("Meaning", "260", (f, e) => e.Options.Count(o => !o.IsCustom) == 0 ? Ui.Txt("", "faint")
                : f.Pick([.. e.Options.Select(o => new ComboItem(o.Name, o.Value))], () => e.Options.Any(o => !o.IsCustom && o.Value == ToInt(source.GetWork(e.Index))) ? ToInt(source.GetWork(e.Index)) : NamedEventConst.CustomMagicValue,
                    v => { if (v != NamedEventConst.CustomMagicValue) Work(e.Index, v); })),
            new("Value", "84", (f, e) => f.Num(() => ToInt(source.GetWork(e.Index)), v => Work(e.Index, v), 0, WorkMax).Cls("compact").Named(e.Name)));
        return Ui.G("*", "Auto,*", bar.Pad(0, 0, 0, 10).At(0), table.At(1));
    }

    private static Control Compare()
    {
        string? before = null, after = null;
        var result = Ui.V(12);
        var a = Ui.Txt("No file chosen", "muted"); var b = Ui.Txt("No file chosen", "muted");
        void Run()
        {
            result.Children.Clear();
            if (before is null || after is null)
                return;
            var diff = new EventBlockDiff<TSave, TWork>(before, after);
            if (diff.Message != EventWorkDiffCompatibility.Valid)
            {
                result.Children.Add(Ui.Txt(diff.Message.GetMessage(), "bad wrap"));
                return;
            }
            string List(IEnumerable<int> l) { var s = string.Join(", ", l.Select(z => $"{z:0000}")); return s.Length == 0 ? "None" : s; }
            void Part(string title, string text) => result.Children.Add(Ui.V(4, Ui.Row("*,Auto", 8, Ui.Txt(title, "strong"), Ui.Btn("Copy", () => Files.Copy(text, "Copied").Forget(), null, "small")), new SelectableTextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap }));
            Part("Flags turned on", List(diff.SetFlags));
            Part("Flags turned off", List(diff.ClearedFlags));
            Part("Values changed", diff.WorkDiff.Count == 0 ? "None" : string.Join('\n', diff.WorkDiff));
        }
        Control Chooser(string text, TextBlock shown, Action<string> set) => Ui.Row("Auto,*", 12, Ui.Btn(text, async () => { if (await Files.PickFile(text) is { } p) { set(p); shown.Text = p; Run(); } }, "folder-open"), shown);
        return Ui.Scroll(Ui.Card(Ui.Txt("Save in the game, do one thing, save again under another name, then compare the two files to find out what changed.", "muted wrap"),
            Chooser("Earlier save", a, p => before = p), Chooser("Later save", b, p => after = p), result));
    }
}
