using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views.Entity;

/// <summary>Searchable move history. All edits, including suggestions, stay on a clone until Apply.</summary>
public static class RecordSheets
{
    public static Task TechRecords(EntityEditor editor) => Show(editor, "Move records", pk =>
    {
        var record = (ITechRecord)pk;
        var analysis = new LegalityAnalysis(pk);
        return new Records(record.Permit.RecordPermitIndexes.ToArray(),
            [new("Learned", record.GetMoveRecordFlag, record.SetMoveRecordFlag)],
            [("Current moves", () => record.SetRecordFlags(pk, TechnicalRecordApplicatorOption.LegalCurrent)),
             ("All compatible", () => record.SetRecordFlags(pk, TechnicalRecordApplicatorOption.LegalAll)),
             ("Clear", () => record.ClearRecordFlags())],
            i => record.Permit.IsRecordPermitted(i) || record.IsRecordPermitted(analysis.Info.EvoChainsAllGens.Get(pk.Context), i));
    });

    public static Task MoveShop(EntityEditor editor) => Show(editor, "Move shop", pk =>
    {
        var shop = (IMoveShop8Mastery)pk;
        return new Records(shop.Permit.RecordPermitIndexes.ToArray(),
            [new("Purchased", shop.GetPurchasedRecordFlag, shop.SetPurchasedRecordFlag),
             new("Mastered", shop.GetMasteredRecordFlag, shop.SetMasteredRecordFlag)],
            [("Current moves", () => { shop.ClearMoveShopFlags(); shop.SetMoveShopFlags(pk); }),
             ("All compatible", () => { shop.ClearMoveShopFlags(); shop.SetMoveShopFlagsAll(pk); }),
             ("Clear", () => shop.ClearMoveShopFlags())], shop.Permit.IsRecordPermitted);
    });

    public static Task PlusRecords(EntityEditor editor) => Show(editor, "Plus moves", pk =>
    {
        var plus = (IPlusRecord)pk;
        var permit = (IPermitPlus)pk.PersonalInfo;
        return new Records(permit.PlusMoveIndexes.ToArray(),
            [new("Plus", plus.GetMovePlusFlag, plus.SetMovePlusFlag)],
            [("Natural", () => plus.SetPlusFlags(pk, permit, PlusRecordApplicatorOption.LegalCurrent)),
             ("Include TMs", () => plus.SetPlusFlags(pk, permit, PlusRecordApplicatorOption.LegalCurrentTM)),
             ("Seeds and TMs", () => plus.SetPlusFlags(pk, permit, PlusRecordApplicatorOption.LegalSeedTM)),
             ("Clear", () => plus.ClearPlusFlags(permit.PlusCountTotal))]);
    });

    private sealed record Flag(string Label, Func<int, bool> Get, Action<int, bool> Set);
    private sealed record Records(ushort[] Moves, Flag[] Flags, (string Label, Action Run)[] Presets, Func<int, bool>? Compatible = null);

    private static async Task Show(EntityEditor editor, string title, Func<PKM, Records> create)
    {
        var original = editor.Pk;
        var copy = original.Clone();
        var records = create(copy);
        var accepted = await Dialogs.Show<bool>(close => Build(title, copy, records, close), 540);
        if (accepted && editor.Pk == original && !copy.Data.SequenceEqual(original.Data))
            editor.Replace(copy);
    }

    private static Control Build(string title, PKM pk, Records records, Action<bool> close)
    {
        var names = GameInfo.Strings.Move;
        var search = new TextBox { PlaceholderText = "Find a move by name or number" }.Id("record-search");
        var selected = new CheckBox { Content = "Checked only" };
        var list = new ListBox { Height = 330 }.Id("record-list");
        var count = Ui.Txt("", "small muted");
        var indexes = Enumerable.Range(0, records.Moves.Length).Where(i => records.Moves[i] != 0)
            .OrderBy(i => names[records.Moves[i]], StringComparer.CurrentCultureIgnoreCase).ToArray();
        bool HasFlag(int i) => records.Flags.Any(f => f.Get(i));
        void UpdateCount() => count.Text = $"{indexes.Count(HasFlag)} of {indexes.Length} moves checked";
        void Refresh()
        {
            var term = search.Text?.Trim() ?? "";
            list.ItemsSource = indexes.Where(i => (selected.IsChecked != true || HasFlag(i)) &&
                (names[records.Moves[i]].Contains(term, StringComparison.CurrentCultureIgnoreCase) || records.Moves[i].ToString() == term)).ToArray();
            UpdateCount();
        }
        list.ItemTemplate = new FuncDataTemplate<int>((i, _) =>
        {
            var move = records.Moves[i];
            var name = names[move];
            var labels = Ui.Hz(6, Ui.Img(Sprite.TypeIcon(MoveInfo.GetType(move, pk.Context), pk.Format), 18, 18), Ui.Txt(name));
            if (records.Compatible?.Invoke(i) == false)
                labels.Children.Add(Ui.Ico("triangle-alert", 14).Res(Icon.ForegroundProperty, "Warn").Tip("This move isn't normally available."));
            var flags = Ui.Hz(10);
            foreach (var f in records.Flags)
            {
                var check = new CheckBox { Content = f.Label, IsChecked = f.Get(i) }.Named($"{name} · {f.Label}");
                check.IsCheckedChanged += (_, _) =>
                {
                    f.Set(i, check.IsChecked == true);
                    if (selected.IsChecked == true && !HasFlag(i)) Refresh();
                    else UpdateCount();
                };
                flags.Children.Add(check);
            }
            return Ui.Row("*,Auto", 8, labels, flags);
        });
        search.TextChanging += (_, _) => Refresh();
        selected.IsCheckedChanged += (_, _) => Refresh();
        var presets = Ui.Wrap(6);
        foreach (var (label, run) in records.Presets)
            presets.Children.Add(Ui.Btn(label, () => { run(); Refresh(); }, null, "small"));
        Refresh();
        var actions = Ui.Hz(8, Ui.Btn("Cancel", () => close(false)), Ui.Btn("Apply", () => close(true), "check", "primary"));
        return Ui.V(10, Ui.Txt(title, "h2"), Ui.Row("*,Auto", 10, search, selected), presets, list, Ui.Row("*,Auto", 8, count, actions));
    }
}
