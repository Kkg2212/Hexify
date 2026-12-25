using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Views;

/// <summary>PKHeX's troubleshooting tools: force a save type, and open bytes pasted as hex.</summary>
public static class Troubleshoot
{
    public static async Task HexImport()
    {
        var hex = (await Files.Paste()).Trim();
        if (hex.Length == 0)
            hex = await Dialogs.Input("Paste the data as hex", "For example 4A 00 FF. Spaces and line breaks are ignored.", "", true) ?? "";
        if (hex.Length == 0)
            return;
        try { await Files.OpenData(Convert.FromHexString(string.Concat(hex.Where(c => !char.IsWhiteSpace(c)))), ""); }
        catch (FormatException) { await Dialogs.Error("That isn't hex data", "Use pairs of digits 0-9 and A-F."); }
    }

    public static async Task ForceLoad()
    {
        if (await Files.PickFile("Open as another game") is not { } path)
            return;
        var types = Enum.GetValues<SaveFileType>().Where(t => t != SaveFileType.None).ToArray();
        var handlers = SaveUtil.Handlers.ToList();
        handlers.Insert(0, new SaveHandlerDefault());
        (SaveFileType Type, GameVersion Version, LanguageID Language, int Handler) pick = (types[0], GameVersion.Any, LanguageID.None, 0);
        List<ComboItem> Versions() => [.. GameUtil.GameVersions.Where(v => v.SaveFileType == pick.Type).Distinct().Select(v => new ComboItem(GameInfo.GetVersionName(v) is { Length: > 0 } n ? n : v.ToString(), (int)v))];
        var versions = Versions();
        var f = new Form();
        var go = await Dialogs.Show<object>(close => Ui.V(16, Ui.Txt("Read it as which game?", "h2"), Ui.Txt("Use this when a save isn't recognised or opens as the wrong game", "muted wrap"),
            f.Row("Save type", f.Pick([.. types.Select((t, i) => new ComboItem(Loc.Words(t.ToString()), i))], () => Array.IndexOf(types, pick.Type), v => { pick.Type = types[v]; versions = Versions(); pick.Version = versions.Count == 0 ? GameVersion.Any : (GameVersion)versions[0].Value; })),
            f.Row("Version", f.Pick(() => versions, () => (int)pick.Version, v => pick.Version = (GameVersion)v), () => versions.Count > 1),
            f.Row("Language", f.PickEnum(() => pick.Language, v => pick.Language = v)),
            f.Row("Container", f.Pick([.. handlers.Select(h => Loc.Words(h.GetType().Name.Replace("SaveHandler", "")))], () => pick.Handler, v => pick.Handler = v), tip: "Only needed for files with extra data around the save"),
            Ui.Hz(8, Ui.Btn("Cancel", () => close(null)), Ui.Btn("Open", () => close(true), null, "primary")).Right()), 480);
        if (go is null)
            return;
        try
        {
            var data = await File.ReadAllBytesAsync(path);
            var hash = System.Security.Cryptography.SHA256.HashData(data); // before parsing, which can change the buffer
            SaveFile? Parse(byte[] bytes) => SaveUtil.TryGetSaveFileHandler(bytes, out var s, path, handlers[pick.Handler], new SaveTypeInfo(pick.Type, pick.Version, pick.Language)) ? s : null;
            if (Parse(data) is not { } sav)
            {
                await Dialogs.Error("The file doesn't fit that game", $"{data.Length:N0} bytes");
                return;
            }
            await Files.OpenSave(sav, path, hash, true, Parse);
        }
        catch (Exception ex) { await Dialogs.Error("Couldn't open the file", ex.Message, ex.ToString()); }
    }
}
