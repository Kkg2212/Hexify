using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views;

/// <summary>Use the same localized PKHeX analysis for hover hints, the full report and clipboard export.</summary>
public static partial class LegalityView
{
    public static int CountProblems(LegalityAnalysis analysis)
    {
        if (!analysis.Parsed) return 1;
        var count = analysis.Results.Count(check => !check.Valid);
        foreach (var move in analysis.Info.Moves)
            if (!move.Valid) count++;
        if (analysis.Info.Entity.Format >= 6)
            foreach (var move in analysis.Info.Relearn)
                if (!move.Valid) count++;
        return count;
    }

    public const string Explanation = "These notes describe differences from known encounters. They don’t predict in-game behavior. You can edit and save normally.";

    public static Control Badge(LegalityAnalysis analysis)
    {
        if (!analysis.Parsed) return Ui.Chip("No comparison", "", "info");
        if (analysis.Valid) return Ui.Chip("Standard encounter", "ok", "check");
        var count = CountProblems(analysis);
        return Ui.Chip(count <= 1 ? "1 note" : $"{count} notes", "warn", "info").Tip(Explanation);
    }

    // Use structured checks so translated diagnostic prefixes never become error labels.
    public static string Notes(LegalityAnalysis analysis)
    {
        if (!analysis.Parsed) return "No encounter comparison is available for this Pokémon.";
        if (analysis.Valid) return "The current details match a standard encounter.";
        var pk = analysis.Info.Entity;
        var lines = new List<string>();
        foreach (var result in analysis.Results.Where(r => !r.Valid))
        {
            lines.Add(result.Identifier switch
            {
                CheckIdentifier.Encounter => "The origin details differ from known encounters for this species.",
                CheckIdentifier.Shiny => "This shiny state differs from the recorded encounter.",
                CheckIdentifier.EVs => $"The effort values ({pk.EVTotal:N0} total) differ from standard training patterns.",
                CheckIdentifier.IVs => "The individual values differ from those expected for this encounter.",
                CheckIdentifier.Level => $"Level {pk.CurrentLevel} and met level {pk.MetLevel} differ from typical encounter or growth data.",
                CheckIdentifier.Ability => "The ability or its slot differs from the usual options for this Pokémon.",
                CheckIdentifier.Ball => "This Poké Ball is unusual for the recorded origin.",
                CheckIdentifier.Misc => "Other Pokémon data differs from the encounter record.",
                var id => $"{Loc.Words(id.ToString())} data differs from the standard encounter.",
            });
        }
        for (int i = 0; i < 4; i++)
        {
            if (!analysis.Info.Moves[i].Valid) lines.Add(MoveNote(pk.GetMove(i), i));
            if (pk.Format >= 6 && !analysis.Info.Relearn[i].Valid) lines.Add(MoveNote(pk.GetRelearnMove(i), i, true));
        }
        return lines.Count == 0 ? "Some details differ from a standard encounter." : string.Join("\n\n", lines.Distinct());
    }

    public static string MoveNote(ushort move, int index, bool relearn = false)
    {
        var name = move > 0 && move < GameInfo.Strings.Move.Count ? $" ({GameInfo.Strings.Move[move]})" : "";
        return $"{(relearn ? "Relearn slot" : "Move")} {index + 1}{name} differs from the usual move history for this Pokémon.";
    }

    public static Task ShowReport(PKM pk, StorageSlotType type = StorageSlotType.None)
    {
        var sav = Session.Current.Sav;
        var analysis = pk.GetType() == sav.PKMType ? new LegalityAnalysis(pk, sav.Personal, type) : new LegalityAnalysis(pk, type);
        return ShowReport(analysis);
    }

    public static Task ShowReport(LegalityAnalysis analysis)
    {
        var context = LegalityLocalizationContext.Create(analysis, Loc.Language);
        if (!analysis.Parsed)
            return Dialogs.Alert("Encounter notes", Notes(analysis));

        var pk = analysis.Info.Entity;
        var summary = Notes(analysis);
        var details = Privacy.Clean(context.Report(true), analysis.EncounterOriginal);
        var status = Badge(analysis);
        var heading = Ui.Row("Auto,*,Auto", 12, Ui.Img(Sprite.Pokemon(pk), 68, 56),
            Ui.V(3, Ui.Txt(context.GetSpeciesName(pk.Species), "h2"), Ui.Txt($"Level {pk.CurrentLevel} · {pk.Version}", "muted")).Mid(), status.Mid());
        var text = new SelectableTextBlock { Text = summary, TextWrapping = TextWrapping.Wrap, LineHeight = 20 }.Id("legality-text");
        var scroll = Ui.Scroll(text).Also(s => s.MaxHeight = 360);
        var toggle = new CheckBox { Content = "Show original PKHeX checks and encounter details" }.Id("legality-details");
        toggle.IsCheckedChanged += (_, _) =>
        {
            text.Text = toggle.IsChecked == true ? details : summary;
            scroll.ScrollToHome();
        };
        var body = Ui.V(12, heading, Ui.Txt(Explanation, "muted wrap"), Ui.Line(), toggle, scroll);
        var copy = Ui.Btn("Copy full report", async () =>
        {
            try
            {
                await Files.Copy(Export(analysis, details), "Report copied");
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or NotSupportedException or UnauthorizedAccessException)
            {
                Dialogs.Toast(ex.Message, "triangle-alert", bad: true);
            }
        }, "clipboard-copy");
        return Dialogs.Sheet("Encounter notes", body, 600, "info", copy);
    }

    internal static string Export(LegalityAnalysis analysis, string details)
    {
        var verbose = Session.Current.Settings.Display.ExportLegalityVerboseProperties;
        var encounter = analysis.EncounterOriginal.GetTextLines(verbose, Loc.Language);
        return details + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, Privacy.Clean(encounter, analysis.EncounterOriginal));
    }
}
