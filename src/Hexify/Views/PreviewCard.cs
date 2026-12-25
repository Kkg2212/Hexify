using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views;

/// <summary>Hover card for a Pokémon: the essentials, its moves, where it came from and the first legality problem.</summary>
public static class PreviewCard
{
    public static Control Build(PKM pk, StorageSlotType type)
    {
        var s = Session.Current;
        var str = GameInfo.Strings;
        var la = pk.GetType() == s.Sav.PKMType ? new LegalityAnalysis(pk, s.Sav.Personal, type) : new LegalityAnalysis(pk, type);
        var ctx = LegalityLocalizationContext.Create(la, Loc.Language);
        var name = str.Species[pk.Species];
        var title = pk.Nickname.Equals(name, StringComparison.OrdinalIgnoreCase) || !pk.IsNicknamed ? name : $"{pk.Nickname} ({name})";

        var facts = new List<string>();
        if (pk.Format >= 3) facts.Add($"{str.Natures[(int)pk.Nature]}, {str.Ability[pk.Ability]}");
        if (pk.Format >= 2 && pk.HeldItem > 0) facts.Add($"Holding {str.GetItemStrings(pk.Context, pk.Version)[pk.HeldItem]}");
        facts.Add($"IVs {pk.IV_HP}/{pk.IV_ATK}/{pk.IV_DEF}/{pk.IV_SPA}/{pk.IV_SPD}/{pk.IV_SPE}");
        if (pk is not IAwakened && pk.EVTotal > 0) facts.Add($"EVs {pk.EV_HP}/{pk.EV_ATK}/{pk.EV_DEF}/{pk.EV_SPA}/{pk.EV_SPD}/{pk.EV_SPE}");
        facts.Add(Privacy.Hidden ? $"OT {pk.OriginalTrainerName}" : $"OT {pk.OriginalTrainerName} ({pk.DisplayTID.ToString(pk.TrainerIDDisplayFormat.GetTrainerIDFormatStringTID())})");

        var moves = Ui.V(3);
        var results = la.Info.Moves;
        for (int i = 0; i < 4; i++)
        {
            var move = pk.GetMove(i);
            if (move == 0 || move >= str.Move.Count)
                continue;
            moves.Children.Add(Ui.Hz(7, Ui.Img(Sprite.TypeIcon(MoveInfo.GetType(move, pk.Context), pk.Format), 16, 16), Ui.Txt(str.Move[move], la.Parsed && i < results.Length && !results[i].Valid ? "accent" : "")));
        }

        Control? hint = null;
        if (s.Settings.Hover.HoverSlotShowLegalityHint && !la.Valid && !Session.HaX)
            hint = Ui.Row("Auto,*", 6, Ui.Ico("info", 15).Res(Icon.ForegroundProperty, "Warn").Top(), Ui.Txt(LegalityView.Notes(la).Split('\n')[0], "muted small wrap"));
        Control? enc = null;
        if (s.Settings.Hover.HoverSlotShowEncounter)
        {
            var lines = new List<string>();
            LegalityFormatting.AddEncounterInfo(ctx, lines);
            enc = Ui.Txt(string.Join('\n', Privacy.Clean(lines).Where(l => !string.IsNullOrWhiteSpace(l))), "muted small wrap");
        }

        var head = Ui.Row("Auto,*", 10, new SpriteView(SpriteArt.Of(pk), 72, 60) { Zoom = 1.7 },
            Ui.V(2, Ui.Hz(6, Ui.Txt(title, "h3"), GenderMark(pk.Gender)), Ui.Hz(6, pk.Format >= 3 ? Ui.Img(Sprite.Ball(pk.Ball), 18, 18) : null, Ui.Txt(pk.IsEgg ? "Egg" : $"Level {pk.CurrentLevel}", "muted small"))).Mid());
        return Ui.V(9, head, Ui.Txt(string.Join('\n', facts), "small").Also(t => t.LineHeight = 18), moves, hint, enc is null ? null : Ui.Line(), enc).W(268).Pad(2);
    }

    public static Control? GenderMark(byte gender, double size = 14) => gender switch
    {
        0 => Ui.Ico("mars", size).Res(Icon.ForegroundProperty, "Male"),
        1 => Ui.Ico("venus", size).Res(Icon.ForegroundProperty, "Female"),
        _ => null,
    };
}
