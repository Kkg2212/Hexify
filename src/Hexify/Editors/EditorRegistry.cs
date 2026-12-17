using PKHeX.Core;

namespace Hexify.Editors;

/// <summary>Every save tool, with the same availability rules as PKHeX's SAV tab.</summary>
public static partial class EditorRegistry
{
    private static readonly List<ToolInfo> Tools = [];
    public static IReadOnlyList<ToolInfo> All => Tools;

    public const string Player = "Player", World = "World and progress", Extras = "Side activities", Online = "Online and events", Advanced = "Advanced";
    public static readonly string[] Groups = [Player, World, Extras, Online, Advanced];

    private static void Add(string id, string title, string icon, string group, string about, Func<SaveFile, bool> available, Func<SaveEditor> create, string? key = null)
        => Tools.Add(new ToolInfo(id, title, icon, group, about, available, create, key is null ? null : "Main." + key));

    public static IEnumerable<ToolInfo> For(SaveFile sav) => !sav.State.Exportable || sav is BulkStorage ? [] : Tools.Where(t => t.Available(sav));
    public static ToolInfo? Find(string id) => Tools.Find(t => t.Id == id);

    static EditorRegistry()
    {
        RegisterCommon();
        RegisterClassic();
        RegisterModern();
        RegisterAdvanced();
    }

    static partial void RegisterCommon();
    /// <summary>Tools for Generations 1 to 5.</summary>
    static partial void RegisterClassic();
    /// <summary>Tools for Generations 7 to 9.</summary>
    static partial void RegisterModern();
    /// <summary>Raw blocks and other tools for every game.</summary>
    static partial void RegisterAdvanced();
}
