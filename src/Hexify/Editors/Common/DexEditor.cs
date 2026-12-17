using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Editors.Common;

/// <summary>One line of a Pokédex. <see cref="Index"/> is whatever number the game uses for it.</summary>
public sealed record DexRow(int Index, ushort Species, byte Form, string Number, string Name);

/// <summary>Shared Pokédex page: searchable list with sprites on the left, the chosen Pokémon's flags on the right.</summary>
public abstract class DexEditor : SaveEditor
{
    private static int _index = -1;
    /// <summary>Options for the "mark many" actions, like holding Shift or Ctrl in PKHeX.</summary>
    protected static bool Shinies, EveryLanguage;

    private IReadOnlyList<DexRow> _rows = [], _shown = [];
    private readonly TextBox _search = new() { PlaceholderText = "Name or number" };
    private readonly Picker _filter = new() { Items = [new("Everyone", 0), new("Caught", 1), new("Not caught", 2), new("Seen, not caught", 3), new("Not seen", 4)], Value = 0 };

    protected abstract IReadOnlyList<DexRow> Rows();
    protected abstract bool Seen(DexRow r);
    protected abstract bool Caught(DexRow r);
    protected abstract Control Detail(Form f, DexRow r);
    /// <summary>"Mark many" menu.</summary>
    protected abstract IEnumerable<Control> Bulk();
    internal abstract void CompleteAll();

    internal void CompletePokedex()
    {
        // Separate earlier manual edits from the one-click undo step.
        S.FlushPage?.Invoke();
        bool changed = S.Edit("Complete Pokédex", CompleteAll);
        Dialogs.Toast(changed ? "Pokédex completed" : "Pokédex already complete", "book-open", changed ? "Undo" : null, S.History.UndoCurrent());
    }

    internal static bool Includes(SaveFile sav, ushort id) => sav switch
    {
        SAV7b => id <= 151 || id is 808 or 809,
        SAV8SWSH sw => sw.Zukan.DexLookup.ContainsKey(id),
        SAV8LA => PokedexSave8a.GetDexIndex(PokedexType8a.Hisui, id) != 0,
        SAV9SV sv => sv.Personal.IsSpeciesInGame(id) && sv.Zukan.GetDexIndex(id) is { Index: > 0 } entry && entry.Group <= sv.SaveRevision + 1,
        SAV9ZA za => za.Personal.IsSpeciesInGame(id),
        _ => true,
    };
    /// <summary>Settings for the whole Pokédex, shown above the list.</summary>
    protected virtual Control? Header() => null;
    /// <summary>Rows that count towards completion.</summary>
    protected virtual bool Counts(DexRow r) => r.Form == 0;

    protected static string NameOf(ushort species) => species < GameInfo.Strings.Species.Count ? GameInfo.Strings.Species[species] : $"#{species}";
    protected LanguageID Language => (LanguageID)Sav.Language;
    protected IReadOnlyList<DexRow> National(int max) => [.. Enumerable.Range(1, max).Select(i => new DexRow(i, (ushort)i, 0, i.ToString("000"), NameOf((ushort)i)))];

    public sealed override Control Build()
    {
        _rows = _shown = Rows();
        _search.TextChanged += (_, _) => Filter();
        _filter.Edited += v => { _filter.Value = v; Filter(); };

        var total = _rows.Count(Counts);
        var bar = new ProgressBar { Maximum = Math.Max(1, total), Height = 6, MinWidth = 120, CornerRadius = new CornerRadius(3) };
        F.Track(bar, b => { b.Value = _rows.Count(r => Counts(r) && Caught(r)); b.Classes.Set("started", b.Value > 0); });
        var counts = F.Label(() => { int c = _rows.Count(r => Counts(r) && Caught(r)), s = _rows.Count(r => Counts(r) && Seen(r)); return $"{c:N0} caught · {s:N0} seen · {total:N0} in all"; }, "num strong");
        var complete = Ui.Btn("Complete Pokédex", CompletePokedex, "sparkles", "primary").Id("dex-complete-all")
            .Tip("Mark every entry seen and caught, including supported forms, languages and completion flags. Undo restores your previous progress.");
        var progress = Ui.V(7, counts, bar);
        var actions = Ui.Wrap(8, complete,
            Sav.Generation < 8 ? Ui.MenuBtn("Mark many", "list-checks", Bulk, "small").Id("dex-bulk") : null);
        var top = Ui.Card(AdaptiveGrid.Create(340, 2, [progress, actions], 16), Header());

        var start = Math.Max(0, _rows.ToList().FindIndex(r => r.Index == _index));
        var list = Lists.MasterDetail(F, () => _shown, Label, (f, r) => Ui.V(14, Detail(f, r)), 300, double.NaN, Ui.V(6, _search, _filter).Pad(8), start, r => _index = r.Index);
        return Ui.G("*", "Auto,*", top.Pad(20, 4, 20, 14).At(0), list.Pad(20, 0, 8, 20).At(1));
    }

    private void Filter()
    {
        var q = Picker.Fold((_search.Text ?? "").Trim());
        bool Want(DexRow r) => _filter.Value switch { 1 => Caught(r), 2 => !Caught(r), 3 => Seen(r) && !Caught(r), 4 => !Seen(r), _ => true };
        _shown = q.Length == 0 && _filter.Value == 0 ? _rows : [.. _rows.Where(r => Want(r) && (q.Length == 0 || Picker.Fold(r.Name).Contains(q, StringComparison.Ordinal) || r.Number.TrimStart('0') == q.TrimStart('0')))];
        F.Refresh();
    }

    private Control Label(Form f, DexRow r)
    {
        var art = new SpriteView(SpriteArt.Of(r.Species, r.Form, 0, false, Sav.Context, 2), 36, 28) { Zoom = 1.8 };
        var mark = new Icon("circle-dot", 14);
        f.Track(art, a => a.Opacity = Seen(r) ? 1 : 0.3);
        f.Track(mark, m =>
        {
            bool caught = Caught(r), seen = Seen(r);
            m.IsVisible = seen;
            m.NameKey = caught ? "circle-check" : "eye";
            m.Res(Icon.ForegroundProperty, caught ? "Ok" : "Faint");
            m.Tip(caught ? "Caught" : "Seen");
        });
        return Ui.Row("Auto,40,*,Auto", 7, art, Ui.Txt(r.Number, "faint caption num"), Ui.Txt(r.Name).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis), mark);
    }

    // Pieces for the detail side

    /// <summary>Picture, name and the two quick buttons.</summary>
    protected Control Title(Form f, DexRow r, Action complete, Action clear, params IEnumerable<Control?> extra)
    {
        var pi = Sav.Personal.GetFormEntry(r.Species, r.Form);
        var types = Ui.Hz(4, Sprite.TypeWide(pi.Type1, Sav.Generation) is { } a ? Ui.Img(a, double.NaN, 18) : null, pi.Type2 != pi.Type1 && Sprite.TypeWide(pi.Type2, Sav.Generation) is { } b ? Ui.Img(b, double.NaN, 18) : null);
        return Ui.Row("Auto,*,Auto", 18, new SpriteView(SpriteArt.Of(r.Species, r.Form, 0, false, Sav.Context), 96, 80) { Zoom = 3 },
            Ui.V(6, Ui.Hz(8, Ui.Txt(r.Name, "h2"), Ui.Txt(r.Number, "faint num")), types, Ui.Hz(8, extra)).Mid(),
            Ui.Hz(6, Ui.Btn("Complete", () => f.Set(complete), "circle-check", "small").Id("dex-complete"), Ui.Btn("Clear", () => f.Set(clear), "x", "small").Id("dex-clear")).Top());
    }

    /// <summary>Seen and shown flags by gender and shininess (Generations 5 to 7).</summary>
    /// <param name="shown">Which picture the Pokédex shows. Only one can be on, and it must have been seen.</param>
    protected static Control GenderGrid(Form f, Func<int, bool> seen, Action<int, bool> setSeen, Func<int, bool> shown, Action<int, bool> setShown, bool male, bool female)
    {
        string[] names = ["Male", "Female", "Shiny male", "Shiny female"];
        if (male && !female) names = ["Normal", "", "Shiny", ""];
        void Show(int i, bool v)
        {
            for (int j = 0; j < 4; j++)
                if (shown(j) != (v && i == j)) setShown(j, v && i == j);
            if (v && !seen(i)) setSeen(i, true);
        }
        void See(int i, bool v)
        {
            setSeen(i, v);
            if (!Enumerable.Range(0, 4).Any(seen)) Show(i, false);
            else if (v && !Enumerable.Range(0, 4).Any(shown)) Show(i, true);
            else if (!v && shown(i)) Show(Enumerable.Range(0, 4).First(seen), true);
        }
        var g = Ui.G("130,Auto,Auto", "Auto,Auto,Auto,Auto,Auto", Ui.Txt("Seen", "muted small strong").At(0, 1), Ui.Txt("Shown in Pokédex", "muted small strong").At(0, 2));
        g.ColumnSpacing = 24; g.RowSpacing = 6;
        for (int i = 0; i < 4; i++)
        {
            if (!(i % 2 == 0 ? male : female))
                continue;
            var n = i;
            g.Children.Add(Ui.Txt(names[i]).At(i + 1));
            g.Children.Add(f.Check(null, () => seen(n), v => See(n, v)).Named($"{names[i]} seen").At(i + 1, 1));
            g.Children.Add(f.Check(null, () => shown(n), v => Show(n, v)).Named($"{names[i]} shown").At(i + 1, 2));
        }
        return Ui.Section("Seen", g);
    }

    public static readonly string[] LanguageNames7 = ["JPN", "ENG", "FRE", "ITA", "GER", "SPA", "KOR"];
    public static readonly string[] LanguageNames9 = [.. LanguageNames7, "CHS", "CHT"];

    protected static Control Languages(Form f, IReadOnlyList<string> names, Func<int, bool> get, Action<int, bool> set, Func<bool>? visible = null)
    {
        var all = Enumerable.Range(0, names.Count);
        var pills = Ui.Wrap(6, all.Select(i => (Control)f.Pill(names[i], () => get(i), v => set(i, v))));
        var card = Ui.Section("Pokédex entry languages", Ui.Btn("All", () => f.Set(() => { var v = !all.All(get); foreach (var i in all) set(i, v); }), null, "small"), pills);
        return visible is null ? card : f.When(card, visible);
    }

    /// <summary>Forms with any number of tick columns.</summary>
    protected Control Forms(Form f, ushort species, IReadOnlyList<(byte Form, string Name)> forms, params (string Title, bool Shiny, Func<byte, bool> Get, Action<byte, bool> Set)[] cols)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*," + string.Join(',', cols.Select(_ => "Auto"))), ColumnSpacing = 18, RowSpacing = 4 };
        g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int c = 0; c < cols.Length; c++)
            g.Children.Add(Ui.Txt(cols[c].Title, "muted small strong").Center().At(0, c + 2));
        for (int i = 0; i < forms.Count; i++)
        {
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var (form, name) = forms[i];
            g.Children.Add(new SpriteView(SpriteArt.Of(species, form, 0, false, Sav.Context, 2), 36, 28) { Zoom = 1.8 }.At(i + 1));
            g.Children.Add(Ui.Txt(name).At(i + 1, 1));
            for (int c = 0; c < cols.Length; c++)
            {
                var col = cols[c];
                g.Children.Add(f.Check(null, () => col.Get(form), v => col.Set(form, v)).Named($"{name} {col.Title}").Center().At(i + 1, c + 2));
            }
        }
        void All(bool v) => f.Set(() => { foreach (var col in cols.Where(c => c.Title.StartsWith("Seen", StringComparison.Ordinal))) foreach (var (form, _) in forms) if (col.Get(form) != v) col.Set(form, v); });
        return Ui.SectionWith("Forms", Ui.Hz(6, Ui.Btn("All", () => All(true), null, "small"), Ui.Btn("None", () => All(false), null, "small")), g);
    }

    protected IReadOnlyList<(byte Form, string Name)> FormNames(ushort species, int count)
    {
        var s = GameInfo.Strings;
        var names = FormConverter.GetFormList(species, s.types, s.forms, GameInfo.GenderSymbolUnicode, Sav.Context);
        return [.. Enumerable.Range(0, count).Select(i => ((byte)i, i < names.Length && names[i].Length != 0 ? names[i] : i == 0 ? "Normal" : $"Form {i}"))];
    }

    /// <summary>Menu entry that can be ticked and leaves the menu open.</summary>
    protected static MenuItem Option(string text, Func<bool> get, Action<bool> set)
    {
        var m = new MenuItem { Header = text, ToggleType = MenuItemToggleType.CheckBox, IsChecked = get(), StaysOpenOnClick = true };
        m.Click += (_, _) => set(m.IsChecked);
        return m;
    }
    protected static MenuItem ShinyOption => Option("Include shiny", () => Shinies, v => Shinies = v);
    protected static MenuItem LanguageOption => Option("In every language", () => EveryLanguage, v => EveryLanguage = v);
    protected MenuItem Mark(string text, Action change, string? icon = null) => Ui.Item(text, () => { Do(change); Dialogs.Toast(text, "check"); }, icon);
}
