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

    public static string FirstProblem(LegalityLocalizationContext context)
    {
        using var lines = new StringReader(context.Report(false));
        while (lines.ReadLine() is { } line)
            if (!string.IsNullOrWhiteSpace(line))
                return line;
        return context.Settings.Lines.AnalysisUnavailable;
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
        var lines = context.Settings.Lines;
        if (!analysis.Parsed)
            return Dialogs.Alert("Legality report", lines.AnalysisUnavailable);

        var pk = analysis.Info.Entity;
        var summary = context.Report(false);
        var details = context.Report(true);
        var status = analysis.Valid ? Ui.Chip(lines.Legal, "ok", "shield-check") : Ui.Chip(lines.SInvalid, "bad", "shield-alert");
        var heading = Ui.Row("Auto,*,Auto", 12, Ui.Img(Sprite.Pokemon(pk), 68, 56),
            Ui.V(3, Ui.Txt(context.GetSpeciesName(pk.Species), "h2"), Ui.Txt($"Level {pk.CurrentLevel} · {pk.Version}", "muted")).Mid(), status.Mid());
        var text = new SelectableTextBlock { Text = summary, TextWrapping = TextWrapping.Wrap, LineHeight = 20 }.Id("legality-text");
        var scroll = Ui.Scroll(text).Also(s => s.MaxHeight = 360);
        var toggle = new CheckBox { Content = "Show all checks and encounter details" }.Id("legality-details");
        toggle.IsCheckedChanged += (_, _) =>
        {
            text.Text = toggle.IsChecked == true ? details : summary;
            scroll.ScrollToHome();
        };
        var body = Ui.V(12, heading, Ui.Line(), toggle, scroll);
        var copy = Ui.Btn("Copy full report", async () =>
        {
            try
            {
                await Files.Copy(Export(analysis, details), "Legality report copied");
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or NotSupportedException or UnauthorizedAccessException)
            {
                Dialogs.Toast(ex.Message, "triangle-alert", bad: true);
            }
        }, "clipboard-copy");
        return Dialogs.Sheet("Legality report", body, 580, "shield-check", copy);
    }

    internal static string Export(LegalityAnalysis analysis, string details)
    {
        var verbose = Session.Current.Settings.Display.ExportLegalityVerboseProperties;
        var encounter = analysis.EncounterOriginal.GetTextLines(verbose, Loc.Language);
        return details + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, encounter);
    }
}
