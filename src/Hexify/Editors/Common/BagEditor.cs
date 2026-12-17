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
        var tabs = Ui.V(4);
        for (int i = 0; i < _bag.Pouches.Count; i++)
        {
            var index = i;
            var pouch = _bag.Pouches[i];
            var count = F.Label(() => pouch.Items.Count(Used).ToString(), "faint small num");
            var b = new Button { Content = Ui.Row("Auto,*,Auto", 10, Ui.Img(Sprite.Program(Picture(pouch.Type), 2), 24, 24), Ui.Txt(Name(pouch.Type)), count) }.Cls("nav").Named(Name(pouch.Type)).Id($"pocket-{pouch.Type}");
            b.MinHeight = 38;
            b.Click += (_, _) => { _pocket = index; host.Content = Pocket(); F.Refresh(); };
            F.Track(b, x => x.Classes.Set("active", _pocket == index));
            tabs.Children.Add(b);
        }
        _search.TextChanged += (_, _) => F.Refresh();
        host.Content = Pocket();
        return Ui.G("Auto,*", "*", new Border { Child = Ui.Scroll(tabs), Width = 210, Padding = new Thickness(20, 4, 0, 20) }.At(0, 0), host.Pad(18, 4, 20, 20).At(0, 1));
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
                ? Ui.Hz(9, Ui.Img(Icon(pouch.Items[i].Index), 26, 26), Ui.Txt(NameOf(pouch.Items[i].Index)))
                : Ui.Hz(8, f.Pick(choices, () => pouch.Items[i].Index, v => { Change(pouch, i, v, Math.Max(1, pouch.Items[i].Count)); Store(); }, Icon, false, 270),
                    f.When(Ui.Chip("Doesn't belong in this pocket", "warn"), () => pouch.Items[i].Index != 0 && !pouch.CanContain((ushort)pouch.Items[i].Index)))),
            new("Count", "96", (f, i) => f.Num(() => pouch.Items[i].Count, v => { if (v == 0 && !Fixed) pouch.Items[i] = pouch.GetEmpty(); else pouch.Items[i].Count = Math.Min(v, Limit(pouch, pouch.Items[i].Index)); Store(); }, 0, Session.HaX ? ushort.MaxValue : Math.Max(pouch.MaxCount, 1), 88).Cls("compact").Named($"{NameOf(pouch.Items[i].Index)} count")),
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

        var add = new Picker { Placeholder = "Add an item…", Value = int.MinValue, Items = choices, IconOf = Icon, Width = 240, DropWidth = 300 }.Named("Add an item").Id("bag-add");
        var addCount = new NumberBox { Min = 1, Max = Math.Max(1, pouch.MaxCount), Value = 1, Width = 72 }.Named("How many");
        add.Edited += v =>
        {
            add.Value = int.MinValue; // ready for the next one
            var i = Array.FindIndex(pouch.Items, x => x.Index == v);
            if (i < 0) i = Array.FindIndex(pouch.Items, x => !Used(x));
            if (i < 0) { Dialogs.Toast("This pocket is full.", "info", bad: true); return; }
            Do(() => { Change(pouch, i, v, (int)addCount.Value); Store(); });
            Dialogs.Toast($"Added {NameOf(v)}", "plus");
        };
        var bar = Ui.Row("Auto,Auto,*,Auto,Auto", 8, Fixed ? null : add, Fixed ? null : addCount, F.Label(() => $"{pouch.Items.Count(Used):N0} of {pouch.Items.Length:N0} slots used", "muted small num"),
            Ui.MenuBtn("Give all", "sparkles", () => GiveMenu(pouch), "small").Id("bag-give"), Ui.MenuBtn("Sort", "arrow-down-up", () => SortMenu(pouch), "small"));
        var table = Lists.Table(F, Rows, double.NaN, [.. cols]);
        return Ui.G("*", "Auto,*", bar.Pad(0, 0, 0, 12).At(0), table.At(1));
    }

    private string NameOf(int item) => item < _names.Length ? _names[item] : $"(Item #{item})";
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
            yield return Ui.Item($"Every item, {Math.Max(1, pouch.MaxCount - 4):N0} each", () => _ = GiveAll(pouch, Math.Max(1, pouch.MaxCount - 4)), "sparkles");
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
        Dialogs.Toast($"Filled {Name(pouch.Type)}", "sparkles");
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
