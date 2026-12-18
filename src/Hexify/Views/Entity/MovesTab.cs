using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views.Entity;

/// <summary>Current moves, relearn moves and move records.</summary>
public static class MovesTab
{
    private static Session S => Session.Current;

    public static Control Build(EntityEditor ed)
    {
        var f = ed.F;
        var pk = ed.Pk;

        var current = Ui.V(7);
        for (int i = 0; i < 4; i++)
            current.Children.Add(MoveRow(ed, i));

        var tools = Ui.Hz(6,
            Ui.Btn("Fill PP", () => ed.Change(Heal), "heart", "small"),
            Ui.Btn("Suggest", () => SuggestMoves(ed, false).Forget(), "wand-sparkles", "small").Id("suggest-moves"),
            Ui.MenuBtn(null, "ellipsis", () =>
            [
                Ui.Item("Random suggested moves", () => SuggestMoves(ed, true).Forget(), "shuffle"),
                Ui.Item("Fill all PP", () => ed.Change(Heal), "heart"),
                Ui.Item("Use the most PP Ups", () => ed.Change(p => { for (int i = 0; i < 4; i++) SetPpUps(p, i, Legal.IsPPUpAvailable(p) && Legal.IsPPUpAvailable(p.GetMove(i)) ? 3 : 0); }), "arrow-up"),
                Ui.Item("Remove all PP Ups", () => ed.Change(p => { for (int i = 0; i < 4; i++) SetPpUps(p, i, 0); }), "arrow-down"),
            ], "small", "More move options"));

        Control? relearn = null;
        if (pk.Format >= 6)
        {
            var list = Ui.V(7);
            for (int i = 0; i < 4; i++)
                list.Children.Add(RelearnRow(ed, i));
            relearn = EntityEditor.Group(Loc.T("Main.GB_RelearnMoves", "Relearn moves"), Ui.Btn("Suggest", () => SuggestRelearn(ed).Forget(), "wand-sparkles", "small"), list);
        }

        var records = Ui.Wrap(8,
            pk is ITechRecord ? Ui.Btn(Loc.T("Main.B_RelearnFlags", "Move records"), () => RecordSheets.TechRecords(ed).Forget(), "list-checks") : null,
            pk is IMoveShop8Mastery ? Ui.Btn(Loc.T("Main.B_MoveShop", "Move shop"), () => RecordSheets.MoveShop(ed).Forget(), "store") : null,
            pk is IPlusRecord ? Ui.Btn(Loc.T("Main.B_PlusRecord", "Plus moves"), () => RecordSheets.PlusRecords(ed).Forget(), "plus") : null);

        Control? alpha = null;
        if (pk is PA8)
        {
            alpha = ed.Row("L_AlphaMastered", "Alpha move", f.Pick(() => GameInfo.FilteredSources.Moves, () => ((PA8)ed.Pk).AlphaMove, v => ((PA8)ed.Pk).AlphaMove = (ushort)v, TypeOf(ed)));
        }

        return Ui.V(6,
            EntityEditor.GroupWith(Loc.T("Main.GB_CurrentMoves", "Current moves"), tools,
                Ui.Row("*,Auto,Auto,Auto", 6, Ui.Txt("Move", "faint small"), Ui.Txt("PP", "faint small").W(46), Ui.Txt("PP Ups", "muted small").W(60), new Panel { Width = 18 }),
                current),
            relearn, alpha, records.Children.Count == 0 ? null : records.Pad(0, 8, 0, 0));
    }

    private static Func<int, Avalonia.Media.IImage?> TypeOf(EntityEditor ed) => v => v <= 0 ? null : Sprite.TypeIcon(MoveInfo.GetType((ushort)v, ed.Pk.Context), ed.Pk.Format);

    private static Control MoveRow(EntityEditor ed, int i)
    {
        var f = ed.F;
        var move = f.Pick(() => GameInfo.FilteredSources.Moves, () => ed.Pk.GetMove(i), v =>
        {
            ed.Pk.SetMove(i, (ushort)v);
            if (v == 0) SetPpUps(ed.Pk, i, 0);
            HealOne(ed.Pk, i);
        }, TypeOf(ed), true).Named($"Move {i + 1}").Id($"move-{i}");
        move.Recommended = v => !Session.HaX && v > 0 && ed.LegalMoves.Info.CanLearn((ushort)v);
        move.ItemsOnOpen = () => Session.HaX ? GameInfo.FilteredSources.Moves : ed.LegalMoves.Display.DataSource; // legal moves first
        var pp = f.Num(() => GetPp(ed.Pk, i), v => SetPp(ed.Pk, i, v), 0, 99, 46).Cls("compact").Named($"Move {i + 1} PP");
        var ups = f.Pick(["0", "1", "2", "3"], () => GetPpUps(ed.Pk, i), v => SetPpUps(ed.Pk, i, v), 52).Named($"Move {i + 1} PP Ups");
        ups.Width = 60;
        ups.DropWidth = 76;
        var mark = f.Track(Ui.Ico("check", 16).W(18), icon =>
        {
            var la = ed.Legality;
            icon.IsVisible = !Session.HaX && la is { Parsed: true } && ed.Pk.Species != 0;
            if (!icon.IsVisible)
                return;
            var result = la.Info.Moves[i];
            bool dummied = result.Valid && MoveInfo.IsDummiedMove(ed.Pk, i);
            icon.NameKey = !result.Valid || dummied ? "info" : ed.Pk.GetMove(i) == 0 ? "minus" : "check";
            icon.Res(Icon.ForegroundProperty, !result.Valid || dummied ? "AccentText" : ed.Pk.GetMove(i) == 0 ? "Faint" : "Ok");
            ToolTip.SetTip(icon, !result.Valid ? LegalityView.MoveNote(ed.Pk.GetMove(i), i) : dummied ? "This move is outside the usual move list for this game." : LegalityLocalizationContext.Create(la, Loc.Language).FormatMove(result, i + 1, ed.Pk.Context));
        });
        var info = f.Label(() =>
        {
            var p = ed.Pk;
            ushort id = p.GetMove(i);
            if (id == 0) return "Empty move slot";
            var type = GameInfo.Strings.types[MoveInfo.GetType(id, p.Context)];
            var max = p.GetMovePP(id, GetPpUps(p, i));
            bool custom = !Session.HaX && ed.Legality is { Parsed: true } la && !la.Info.Moves[i].Valid;
            int remaining = GetPp(p, i);
            string usage = remaining == 0 ? "Out of PP" : remaining < max ? $"{max - remaining} PP to restore" : remaining == max ? "Full PP" : "Above usual PP";
            return $"{type}   ·   {remaining} / {max} PP   ·   {usage}" + (custom ? "   ·   Non-standard move" : "");
        }, "muted small num wrap");
        return Ui.V(4, Ui.Row("*,Auto,Auto,Auto", 6, move, pp, ups, mark), info.Pad(8, 0, 0, 3));
    }

    private static Control RelearnRow(EntityEditor ed, int i)
    {
        var f = ed.F;
        var move = f.Pick(() => GameInfo.FilteredSources.Relearn, () => ed.Pk.GetRelearnMove(i), v => ed.Pk.SetRelearnMove(i, (ushort)v), TypeOf(ed), true).Named($"Relearn move {i + 1}");
        var mark = f.Track(Ui.Ico("check", 16).W(18), icon =>
        {
            var la = ed.Legality;
            var bad = !Session.HaX && la is { Parsed: true } && !la.Info.Relearn[i].Valid;
            icon.Opacity = bad ? 1 : 0;
            icon.NameKey = "info";
            icon.Res(Icon.ForegroundProperty, "AccentText");
            ToolTip.SetTip(icon, bad ? LegalityView.MoveNote(ed.Pk.GetRelearnMove(i), i, true) : null);
        });
        return Ui.Row("*,Auto", 6, move, mark);
    }

    private static int GetPp(PKM pk, int i) => i switch { 0 => pk.Move1_PP, 1 => pk.Move2_PP, 2 => pk.Move3_PP, _ => pk.Move4_PP };
    private static void SetPp(PKM pk, int i, int v) { switch (i) { case 0: pk.Move1_PP = v; break; case 1: pk.Move2_PP = v; break; case 2: pk.Move3_PP = v; break; default: pk.Move4_PP = v; break; } }
    private static int GetPpUps(PKM pk, int i) => i switch { 0 => pk.Move1_PPUps, 1 => pk.Move2_PPUps, 2 => pk.Move3_PPUps, _ => pk.Move4_PPUps };
    private static void SetPpUps(PKM pk, int i, int v)
    {
        switch (i) { case 0: pk.Move1_PPUps = v; break; case 1: pk.Move2_PPUps = v; break; case 2: pk.Move3_PPUps = v; break; default: pk.Move4_PPUps = v; break; }
        HealOne(pk, i);
    }
    private static void HealOne(PKM pk, int i) => SetPp(pk, i, pk.GetMove(i) == 0 ? 0 : pk.GetMovePP(pk.GetMove(i), GetPpUps(pk, i)));
    private static void Heal(PKM pk) { for (int i = 0; i < 4; i++) HealOne(pk, i); }

    private static string Names(IEnumerable<ushort> moves) => string.Join('\n', moves.Where(m => m != 0).Select(m => GameInfo.Strings.Move[m]));

    private static async Task SuggestMoves(EntityEditor ed, bool random)
    {
        var moves = new ushort[4];
        ed.PreparePKM().GetMoveSet(moves, random);
        if (moves[0] == 0)
        {
            Dialogs.Toast("No move suggestions for this Pokémon.", "info");
            return;
        }
        var now = new ushort[4];
        ed.Pk.GetMoves(now);
        if (ed.Pk.IsEgg ? now.SequenceEqual(moves) : moves.All(now.Contains))
        {
            Dialogs.Toast("The current moves match the suggestions.", "check");
            return;
        }
        if (!await Dialogs.Confirm("Use these moves?", Names(moves), "Use them"))
            return;
        ed.Change(pk =>
        {
            pk.SetMoves(moves);
            if (pk is ITechRecord tr)
            {
                tr.ClearRecordFlags();
                tr.SetRecordFlags(moves, new LegalityAnalysis(pk).Info.EvoChainsAllGens.Get(pk.Context));
            }
            Heal(pk);
        });
    }

    private static async Task SuggestRelearn(EntityEditor ed)
    {
        var moves = new ushort[4];
        ed.CheckNow().GetSuggestedRelearnMoves(moves);
        var now = new ushort[4];
        ed.Pk.GetRelearnMoves(now);
        if (moves.SequenceEqual(now))
        {
            Dialogs.Toast("The relearn moves match the suggestions.", "shield-check");
            return;
        }
        var names = Names(moves);
        if (await Dialogs.Confirm("Use these relearn moves?", names.Length == 0 ? "This encounter has none, so they will be cleared." : names, "Use them"))
            ed.Change(pk => pk.SetRelearnMoves(moves));
    }
}
