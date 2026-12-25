using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using PKHeX.Core;
using static PKHeX.Core.MessageStrings;

namespace Hexify.Services;

/// <summary>Opening, saving and sharing files.</summary>
public static class Files
{
    private static Session S => Session.Current;
    /// <summary>The main window; provides file pickers and the clipboard.</summary>
    public static TopLevel? Top { get; set; }
    /// <summary>Raised when something asks to see the boxes after data was loaded.</summary>
    public static event Action<string>? NavigateRequested;
    public static void GoTo(string page) => NavigateRequested?.Invoke(page);

    private static readonly FilePickerFileType All = new("All files") { Patterns = ["*"], AppleUniformTypeIdentifiers = ["public.data"], MimeTypes = ["*/*"] };

    // Pickers
    public static List<string> LocalPaths(IEnumerable<IStorageItem>? items)
        => items?.Select(i => i.TryGetLocalPath()).OfType<string>().ToList() ?? [];

    public static async Task<string?> PickFile(string title, params FilePickerFileType[] types)
    {
        if (Top?.StorageProvider is not { } p)
            return null;
        var r = await p.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, FileTypeFilter = [.. types, All] });
        return LocalPaths(r).FirstOrDefault();
    }

    public static async Task<string?> PickFolder(string title)
    {
        if (Top?.StorageProvider is not { } p)
            return null;
        return LocalPaths(await p.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title })).FirstOrDefault();
    }

    public static async Task<string?> PickSave(string title, string suggestedName, string extension = "", string? folder = null)
    {
        if (Top?.StorageProvider is not { } p)
            return null;
        var options = new FilePickerSaveOptions { Title = title, SuggestedFileName = PathUtil.CleanFileName(suggestedName), ShowOverwritePrompt = true };
        if (extension.Length != 0)
        {
            options.DefaultExtension = extension;
            options.FileTypeChoices = [new FilePickerFileType(extension.ToUpperInvariant()) { Patterns = [$"*.{extension}"] }, All];
        }
        if (folder is not null && Directory.Exists(folder))
            options.SuggestedStartLocation = await p.TryGetFolderFromPathAsync(new Uri(folder));
        return (await p.SaveFilePickerAsync(options))?.TryGetLocalPath();
    }

    public static async Task<bool> SaveBytes(string title, string name, string extension, byte[] data)
    {
        if (await PickSave(title, name, extension) is not { } path)
            return false;
        return await TryWrite(path, data);
    }

    private static async Task<bool> TryWrite(string path, byte[] data)
    {
        try
        {
            await File.WriteAllBytesAsync(path, data);
            Dialogs.Toast($"Saved {Path.GetFileName(path)}", "file-down");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialogs.Error("Couldn't save the file", ex.Message);
            return false;
        }
    }

    // Opening
    public static async Task OpenDialog()
    {
        if (await PickFile("Open a save file or Pokémon") is { } path)
            await OpenPath(path);
    }

    public static async Task<bool> OpenPath(string path)
    {
        if (Directory.Exists(path))
        {
            await LoadBoxes(path);
            return true;
        }
        byte[] data;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) { await Dialogs.Error("That file no longer exists", path); return false; }
            if (FileUtil.IsFileTooBig(info.Length)) { await Dialogs.Error("That file is too large to be a save", $"{path}\n{info.Length:N0} bytes"); return false; }
            if (FileUtil.IsFileTooSmall(info.Length)) { await Dialogs.Error("That file is too small to hold Pokémon data", $"{path}\n{info.Length:N0} bytes"); return false; }
            data = await File.ReadAllBytesAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialogs.Error("Couldn't read the file", ex.Message);
            return false;
        }
        return await OpenData(data, path);
    }

    public static async Task<bool> OpenData(byte[] data, string path)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(data); // before parsing, which can decrypt the buffer in place
        object? obj;
        try { obj = FileUtil.GetSupportedFile(data, Path.GetExtension(path), S.Sav); }
        catch (Exception ex) // malformed input can fail anywhere in the parsers
        {
            await Dialogs.Error("Couldn't open the file", path, ex.ToString());
            return false;
        }
        if (obj is not null && await OpenObject(obj, path, hash))
            return true;
        var hint = !data.AsSpan().ContainsAnyExcept<byte>(0) ? MsgFileLoadAllZero : !data.AsSpan().ContainsAnyExcept<byte>(0xFF) ? MsgFileLoadAllFFFF : "It isn't a save file, Pokémon or gift that Hexify recognises.";
        if (obj is null)
            await Dialogs.Error("Couldn't open this file", $"{hint}\n\n{Path.GetFileName(path)} · {data.Length:N0} bytes");
        return false;
    }

    private static async Task<bool> OpenObject(object obj, string path, byte[] hash)
    {
        switch (obj)
        {
            case SaveFile s: return await OpenSave(s, path, hash);
            case PKM pk: return await OpenPokemon(pk);
            case IPokeGroup g: return await OpenGroup(g);
            case MysteryGift g: return await OpenGift(g);
            case ConcatenatedEntitySet set: return await OpenBoxData(set);
            case IEncounterConvertible enc: return await OpenPokemon(enc.ConvertToPKM(S.Sav));
            case SAV3GCMemoryCard gc:
                if (!await ChooseMemoryCardGame(gc, path))
                    return true;
                if (!SaveUtil.TryGetSaveFile(gc, out var sav))
                    return false;
                return await OpenSave(sav, path, hash);
        }
        return false;
    }

    public static async Task<bool> OpenPokemon(PKM pk)
    {
        var sav = S.Sav;
        var tmp = EntityConverter.ConvertToType(pk, sav.PKMType, out var c);
        if (tmp is null)
        {
            await Dialogs.Error("This Pokémon can't move to this game", c.GetDisplayString(pk, sav.PKMType));
            return true;
        }
        if (ReferenceEquals(pk, tmp) && sav.State.Exportable)
            sav.AdaptToSaveFile(tmp);
        await SlotActions.Editor.Open(tmp, null);
        return true;
    }

    private static async Task<bool> OpenGift(MysteryGift g)
    {
        if (!g.IsEntity)
        {
            await Dialogs.Alert("This gift isn't a Pokémon", "Open Mystery Gifts to add it to a save file.");
            return true;
        }
        return await OpenPokemon(g.ConvertToPKM(S.Sav));
    }

    private static async Task<bool> OpenGroup(IPokeGroup group)
    {
        var box = S.Sav.CurrentBox;
        if (!S.Sav.HasBox || !await Dialogs.Confirm("Import these Pokémon?", $"They will replace the contents of {S.BoxName(box)}.", "Import"))
            return true;
        int placed = 0, skipped = 0;
        var changed = S.Edit($"Import into {S.BoxName(box)}", () => (placed, skipped) = ImportGroup(group.Contents, S.Sav, box));
        // Undo belongs to this import only. If it did nothing, the latest step is something else.
        if (placed == 0)
        {
            await Dialogs.Alert("Nothing was imported", skipped == 0 ? "This file has no Pokémon in it. Your boxes weren't changed."
                : $"None of these Pokémon can go into {S.BoxName(box)}: they don't work with this game, or their slots are protected. Your boxes weren't changed.");
            return true;
        }
        if (!changed) Dialogs.Toast($"{S.BoxName(box)} already holds these Pokémon", "info");
        else Dialogs.Toast(skipped > 0 ? $"Imported; {skipped} could not be placed." : $"Imported into {S.BoxName(box)}", "check", "Undo", S.History.UndoCurrent());
        GoTo("boxes");
        return true;
    }

    private static (int Placed, int Skipped) ImportGroup(IEnumerable<PKM> data, SaveFile sav, int box)
    {
        int placed = 0, skipped = 0, index = 0;
        foreach (var x in data)
        {
            var i = index++;
            if (x.Species == 0)
                continue; // a gap in the team has nothing to place, and would empty the slot
            if (i >= sav.BoxSlotCount || sav.IsBoxSlotOverwriteProtected(box, i) || BoxTools.IsLinked(sav, box * sav.BoxSlotCount + i) || EntityConverter.ConvertToType(x, sav.PKMType, out _) is not { } pk)
                skipped++;
            else
            {
                sav.SetBoxSlotAtIndex(pk, box, i);
                placed++;
            }
        }
        return (placed, skipped);
    }

    private static async Task<bool> OpenBoxData(ConcatenatedEntitySet set)
    {
        var sav = S.Sav;
        var data = set.Data;
        var box = sav.CurrentBox;
        bool all = data.Length == sav.SlotCount * sav.SIZE_BOXSLOT;
        if (!sav.HasBox || !all && (data.Length != sav.BoxSlotCount * sav.SIZE_BOXSLOT || (uint)box >= sav.BoxCount))
        {
            await Dialogs.Error("This box data is from a different game", string.Format(MsgSaveCurrentGeneration, sav.Generation));
            return true;
        }
        var target = all ? "every box" : S.BoxName(box);
        if (!await Dialogs.Confirm("Replace box contents?", $"This file replaces everything in {target}.", "Replace", danger: true)
            || !ReferenceEquals(sav, S.Sav))
            return true;
        var boxes = Enumerable.Range(all ? 0 : box, all ? sav.BoxCount : 1);
        if (boxes.Any(b => SlotActions.IsProtectedBox(sav, b)))
        {
            await Dialogs.Error("Some slots are protected", "The import would replace a protected Pokémon. No boxes were changed.");
            return true;
        }
        bool accepted = false;
        bool changed = S.Edit($"Replace {target}", () => accepted = all ? sav.SetPCBinary(data.Span) : sav.SetBoxBinary(data.Span, box));
        if (!accepted)
            await Dialogs.Error("Couldn't replace box contents", "The game rejected this box data.");
        else if (changed)
            Dialogs.Toast($"Replaced {target}", "check", "Undo", S.History.UndoCurrent());
        else
            Dialogs.Toast("Box contents are unchanged", "info");
        return true;
    }

    private static async Task<bool> ChooseMemoryCardGame(SAV3GCMemoryCard card, string path)
    {
        switch (card.GetMemoryCardState())
        {
            case MemoryCardSaveStatus.NoPkmSaveGame: await Dialogs.Error("No Pokémon save on this memory card", path); return false;
            case MemoryCardSaveStatus.DuplicateCOLO or MemoryCardSaveStatus.DuplicateXD or MemoryCardSaveStatus.DuplicateRSBOX:
                await Dialogs.Error("This memory card has duplicate saves", MsgFileGameCubeDuplicate); return false;
            case MemoryCardSaveStatus.SaveGameCOLO: card.SelectSaveGame(SaveFileType.Colosseum); return true;
            case MemoryCardSaveStatus.SaveGameXD: card.SelectSaveGame(SaveFileType.XD); return true;
            case MemoryCardSaveStatus.SaveGameRSBOX: card.SelectSaveGame(SaveFileType.RSBox); return true;
            case MemoryCardSaveStatus.MultipleSaveGame:
                var pick = await Dialogs.Pick("Which game?", "This memory card holds several Pokémon saves.", [MsgGameColosseum, MsgGameXD, MsgGameRSBOX]);
                if (pick < 0)
                    return false;
                card.SelectSaveGame(pick switch { 0 => SaveFileType.Colosseum, 1 => SaveFileType.XD, _ => SaveFileType.RSBox });
                return true;
            default: await Dialogs.Error("This memory card can't be read", path); return false;
        }
    }

    /// <summary>The Pokémon in the editor has no slot it could be applied to.</summary>
    private static bool NoSlotForDraft => SlotActions.Editor is null or { Target: null } or { IsReadOnly: true };

    /// <summary>Asks to keep or drop unsaved work before replacing the open save.</summary>
    public static async Task<bool> ConfirmLeave()
    {
        bool pending = SlotActions.Editor?.HasUnappliedChanges == true;
        if (!pending && (!S.Settings.SlotWrite.ModifyUnset || !S.Sav.State.Edited))
            return true;
        if (pending && NoSlotForDraft && !await Dialogs.Confirm("Discard this Pokémon draft?", "Select an empty slot or export the Pokémon to keep your edits.", "Discard", danger: true))
            return false;
        if (!S.Sav.State.Edited && NoSlotForDraft) return true;
        if (!S.HasRealSave)
            return await Dialogs.Confirm("Discard your changes?", "You changed Pokémon in a blank save. They will be lost unless you export them first.", "Discard", danger: true);
        return await Dialogs.Ask("Save your changes first?", $"{S.Sav.Metadata.FileName} has changes that aren't saved yet.", ["Save", "Don't save", "Cancel"]) switch
        {
            0 => await Save(),
            1 => true,
            _ => false,
        };
    }

    /// <summary>
    /// Remembers where a save came from. The engine names backups after a summary that includes the date last saved,
    /// and an impossible date (an odd or damaged file) makes that fail; the path is kept anyway.
    /// </summary>
    internal static void SetPath(SaveFile sav, string path)
    {
        try { sav.Metadata.SetExtraInfo(path); }
        catch (ArgumentOutOfRangeException)
        {
            var m = sav.Metadata;
            var t = typeof(SaveFileMetadata);
            t.GetProperty(nameof(m.FilePath))!.SetValue(m, path);
            t.GetProperty(nameof(m.FileFolder))!.SetValue(m, Path.GetDirectoryName(path));
            t.GetProperty(nameof(m.FileName))!.SetValue(m, Path.GetFileName(path));
        }
    }

    private static string BackupName(SaveFile sav)
    {
        try { return sav.Metadata.BAKName; }
        catch (ArgumentOutOfRangeException) { return $"{sav.Metadata.FileName} [backup].bak"; }
    }

    /// <param name="hash">Fingerprint of the file the save was read from.</param>
    /// <param name="force">Accept a save whose game isn't recognised.</param>
    /// <param name="parse">How to read the file again if it changes before it is opened. By default the way any save is read.</param>
    public static async Task<bool> OpenSave(SaveFile sav, string path, byte[]? hash, bool force = false, Func<byte[], SaveFile?>? parse = null)
    {
        // BD/SP throws from the version getter for an unknown ROM code.
        // Reject the file before replacing the active save or its undo history.
        if (sav is SAV8BS { MyStatus.ROMCode: > 1 } || (!force && !sav.IsVersionValid()))
        {
            await Dialogs.Error("This save can't be read", MsgFileLoadSaveLoadFail + "\n" + path);
            return true;
        }
        if (path.Length != 0)
            SetPath(sav, path);
        if (await ResolveGen3Version(sav) is not { } resolved)
            return true;
        sav = resolved;
        if (!await ConfirmLeave())
            return true;
        // "Save" in that question can have written to this very file, which makes the copy read earlier out of date.
        if (path.Length != 0 && hash is not null)
        {
            try
            {
                if (File.Exists(path) && await File.ReadAllBytesAsync(path) is var data && System.Security.Cryptography.SHA256.HashData(data) is var now && !now.AsSpan().SequenceEqual(hash))
                {
                    SaveFile? fresh;
                    try { fresh = parse is null ? Reread(data, path, sav) : parse(data); }
                    catch (Exception) { fresh = null; } // malformed input can fail anywhere in the parsers
                    if (fresh is null)
                    {
                        await Dialogs.Error("This save can't be read", MsgFileLoadSaveLoadFail + "\n" + path);
                        return true;
                    }
                    SetPath(fresh, path);
                    if (await ResolveGen3Version(fresh) is not { } latest)
                        return true;
                    (sav, hash) = (latest, now);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await Dialogs.Error("Couldn't read the file", ex.Message);
                return true;
            }
        }

        S.Open(sav, hash);
        if (path.Length != 0)
        {
            S.Settings.Startup.Remember(path);
            S.Settings.Save();
            if (FileUtil.IsFileLocked(path))
                await Dialogs.Alert("This file is write-protected", MsgFileWriteProtectedAdvice);
            if (!sav.ChecksumsValid)
                await Dialogs.Alert("This save has checksum errors", "It may be damaged or edited by another tool. Saving from Hexify recalculates every checksum.", sav.ChecksumInfo);
        }
        GoTo("home");
        return true;
    }

    private static SaveFile? Reread(byte[] data, string path, SaveFile earlier)
    {
        switch (FileUtil.GetSupportedFile(data, Path.GetExtension(path), S.Sav))
        {
            case SaveFile sav: return sav;
            case SAV3GCMemoryCard card: // the game was already chosen
                card.GetMemoryCardState();
                card.SelectSaveGame(earlier switch { SAV3Colosseum => SaveFileType.Colosseum, SAV3XD => SaveFileType.XD, _ => SaveFileType.RSBox });
                return SaveUtil.TryGetSaveFile(card, out var game) ? game : null;
            default: return null;
        }
    }

    /// <summary>Generation 3 saves sometimes don't say which game they are from; ask when the engine can't tell.</summary>
    private static async Task<SaveFile?> ResolveGen3Version(SaveFile sav)
    {
        if (sav.Generation <= 3)
            SaveLanguage.TryRevise(sav);
        if (!sav.State.Exportable || sav is not SAV3 s3)
            return sav;
        if (s3.IsCorruptPokedexFF())
        {
            GameVersion[] choices = [GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG];
            var i = await Dialogs.Pick("Which game is this?", "The save doesn't say which Generation 3 game it belongs to.", [.. choices.Select(GameInfo.GetVersionName)], Math.Max(0, Array.IndexOf(choices, s3.Version)));
            if (i < 0)
                return null;
            var s = s3.ForceLoad(choices[i]);
            if (s is SAV3FRLG fr && !fr.ResetPersonal(choices[i]))
                return null;
            if (sav.Metadata.FilePath is { } origin)
                SetPath(s, origin);
            return s;
        }
        if (s3 is SAV3FRLG frlg && !frlg.Version.IsValidSavedVersion())
        {
            GameVersion[] choices = [GameVersion.FR, GameVersion.LG];
            var i = await Dialogs.Pick("FireRed or LeafGreen?", "Both games use the same save format.", [.. choices.Select(GameInfo.GetVersionName)]);
            return i >= 0 && frlg.ResetPersonal(choices[i]) ? frlg : null;
        }
        return sav;
    }

    public static async Task NewBlank(GameVersion version)
    {
        if (!await ConfirmLeave())
            return;
        S.Open(BlankSaveFile.Get(version, S.Sav is FakeSaveFile ? null : S.Sav));
        GoTo("home");
    }

    // Saving
    public static async Task<bool> Save()
    {
        var sav = S.Sav;
        if (!sav.State.Exportable)
            return await SaveAs();
        // A backup is the copy to fall back on, so never replace it in place.
        if (S.Settings.Advanced.SaveExportForceSaveAs || IsBackup(sav.Metadata.FilePath) || !File.Exists(sav.Metadata.FilePath))
            return await SaveAs();
        if (!await ReadyToWrite())
            return false;
        return await Write(sav.Metadata.FilePath!);
    }

    // Windows and macOS ignore case in file names, and other tools write .BAK too.
    internal static bool IsBackup(string? path) => path?.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>The name to offer for a copy: never the backup's own, which would invite replacing it.</summary>
    internal static string CopyName(SaveFile sav)
    {
        var name = sav.Metadata.FileName ?? "main";
        return IsBackup(name) && name.Length > 4 ? name[..^4] : name;
    }

    public static async Task<bool> SaveAs()
    {
        var sav = S.Sav;
        if (!sav.State.Exportable)
        {
            await Dialogs.Alert("This is a blank save", "Games can't load it, so there is nothing to export. Save Pokémon as files instead, or open a real save.");
            return false;
        }
        if (!await ReadyToWrite())
            return false;
        if (await PickSave("Save a copy as", CopyName(sav), "", sav.Metadata.FileFolder) is not { } path)
            return false;
        return await Write(path);
    }

    private static async Task<bool> ReadyToWrite()
    {
        if (SlotActions.Editor.HasUnappliedChanges && (S.Settings.Advanced.SaveExportCheckUnsavedEntity || !S.Sav.State.Edited))
        {
            if (NoSlotForDraft)
            {
                var why = SlotActions.Editor.IsReadOnly ? "This Pokémon's slot is read-only, so your changes to it can't be saved." : "This Pokémon has no slot. Select an empty slot to include it in the save.";
                if (!await Dialogs.Confirm("Save without the draft?", why, "Save without draft")) return false;
            }
            else
            {
                switch (await Dialogs.Ask("Include the Pokémon you're editing?", "Changes in the Pokémon editor haven't been applied to a slot yet.", ["Apply and save", "Save without them", "Cancel"]))
                {
                    case 0: if (!await SlotActions.Editor.Apply()) return false; break;
                    case 1: break;
                    default: return false;
                }
            }
        }
        S.FlushPage?.Invoke();
        return true;
    }

    // Packing storage moves Pokémon out from under the editor, drafts and slot undo records.
    // Only pack the exported bytes, even if the write is cancelled or fails.
    internal static byte[] ExportData(SaveFile sav, BinaryExportSetting flags, out int? packedCount)
    {
        packedCount = null;
        if (sav is SAV7b letsGo)
        {
            var copy = (SAV7b)letsGo.Clone();
            // An already packed list needs only its length updated, with no change to slot indices.
            if (!copy.FixStoragePreWrite())
                packedCount = copy.Storage.Count;
            return copy.Write(flags).ToArray();
        }
        if (sav is not IStorageCleanup storage)
            return sav.Write(flags).ToArray();

        // Stadium's original byte order is known only to the loaded instance.
        var before = sav.Data.ToArray();
        bool edited = sav.State.Edited;
        try
        {
            storage.FixStoragePreWrite();
            return sav.Write(flags).ToArray();
        }
        finally
        {
            before.CopyTo(sav.Data);
            sav.State.Edited = edited;
        }
    }

    /// <summary>
    /// Which emulator data to leave out. DeSmuME (.dsv) adds a footer and Dolphin (.gci) a header; saving as another type
    /// drops it. PKHeX decides that from the open file's name, so it would come back the next time the new file is saved.
    /// </summary>
    internal static BinaryExportSetting ExportFlags(SaveFile sav, string path, BinaryExportSetting leftOut)
    {
        var m = sav.Metadata;
        bool From(string type) => HasType(m.FileName, type) || HasType(m.FilePath, type);
        static bool HasType(string? name, string type) => name?.EndsWith(type, StringComparison.OrdinalIgnoreCase) == true;
        var flags = leftOut;
        if (HasType(path, ".dsv")) flags &= ~BinaryExportSetting.ExcludeFooter;
        else if (From(".dsv")) flags |= BinaryExportSetting.ExcludeFooter;
        if (HasType(path, ".gci")) flags &= ~BinaryExportSetting.ExcludeHeader;
        else if (From(".gci")) flags |= BinaryExportSetting.ExcludeHeader;
        return flags;
    }

    internal static async Task<bool> Write(string path)
    {
        var session = S;
        var sav = session.Sav;
        try
        {
            var expected = File.Exists(path) ? SaveWriter.Fingerprint(path) : null;
            bool sameFile = path == sav.Metadata.FilePath;
            if (sameFile && expected is not null && session.FileHash is { } known && !expected.AsSpan().SequenceEqual(known)
                && await Dialogs.Ask("This file changed outside Hexify", $"The game or another program wrote to {Path.GetFileName(path)} after you opened it. Replacing it loses those changes. To keep both, cancel and use Save a copy as.", ["Cancel", "Replace the file"], icon: "triangle-alert") != 1)
                return false;
            var flags = ExportFlags(sav, path, session.LeftOut);
            var data = ExportData(sav, flags, out var packedCount);
            var source = sav.Metadata.FilePath;
            bool changed = false;
            void OnTouched() => changed = true;
            session.Touched += OnTouched;
            byte[] written;
            try { written = await Task.Run(() => SaveWriter.Write(path, data, source, expected)); }
            finally { session.Touched -= OnTouched; }
            if (changed || session != S || sav != S.Sav)
            {
                if (sameFile && sav == session.Sav)
                    session.FileHash = written;
                Dialogs.Toast("Exported the earlier version. Newer changes are still unsaved.", "info");
                return false;
            }
            if (packedCount is int count && sav is SAV7b letsGo)
                letsGo.Storage.Count = count;
            SetPath(sav, path);
            S.FileHash = written;
            S.LeftOut = flags;
            S.MarkSaved();
            S.Settings.Startup.Remember(path);
            S.Settings.Save();
            Dialogs.Toast($"Saved {Path.GetFileName(path)}", "save");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            await Dialogs.Error("Couldn't write the save", ex.Message);
            return false;
        }
    }

    public static async Task ExportBackup()
    {
        var m = S.Sav.Metadata;
        if (m.FilePath is not { } file || !File.Exists(file))
        {
            await Dialogs.Error("The original file can't be found", m.FilePath ?? "");
            return;
        }
        if (await PickSave("Copy the original file to", BackupName(S.Sav)) is { } path)
            await TryWrite(path, await File.ReadAllBytesAsync(file));
    }

    // Pokémon files
    public static async Task SavePokemon(PKM pk)
    {
        var ext = pk.Extension;
        bool encrypted = pk.Format >= 3 && ext.StartsWith('p');
        if (await PickSave("Save Pokémon", pk.FileName, ext) is not { } path)
            return;
        pk = pk.Clone();
        var data = new byte[pk.SIZE_PARTY];
        if (encrypted && Path.GetExtension(path).StartsWith(".ek", StringComparison.OrdinalIgnoreCase))
            pk.WriteEncryptedDataParty(data);
        else
            pk.WriteDecryptedDataParty(data);
        await TryWrite(path, data);
    }

    // Clipboard
    public static async Task Copy(string text, string message)
    {
        if (Top?.Clipboard is { } c)
            await c.SetTextAsync(text);
        LastCopied = text;
        Dialogs.Toast(message, "clipboard-copy");
    }

    public static string? LastCopied { get; private set; }
    public static async Task<string> Paste() => Top?.Clipboard is { } c ? await c.TryGetTextAsync() ?? "" : "";

    private static BattleTemplateExportSettings ShowdownSettings(EntityContext context)
        => S.Settings.BattleTemplate.Export.GetSettings(Language.GetLanguageValue(Loc.Language), context);

    public static string GetShowdown(IEnumerable<PKM> pks)
        => ShowdownParsing.GetShowdownSets(pks.Where(p => p.Species != 0), Environment.NewLine + Environment.NewLine, ShowdownSettings(S.Sav.Context));

    public static async Task CopyShowdown(IReadOnlyList<PKM> pks)
    {
        var text = GetShowdown(pks);
        if (string.IsNullOrWhiteSpace(text))
        {
            Dialogs.Toast("There are no Pokémon to copy", "info", bad: true);
            return;
        }
        await Copy(text, pks.Count(p => p.Species != 0) == 1 ? "Copied as a Showdown set" : "Copied as a Showdown team");
    }

    /// <summary>Applies a Showdown set from the clipboard to the Pokémon in the editor.</summary>
    public static async Task ImportShowdown(string? text = null)
    {
        text ??= await Paste();
        var set = BattleTemplateTeams.TryGetSets(text).FirstOrDefault();
        if (set is null || set.Species == 0)
        {
            text = await Dialogs.Input("Paste a Showdown set", "The clipboard doesn't contain one. Paste or type it here.", "", true);
            set = text is null ? null : BattleTemplateTeams.TryGetSets(text).FirstOrDefault();
            if (set is null || set.Species == 0)
                return;
        }
        // ApplySetDetails clamps unsupported species to the last one in the format.
        // Older formats can also retry forever when a form or gender is impossible.
        var sav = S.Sav;
        if (set.Species > sav.MaxSpeciesID || !sav.Personal.IsPresentInGame(set.Species, set.Form))
        {
            await Dialogs.Alert("This set doesn't fit this game", "The species or form isn't available in this save.");
            return;
        }
        var info = sav.Personal.GetFormEntry(set.Species, set.Form);
        if (sav.Generation <= 5 && set.Gender is byte gender && (info.IsDualGender ? gender > 1 : gender != info.FixedGender()))
        {
            await Dialogs.Alert("This set has an incompatible gender", "Remove the gender from the set or choose one this species can have.");
            return;
        }
        var preview = set.GetText(ShowdownSettings(set.Context));
        string? bad = null;
        if (set.InvalidLines.Count != 0)
        {
            var loc = BattleTemplateParseErrorLocalization.Get(Loc.Language);
            bad = "These lines will be ignored:\n" + string.Join('\n', set.InvalidLines.Select(l => l.Humanize(loc)));
        }
        if (await Dialogs.Ask("Use this set?", preview, ["Use set", "Cancel"], details: bad) != 0)
            return;
        if (!ReferenceEquals(sav, S.Sav)) return;
        var pk = SlotActions.Editor.PreparePKM();
        try { pk.ApplySetDetails(set); }
        catch (Exception e) when (e is InvalidOperationException or ArgumentOutOfRangeException)
        {
            // Impossible requests, such as a shiny that can't keep the set's nature, used to loop forever.
            await Dialogs.Error("Couldn't use this set", "Part of it isn't possible for this Pokémon in this game, such as being shiny with this nature, gender or form.");
            return;
        }
        SlotActions.Editor.PopulateFields(pk);
        Dialogs.Toast($"Loaded {GameInfo.Strings.Species[set.Species]}", "clipboard-paste");
    }

    // Boxes in bulk
    public static async Task LoadBoxes(string? path = null)
    {
        var sav = S.Sav;
        if (!sav.HasBox)
            return;
        path ??= await PickFolder("Choose a folder of Pokémon files");
        if (path is null || !Directory.Exists(path))
            return;
        var mode = await Dialogs.Ask("Import every Pokémon in this folder?", $"{path}\n\nThey are placed from {S.BoxName(sav.CurrentBox)} onwards, skipping occupied slots.", ["Add to boxes", "Clear boxes first", "Cancel"]);
        if (mode is not (0 or 1) || !ReferenceEquals(sav, S.Sav))
            return;
        List<PKM> found;
        try { found = ReadFolder(path, sav); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialogs.Error("Couldn't read the folder", ex.Message);
            return;
        }
        // Know there is something to import before clearing anything.
        if (found.Count == 0)
        {
            await Dialogs.Alert("Nothing to import", "This folder has no Pokémon files that work with this game. Your boxes weren't changed.");
            return;
        }
        int start = sav.CurrentBox, added = 0;
        try
        {
            S.Edit("Import folder", () =>
            {
                if (mode == 1)
                    BoxTools.Clear(sav, start, sav.BoxCount - 1);
                added = sav.ImportPKMs(found, boxStart: start);
                if (added == 0)
                    throw new NothingImportedException(); // puts back what was cleared
            });
        }
        catch (NothingImportedException) { }
        if (added == 0)
        {
            await Dialogs.Alert("No room for these Pokémon", $"Every slot from {S.BoxName(start)} onwards is taken. Your boxes weren't changed.");
            return;
        }
        Dialogs.Toast(string.Format(MsgSaveBoxImportSuccess, added), "folder-open", "Undo", S.History.UndoCurrent());
        GoTo("boxes");
    }

    private sealed class NothingImportedException : Exception;

    /// <summary>
    /// Other tools sometimes leave a wrong checksum on a good Pokémon, which is easily repaired. The same mismatch also
    /// marks a damaged file, so repair it only when everything inside is a value the format can hold.
    /// </summary>
    private static bool Usable(PKM pk)
    {
        if (pk.ChecksumValid) return pk.Valid;
        if (pk.Species == 0 || pk.Species > pk.MaxSpeciesID || pk.HeldItem > pk.MaxItemID || pk.Version > pk.MaxGameID || pk.Language == 0 || !Enum.IsDefined((LanguageID)pk.Language))
            return false;
        if (pk.Format >= 3 && (pk.Ability > pk.MaxAbilityID || pk.Ball > pk.MaxBallID || !pk.Nature.IsFixed || pk.EVTotal > EffortValues.Max510))
            return false;
        if (new[] { pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE }.Any(ev => ev > pk.MaxEV) || pk.EXP > Experience.GetEXP(Experience.MaxLevel, pk.PersonalInfo.EXPGrowth))
            return false;
        for (int i = 0; i < 4; i++)
            if (pk.GetMove(i) > pk.MaxMoveID || pk.Format >= 6 && pk.GetRelearnMove(i) > pk.MaxMoveID)
                return false;
        if (pk.Move1 == 0 || string.IsNullOrWhiteSpace(pk.OriginalTrainerName))
            return false;
        pk.RefreshChecksum();
        return pk.Valid;
    }

    /// <summary>Every Pokémon in a folder that this save can hold, converted and ready to store.</summary>
    private static List<PKM> ReadFolder(string path, SaveFile sav)
    {
        var found = new List<PKM>();
        foreach (var file in Directory.EnumerateFiles(path))
        {
            try
            {
                IEnumerable<PKM> contents = FileUtil.GetSupportedFile(file, sav) switch
                {
                    PKM pk => Usable(pk) ? [pk] : [],
                    MysteryGift g => g.IsEntity ? [g.ConvertToPKM(sav)] : [],
                    IEncounterInfo e => e.Species != 0 ? [e.ConvertToPKM(sav)] : [],
                    IPokeGroup g => g.Contents,
                    IEnumerable<PKM> many => many,
                    _ => [],
                };
                found.AddRange(sav.GetCompatible(contents.Where(pk => pk.Species != 0)).Where(pk => pk.Species != 0).ToList());
            }
            catch (Exception ex) // a damaged file can fail anywhere in the parsers; the others still count
            {
                System.Diagnostics.Debug.WriteLine($"{file}: {ex.Message}");
            }
        }
        return found;
    }

    public static async Task SaveBoxData(bool all)
    {
        var sav = S.Sav;
        var box = sav.CurrentBox;
        await SaveBytes("Save box data", all ? "pcdata.bin" : $"boxdata {S.BoxName(box)}.bin", "bin", all ? sav.GetPCBinary() : sav.GetBoxBinary(box));
    }
}
