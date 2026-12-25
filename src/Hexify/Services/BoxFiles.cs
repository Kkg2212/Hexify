using PKHeX.Core;

namespace Hexify.Services;

/// <summary>
/// Writes boxes as single Pokémon files, named and sorted into folders as PKHeX does. PKHeX's own export writes identical
/// Pokémon to the same file name, so all but one would be lost; here each further one gets a number.
/// </summary>
internal static class BoxFiles
{
    /// <returns>How many files were written.</returns>
    public static int Export(SaveFile sav, string destination, IFileNamer<PKM> namer, BoxExportSettings settings)
    {
        if (!sav.HasBox)
            return 0;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // most disks ignore case
        var data = new byte[sav.SIZE_PARTY];
        int slots = sav.BoxSlotCount, count = 0;
        var (first, last) = settings.Scope == BoxExportScope.Current ? (sav.CurrentBox, sav.CurrentBox) : (0, sav.BoxCount - 1);
        for (int box = first; box <= last; box++)
        {
            var folder = settings.FolderCreation == BoxExportFolderMode.FolderEachBox ? Path.Combine(destination, FolderName(sav, box, settings.FolderPrefix)) : destination;
            Directory.CreateDirectory(folder);
            for (int slot = 0; slot < slots && box * slots + slot < sav.SlotCount; slot++) // the last box can be shorter
            {
                var pk = sav.GetBoxSlotAtIndex(box, slot);
                if ((pk.Species == 0 || !pk.Valid) && settings.EmptySlots == BoxExportEmptySlots.Skip)
                    continue;
                var name = Prefix(settings.FileIndexPrefix, box, slot, slots) + Name(namer, pk);
                var path = Path.Combine(folder, $"{name}.{pk.Extension}");
                for (int n = 2; !used.Add(path.Normalize()); n++)
                    path = Path.Combine(folder, $"{name} ({n}).{pk.Extension}");
                if (sav.SIZE_BOXSLOT != sav.SIZE_PARTY)
                    pk.ForcePartyData(); // other tools like to see the stats
                pk.WriteDecryptedDataParty(data);
                File.WriteAllBytes(path, data);
                count++;
            }
        }
        return count;
    }

    private static string FolderName(SaveFile sav, int box, BoxExportFolderNaming mode)
    {
        var name = PathUtil.CleanFileName(sav is IBoxDetailNameRead r ? r.GetBoxName(box) : BoxDetailNameExtensions.GetDefaultBoxName(box));
        return mode switch { BoxExportFolderNaming.Index => $"{box + 1:00}", BoxExportFolderNaming.IndexBoxName => $"{box + 1:00} {name}", _ => name };
    }

    private static string Prefix(BoxExportIndexPrefix mode, int box, int slot, int slots) => mode switch
    {
        BoxExportIndexPrefix.InAll => $"{box * slots + slot:0000} - ",
        BoxExportIndexPrefix.InBox => $"{slot:00} - ",
        BoxExportIndexPrefix.InBoxAndSlot => $"{box + 1:00}-{slot:00} - ",
        _ => "",
    };

    private static string Name(IFileNamer<PKM> namer, PKM pk)
    {
        try { return PathUtil.CleanFileName(namer.GetName(pk)); }
        catch (Exception) { return "Name Error"; } // names come from the Pokémon's own, possibly damaged, data
    }
}
