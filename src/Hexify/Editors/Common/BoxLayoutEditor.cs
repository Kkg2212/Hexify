using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Editors.Common;

/// <summary>Box names, wallpapers, order and how many boxes are unlocked.</summary>
public sealed class BoxLayoutEditor : SaveEditor
{
    private static int _box;

    public override Control Build()
    {
        _box = Math.Clamp(_box, 0, Math.Max(0, Sav.BoxCount - 1));
        var boxes = Enumerable.Range(0, Sav.BoxCount).ToList();
        var main = Lists.MasterDetail(F, () => boxes, b => Ui.Row("Auto,*", 10, new Border { Width = 34, Height = 28, CornerRadius = new CornerRadius(5), ClipToBounds = true, Background = new ImageBrush(Wallpaper.Get(Sav, b)) { Stretch = Stretch.UniformToFill } }, Ui.Txt(S.BoxName(b))), Detail, 230, 560);
        var extra = new List<Control?>();
        if (Sav.BoxesUnlocked > 0)
            extra.Add(F.Row("Unlocked boxes", F.Num(() => Sav.BoxesUnlocked, v => Sav.BoxesUnlocked = v, 0, Sav.BoxCount, 64)));
        if (Sav.BoxFlags is { Length: > 0 } flags)
        {
            extra.Add(F.Row("Unlock flags", Ui.Wrap(4, Enumerable.Range(0, flags.Length).Select(i => (Control)F.Hex(() => Sav.BoxFlags[i], v => { var now = Sav.BoxFlags; now[i] = (byte)v; Sav.BoxFlags = now; }, 2, 46).Cls("compact").Named($"Flag byte {i + 1}"))), tip: "Special wallpapers and the last box"));
        }
        return Page(Ui.Card(main), extra.Count == 0 ? null : Ui.Section("Unlocked", extra));
    }

    private Control Detail(Form f, int box)
    {
        _box = box;
        var rows = new List<Control?>();
        var editable = Sav is IBoxDetailName;
        if (Sav is IBoxDetailNameRead read)
        {
            var name = f.Text(() => read.GetBoxName(box), v => (Sav as IBoxDetailName)?.SetBoxName(box, v), Sav switch
            {
                SAV2 { Japanese: false, Korean: false } => 16, SAV3RSBox => 8 + SAV3RSBox.BoxNamePrefix,
                { Generation: 6 or 7 } => 14, { Generation: >= 8 } => 16, _ => 8,
            }, 240);
            name.IsEnabled = editable;
            rows.Add(f.Row("Name", name));
        }
        if (Sav is IBoxDetailWallpaper wp)
        {
            var names = WallpaperNames(Sav);
            var tiles = Ui.Wrap(8, names.Select((n, i) =>
            {
                var image = Wallpaper.Get(Sav.Version, i);
                var b = new Button { Content = Ui.V(4, new Border { Width = 104, Height = 70, CornerRadius = new CornerRadius(6), Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill } }, Ui.Txt(n, "caption").Center().Also(t => { t.MaxWidth = 104; t.TextTrimming = TextTrimming.CharacterEllipsis; })), Padding = new Thickness(5), Width = 116, Height = 100 }.Cls("ghost").Named(n);
                b.Click += (_, _) => f.Set(() => wp.SetBoxWallpaper(box, i));
                return (Control)f.Track(b, x => x.Classes.Set("on", wp.GetBoxWallpaper(box) == i));
            }));
            rows.Add(Ui.V(8, Ui.Txt("Wallpaper", "muted"), tiles));
        }
        rows.Add(Ui.Hz(6, Ui.Btn("Move up", () => Move(box, -1), "arrow-up", "small"), Ui.Btn("Move down", () => Move(box, 1), "arrow-down", "small")));
        return Ui.V(14, rows);
    }

    private void Move(int box, int by)
    {
        var to = box + by;
        if (to < 0 || to >= Sav.BoxCount)
            return;
        bool ok = false;
        if (!SlotActions.IsProtectedBox(Sav, box) && !SlotActions.IsProtectedBox(Sav, to))
            Do(() => ok = Sav.SwapBox(box, to));
        Dialogs.Toast(ok ? $"Swapped with {S.BoxName(box)}" : "Protected slots prevent moving this box.", ok ? "check" : "lock", bad: !ok);
    }

    /// <summary>Wallpaper names in the order each game stores them.</summary>
    public static IReadOnlyList<string> WallpaperNames(SaveFile sav)
    {
        var all = GameInfo.Strings.wallpapernames;
        IEnumerable<string> Take(int n) => all.Take(n);
        IEnumerable<string> Pick(params int[] ids) => ids.Select(i => all[i]);
        IEnumerable<string> Number(int n) => Enumerable.Range(1, n).Select(i => $"Wallpaper {i}");
        return [.. sav switch
        {
            SAV3RSBox => [.. Take(12), .. Pick(24, 12, 25, 26, 30, 29, 31, 32, 33)],
            SAV3RS => [.. Take(12), .. Pick(24, 12, 25, 26)],
            SAV3E => [.. Take(12), .. Pick(24, 12, 25, 15, 27)],
            SAV3FRLG => [.. Take(12), .. Pick(28, 12, 29, 15)],
            SAV4DP => [.. Take(16), .. Pick(34, 35, 36, 37, 38, 39, 40, 41)],
            SAV4Pt => [.. Take(16), .. Pick(42, 43, 36, 44, 38, 39, 40, 41)],
            SAV4HGSS => [.. Take(16), .. Pick(45, 46, 47, 48, 38, 49, 50, 51)],
            SAV5BW => [.. Take(16), .. Pick(52, 53, 54, 55, 56, 57, 58, 59)],
            SAV5B2W2 => [.. Take(16), .. Pick(54, 55, 60, 61, 62, 63, 52, 53)],
            SAV6 => Take(24),
            SAV8BS => [.. Take(16), .. Pick(34, 35, 36, 37, 38, 39, 40, 41), .. Pick(42, 43, 36, 44, 38, 39, 40, 41).Select(n => n + " (Platinum)")],
            { Generation: 7 } => Take(16),
            { Generation: 8 } => Number(19),
            { Generation: 9 } => Number(20),
            _ => Take(16),
        }];
    }
}
