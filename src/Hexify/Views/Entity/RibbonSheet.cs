using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views.Entity;

/// <summary>All ribbons and marks, with the ones this Pokémon can really have listed first.</summary>
public static class RibbonSheet
{
    public static IImage? ImageOf(RibbonInfo r, PKM pk)
    {
        if (r.Type is RibbonValueType.Boolean)
            return Sprite.Ribbon(r.Name);
        var max = r.MaxCount;
        if (max == 8 && r.Name is nameof(IRibbonSetMemory6.RibbonCountMemoryBattle) && pk.Format >= 9)
            max = 7;
        return Sprite.Ribbon(r.Name, max, r.RibbonCount) ?? Sprite.Ribbon(r.Name);
    }

    private enum State { Missing, Possible, Wrong, Other, Mark }

    public static Task Show(EntityEditor ed)
    {
        var f = new Form();
        f.Edited += () => ed.Change(_ => { });
        var names = GameInfo.Strings.Ribbons;

        // What is possible: give a copy every valid ribbon and see which ones stick.
        var la = ed.CheckNow();
        var states = new Dictionary<string, State>();
        if (la.Parsed)
        {
            var infos = RibbonInfo.GetRibbonInfo(ed.Pk);
            var results = new RibbonResult[infos.Count];
            var n = RibbonVerifier.GetRibbonResults(new RibbonVerifierArguments(ed.Pk, la.EncounterOriginal, la.Info.EvoChainsAllGens), results);
            var clone = ed.Pk.Clone();
            RibbonApplicator.SetAllValidRibbons(clone);
            foreach (var r in RibbonInfo.GetRibbonInfo(clone))
                states[r.Name] = r.Name.StartsWith("RibbonMark", StringComparison.Ordinal) ? State.Mark : r.HasRibbon || r.RibbonCount > 0 ? State.Possible : State.Other;
            foreach (var r in results.Take(n))
                states[r.PropertyName] = r.IsMissing ? State.Missing : State.Wrong;
        }

        var search = new TextBox { PlaceholderText = "Filter ribbons" };
        var body = Ui.V(14);
        void Rebuild()
        {
            f.Clear();
            body.Children.Clear();
            var q = Picker.Fold(search.Text ?? "");
            var all = RibbonInfo.GetRibbonInfo(ed.Pk).Where(r => q.Length == 0 || Picker.Fold(names.GetName(r.Name)).Contains(q)).ToList();
            foreach (var (state, title, note) in new[]
            {
                (State.Wrong, "Non-standard ribbons", "accent"), (State.Missing, "Usually present", "accent"), (State.Possible, "Possible for this Pokémon", "ok"), (State.Mark, "Marks", ""), (State.Other, "Other ribbons", ""),
            })
            {
                var group = all.Where(r => states.GetValueOrDefault(r.Name, State.Other) == state).OrderBy(r => names.GetName(r.Name), StringComparer.CurrentCulture).ToList();
                if (group.Count == 0)
                    continue;
                body.Children.Add(Ui.V(8, Ui.Hz(8, Ui.Txt(title, "strong"), Ui.Chip($"{group.Count}", note)), Ui.Cols(3, 8, group.Select(r => Tile(ed, f, r, names.GetName(r.Name))))));
            }
        }
        search.TextChanged += (_, _) => Rebuild();
        Rebuild();

        Control? affixed = null;
        if (ed.Pk is IRibbonSetAffixed)
        {
            List<ComboItem> options = [new("None", AffixedRibbon.None), .. Enumerable.Range(0, AffixedRibbon.Max + 1).Select(i => new ComboItem(names.GetName($"Ribbon{(RibbonIndex)i}"), i)).OrderBy(i => i.Text, StringComparer.CurrentCulture)];
            var pick = new Picker { Items = options, Value = ((IRibbonSetAffixed)ed.Pk).AffixedRibbon, Width = 230, IconOf = v => v < 0 ? null : Sprite.Ribbon($"Ribbon{(RibbonIndex)v}") };
            pick.Edited += v => ed.Change(pk => ((IRibbonSetAffixed)pk).AffixedRibbon = (sbyte)v);
            affixed = Ui.Hz(8, Ui.Txt("Shown after its name", "muted"), pick);
        }
        var top = Ui.Row("*,Auto", 12, search, affixed);
        var content = Ui.G("*", "Auto,*", top.At(0), Ui.Scroll(body.Pad(0, 12, 12, 0)).Also(s => s.Height = 470).At(1));
        return Dialogs.Sheet("Ribbons and marks", content, 840, "award",
            Ui.Btn("All standard", () => { ed.Change(pk => { RibbonApplicator.RemoveAllValidRibbons(pk); RibbonApplicator.SetAllValidRibbons(pk); }); Rebuild(); }, "shield-check").Id("ribbons-legal"),
            Ui.Btn("None", () => { ed.Change(pk => { RibbonApplicator.RemoveAllValidRibbons(pk); Clear(pk); }); Rebuild(); }, "x"));
    }

    private static void Clear(PKM pk)
    {
        foreach (var r in RibbonInfo.GetRibbonInfo(pk))
            Set(pk, r.Name, r.Type is RibbonValueType.Boolean ? false : (byte)0);
        if (pk is IRibbonSetAffixed a)
            a.AffixedRibbon = AffixedRibbon.None;
    }

    private static void Set(PKM pk, string name, object value) => ReflectUtil.SetValue(pk, name, value);

    private static Control Tile(EntityEditor ed, Form f, RibbonInfo rib, string display)
    {
        RibbonInfo Now() => RibbonInfo.GetRibbonInfo(ed.Pk).First(r => r.Name == rib.Name);
        var current = rib;
        var img = Ui.Img(ImageOf(rib, ed.Pk), 34, 34);
        var text = Ui.Txt(display, "small wrap").Also(t => t.MaxLines = 2);
        if (rib.Type is RibbonValueType.Byte)
        {
            var box = f.Num(() => Now().RibbonCount, v => Set(ed.Pk, rib.Name, (byte)v), 0, rib.MaxCount, 44).Cls("compact").Named(display);
            f.Track(img, i => { current = Now(); i.Source = ImageOf(current, ed.Pk); i.Opacity = current.RibbonCount > 0 ? 1 : 0.35; });
            return new Border { Child = Ui.Row("Auto,*,Auto", 8, img, text, box), Padding = new Thickness(8, 6) }.Cls("inset");
        }
        var b = new Button { Content = Ui.Row("Auto,*", 8, img, text), Padding = new Thickness(8, 6), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch }.Named(display);
        b.Click += (_, _) => f.Set(() => Set(ed.Pk, rib.Name, !Now().HasRibbon));
        f.Track(b, x => { var on = Now().HasRibbon; x.Classes.Set("on", on); img.Opacity = on ? 1 : 0.35; });
        return b;
    }
}
