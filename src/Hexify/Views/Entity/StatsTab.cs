using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views.Entity;

/// <summary>Base stats, IVs, EVs and everything else that shapes battle stats.</summary>
public static class StatsTab
{
    private static Session S => Session.Current;
    // The engine orders stats HP, Atk, Def, Spe, SpA, SpD; people read Spe last.
    private static readonly (int Index, string TKey, string Label)[] Order =
        [(0, "Label_HP", "HP"), (1, "Label_ATK", "Attack"), (2, "Label_DEF", "Defense"), (4, "Label_SPA", "Sp. Atk"), (5, "Label_SPD", "Sp. Def"), (3, "Label_SPE", "Speed")];
    private static readonly (int Index, string TKey, string Label)[] Gen1Order =
        [(0, "Label_HP", "HP"), (1, "Label_ATK", "Attack"), (2, "Label_DEF", "Defense"), (3, "Label_SPE", "Speed"), (4, "Label_SPC", "Special")];

    public static Control Build(EntityEditor ed)
    {
        var f = ed.F;
        var pk = ed.Pk;
        var format = pk.Format;
        bool awakened = pk is IAwakened, ganbaru = pk is IGanbaru, hyper = pk is IHyperTrain, evs = !awakened || Session.HaX;
        var rows = format == 1 ? Gen1Order : Order;

        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 6, ColumnDefinitions = new ColumnDefinitions($"Auto,*,Auto{(evs ? ",Auto" : "")}{(awakened ? ",Auto" : "")}{(ganbaru ? ",Auto" : "")},Auto") };
        for (int i = 0; i <= rows.Length + 1; i++)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        var heads = new List<Control> { new Panel(), Ui.Txt(Loc.T("Main.Label_Base", "Base"), "muted small"), Menu(Loc.T("Main.Label_IVs", "IVs"), () => IvMenu(ed)) };
        if (evs) heads.Add(Menu(Loc.T("Main.Label_EVs", "EVs"), () => EvMenu(ed)));
        if (awakened) heads.Add(Menu(Loc.T("Main.Label_AVs", "AVs"), () => AvMenu(ed)));
        if (ganbaru) heads.Add(Menu(Loc.T("Main.Label_GVs", "GVs"), () => GvMenu(ed)));
        heads.Add(Ui.Txt(Loc.T("Main.Label_Stats", "Stat"), "muted small").Right());
        for (int i = 0; i < heads.Count; i++)
            grid.Children.Add(heads[i].At(0, i));

        for (int r = 0; r < rows.Length; r++)
        {
            var (index, tkey, label) = rows[r];
            int row = r + 1, col = 0;
            grid.Children.Add(StatLabel(ed, index, Loc.T("Main." + tkey, label)).At(row, col++));
            grid.Children.Add(BaseBar(ed, index).At(row, col++));

            var iv = f.Num(() => ed.Pk.GetIV(index), v => SetIv(ed.Pk, index, v), 0, pk.MaxIV, 46).Cls("compact").Named($"{label} IV").Id($"iv-{index}");
            iv.IsEnabled = !(format <= 2 && index == 0) && !(format <= 2 && index == 5); // derived from the other DVs
            f.Track(iv, b => b.Classes.Set("good", ed.Pk is IHyperTrain h && h.IsHyperTrained(index)));
            Control ivCell = iv;
            if (hyper)
            {
                var ht = Ui.IconBtn("crown", "Hyper trained", () => ed.Change(p => ((IHyperTrain)p).HyperTrainInvert(index)), "ghost small");
                f.Track(ht, b => b.Classes.Set("on", ((IHyperTrain)ed.Pk).IsHyperTrained(index)));
                ivCell = Ui.Hz(2, iv, ht);
            }
            grid.Children.Add(ivCell.At(row, col++));
            if (evs)
            {
                var ev = f.Num(() => ed.Pk.GetEV(index), v => ed.Pk.SetEV(index, v), 0, pk.MaxEV, format <= 2 ? 62 : 50).Cls("compact").Named($"{label} EV").Id($"ev-{index}");
                ev.Step = format <= 2 ? 256 : 4;
                ev.IsEnabled = !(format <= 2 && index == 5);
                grid.Children.Add(ev.At(row, col++));
            }
            if (awakened)
                grid.Children.Add(f.Num(() => ((IAwakened)ed.Pk).GetAV(index), v => ((IAwakened)ed.Pk).SetAV(index, (byte)v), 0, AwakeningUtil.AwakeningMax, 50).Cls("compact").Named($"{label} AV").At(row, col++));
            if (ganbaru)
            {
                var gv = f.Num(() => ((IGanbaru)ed.Pk).GetGV(index), v => ((IGanbaru)ed.Pk).SetGV(index, (byte)v), 0, GanbaruExtensions.TrueMax, 46).Cls("compact").Named($"{label} GV");
                f.Track(gv, b =>
                {
                    var (now, max) = (((IGanbaru)ed.Pk).GetGV(index), ((IGanbaru)ed.Pk).GetMax(ed.Pk, index));
                    b.Classes.Set("good", now == max);
                    b.Tip(now > max ? $"Usual maximum for this stat is {max}." : null);
                });
                grid.Children.Add(gv.At(row, col++));
            }
            grid.Children.Add(StatCell(ed, index).At(row, col));
        }

        // Totals
        int last = rows.Length + 1, c = 1;
        grid.Children.Add(f.Label(() => $"Total {Enumerable.Range(0, format == 1 ? 5 : 6).Sum(i => ed.Pk.PersonalInfo.GetBaseStatValue(i))}", "faint small num").At(last, c++));
        grid.Children.Add(f.Label(() => ed.Pk.IVTotal.ToString(), "faint small num").At(last, c++));
        if (evs && format >= 3)
        {
            var total = f.Label(() => ed.Pk.EVTotal.ToString(), "small num strong");
            f.Track(total, t =>
            {
                var grade = EffortValues.GetGrade(ed.Pk.EVTotal);
                t.Res(TextBlock.ForegroundProperty, grade switch { EffortValueGrade.Illegal => "AccentText", EffortValueGrade.MaxLegal => "Ok", EffortValueGrade.MaxEffective => "Warn", _ => "Faint" });
                ToolTip.SetTip(t, ed.Pk.EVTotal > 510 ? $"{ed.Pk.EVTotal - 510} above the standard total of 510" : $"{510 - ed.Pk.EVTotal} left of 510");
            });
            grid.Children.Add(total.At(last, c));
        }
        if (evs) c++;
        if (awakened) grid.Children.Add(f.Label(() => ((IAwakened)ed.Pk).AwakeningSum().ToString(), "faint small num").At(last, c));

        var chart = f.Track(new HexChart(), h =>
        {
            var p = ed.Pk;
            int[] clockwise = format == 1 ? [0, 1, 2, 3, 4, 4] : [0, 1, 2, 3, 5, 4];
            for (int i = 0; i < 6; i++)
            {
                var s = clockwise[i];
                h.Base[i] = p.PersonalInfo.GetBaseStatValue(s) / 160.0;
                var iv = p.GetIV(s) / (double)Math.Max(1, p.MaxIV);
                var ev = p is IAwakened a ? a.GetAV(s) / 200.0 : p is IGanbaru g ? g.GetGV(s) / 10.0 : Math.Min(1, p.GetEV(s) / (format <= 2 ? 65535.0 : 252.0));
                h.Trained[i] = iv * 0.5 + ev * 0.5;
            }
            h.InvalidateVisual();
        });
        var legend = Ui.V(4, Ui.Hz(6, new Border { Width = 14, Height = 3, CornerRadius = new CornerRadius(2) }.Res(Border.BackgroundProperty, "Accent"), Ui.Txt("Base stats", "muted small")),
            Ui.Hz(6, new Border { Width = 14, Height = 3, CornerRadius = new CornerRadius(2) }.Res(Border.BackgroundProperty, "Ok"), Ui.Txt(awakened ? "Training (IVs and AVs)" : ganbaru ? "Training (IVs and GVs)" : "Training (IVs and EVs)", "muted small")),
            f.Label(() => "Potential  " + ed.Pk.GetPotentialString(S.Settings.Display.Unicode), "muted small").Pad(0, 6, 0, 0),
            format >= 3 ? f.Label(() => ed.Pk.Characteristic is > -1 and var i && i < GameInfo.Strings.characteristics.Length ? GameInfo.Strings.characteristics[i] : "", "muted small wrap") : null).Mid();

        var note = f.Label(() => ed.Pk.EVTotal > 510
            ? $"{ed.Pk.EVTotal - 510} above the usual 510 EVs. This spread can still be saved."
            : $"{510 - ed.Pk.EVTotal} EVs remaining of 510", "muted small wrap");
        var summary = Ui.V(6, Ui.Row("*,Auto", 8, Ui.Txt("Battle stats", "h3"), f.Label(() => $"Level {ed.Pk.CurrentLevel}", "accent strong num")),
            Ui.Txt($"IVs set individual potential (0–{pk.MaxIV}). Select a column heading for presets.", "muted small wrap"));
        return Ui.V(12, summary, grid,
            evs && format >= 3 ? Ui.V(6,
                f.Track(new ProgressBar { Maximum = 510, Height = 6, MinHeight = 6 }, bar => bar.Value = Math.Min(510, ed.Pk.EVTotal)),
                Ui.Row("Auto,*", 6, Ui.Ico("info", 15).Res(Icon.ForegroundProperty, "AccentText"), note)) : null,
            Session.HaX ? f.Toggle("Set battle stats by hand", () => ed.ManualStats, v => ed.ManualStats = v) : null,
            Ui.Row("Auto,*", 12, chart, legend),
            Extras(ed));
    }

    private static Button Menu(string text, Func<IEnumerable<Control>> items)
    {
        Button b = null!;
        b = new Button { Content = Ui.Hz(3, Ui.Txt(text, "small"), Ui.Ico("chevron-down", 11)) }.Cls("ghost small value").Named($"{text} options");
        b.Padding = new Thickness(4, 0);
        b.HorizontalAlignment = HorizontalAlignment.Left;
        b.Click += (_, _) => Ui.OpenMenu(b, items());
        return b;
    }

    private static void SetIv(PKM pk, int index, int value)
    {
        pk.SetIV(index, value);
        if (pk is IGanbaru g)
            g.SetGV(index, Math.Min(g.GetGV(index), g.GetMax(pk, index)));
    }

    /// <summary>The stat name shows the nature's effect; clicking changes the nature to match.</summary>
    private static Control StatLabel(EntityEditor ed, int index, string label)
    {
        var text = Ui.Txt(label, "");
        var arrow = Ui.Ico("arrow-up", 12);
        var b = new Button { Content = Ui.Hz(3, text, arrow), Width = 82, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(2, 0) }.Cls("ghost small value").Named($"{label} nature effect");
        ed.F.Track(b, _ =>
        {
            var pk = ed.Pk;
            int change = 0;
            if (pk.Format >= 3 && index > 0)
            {
                var (up, dn) = pk.StatAlignment.GetNatureModification();
                if (!pk.StatAlignment.IsNeutralOrInvalid(up, dn))
                    change = up + 1 == index ? 1 : dn + 1 == index ? -1 : 0;
            }
            arrow.IsVisible = change != 0;
            arrow.NameKey = change > 0 ? "arrow-up" : "arrow-down";
            var color = change > 0 ? "Ok" : change < 0 ? "Male" : "Text"; // the games colour raised stats red and lowered stats blue
            text.Res(TextBlock.ForegroundProperty, color);
            arrow.Res(Icon.ForegroundProperty, color);
        });
        b.IsHitTestVisible = ed.Pk.Format >= 3 && index > 0;
        b.Click += (_, _) =>
        {
            void Amp(NatureAmpRequest r) => ed.Change(pk =>
            {
                var n = r.GetNewNature(index - 1, pk.StatAlignment);
                if (n == Nature.Random) return;
                if (pk.Format >= 8) pk.StatAlignment = n; else MainTab.SetNature(pk, n);
            });
            Ui.OpenMenu(b, [Ui.Item($"Raise {label}", () => Amp(NatureAmpRequest.Increase), "arrow-up"), Ui.Item($"Lower {label}", () => Amp(NatureAmpRequest.Decrease), "arrow-down"), Ui.Item("No change", () => Amp(NatureAmpRequest.Neutral), "minus")]);
        };
        return b;
    }

    private static Control BaseBar(EntityEditor ed, int index)
    {
        var fill = new Border { CornerRadius = new CornerRadius(3), Height = 6, HorizontalAlignment = HorizontalAlignment.Left };
        var track = new Border { CornerRadius = new CornerRadius(3), Height = 6, Child = fill, MinWidth = 24, VerticalAlignment = VerticalAlignment.Center }.Res(Border.BackgroundProperty, "Line");
        var num = ed.F.Label(() => ed.Pk.PersonalInfo.GetBaseStatValue(index).ToString(), "small num").W(25);
        void Size()
        {
            var v = ed.Pk.PersonalInfo.GetBaseStatValue(index);
            fill.Width = Math.Max(2, track.Bounds.Width * Math.Min(1, v / 180.0));
            fill.Background = new SolidColorBrush(GameColors.BaseStat(v));
        }
        track.SizeChanged += (_, _) => Size();
        ed.F.Track(track, _ => Size());
        return Ui.Row("Auto,*", 6, num, track);
    }

    private static Control StatCell(EntityEditor ed, int index)
    {
        int Get() => index switch { 0 => ed.Pk.Stat_HPCurrent, 1 => ed.Pk.Stat_ATK, 2 => ed.Pk.Stat_DEF, 3 => ed.Pk.Stat_SPE, 4 => ed.Pk.Stat_SPA, _ => ed.Pk.Stat_SPD };
        if (!Session.HaX)
        {
            var t = ed.F.Label(() => index == 0 && ed.Pk.Stat_HPCurrent != ed.Pk.Stat_HPMax ? $"{ed.Pk.Stat_HPCurrent}/{ed.Pk.Stat_HPMax}" : Get().ToString(), "strong num");
            t.MinWidth = 34; t.TextAlignment = TextAlignment.Right;
            return t;
        }
        var box = ed.F.Num(Get, v =>
        {
            var pk = ed.Pk;
            switch (index)
            {
                case 0: pk.Stat_HPCurrent = pk.Stat_HPMax = v; break;
                case 1: pk.Stat_ATK = v; break;
                case 2: pk.Stat_DEF = v; break;
                case 3: pk.Stat_SPE = v; break;
                case 4: pk.Stat_SPA = v; break;
                default: pk.Stat_SPD = v; break;
            }
        }, 0, ushort.MaxValue, 56).Cls("compact");
        return ed.F.EnabledWhen(box, () => ed.ManualStats);
    }

    // Presets
    private static void SetAll(EntityEditor ed, Action<PKM, Span<int>> fill) => ed.Change(pk =>
    {
        Span<int> ivs = stackalloc int[6];
        fill(pk, ivs);
        pk.SetIVs(ivs);
    });

    private static IEnumerable<Control> IvMenu(EntityEditor ed)
    {
        yield return Ui.Item("All perfect", () => SetAll(ed, (pk, v) => { v.Fill(pk.MaxIV); if (pk is IGanbaru) pk.SetIVs(v); }), "chevron-up");
        yield return Ui.Item("All zero", () => SetAll(ed, (_, v) => v.Clear()), "chevron-down");
        yield return Ui.Item("Random, as this encounter allows", () => SetAll(ed, (pk, v) =>
        {
            var enc = ed.CheckNow().EncounterMatch;
            if (enc is IFlawlessIVCount { FlawlessIVCount: not 0 } fc) pk.SetRandomIVs(v, fc.FlawlessIVCount);
            else if (enc is IFixedIVSet { IVs: { IsSpecified: true } iv }) pk.SetRandomIVs(v, iv);
            else if (enc is IFlawlessIVCountConditional c && c.GetFlawlessIVCount(pk) is { Max: not 0 } x) pk.SetRandomIVs(v, Util.Rand.Next(x.Min, x.Max + 1));
            else pk.SetRandomIVs(v);
        }), "shuffle");
        if (ed.Pk is IHyperTrain)
        {
            yield return Ui.Sep();
            yield return Ui.Item("Hyper train everything useful", () => ed.Change(pk => pk.SetSuggestedHyperTrainingData()), "crown");
            yield return Ui.Item("Remove hyper training", () => ed.Change(pk => ((IHyperTrain)pk).HyperTrainClear()), "x");
        }
    }

    private static IEnumerable<Control> EvMenu(EntityEditor ed)
    {
        void Set(Action<PKM, int[]> fill) => ed.Change(pk => { var v = new int[6]; fill(pk, v); pk.SetEVs(v); });
        yield return Ui.Item("Best spread for its stats", () => Set((pk, v) => EffortValues.SetMax(v, pk)), "wand-sparkles");
        yield return Ui.Item("Random", () => Set((pk, v) => EffortValues.SetRandom(v, pk.Format)), "shuffle");
        yield return Ui.Item("All zero", () => Set((_, v) => EffortValues.Clear(v)), "chevron-down");
        yield return Ui.Sep();
        foreach (var (index, _, label) in ed.Pk.Format == 1 ? Gen1Order : Order)
            yield return Ui.Item($"Put the rest into {label}", () => ed.Change(pk => pk.SetEV(index, pk.GetMaximumEV(index))), "plus");
    }

    private static IEnumerable<Control> AvMenu(EntityEditor ed)
    {
        yield return Ui.Item("Highest possible", () => ed.Change(pk => ((IAwakened)pk).SetSuggestedAwakenedValues(pk)), "chevron-up");
        yield return Ui.Item("Random", () => ed.Change(pk => ((IAwakened)pk).AwakeningSetRandom()), "shuffle");
        yield return Ui.Item("Lowest for its level", () => ed.Change(pk => ((IAwakened)pk).AwakeningMinimum()), "chevron-down");
    }

    private static IEnumerable<Control> GvMenu(EntityEditor ed)
    {
        yield return Ui.Item("Highest possible", () => ed.Change(pk => ((IGanbaru)pk).SetSuggestedGanbaruValues(pk)), "chevron-up");
        yield return Ui.Item("All zero", () => ed.Change(pk => ((IGanbaru)pk).ClearGanbaruValues()), "chevron-down");
    }

    // Hidden Power, Tera Type, Dynamax and friends
    private static Control Extras(EntityEditor ed)
    {
        var f = ed.F;
        var pk = ed.Pk;
        var types = GameInfo.Strings.types;
        var list = new List<Control?>();
        if ((pk.Format is >= 2 and <= 7) || pk is PB8)
        {
            var hp = f.Pick([.. types.Skip(1).Take(HiddenPower.TypeCount).Select((t, i) => new ComboItem(t, i))], () => ed.Pk.HPType, v => ed.Pk.SetIVsForHiddenPower(v, S.Settings.EntityEditor.HiddenPowerOnChangeMaxPower), v => Sprite.TypeIcon((byte)(v + 1)));
            var power = f.Label(() => $"Power {ed.Pk.HPPower}", "muted small");
            list.Add(ed.Row("Label_HiddenPowerPrefix", "Hidden Power", pk.Format <= 5 ? Ui.Row("*,Auto", 8, hp, power) : hp, tip: "Changing the type adjusts the IVs"));
        }
        if (pk is IDynamaxLevel)
            list.Add(ed.Row("L_DynamaxLevel", "Dynamax level", f.Num(() => ((IDynamaxLevel)ed.Pk).DynamaxLevel, v => ((IDynamaxLevel)ed.Pk).DynamaxLevel = (byte)v, 0, 10, 64).Left()));
        if (pk is IGigantamax)
            list.Add(f.Row("", f.Toggle(Loc.T("Main.CHK_Gigantamax", "Can Gigantamax"), () => ((IGigantamax)ed.Pk).CanGigantamax, v => ((IGigantamax)ed.Pk).CanGigantamax = v)));
        if (pk is ITeraType)
        {
            ITeraType T() => (ITeraType)ed.Pk;
            List<ComboItem> tera = [new("Not changed", TeraTypeUtil.OverrideNone), .. types.Take(TeraTypeUtil.StellarTypeDisplayStringIndex).Select((t, i) => new ComboItem(t, i)), new(types[TeraTypeUtil.StellarTypeDisplayStringIndex], TeraTypeUtil.Stellar)];
            Avalonia.Media.Imaging.Bitmap? Gem(int v) => v == TeraTypeUtil.OverrideNone ? null : Sprite.TypeGem((byte)v);
            list.Add(ed.Row("L_TeraTypeOriginal", "Original Tera Type", f.Pick(tera, () => (int)T().TeraTypeOriginal, v => T().TeraTypeOriginal = (MoveType)v, Gem)));
            list.Add(ed.Row("L_TeraTypeOverride", "Changed Tera Type", f.Pick(tera, () => (int)T().TeraTypeOverride, v => T().TeraTypeOverride = (MoveType)v, Gem)));
        }
        if (pk is IAlpha)
            list.Add(f.Row("", f.Toggle(Loc.T("Main.CHK_IsAlpha", "Alpha"), () => ((IAlpha)ed.Pk).IsAlpha, v => ((IAlpha)ed.Pk).IsAlpha = v)));
        if (pk is INoble)
            list.Add(f.Row("", f.Toggle(Loc.T("Main.CHK_IsNoble", "Noble"), () => ((INoble)ed.Pk).IsNoble, v => ((INoble)ed.Pk).IsNoble = v)));
        return Ui.V(8, list);
    }

    private static void SetIVsForHiddenPower(this PKM pk, int type, bool maxPower)
    {
        Span<int> ivs = stackalloc int[6];
        pk.GetIVs(ivs);
        if (maxPower)
            ivs.Fill(pk.MaxIV);
        HiddenPower.SetIVs(type, ivs, pk.Context);
        pk.SetIVs(ivs);
    }
}
