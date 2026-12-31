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
        var full = Ui.Btn(Loc.Text("Full report"), () => ShowReport(editor.CheckNow()).Forget(), "file-text");
        var status = new ContentControl();
        var page = Ui.V(12, Ui.Row("*,Auto", 8, Ui.Txt(Loc.Text("Encounter notes"), "h2"), full), status, Ui.Txt(Explanation, "muted wrap"), Ui.Line(), summary,
            Ui.Line(), Ui.Txt("Encounter", "h3"), details);
        LegalityAnalysis? last = null;
        bool hidden = false;
        void Update()
        {
            if (editor.Legality is not { } analysis || ReferenceEquals(last, analysis) && hidden == Privacy.Hidden)
                return;
            (last, hidden) = (analysis, Privacy.Hidden);
            var context = LegalityLocalizationContext.Create(analysis, Loc.Language);
            var lines = context.Settings.Lines;
            status.Content = Badge(analysis);
            summary.Text = Notes(analysis);
            var encounter = new List<string>();
            if (analysis.Parsed)
                LegalityFormatting.AddEncounterInfo(context, encounter);
            details.Text = encounter.Count > 0 ? string.Join(Environment.NewLine, Privacy.Clean(encounter)) : lines.AnalysisUnavailable;
        }
        page.AttachedToVisualTree += (_, _) => { editor.LegalityChanged += Update; Update(); };
        page.DetachedFromVisualTree += (_, _) => editor.LegalityChanged -= Update;
        return page;
    }
}
