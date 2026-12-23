using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Editors;
using Hexify.Services;

namespace Hexify.Views;

/// <summary>All tools the open save supports, grouped and searchable.</summary>
public sealed class ToolsPage : AppPage
{
    public override string Title => "All tools";
    public override bool ShowsEntity => false;
    private readonly TextBox _search = new() { PlaceholderText = "Filter tools", Width = 220 };
    public override IEnumerable<Control> Actions => [_search];

    public ToolsPage()
    {
        _search.TextChanged += (_, _) => Build();
        Build();
    }

    private void Build()
    {
        var q = Picker.Fold(_search.Text ?? "");
        var tools = EditorRegistry.For(Session.Current.Sav).Where(t => q.Length == 0 || Picker.Fold(t.DisplayTitle + " " + t.About).Contains(q)).ToList();
        if (tools.Count == 0)
        {
            Content = Ui.Empty("wrench", q.Length == 0 ? "No save file is open" : "No tool matches", q.Length == 0 ? "Open a save to edit its trainer, bag, Pokédex and more." : $"Nothing is called “{_search.Text?.Trim()}”. Try a shorter word.", q.Length == 0 ? Ui.Btn("Open file…", () => Files.OpenDialog().Forget(), null, "primary") : null);
            return;
        }
        Content = Ui.Scroll(Fit.Page(Ui.V(24, EditorRegistry.Groups.Select(g =>
        {
            var list = tools.Where(t => t.Group == g).OrderBy(t => t.DisplayTitle, StringComparer.CurrentCulture).ToList();
            return list.Count == 0 ? null : Ui.Section(g, AdaptiveGrid.Create(300, 5, list.Select(t => (Control)HomePage.ToolRow(t)), 4, even: true, aligned: true));
        })).Pad(24, 8, 24, 32), 1120));
    }
}
