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
    Task<bool> Open(PKM pk, ISlotInfo? from);
    void SetTarget(ISlotInfo? slot);
    Task<bool> Apply();
    void NotifyWritten();
}

/// <summary>What happens when slots are clicked, dropped on or changed from a menu. Mirrors PKHeX's rules and messages.</summary>
public static class SlotActions
{
    private static Session S => Session.Current;
    public static IEntityEditor Editor { get; set; } = null!;

    public static async Task View(ISlotInfo slot)
    {
        var pk = slot.Read(S.Sav);
        if (pk.Species == 0)
        {
            Editor.SetTarget(slot);
            return;
        }
        await Editor.Open(pk, slot);
    }

    /// <summary>Writes the editor's Pokémon into a slot.</summary>
    public static async Task<bool> Set(ISlotInfo slot, bool verbatim = false)
    {
        if (!Editor.EditsComplete)
        {
            Dialogs.Toast("Choose a species and fix the highlighted fields first.", "triangle-alert", bad: true);
            return false;
        }
        var pk = Editor.PreparePKM();
        if (!await Store(slot, pk, verbatim))
            return false;
        Editor.SetTarget(slot);
        Editor.NotifyWritten();
        return true;
    }

    /// <summary>Writes any Pokémon into a slot after converting it and asking about incompatibilities.</summary>
    public static async Task<bool> Store(ISlotInfo slot, PKM pk, bool verbatim = false)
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
        var settings = verbatim ? EntityImportSettings.Verbatim : default;
        return S.Write(slot, pk, settings);
    }

    private static async Task<bool> CheckWritable(ISlotInfo slot, PKM pk)
    {
        switch (slot.CanWriteTo(S.Sav, pk))
        {
            case WriteBlockedMessage.None: return true;
            case WriteBlockedMessage.InvalidPartyConfiguration: await Dialogs.Alert("The party needs a Pokémon", MsgSaveSlotEmpty); return false;
            case WriteBlockedMessage.InvalidDestination: await Dialogs.Alert("This slot is locked", MsgSaveSlotLocked); return false;
            default: await Dialogs.Alert("This slot can't hold that Pokémon"); return false;
        }
    }

    public static async Task Delete(ISlotInfo slot)
    {
        if (slot.Read(S.Sav).Species == 0 || !await CheckWritable(slot, S.Sav.BlankPKM))
            return;
        if (S.Delete(slot))
            Dialogs.Toast($"Deleted from {S.Describe(slot)}", "trash-2", "Undo", S.History.Undo);
    }

    /// <summary>Drag and drop between two slots: swap by default, Shift copies, Alt replaces, Ctrl/Cmd skips automatic fixes.</summary>
    public static async Task Drop(ISlotInfo from, ISlotInfo to, KeyModifiers keys)
    {
        if (from.Equals(to))
            return;
        if (!from.CanWriteTo(S.Sav) || !to.CanWriteTo(S.Sav))
        {
            Dialogs.Toast("That slot is read-only.", "lock", bad: true);
            return;
        }
        bool verbatim = (keys & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        var ok = keys.HasFlag(KeyModifiers.Shift) ? S.Clone(from, to, verbatim)
            : keys.HasFlag(KeyModifiers.Alt) ? S.Overwrite(from, to, verbatim)
            : S.Swap(from, to, verbatim);
        if (!ok)
        {
            await Dialogs.Alert("That move isn't allowed", MsgSaveSlotEmpty);
            return;
        }
        if (Editor.Target is { } t && !keys.HasFlag(KeyModifiers.Shift) && t.Equals(from))
            Editor.SetTarget(to); // keep following the Pokémon that was moved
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
        if (await Store(to!, pk, (keys & (KeyModifiers.Control | KeyModifiers.Meta)) != 0))
            Dialogs.Toast($"Added {GameInfo.Strings.Species[pk.Species]} to {S.Describe(to!)}", "check", "Undo", S.History.Undo);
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
        _ = CleanUp(path);
        return path;

        static async Task CleanUp(string path)
        {
            await Task.Delay(TimeSpan.FromSeconds(60));
            try { File.Delete(path); } catch (IOException) { }
        }
    }
}
