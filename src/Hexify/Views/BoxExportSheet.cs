using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Views;

/// <summary>Exports boxes as individual Pokémon files, with PKHeX's naming and folder options.</summary>
public static class BoxExportSheet
{
    public static Task Show(int currentBox)
    {
        var s = Session.Current;
        var settings = s.Settings.SlotExport.BoxExport;
        var f = new Form();
        var namers = EntityFileNamer.AvailableNamers;
        int namer = Math.Max(0, namers.ToList().FindIndex(n => n.Name == s.Settings.SlotExport.DefaultBoxExportNamer));
        var body = Ui.V(10,
            f.Row("What", f.Pick([$"Only {s.BoxName(currentBox)}", "Every box"], () => settings.Scope == BoxExportScope.Current ? 0 : 1, v => settings.Scope = v == 0 ? BoxExportScope.Current : BoxExportScope.All)),
            f.Row("Folders", f.PickEnum(() => settings.FolderCreation, v => settings.FolderCreation = v)),
            f.Row("Folder names", f.PickEnum(() => settings.FolderPrefix, v => settings.FolderPrefix = v), () => settings.FolderCreation == BoxExportFolderMode.FolderEachBox),
            f.Row("File names", f.Pick([.. namers.Select(n => n.Name)], () => namer, v => { namer = v; s.Settings.SlotExport.DefaultBoxExportNamer = namers[v].Name; })),
            f.Row("Number files", f.PickEnum(() => settings.FileIndexPrefix, v => settings.FileIndexPrefix = v)),
            f.Row("Empty slots", f.PickEnum(() => settings.EmptySlots, v => settings.EmptySlots = v)));
        return Dialogs.Show<object>(close => Ui.V(16, Ui.Txt("Export Pokémon as files", "h2"), body,
            Ui.Hz(8, Ui.Btn("Cancel", () => close(null)), Ui.Btn("Choose folder…", async () =>
            {
                if (await Files.PickFolder("Export Pokémon to") is not { } path)
                    return;
                s.Sav.CurrentBox = currentBox;
                var count = await Task.Run(() => BoxExport.Export(s.Sav, path, namers[namer], settings));
                s.Settings.Save();
                close(null);
                Dialogs.Toast($"Exported {count:N0} Pokémon", "folder", "Show", () => Shell.Reveal(path));
            }, "folder-open", "primary")).Right()), 480);
    }
}
