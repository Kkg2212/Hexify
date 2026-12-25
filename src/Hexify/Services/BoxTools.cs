using PKHeX.Core;

namespace Hexify.Services;

/// <summary>Changes to many box slots at once, with the checks PKHeX's own helpers leave out.</summary>
internal static class BoxTools
{
    /// <summary>
    /// Let's Go stores the party and the partner as references to box slots. PKHeX protects the partner from bulk
    /// changes but not the party, so emptying such a slot would leave the party pointing at nothing.
    /// </summary>
    public static bool IsLinked(SaveFile sav, int index)
    {
        var flags = sav.GetBoxSlotFlags(index);
        return flags.IsParty() >= 0 || flags.HasFlag(StorageSlotSource.Starter);
    }

    /// <summary>Empties every slot from one box to another, except protected ones. Returns how many Pokémon were removed.</summary>
    public static int Clear(SaveFile sav, int first, int last) => KeepingLinked(sav, first, last, () => sav.ClearBoxes(first, last));

    /// <summary>Runs one of PKHeX's box tools. Returns how many Pokémon it changed.</summary>
    public static int Run(IBoxManip tool, SaveFile sav, int first, int last)
    {
        // PKHeX's version for Legends: Arceus deletes everyone who isn't fully trained, and the one for Let's Go
        // looks at effort values, which that game doesn't use.
        if (tool.Type == BoxManipType.DeleteUntrained && sav is (SAV8LA or SAV7b))
            tool = new BoxManipClear(BoxManipType.DeleteUntrained, IsUntrained);
        var param = new BoxManipParam(first, last, false);
        return IsDelete(tool) ? KeepingLinked(sav, first, last, () => tool.Execute(sav, param)) : tool.Execute(sav, param);
    }

    public static bool IsDelete(IBoxManip tool) => tool.Type.ToString().StartsWith("Delete", StringComparison.Ordinal);

    // Training raises effort levels in Legends: Arceus and awakening values in Let's Go. Effort values can come along from another game.
    private static bool IsUntrained(PKM pk) => pk.EVTotal == 0
        && pk is (IGanbaru { GV_HP: 0, GV_ATK: 0, GV_DEF: 0, GV_SPA: 0, GV_SPD: 0, GV_SPE: 0 } or IAwakened { AV_HP: 0, AV_ATK: 0, AV_DEF: 0, AV_SPA: 0, AV_SPD: 0, AV_SPE: 0 });

    // The engine's delete rules see a Pokémon but not its slot, so put back the linked ones they removed.
    private static int KeepingLinked(SaveFile sav, int first, int last, Func<int> delete)
    {
        var kept = new List<(int Index, byte[] Data)>();
        int end = Math.Min((last + 1) * sav.BoxSlotCount, sav.SlotCount);
        for (int i = first * sav.BoxSlotCount; i < end; i++)
        {
            if (!IsLinked(sav, i) || sav.GetBoxSlotAtIndex(i).Species == 0)
                continue;
            var data = new byte[sav.SIZE_BOXSLOT];
            sav.GetBoxSlotRaw(i, data);
            kept.Add((i, data));
        }
        int removed = delete();
        foreach (var (index, data) in kept)
        {
            if (sav.GetBoxSlotAtIndex(index).Species != 0)
                continue;
            sav.SetBoxSlotRaw(data, index);
            removed--;
        }
        return removed;
    }
}
