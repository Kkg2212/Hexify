using Avalonia.Input;
using PKHeX.Core;
using static PKHeX.Core.MessageStrings;

namespace Hexify.Services;

/// <summary>The Pokémon editor as seen by the rest of the app.</summary>
public interface IEntityEditor : IPKMView
{
    /// <summary>The slot the current Pokémon was opened from, and where Apply writes to.</summary>
    ISlotInfo? Target { get; }
    bool HasUnappliedChanges { get; }
    /// <summary>The game manages the current slot (daycare, GTS, locked box slots), so its Pokémon can only be looked at.</summary>
    bool IsReadOnly { get; }
    Task<bool> Open(PKM pk, ISlotInfo? from);
    void SetTarget(ISlotInfo? slot);
    Task<bool> Apply();
    void NotifyWritten();
    bool MatchesOriginal(ISlotInfo slot);
    void ReloadTarget();
}

/// <summary>What happens when slots are clicked, dropped on or changed from a menu. Mirrors PKHeX's rules and messages.</summary>
public static class SlotActions
{
    private static Session S => Session.Current;
    public static IEntityEditor Editor { get; set; } = null!;

    private static PKM? _copy;
    public static string? CopiedName => _copy is null ? null : Name(_copy);
    public static bool CanPaste => _copy is not null;
    public static event Action? ClipboardChanged;
    internal static void ClearClipboard() { _copy = null; ClipboardChanged?.Invoke(); }

    // Keep the full entity, including data a text set cannot represent.
    public static void Copy(PKM pk)
    {
        if (pk.Species == 0) return;
        _copy = pk.Clone();
        ClipboardChanged?.Invoke();
        Dialogs.Toast($"Copied {Name(pk)}. Select a slot and paste.", "copy");
    }

    private static string Name(PKM pk) => pk.Species < GameInfo.Strings.Species.Count ? GameInfo.Strings.Species[pk.Species] : "Pokémon";
    private static bool Selected(ISlotInfo slot) => Editor.Target is { } t && Session.SameSlot(t, slot);

    public static async Task View(ISlotInfo slot)
    {
        if (slot.Read(S.Sav).Species == 0 && !slot.CanWriteTo(S.Sav))
        {
            Dialogs.Toast("This slot is read-only.", "lock");
            return;
        }
        await Editor.Open(slot.Read(S.Sav), CopyPartySlot(slot));
    }

    // SlotInfoParty.WriteTo rewrites its own index when the party is compacted.
    // Hand the engine a private destination, never the one bound to a visible control.
    private static ISlotInfo CopyPartySlot(ISlotInfo slot) => slot is SlotInfoParty p ? new SlotInfoParty(p.Slot) : slot;

    public static async Task<bool> Paste(ISlotInfo slot)
    {
        if (_copy is null) return false;
        slot = CopyPartySlot(slot);
        var pk = _copy.Clone();
        if (!await Store(slot, pk)) return false;
        Dialogs.Toast($"Pasted {Name(pk)} into {S.Describe(slot)}", "clipboard-paste", "Undo", S.History.UndoCurrent());
        return true;
    }

    /// <summary>Writes the editor's Pokémon into a slot.</summary>
    public static async Task<bool> Set(ISlotInfo slot, bool verbatim = false)
    {
        if (!Editor.EditsComplete)
        {
            Dialogs.Toast("Choose a species first.", "triangle-alert", bad: true);
            return false;
        }
        if (!verbatim && !Editor.HasUnappliedChanges && Editor.MatchesOriginal(slot) && slot.Read(S.Sav).Species != 0)
            return true;
        slot = CopyPartySlot(slot);
        var pk = Editor.PreparePKM();
        if (!await Store(slot, pk, verbatim, fromEditor: true))
            return false;
        Editor.SetTarget(slot);
        Editor.NotifyWritten();
        return true;
    }

    /// <summary>Writes any Pokémon into a slot after converting it and asking about incompatibilities.</summary>
    internal static async Task<bool> Store(ISlotInfo slot, PKM pk, bool verbatim = false, bool fromEditor = false)
    {
        var sav = S.Sav;
        if (pk.GetType() != sav.PKMType)
        {
            var converted = EntityConverter.ConvertToType(pk, sav.PKMType, out var result);
            if (converted is null)
            {
                await Dialogs.Error("This Pokémon can't move to this game", result.GetDisplayString(pk, sav.PKMType));
                return false;
            }
            pk = converted;
        }
        if (!await CheckWritable(slot, pk))
            return false;
        if (sav is ILangDeviantSave il && !EntityConverter.IsCompatibleGB(pk, il.Japanese, pk.Japanese))
        {
            await Dialogs.Error("Language mismatch", EntityConverterResult.IncompatibleLanguageGB.GetIncompatibleGBMessage(pk, il.Japanese));
            return false;
        }
        var errata = sav.EvaluateCompatibility(pk);
        if (errata.Count != 0 && !await Dialogs.Confirm("Some data doesn't fit this game", string.Join('\n', errata), "Store anyway"))
            return false;
        // Only an edit to the same, unchanged source may replace an occupant silently.
        bool editing = fromEditor && Editor.MatchesOriginal(slot) && slot.Read(sav).Species == pk.Species;
        if (!editing && !await ConfirmReplacement(slot, pk, fromEditor))
            return false;
        var settings = verbatim ? EntityImportSettings.Verbatim : default;
        if (!ReferenceEquals(sav, S.Sav) || !S.Write(slot, pk, settings)) return false;
        if (!fromEditor && Selected(slot)) Editor.ReloadTarget();
        return true;
    }

    private static async Task<bool> ConfirmReplacement(ISlotInfo slot, PKM incoming, bool fromEditor = false)
    {
        var current = slot.Read(S.Sav);
        bool draft = !fromEditor && Selected(slot) && Editor.HasUnappliedChanges;
        if (current.Species == 0 && !draft) return true;
        var name = current.Species == 0 ? "this draft" : Name(current);
        var message = $"Put {Name(incoming)} in {S.Describe(slot)}?" + (draft ? " Unapplied edits here will be discarded." : "");
        return await Dialogs.Ask($"Replace {name}?", message, ["Replace", "Cancel"], primary: 1) == 0;
    }

    private static async Task<bool> CheckWritable(ISlotInfo slot, PKM pk)
    {
        if (!slot.CanWriteTo(S.Sav))
        {
            Dialogs.Toast("This slot is read-only.", "lock");
            return false;
        }
        switch (slot.CanWriteTo(S.Sav, pk))
        {
            case WriteBlockedMessage.None: return true;
            case WriteBlockedMessage.InvalidPartyConfiguration: await Dialogs.Alert("The party needs a Pokémon", MsgSaveSlotEmpty); return false;
            case WriteBlockedMessage.InvalidDestination: await Dialogs.Alert("This slot is locked", MsgSaveSlotLocked); return false;
            default: await Dialogs.Alert("This slot can't hold that Pokémon"); return false;
        }
    }

    // Some games keep team membership outside the pointer list used by the
    // engine's region checks. Inspect every destination before replacing a box.
    internal static bool IsProtectedBox(SaveFile sav, int box)
    {
        for (int i = 0; i < sav.BoxSlotCount; i++)
        {
            var flags = sav.GetBoxSlotFlags(box, i);
            if (flags.IsOverwriteProtected() || flags.IsParty() >= 0)
                return true;
        }
        return false;
    }

    // Let's Go stores the party and partner as references into box storage.
    // Swapping moves the references. Clearing the source would leave them dangling.
    private static bool CanClear(ISlotInfo slot)
    {
        if (S.Sav is not SAV7b sav || slot is not SlotInfoBox box) return true;
        var flags = sav.GetBoxSlotFlags(box.Box, box.Slot);
        if (flags.IsParty() < 0 && !flags.HasFlag(StorageSlotSource.Starter)) return true;
        Dialogs.Toast("This Pokémon is in the party or is your partner. Swap slots to move it.", "lock", bad: true);
        return false;
    }

    public static async Task Delete(ISlotInfo slot)
    {
        var pk = slot.Read(S.Sav);
        if (pk.Species == 0 || !CanClear(slot) || !await CheckWritable(slot, S.Sav.BlankPKM)) return;
        if (slot is SlotInfoParty party && S.Sav.IsPartyAllEggs(party.Slot))
        {
            await Dialogs.Alert("Keep one party member", "The party needs at least one Pokémon that isn't an egg.");
            return;
        }
        var where = S.Describe(slot);
        if (await Dialogs.Ask($"Remove {Name(pk)}?", $"Remove this Pokémon from {where}?" +
            (Selected(slot) && Editor.HasUnappliedChanges ? " Its unapplied edits will be discarded." : ""), ["Remove", "Cancel"], primary: 1) != 0) return;
        bool selected = Selected(slot);
        var shifted = ShiftedPartyDraft(slot);
        if (!S.Delete(CopyPartySlot(slot))) return;
        if (selected) Editor.ReloadTarget();
        else if (shifted is not null) Editor.SetTarget(shifted);
        Dialogs.Toast($"Removed {Name(pk)} from {where}", "trash-2", "Undo", S.History.UndoCurrent());
    }

    // Removing a member also moves every later member left. Only carry a draft
    // along if it still belongs to the original occupant before the move.
    private static SlotInfoParty? ShiftedPartyDraft(ISlotInfo from)
    {
        if (from is SlotInfoParty source && Editor.Target is SlotInfoParty target &&
            target.Slot > source.Slot && target.Slot < S.Sav.PartyCount &&
            Editor.HasUnappliedChanges && Editor.MatchesOriginal(target))
            return new SlotInfoParty(target.Slot - 1);
        return null;
    }

    /// <summary>Drag and drop between two slots: swap by default, Shift copies, Alt replaces, Ctrl/Cmd skips automatic fixes.</summary>
    public static async Task Drop(ISlotInfo from, ISlotInfo to, KeyModifiers keys)
    {
        if (Session.SameSlot(from, to))
            return;
        if (!from.CanWriteTo(S.Sav) || !to.CanWriteTo(S.Sav))
        {
            Dialogs.Toast("That slot is read-only.", "lock", bad: true);
            return;
        }
        bool verbatim = (keys & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        bool copy = keys.HasFlag(KeyModifiers.Shift), replace = keys.HasFlag(KeyModifiers.Alt);
        if (replace && !copy && !CanClear(from)) return;
        // A cross-storage move can clear the party slot even though the engine allows writing blanks.
        if (!copy && from is SlotInfoParty member && to is not SlotInfoParty &&
            (replace || to.Read(S.Sav).Species == 0) && S.Sav.IsPartyAllEggs(member.Slot))
        {
            await Dialogs.Alert("Keep one party member", "The party needs at least one Pokémon that isn't an egg.");
            return;
        }
        bool sourceSelected = Selected(from), targetSelected = Selected(to);
        if ((copy || replace) && !await ConfirmReplacement(to, from.Read(S.Sav))) return;
        var keepDraft = Editor.HasUnappliedChanges;
        var shifted = !copy && from is SlotInfoParty && (replace || to.Read(S.Sav).Species == 0)
            ? ShiftedPartyDraft(from) : null;
        from = CopyPartySlot(from);
        to = CopyPartySlot(to);
        var ok = copy ? S.Clone(from, to, verbatim)
            : replace ? S.Overwrite(from, to, verbatim)
            : S.Swap(from, to, verbatim);
        if (!ok)
        {
            await Dialogs.Alert("That move isn't allowed", MsgSaveSlotEmpty);
            return;
        }
        if (!copy && (sourceSelected || (targetSelected && !replace)))
        {
            // Slot notifications can refresh the old selection before the drag finishes.
            // Moving to an empty party position appends. Overwriting a later member
            // removes the source first, shifting the destination one place left.
            if (from is SlotInfoParty src && to is SlotInfoParty dst)
            {
                int index = replace && src.Slot < dst.Slot ? dst.Slot - 1 : dst.Slot;
                to = new SlotInfoParty(Math.Min(index, S.Sav.PartyCount - 1));
            }
            Editor.SetTarget(sourceSelected ? to : from);
            if (!keepDraft) Editor.ReloadTarget();
        }
        else if (targetSelected)
        {
            if (!copy && replace && from is SlotInfoParty a && to is SlotInfoParty b && a.Slot < b.Slot)
                Editor.SetTarget(new SlotInfoParty(Math.Min(b.Slot - 1, S.Sav.PartyCount - 1)));
            Editor.ReloadTarget();
        }
        else if (shifted is not null)
            Editor.SetTarget(shifted);
    }

    /// <summary>Files dropped from outside the app onto a slot.</summary>
    public static async Task DropFiles(IReadOnlyList<string> paths, ISlotInfo? to, KeyModifiers keys)
    {
        if (paths.Count == 0)
            return;
        var pk = to is null || Directory.Exists(paths[0]) ? null : FileUtil.GetSingleFromPath(paths[0], S.Sav);
        if (pk is null)
        {
            await Files.OpenPath(paths[0]);
            return;
        }
        to = CopyPartySlot(to!);
        if (await Store(to, pk, (keys & (KeyModifiers.Control | KeyModifiers.Meta)) != 0))
            Dialogs.Toast($"Added {GameInfo.Strings.Species[pk.Species]} to {S.Describe(to)}", "check", "Undo", S.History.UndoCurrent());
    }

    /// <summary>Writes a Pokémon to a temporary file so it can be dragged to Finder, Explorer or another app.</summary>
    public static string ExportTemp(PKM pk, bool encrypt = false)
    {
        pk = pk.Clone();
        pk.ForcePartyData();
        var path = FileUtil.GetPKMTempFileName(pk, encrypt);
        var data = new byte[pk.SIZE_PARTY];
        if (encrypt) pk.WriteEncryptedDataParty(data);
        else pk.WriteDecryptedDataParty(data);
        File.WriteAllBytes(path, data);
        CleanUp(path).Forget();
        return path;

        static async Task CleanUp(string path)
        {
            await Task.Delay(TimeSpan.FromSeconds(60));
            try { File.Delete(path); } catch (IOException) { }
        }
    }
}
