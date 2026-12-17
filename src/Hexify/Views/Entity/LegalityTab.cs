using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Views.Entity;
using PKHeX.Core;

namespace Hexify.Views;

public static partial class LegalityView
{
    public static Control BuildTab(EntityEditor editor)
    {
        var summary = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
        var details = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
        var full = Ui.Btn("Full report", () => _ = ShowReport(editor.CheckNow()), "file-text");
        var status = new ContentControl();
        var page = Ui.V(12, Ui.Row("*,Auto", 8, Ui.Txt("Legality", "h2"), full), status, summary,
            Ui.Line(), Ui.Txt("Encounter", "h3"), details);
        LegalityAnalysis? last = null;
        void Update()
        {
            if (editor.Legality is not { } analysis || ReferenceEquals(last, analysis))
                return;
            last = analysis;
            var context = LegalityLocalizationContext.Create(analysis, Loc.Language);
            var lines = context.Settings.Lines;
            status.Content = analysis.Valid ? Ui.Chip(lines.Legal, "ok", "shield-check")
                : Ui.Chip(lines.SInvalid, "bad", "shield-alert");
            summary.IsVisible = !analysis.Valid;
            summary.Text = context.Report(false);
            var encounter = new List<string>();
            if (analysis.Parsed)
                LegalityFormatting.AddEncounterInfo(context, encounter);
            details.Text = encounter.Count > 0 ? string.Join(Environment.NewLine, encounter) : lines.AnalysisUnavailable;
        }
        page.AttachedToVisualTree += (_, _) => { editor.LegalityChanged += Update; Update(); };
        page.DetachedFromVisualTree += (_, _) => editor.LegalityChanged -= Update;
        return page;
    }
}
