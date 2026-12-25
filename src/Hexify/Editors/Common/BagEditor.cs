using Avalonia;
using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Editors.Common;

/// <summary>Every bag pocket. Changes are written to the save as they are made.</summary>
public sealed class BagEditor : SaveEditor
{
    private PlayerBag _bag = null!;
    private string[] _names = [];
    private Form _pocketForm = new();
    private static int _pocket; // stay on the same pocket after undo
    private readonly TextBox _search = new() { PlaceholderText = "Filter items", Width = 200, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
    private bool HasNew => _bag.Pouches[0].Items.FirstOrDefault() is IItemNewFlag;
    /// <summary>Scarlet/Violet and Z-A give every item a fixed place, so the item itself can't be swapped.</summary>
    private bool Fixed => Sav is SAV9SV or SAV9ZA;

    private InventoryPouch Pouch => _bag.Pouches[_pocket];

    public override IEnumerable<Control> Actions => [_search];

    public override Control Build()
    {
        _bag = Sav.Inventory;
        _names = [.. GameInfo.Strings.GetItemStrings(Sav.Context, Sav.Version)];
        for (int i = 0; i < _names.Length; i++)
        {
            if (string.IsNullOrEmpty(_names[i]))
                _names[i] = $"(Item #{i:000})";
        }
        _pocket = Math.Clamp(_pocket, 0, _bag.Pouches.Count - 1);

        var host = new ContentControl { HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Stretch };
        F.OnRefresh(() => _pocketForm.Refresh());
        var tabs = Ui.V(5, Ui.Txt("Pockets", "h3").Pad(10, 4, 0, 8));
        for (int i = 0; i < _bag.Pouches.Count; i++)
        {
            var index = i;
            var pouch = _bag.Pouches[i];
            var count = F.Label(() => pouch.Items.Count(Used).ToString(), "muted strong num");
            var b = new Button { Content = Ui.Row("Auto,*,Auto", 10, Ui.Img(Sprite.Program(Picture(pouch.Type), 2), 24, 24), Ui.Txt(Name(pouch.Type)), count) }.Cls("nav").Named(Name(pouch.Type)).Id($"pocket-{pouch.Type}");
            b.MinHeight = 44;
            b.Click += (_, _) => { if (_pocket != index) Theme.Motion.Enter(host, Theme.MotionPart.Pages, 0, 6, 160); _pocket = index; host.Content = Pocket(); F.Refresh(); };
            F.Track(b, x => x.Classes.Set("active", _pocket == index));
            tabs.Children.Add(b);
        }
        _search.TextChanged += (_, _) => F.Refresh();
        host.Content = Pocket();
        var pockets = new Border { Child = Ui.Scroll(tabs), Width = 202, Padding = new Thickness(8) }.Cls("panel").Top();
        return Ui.G("Auto,*", "*", pockets.At(0, 0), host.Pad(16, 0, 0, 0).At(0, 1)).Pad(24, 8, 24, 24);
    }

    private static bool Used(InventoryItem i) => i.Index != 0 && i.Count != 0;
    private static string Name(InventoryType t) => Loc.Enum(t) switch { "TMHMs" or "TMH Ms" => "TMs and HMs", "PC Items" => "PC items", var n => n };

    private static string Picture(InventoryType type) => type switch
    {
        InventoryType.Items => "bag_items", InventoryType.KeyItems => "bag_key", InventoryType.TMHMs => "bag_tech", InventoryType.Medicine => "bag_medicine", InventoryType.Berries => "bag_berries",
        InventoryType.Balls => "bag_balls", InventoryType.BattleItems => "bag_battle", InventoryType.MailItems => "bag_mail", InventoryType.PCItems => "bag_pcitems", InventoryType.FreeSpace => "bag_free",
        InventoryType.ZCrystals => "bag_z", InventoryType.Candy => "bag_candy", InventoryType.Treasure => "bag_treasure", InventoryType.Ingredients => "bag_ingredient", InventoryType.MegaStones => "bag_mega", _ => "bag_items",
    };

    /// <summary>Puts the working copy of the bag into the save.</summary>
    private void Store()
    {
        if (!HasNew) // these games expect no gaps between items
        {
            foreach (var p in _bag.Pouches)
            {
                var used = p.Items.Where(Used).ToArray();
                for (int i = 0; i < p.Items.Length; i++)
                    p.Items[i] = i < used.Length ? used[i] : p.GetEmpty();
            }
        }
        _bag.CopyTo(Sav);
    }

    private int Limit(InventoryPouch p, int item)
    {
        int count = int.MaxValue;
        _bag.IsQuantitySane(p.Type, item, ref count, HasNew, Session.HaX);
        return count == int.MaxValue ? p.MaxCount : Math.Max(count, 0);
    }

    private Control Pocket()
    {
        var pouch = Pouch;
        var form = _pocketForm = new Form();
        form.Edited += () => Do(() => { });
        IReadOnlyList<int> Rows()
        {
            var q = Picker.Fold(_search.Text ?? "");
            var rows = Enumerable.Range(0, pouch.Items.Length).Where(i => Fixed ? pouch.Items[i].Index != 0 : Used(pouch.Items[i]));
            if (q.Length != 0)
                rows = rows.Where(i => Picker.Fold(NameOf(pouch.Items[i].Index)).Contains(q));
            return [.. Fixed ? rows.OrderBy(i => NameOf(pouch.Items[i].Index), StringComparer.CurrentCulture) : rows];
        }

        var first = pouch.Items.FirstOrDefault();
        ComboItem[] choices = Session.HaX ? [.. _names.Select((n, i) => new ComboItem(n, i)).Skip(1)] : [.. pouch.GetAllItems().ToArray().Where(i => i < _names.Length).Select(i => new ComboItem(_names[i], i)).OrderBy(i => i.Text, StringComparer.CurrentCulture)];
        var cols = new List<Col<int>>
        {
            new("Item", "*", (f, i) => Fixed
                ? Ui.Row("Auto,*", 9, Ui.Img(Icon(pouch.Items[i].Index), 30, 30), Ui.Txt(NameOf(pouch.Items[i].Index)).Also(t => t.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis))
                : Ui.Row("*,Auto", 6, f.Pick(choices, () => pouch.Items[i].Index, v => { Change(pouch, i, v, Math.Max(1, pouch.Items[i].Count)); Store(); }, Icon),
                    f.When(Ui.Ico("info", 16).Tip("Usually stored in another pocket."), () => pouch.Items[i].Index != 0 && !pouch.CanContain((ushort)pouch.Items[i].Index)))),
            new("Count", "82", (f, i) => f.Num(() => pouch.Items[i].Count, v => { if (v == 0 && !Fixed) pouch.Items[i] = pouch.GetEmpty(); else pouch.Items[i].Count = Math.Min(v, Limit(pouch, pouch.Items[i].Index)); Store(); }, 0, Session.HaX ? ushort.MaxValue : Math.Max(pouch.MaxCount, 1), 80).Cls("compact").Mid().Named($"{NameOf(pouch.Items[i].Index)} count").Also(b => b.KeepWhenEmpty = true)),
        };
        void Flag(string name, Func<InventoryItem, bool> get, Action<InventoryItem, bool> set)
            => cols.Add(new(name, "70", (f, i) => f.Check(null, () => get(pouch.Items[i]), v => { set(pouch.Items[i], v); Store(); }).Named(name)));
        if (first is IItemFavorite) Flag("Favorite", i => ((IItemFavorite)i).IsFavorite, (i, v) => ((IItemFavorite)i).IsFavorite = v);
        if (first is IItemNewFlag) Flag("New", i => ((IItemNewFlag)i).IsNew, (i, v) => ((IItemNewFlag)i).IsNew = v);
        if (first is IItemFreeSpace) Flag("Free space", i => ((IItemFreeSpace)i).IsFreeSpace, (i, v) => ((IItemFreeSpace)i).IsFreeSpace = v);
        if (first is IItemFreeSpaceIndex) cols.Add(new("Order", "80", (f, i) => f.Num(() => (decimal)((IItemFreeSpaceIndex)pouch.Items[i]).FreeSpaceIndex, v => { ((IItemFreeSpaceIndex)pouch.Items[i]).FreeSpaceIndex = (uint)v; Store(); }, 0, uint.MaxValue, 72).Cls("compact")));
        if (first is IItemNewShopFlag) Flag("Shop", i => ((IItemNewShopFlag)i).IsNewShop, (i, v) => ((IItemNewShopFlag)i).IsNewShop = v);
        if (first is IItemHeldFlag) Flag("Held", i => ((IItemHeldFlag)i).IsHeld, (i, v) => ((IItemHeldFlag)i).IsHeld = v);
        if (!Fixed)
            cols.Add(new("", "34", (_, i) => Ui.IconBtn("x", "Remove", () => Do(() => { pouch.Items[i] = pouch.GetEmpty(); Store(); }), "ghost small")));

        var add = new Picker { Placeholder = "Add an item", Value = int.MinValue, Items = choices, IconOf = Icon, Width = 240, DropWidth = 300 }.Named("Add an item").Id("bag-add");
        var addCount = new NumberBox { Min = 1, Max = Math.Max(1, pouch.MaxCount), Value = 1, Width = 72 }.Named("How many");
        add.Edited += v =>
        {
            add.Value = int.MinValue; // ready for the next one
            var i = Array.FindIndex(pouch.Items, x => x.Index == v);
            if (i >= 0 && Used(pouch.Items[i]))
            {
                int had = pouch.Items[i].Count, now = Math.Max(had, Math.Min(had + (int)addCount.Value, Limit(pouch, v)));
                if (now == had) { Dialogs.Toast($"You can't carry more {NameOf(v)} than the {had:N0} you have", "info"); return; }
                Do(() => { pouch.Items[i].Count = now; Store(); });
                Dialogs.Toast($"Added {now - had:N0} {NameOf(v)}, {now:N0} in total", "plus");
                return;
            }
            if (i < 0) i = Array.FindIndex(pouch.Items, x => !Used(x));
            if (i < 0) { Dialogs.Toast("This pocket is full", "info", bad: true); return; }
            Do(() => { Change(pouch, i, v, (int)addCount.Value); Store(); });
            Dialogs.Toast($"Added {NameOf(v)}", "plus");
        };
        var used = form.Label(() => $"{pouch.Items.Count(Used):N0} / {pouch.Items.Length:N0} slots   ·   {pouch.Items.Where(Used).Sum(i => (long)i.Count):N0} items", "muted num");
        var heading = Ui.Row("Auto,*,Auto", 12, Ui.Img(Sprite.Program(Picture(pouch.Type), 2), 38, 38),
            Ui.V(3, Ui.Txt(Name(pouch.Type), "h2"), used),
            Ui.Hz(6, Ui.MenuBtn("Give all", "list-checks", () => GiveMenu(pouch)).Id("bag-give"),
                Ui.MenuBtn("Sort", "arrow-down-up", () => SortMenu(pouch))));
        var actions = Fixed ? null : Ui.Row("*,Auto,Auto", 10, add.Also(p => p.Width = double.NaN), Ui.Txt("Quantity", "muted"), addCount);
        var table = InventoryTable(form, Rows, cols);
        return Ui.G("*", "Auto,*", Ui.Card(heading, actions).Pad(0, 0, 0, 12).At(0), table.At(1));
    }

    // Include the layout in the row identity so even a one-item pocket reflows
    // when resized, without discarding focused fields on every pixel of a drag.
    private readonly record struct InventoryRow(int Columns, int A, int B, int C, int D);

    private Control InventoryTable(Form form, Func<IReadOnlyList<int>> rows, List<Col<int>> cols)
    {
        var widths = string.Join(',', cols.Select(c => c.Width));
        int columns = 1;
        string layout = "*";
        Grid Head() => Ui.Row(widths, 8, cols.Select(c => Ui.Txt(c.Header, "muted small strong")));
        var header = new ContentControl { Content = Head(), HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        var empty = Ui.Txt("", "muted wrap").Center().Top().Pad(12, 32);
        IReadOnlyList<InventoryRow> Lines()
        {
            var items = rows();
            empty.IsVisible = items.Count == 0;
            empty.Text = string.IsNullOrWhiteSpace(_search.Text) ? "This pocket is empty. Choose an item above to add it." : "No items match your filter.";
            var lines = new List<InventoryRow>();
            for (int i = 0; i < items.Count; i += columns)
            {
                int At(int n) => n < columns && i + n < items.Count ? items[i + n] : -1;
                lines.Add(new(columns, items[i], At(1), At(2), At(3)));
            }
            return lines;
        }
        Control? Cell(Form f, int i) => i < 0 ? null : Ui.Row(widths, 8, cols.Select(c => c.Cell(f, i))).Also(g => g.MinHeight = 44);
        var list = Lists.Virtual(form, Lines, (f, line) =>
            Ui.Row(layout, 24, Cell(f, line.A), Cell(f, line.B), Cell(f, line.C), Cell(f, line.D)));
        var table = new Border { Child = Ui.G("*", "Auto,Auto,*", header.Pad(2, 0, 14, 10).At(0), Ui.Line().At(1),
            new Panel { Children = { list, empty } }.Pad(2, 6, 0, 0).At(2)) }.Cls("card");
        double minColumn = 240 + cols.Skip(1).Sum(c => int.Parse(c.Width) + 8);
        table.SizeChanged += (_, _) =>
        {
            int next = Math.Clamp((int)((table.Bounds.Width - 22) / (minColumn + 24)), 1, 4);
            if (next == columns) return;
            columns = next;
            layout = string.Join(",", Enumerable.Repeat("*", columns));
            header.Content = Ui.Row(layout, 24, Enumerable.Range(0, columns).Select(_ => Head()));
            form.Refresh();
        };
        return table;
    }

    private string NameOf(int item) => (uint)item < (uint)_names.Length ? _names[item] : $"(Item #{item})";
    private Avalonia.Media.IImage? Icon(int item) => item <= 0 ? null : Sprite.Item(ItemConverter.GetItemDisplay(item, Sav.Context), Sav.Context);

    private void Change(InventoryPouch pouch, int slot, int item, int count)
    {
        var old = pouch.Items[slot];
        var now = pouch.GetEmpty(item, Math.Min(count, Math.Max(1, Limit(pouch, item))));
        if (old is IItemFavorite a && now is IItemFavorite b) b.IsFavorite = a.IsFavorite;
        if (now is IItemNewFlag n) n.IsNew = old.Index != item;
        pouch.Items[slot] = now;
    }

    private IEnumerable<Control> GiveMenu(InventoryPouch pouch)
    {
        bool usual = pouch.Type is not (InventoryType.PCItems or InventoryType.FreeSpace) || Sav is SAV8LA || Session.HaX;
        if (usual)
        {
            yield return Ui.Item($"Every item, {Math.Max(1, pouch.MaxCount - 4):N0} each", () => GiveAll(pouch, Math.Max(1, pouch.MaxCount - 4)).Forget(), "list-checks");
            yield return Ui.Item("Every item, choose how many…", async () => { if (int.TryParse(await Dialogs.Input("How many of each?", $"Up to {pouch.MaxCount:N0}.", "99"), out var n)) await GiveAll(pouch, n); }, "list-checks");
            yield return Ui.Item("Set the count of items you have…", async () => { if (int.TryParse(await Dialogs.Input("How many of each?", $"Up to {pouch.MaxCount:N0}.", "99"), out var n)) Do(() => { pouch.ModifyAllCount(_bag, n); Store(); }); }, "hash");
            yield return Ui.Sep();
        }
        yield return Ui.Item("Empty this pocket", () => Do(() => { pouch.RemoveAll(); Store(); }), "trash-2");
    }

    private async Task GiveAll(InventoryPouch pouch, int count)
    {
        var items = pouch.GetAllItems().ToArray();
        if (pouch.IsCramped && !Fixed)
        {
            var pick = await Dialogs.Ask("Not everything fits", $"This pocket has {pouch.Items.Length:N0} slots but there are {items.Length:N0} items.", ["Fill in order", "Pick at random", "Cancel"]);
            if (pick is not (0 or 1)) return;
            if (pick == 1) Util.Rand.Shuffle(items);
        }
        Do(() => { pouch.GiveAllItems(_bag, items, count); Store(); });
        Dialogs.Toast($"Filled {Name(pouch.Type)}", "circle-check");
    }

    private IEnumerable<Control> SortMenu(InventoryPouch pouch)
    {
        void Sort(Action a) => Do(() => { a(); Store(); });
        yield return Ui.Item("Name, A to Z", () => Sort(() => pouch.SortByName(_names)), "arrow-down-a-z");
        yield return Ui.Item("Name, Z to A", () => Sort(() => pouch.SortByName(_names, true)), "arrow-up");
        yield return Ui.Item("Most first", () => Sort(() => pouch.SortByCount(true)), "arrow-down-wide-narrow");
        yield return Ui.Item("Fewest first", () => Sort(() => pouch.SortByCount()), "arrow-up-narrow-wide");
        yield return Ui.Item("Game order", () => Sort(() => pouch.SortByIndex()), "hash");
        yield return Ui.Item("Game order, reversed", () => Sort(() => pouch.SortByIndex(true)), "hash");
    }
}
