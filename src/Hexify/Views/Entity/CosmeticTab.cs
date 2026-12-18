using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views.Entity;

/// <summary>Markings, ribbons, contest stats, size and other things that don't affect battles.</summary>
public static class CosmeticTab
{
    public static Control Build(EntityEditor ed)
    {
        var f = ed.F;
        var pk = ed.Pk;
        return Ui.V(8,
            MarkingRow(ed),
            RibbonSection(ed),
            pk is ISuperTrainRegimen && pk.Format is 6 or 7 && pk is not PB7
                ? EntityEditor.Group(Loc.T("Main.BTN_Medals", "Super Training"), Ui.Btn("Edit", () => MemorySheets.SuperTraining(ed).Forget(), "medal", "small"),
                    f.Label(() => ed.Pk is ISuperTrainRegimen s ? $"{Enumerable.Range(0, SuperTrainRegimenExtensions.CountRegimen).Count(s.GetRegimenState)} of {SuperTrainRegimenExtensions.CountRegimen} regimens completed" : "", "muted small"))
                : null,
            pk is IContestStats ? ContestSection(ed) : null,
            pk is IScaledSize ? SizeSection(ed) : null,
            pk is G4PKM ? Gen4Section(ed) : null,
            pk is PK5 ? EntityEditor.Group("Pokéstar Studios", ed.Row("L_PokeStarFame", "Fame", f.Num(() => ((PK5)ed.Pk).PokeStarFame, v => ((PK5)ed.Pk).PokeStarFame = (byte)v, 0, 255, 64).Left())) : null,
            pk is PB7 ? EntityEditor.Group("Partner", ed.Row("L_Spirit7b", "Spirit", f.Num(() => ((PB7)ed.Pk).Spirit, v => ((PB7)ed.Pk).Spirit = (byte)v, 0, 255, 64).Left()),
                ed.Row("L_Mood7b", "Mood", f.Num(() => ((PB7)ed.Pk).Mood, v => ((PB7)ed.Pk).Mood = (byte)v, 0, 255, 64).Left())) : null);
    }

    // Markings
    private static Control MarkingRow(EntityEditor ed)
    {
        var f = ed.F;
        var row = Ui.Wrap(6);
        int count = ed.Pk switch { IAppliedMarkings<bool> b => b.MarkingCount, IAppliedMarkings<MarkingColor> c => c.MarkingCount, _ => 0 };
        // Generation 3 stores the square before the triangle.
        int[] order = ed.Pk.Format == 3 ? [0, 2, 1, 3] : [.. Enumerable.Range(0, count)];
        string[] names = ["Circle", "Triangle", "Square", "Heart", "Star", "Diamond"];
        foreach (var picture in order.Take(count))
        {
            var index = ed.Pk.Format == 3 ? Array.IndexOf(order, picture) : picture;
            var shape = new Image { Width = 18, Height = 18 };
            var b = new Button { Content = shape }.Cls("icon").Named(names[picture]);
            b.Click += (_, _) => ed.Change(pk => pk.ToggleMarking(index));
            f.Track(b, x =>
            {
                MarkingColor state = ed.Pk switch
                {
                    IAppliedMarkings<bool> m => m.GetMarking(index) ? MarkingColor.Blue : MarkingColor.None,
                    IAppliedMarkings<MarkingColor> m => m.GetMarking(index),
                    _ => MarkingColor.None,
                };
                bool two = ed.Pk is IAppliedMarkings<MarkingColor>;
                var color = state == MarkingColor.None ? null : two ? state == MarkingColor.Pink ? "#FF75B3" : "#00BFFF" : "#5B8CFF";
                shape.Source = Sprite.Tinted($"box_mark_0{picture + 1}", color is null ? Colors.Gray : Color.Parse(color));
                shape.Opacity = color is null ? 0.35 : 1;
                x.Classes.Set("on", color is not null);
            });
            row.Children.Add(b);
        }
        if (ed.Pk is IFavorite)
        {
            var fav = Ui.IconBtn("star", "Favorite", () => ed.Change(pk => ((IFavorite)pk).IsFavorite ^= true), "");
            row.Children.Add(f.Track(fav, b => b.Classes.Set("on", ((IFavorite)ed.Pk).IsFavorite)));
        }
        return EntityEditor.Group(Loc.T("Main.GB_Markings", "Markings"), row);
    }

    // Ribbons
    private static Control RibbonSection(EntityEditor ed)
    {
        var shown = Ui.Wrap(4);
        ed.F.Track(shown, p =>
        {
            p.Children.Clear();
            foreach (var r in RibbonInfo.GetRibbonInfo(ed.Pk).Where(r => r.HasRibbon || r.RibbonCount > 0).Take(24))
            {
                var img = RibbonSheet.ImageOf(r, ed.Pk);
                if (img is not null)
                    p.Children.Add(Ui.Img(img, 30, 30).Tip(GameInfo.Strings.Ribbons.GetName(r.Name)));
            }
            if (p.Children.Count == 0)
                p.Children.Add(Ui.Txt("None", "faint small"));
        });
        return EntityEditor.Group(Loc.T("Main.BTN_Ribbons", "Ribbons"), Ui.Btn("Edit", () => RibbonSheet.Show(ed).Forget(), "award", "small").Id("edit-ribbons"), shown);
    }

    // Contest stats
    private static Control ContestSection(EntityEditor ed)
    {
        IContestStats C() => (IContestStats)ed.Pk;
        var f = ed.F;
        bool smart = ed.Pk.Context.IsEraPre3DS;
        (string Key, string Name, Func<byte> Get, Action<byte> Set, int Color)[] stats =
        [
            ("Label_Cool", "Cool", () => C().ContestCool, v => C().ContestCool = v, 0),
            ("Label_Beauty", "Beauty", () => C().ContestBeauty, v => C().ContestBeauty = v, 1),
            ("Label_Cute", "Cute", () => C().ContestCute, v => C().ContestCute = v, 2),
            (smart ? "Label_Smart" : "Label_Clever", smart ? "Smart" : "Clever", () => C().ContestSmart, v => C().ContestSmart = v, 3),
            ("Label_Tough", "Tough", () => C().ContestTough, v => C().ContestTough = v, 4),
            ("Label_Sheen", "Sheen", () => C().ContestSheen, v => C().ContestSheen = v, -1),
        ];
        var grid = Ui.Cols(3, 8, stats.Select(s => (Control)Ui.V(3,
            Ui.Hz(5, new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = s.Color < 0 ? Brushes.Silver : new SolidColorBrush(GameColors.Contest[s.Color]) }, Ui.Txt(Loc.T("Main." + s.Key, s.Name), "muted small")),
            f.Num(() => s.Get(), v => s.Set((byte)v), 0, 255).Named(s.Name))));
        var menu = Ui.MenuBtn(null, "ellipsis", () =>
        [
            Ui.Item("Maximum", () => ed.Change(_ => { foreach (var s in stats) s.Set(255); }), "chevron-up"),
            Ui.Item("Zero", () => ed.Change(_ => { foreach (var s in stats) s.Set(0); }), "chevron-down"),
        ], "small", "Contest presets");
        return EntityEditor.Group(Loc.T("Main.Label_ContestStats", "Contest stats"), menu, grid);
    }

    // Size
    private static Control SizeSection(EntityEditor ed)
    {
        var f = ed.F;
        IScaledSize Z() => (IScaledSize)ed.Pk;
        var auto = true;
        void Recalculate() { if (!auto) return; if (ed.Pk is IScaledSizeValue v) { v.ResetHeight(); v.ResetWeight(); } if (ed.Pk is ICombatPower c) c.ResetCP(); }
        string Rating(byte v) => ed.Pk is PK9 && false ? "" : Loc.Enum(PokeSizeUtil.GetSizeRating(v));
        var height = f.Num(() => Z().HeightScalar, v => { Z().HeightScalar = (byte)v; if (ed.Pk is PA8 a) a.Scale = (byte)v; Recalculate(); }, 0, 255, 60);
        var weight = f.Num(() => Z().WeightScalar, v => { Z().WeightScalar = (byte)v; Recalculate(); }, 0, 255, 60);
        var random = Ui.IconBtn("shuffle", "Random size", () => ed.Change(_ => { Z().HeightScalar = PokeSizeUtil.GetRandomScalar(); Z().WeightScalar = PokeSizeUtil.GetRandomScalar(); if (ed.Pk is IScaledSize3 s) s.Scale = ed.Pk is PA8 ? Z().HeightScalar : PokeSizeUtil.GetRandomScalar(); Recalculate(); }), "small");
        var rows = new List<Control?>
        {
            ed.Row("L_Height", "Height", Ui.Hz(8, height, f.Label(() => Rating(Z().HeightScalar), "muted small"), Abs(ed, true))),
            ed.Row("L_Weight", "Weight", Ui.Hz(8, weight, f.Label(() => Rating(Z().WeightScalar), "muted small"), Abs(ed, false))),
        };
        if (ed.Pk is IScaledSize3)
        {
            IScaledSize3 S3() => (IScaledSize3)ed.Pk;
            rows.Add(ed.Row("L_Scale", "Scale", Ui.Hz(8, f.Num(() => S3().Scale, v => { S3().Scale = (byte)v; if (ed.Pk is PA8) Z().HeightScalar = (byte)v; Recalculate(); }, 0, 255, 60),
                f.Label(() => ed.Pk is PK9 ? Loc.Enum(PokeSizeDetailedUtil.GetSizeRating(S3().Scale)) : Rating(S3().Scale), "muted small"),
                f.When(Ui.Chip("Size mark possible", "warn"), () => S3().Scale is 0 or 255))));
        }
        if (ed.Pk is ICombatPower)
            rows.Add(ed.Row("L_CP", "CP", f.Num(() => Math.Min(65535, ((ICombatPower)ed.Pk).Stat_CP), v => ((ICombatPower)ed.Pk).Stat_CP = v, 0, 65535, 70).Left()));
        if (ed.Pk is IScaledSizeValue or ICombatPower)
            rows.Add(f.Row("", f.Toggle("Calculate automatically", () => auto, v => { auto = v; Recalculate(); })));
        return EntityEditor.Group("Size", random, rows);
    }

    private static Control? Abs(EntityEditor ed, bool height)
    {
        if (ed.Pk is not IScaledSizeValue)
            return null;
        IScaledSizeValue V() => (IScaledSizeValue)ed.Pk;
        return height ? ed.F.Dec(() => V().HeightAbsolute, v => V().HeightAbsolute = v, 0, 100000, 4, 92).Tip("Exact height") : ed.F.Dec(() => V().WeightAbsolute, v => V().WeightAbsolute = v, 0, 1000000, 4, 92).Tip("Exact weight");
    }

    // Generation 4
    private static Control Gen4Section(EntityEditor ed)
    {
        var f = ed.F;
        G4PKM P() => (G4PKM)ed.Pk;
        var leaves = Ui.Hz(4);
        for (int i = 0; i < 6; i++)
        {
            var bit = i;
            var b = new Button { Content = Ui.Img(Sprite.Program(i == 5 ? "crown" : "leaf", 2), 20, 20) }.Cls("icon").Named(i == 5 ? "Crown" : $"Shiny Leaf {i + 1}");
            b.Click += (_, _) => ed.Change(_ =>
            {
                var v = P().ShinyLeaf ^ (1 << bit);
                if ((v & 0x1F) != 0x1F) v &= 0x1F; // the crown needs all five leaves
                P().ShinyLeaf = v;
            });
            f.Track(b, x =>
            {
                var on = (P().ShinyLeaf & (1 << bit)) != 0;
                x.Classes.Set("on", on);
                ((Control)x.Content!).Opacity = on ? 1 : 0.35;
                x.IsEnabled = bit != 5 || (P().ShinyLeaf & 0x1F) == 0x1F;
            });
            leaves.Children.Add(b);
        }
        return EntityEditor.Group("HeartGold and SoulSilver", f.Row("Shiny Leaves", leaves), ed.Row("L_WalkingMood", "Walking mood", f.Num(() => P().WalkingMood, v => P().WalkingMood = (sbyte)v, -127, 127, 64).Left()));
    }
}
