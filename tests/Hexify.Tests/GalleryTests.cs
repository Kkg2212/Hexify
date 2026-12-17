using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media.Imaging;
using Hexify.Controls;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Tests;

[Trait("Suite", "Gallery")]
public class GalleryTests
{
    [Fact]
    public Task Sprites() => Ux.Run(async () =>
    {
        Image Px(Bitmap b, double w, double h) => new Image { Source = b, Width = w, Height = h }.Also(i => Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(i, BitmapInterpolationMode.None));
        var row1 = Ui.Hz(8); var row2 = Ui.Hz(8); var row3 = Ui.Hz(8); var row4 = Ui.Hz(8);
        foreach (var s in new ushort[] { 6, 25, 658, 448, 94, 150, 384, 700 })
        {
            row1.Children.Add(Px(SpriteStore.Get(SpriteSet.PokeSprite, $"b_{s}")!, 136, 112));
            row2.Children.Add(Ui.Img(SpriteStore.Get(SpriteSet.PokeSprite, $"b_{s}", 4), 136, 112));
            row3.Children.Add(Px(SpriteStore.Get(SpriteSet.PokeSprite, $"a_{s}")!, 136, 112));
            row4.Children.Add(Ui.Img(SpriteStore.Get(SpriteSet.PokeSprite, $"a_{s}", 4), 136, 112));
        }
        var items = Ui.Hz(8);
        foreach (var i in new[] { 1, 4, 50, 53, 236, 660, 92 }) items.Children.Add(Ui.Img(Sprite.Item(i, EntityContext.Gen6), 40, 40));
        for (byte b = 1; b < 10; b++) items.Children.Add(Ui.Img(Sprite.Ball(b), 40, 40));
        var icons = Ui.Wrap(10); foreach (var n in new[] { "house", "boxes", "user", "backpack", "book-open", "flag", "settings", "search", "shield-check", "shield-alert", "sparkles", "database", "egg", "gift", "trophy", "wand-sparkles", "save", "folder-open", "undo-2", "redo-2" }) icons.Children.Add(Ui.Ico(n, 22));
        var controls = Ui.Wrap(8, Ui.Btn("Save", () => { }, "save", "primary"), Ui.Btn("Cancel", () => { }), Ui.Btn("Delete", () => { }, "trash-2", "danger"), Ui.IconBtn("ellipsis", "More", () => { }),
            new Switch { Content = "Shiny", IsChecked = true }, new Switch { Content = "Egg" }, new TextBox { Text = "Frogadier", Width = 140 }, new CheckBox { Content = "Nicknamed", IsChecked = true },
            new TabStrip { ItemsSource = new[] { "Main", "Met", "Stats", "Moves" }, SelectedIndex = 0 }, Ui.Chip("Legal", "ok", "shield-check"), Ui.Chip("3 issues", "bad", "shield-alert"), Ui.Chip("Note", "warn", "info"));
        var root = Ui.V(10, Ui.Txt("Pixel sprites: nearest vs xBRZ", "h2"), row1, row2, Ui.Txt("Artwork sprites: nearest vs xBRZ", "h2"), row3, row4, items, icons, controls).Pad(20);
        foreach (var dark in new[] { true, false })
        {
            var w = Ux.Show(root, 1240, 820, dark);
            await Ux.Shot(w, dark ? "gallery-dark" : "gallery-light");
            w.Content = null; w.Close();
        }
    });
}
