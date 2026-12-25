using System.Runtime.CompilerServices;
using PKHeX.Core;

namespace Hexify.Services;

/// <summary>The open save file, the Pokémon editor and everything that can change them.</summary>
public sealed class Session
{
    public static Session Current { get; private set; } = new();
    /// <summary>PKHeX's "HaX" mode: no legality, no limits.</summary>
    public static bool HaX { get; set; }

    public AppSettings Settings { get; } = AppSettings.Load();
    public SaveFile Sav { get; private set; } = FakeSaveFile.Default;
    /// <summary>Hash of the open file as Hexify last read or wrote it. Null when unknown, such as for a blank save.</summary>
    internal byte[]? FileHash { get; set; }
    /// <summary>Emulator data around the save that was left out when the file was converted, so later saves leave it out too.</summary>
    internal BinaryExportSetting LeftOut { get; set; }
    public SlotEditor<object> Slots { get; private set; } = new(FakeSaveFile.Default);
    public History History { get; }
    /// <summary>True when a real save file is open, rather than a blank one.</summary>
    public bool HasRealSave => Sav.State.Exportable;
    public Func<PKM, bool>? Filter { get; private set; }
    /// <summary>Set by an open tool page: records its unsaved edits as one undo step before anything else changes the save.</summary>
    public Action? FlushPage { get; set; }

    public event Action? SaveLoaded;
    /// <summary>Raised after any edit, so indicators such as "unsaved changes" can update.</summary>
    public event Action? Touched;
    public event Action<IReadOnlyList<ISlotInfo>, SlotTouchType>? SlotsChanged;
    /// <summary>Everything may have changed (undo of a page edit, language or settings change).</summary>
    public event Action? Reloaded;

    public Session() => History = new History(this);

    public static Session Reset() => Current = new Session();

    public void Open(SaveFile sav, byte[]? fileHash = null)
    {
        Sav = sav;
        FileHash = fileHash;
        LeftOut = BinaryExportSetting.None;
        Slots = new SlotEditor<object>(sav);
        History.Clear();
        SlotActions.ClearClipboard();
        Filter = null;

        if (sav is SAV3 sav3)
            EReaderBerrySettings.LoadFrom(sav3);
        ParseSettings.InitFromSaveFileData(sav);
        RecentTrainerCache.SetRecentTrainer(sav);
        Sprites.SpriteNames.Initialize(sav);
        GameInfo.FilteredSources = new FilteredGameDataSource(sav, GameInfo.Sources, HaX);
        sav.State.Edited = false;
        SaveLoaded?.Invoke();
        Touched?.Invoke();
    }

    public void SetLanguage(string language)
    {
        if (!GameLanguage.IsLanguageValid(language))
            language = GameLanguage.DefaultLanguage;
        Settings.Startup.Language = language;
        GameInfo.CurrentLanguage = language;
        Loc.Load(language);
        LocalizeUtil.InitializeStrings(language, Sav is FakeSaveFile ? null : Sav, HaX);
        Reloaded?.Invoke();
    }

    /// <summary>Call after changing save data directly.</summary>
    public void Touch()
    {
        Sav.State.Edited = true;
        Touched?.Invoke();
    }

    public void MarkSaved()
    {
        Sav.State.Edited = false;
        Touched?.Invoke();
    }

    public void ReloadAll()
    {
        Touched?.Invoke();
        Reloaded?.Invoke();
    }

    public void SetFilter(Func<PKM, bool>? filter)
    {
        Filter = filter;
        Reloaded?.Invoke();
    }

    // Slot operations. Each one is a single undo step.
    public string Describe(ISlotInfo slot) => slot switch
    {
        SlotInfoBox b => $"{BoxName(b.Box)} · {b.Slot + 1}",
        SlotInfoParty p => $"Party · {p.Slot + 1}",
        SlotInfoMisc m => $"{Loc.Words(m.Type.ToString())} · {m.Slot + 1}",
        _ => Loc.Words(slot.Type.ToString()),
    };

    public string BoxName(int box)
    {
        if (Sav is IBoxDetailNameRead n && n.GetBoxName(box) is { Length: > 0 } name)
            return name;
        return BoxDetailNameExtensions.GetDefaultBoxName(box);
    }

    public bool Write(ISlotInfo slot, PKM pk, EntityImportSettings settings = default, string? label = null)
        => Commit(() => Slots.Set(slot, pk, settings), [slot], SlotTouchType.Set, label ?? $"Set {Describe(slot)}");

    public bool Delete(ISlotInfo slot)
        => Commit(() => Slots.Delete(slot), [slot], SlotTouchType.Delete, $"Delete {Describe(slot)}");

    public bool Swap(ISlotInfo from, ISlotInfo to, bool verbatim = false)
        => !SameSlot(from, to) && Commit(() => Slots.Swap(from, to, verbatim), [from, to], SlotTouchType.Swap, $"Move to {Describe(to)}");

    public bool Clone(ISlotInfo from, ISlotInfo to, bool verbatim = false)
        => !SameSlot(from, to) && Commit(() => Slots.Clone(from, to, verbatim), [from, to], SlotTouchType.Set, $"Copy to {Describe(to)}");

    public bool Overwrite(ISlotInfo from, ISlotInfo to, bool verbatim = false)
        => !SameSlot(from, to) && Commit(() => Slots.MoveOverwrite(from, to, verbatim), [from, to], SlotTouchType.Set, $"Replace {Describe(to)}");

    // MoveOverwrite clears the source after copying. Two different UI controls can address the same slot.
    internal static bool SameSlot(ISlotInfo from, ISlotInfo to) => (from, to) switch
    {
        (SlotInfoBox a, SlotInfoBox b) => a.Box == b.Box && a.Slot == b.Slot,
        (SlotInfoMisc a, SlotInfoMisc b) => a.Data.Equals(b.Data),
        _ => from.Equals(to),
    };

    private bool Commit(Func<SlotTouchResult> apply, IReadOnlyList<ISlotInfo> slots, SlotTouchType type, string label)
    {
        FlushPage?.Invoke();
        var before = new SlotDelta.Mark(Sav);
        if (apply() != SlotTouchResult.Success)
            return false;
        History.PushSlots(label, before.Changes());
        SlotsChanged?.Invoke(slots, type);
        Touched?.Invoke();
        return true;
    }

    internal void NotifySlots(IReadOnlyList<ISlotInfo> slots, SlotTouchType type)
    {
        SlotsChanged?.Invoke(slots, type);
        Touched?.Invoke();
    }

    /// <summary>Runs a change that can touch anything in the save, as one undo step. Returns false if nothing changed.</summary>
    public bool Edit(string label, Action change)
    {
        FlushPage?.Invoke();
        var wasEdited = Sav.State.Edited;
        var before = History.Capture();
        SaveSnapshot after;
        try
        {
            change();
            if (!before.Differs(Sav))
            {
                Sav.State.Edited = wasEdited;
                return false;
            }
            after = SaveSnapshot.Take(Sav, before);
        }
        catch
        {
            before.RestoreTo(Sav);
            Sav.State.Edited = wasEdited;
            throw;
        }
        History.PushSnapshot(label, before, after);
        Sav.State.Edited = true;
        ReloadAll();
        return true;
    }
}

/// <summary>Immutable save state. Adjacent undo steps share unchanged blocks, never the live save's buffers.</summary>
public abstract class SaveSnapshot
{
    private SaveSnapshot() { }

    public static SaveSnapshot Take(SaveFile sav) => Take(sav, null);

    internal static SaveSnapshot Take(SaveFile sav, SaveSnapshot? previous) => sav switch
    {
        ISCBlockArray blocks => new BlockSnapshot(blocks.AllBlocks, previous as BlockSnapshot),
        SAV1 or SAV2 => new GameBoySnapshot(sav, previous as GameBoySnapshot),
        SAV7b letsGo => new LetsGoSnapshot(letsGo, previous as LetsGoSnapshot),
        // These formats restore with SaveFile.CopyChangesFrom, which copies Data verbatim.
        SAV5 or SAV6 or SAV7 or SAV8BS => new DataSnapshot(sav, previous as DataSnapshot),
        _ => new FullSnapshot(Copy(sav), PokedexMemo.Read(sav)),
    };

    public abstract bool Differs(SaveFile sav);
    public abstract void RestoreTo(SaveFile sav);

    private sealed class BlockSnapshot : SaveSnapshot
    {
        private readonly SCBlock[] _blocks;

        public BlockSnapshot(IReadOnlyList<SCBlock> blocks, BlockSnapshot? previous)
        {
            _blocks = new SCBlock[blocks.Count];
            for (int i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                var old = previous?._blocks[i];
                _blocks[i] = old is not null && Same(block, old) ? old : block.Clone();
            }
        }

        private static bool Same(SCBlock a, SCBlock b) => a.Key == b.Key && a.Type == b.Type &&
            a.SubType == b.SubType && a.Data.SequenceEqual(b.Data);

        public override bool Differs(SaveFile sav)
        {
            var blocks = ((ISCBlockArray)sav).AllBlocks;
            for (int i = 0; i < _blocks.Length; i++)
                if (!Same(blocks[i], _blocks[i]))
                    return true;
            return false;
        }

        public override void RestoreTo(SaveFile sav)
        {
            var blocks = ((ISCBlockArray)sav).AllBlocks;
            for (int i = 0; i < _blocks.Length; i++)
                blocks[i].CopyFrom(_blocks[i]);
            sav.State.Edited = true;
        }
    }

    /// <summary>A copy of a buffer, sharing the pages an earlier copy already holds.</summary>
    private sealed class Pages
    {
        private const int PageSize = 4096;
        private readonly byte[][] _pages;

        public Pages(ReadOnlySpan<byte> data, Pages? previous)
        {
            _pages = new byte[(data.Length + PageSize - 1) / PageSize][];
            for (int i = 0; i < _pages.Length; i++)
            {
                var page = data[..Math.Min(data.Length, PageSize)];
                var old = previous?._pages[i];
                _pages[i] = old is not null && page.SequenceEqual(old) ? old : page.ToArray();
                data = data[page.Length..];
            }
        }

        public bool Matches(ReadOnlySpan<byte> data)
        {
            for (int i = 0; i < _pages.Length; i++)
                if (!data.Slice(i * PageSize, _pages[i].Length).SequenceEqual(_pages[i]))
                    return false;
            return true;
        }

        public void CopyTo(Span<byte> data)
        {
            for (int i = 0; i < _pages.Length; i++)
                _pages[i].CopyTo(data[(i * PageSize)..]);
        }
    }

    private sealed class DataSnapshot(SaveFile sav, DataSnapshot? previous) : SaveSnapshot
    {
        private readonly Pages _data = new(sav.Data, previous?._data);
        private readonly int[][] _teams = SavePointers.Copy(sav);

        public override bool Differs(SaveFile sav) => !_data.Matches(sav.Data) || !SavePointers.Match(sav, _teams);

        public override void RestoreTo(SaveFile sav)
        {
            _data.CopyTo(sav.Data);
            SavePointers.Restore(sav, _teams);
            sav.State.Edited = true;
        }
    }

    // Generations 1 and 2 unpack the party, boxes and daycare into a buffer of their own, and pack it into Data only
    // when the save is written. Keep both exactly as they are: cloning the save would pack the live one as a side effect.
    private sealed class GameBoySnapshot(SaveFile sav, GameBoySnapshot? previous) : SaveSnapshot
    {
        private readonly Pages _data = new(sav.Data, previous?._data);
        private readonly Pages _slots = new(Slots(sav), previous?._slots);

        public override bool Differs(SaveFile sav) => !_data.Matches(sav.Data) || !_slots.Matches(Slots(sav));

        public override void RestoreTo(SaveFile sav)
        {
            _data.CopyTo(sav.Data);
            _slots.CopyTo(Slots(sav));
            sav.State.Edited = true;
        }

        private static Span<byte> Slots(SaveFile sav) => (sav is SAV1 one ? SaveSnapshot.Slots(one) : SaveSnapshot.Slots((SAV2)sav)).Span;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "Reserved")]
    internal static extern ref readonly Memory<byte> Slots(SAV1 sav);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "Reserved")]
    internal static extern ref readonly Memory<byte> Slots(SAV2 sav);

    // Let's Go keeps which box slots are the party and the partner outside Data until the save is written.
    private sealed class LetsGoSnapshot(SAV7b sav, LetsGoSnapshot? previous) : SaveSnapshot
    {
        private readonly Pages _data = new(sav.Data, previous?._data);
        private readonly int[][] _pointers = SavePointers.Copy(sav);
        private readonly int _partyCount = sav.Storage.PartyCount;

        public override bool Differs(SaveFile sav)
        {
            var storage = ((SAV7b)sav).Storage;
            return !_data.Matches(sav.Data) || _partyCount != storage.PartyCount || !SavePointers.Match(sav, _pointers);
        }

        public override void RestoreTo(SaveFile sav)
        {
            var storage = ((SAV7b)sav).Storage;
            _data.CopyTo(sav.Data);
            SavePointers.Restore(sav, _pointers);
            storage.PartyCount = _partyCount;
            sav.State.Edited = true;
        }
    }

    internal static SaveFile Copy(SaveFile sav)
    {
        // SAV4.Clone copies into its new buffers through SetData on the source.
        // Opening an editor or taking an undo snapshot must leave its dirty flag alone.
        if (sav is SAV4)
        {
            bool edited = sav.State.Edited;
            try { return sav.Clone(); }
            finally { sav.State.Edited = edited; }
        }
        if (sav is SAV_STADIUM)
        {
            // Cloning repeats the load-time clean-up (byte order and empty boxes), which changes a blank save.
            var same = sav.Clone();
            sav.Data.CopyTo(same.Data);
            return same;
        }
        if (sav is not SAV3 third) return sav.Clone();
        // SAV3.Clone writes the working buffers back to the source sectors.
        // Blank saves have no sectors. Copy the buffers themselves in both cases.
        var raw = third.Data.ToArray();
        SAV3 copy = third switch
        {
            SAV3E => raw.Length == 0 ? new SAV3E(third.Japanese) : new SAV3E(raw),
            SAV3RS => raw.Length == 0 ? new SAV3RS(third.Japanese) : new SAV3RS(raw),
            SAV3FRLG => raw.Length == 0 ? new SAV3FRLG(third.Japanese) : new SAV3FRLG(raw),
            _ => throw new NotSupportedException(third.GetType().Name),
        };
        copy.CopyChangesFrom(third);
        return copy;
    }

    // Older saves can have separate working buffers, sector layouts or byte ordering.
    private sealed class FullSnapshot(SaveFile copy, byte[]? memo) : SaveSnapshot
    {
        public override void RestoreTo(SaveFile sav)
        {
            sav.CopyChangesFrom(copy);
            PokedexMemo.Restore(sav, memo);
            sav.State.Edited = true;
        }

        public override bool Differs(SaveFile sav)
        {
            if (!sav.Data.SequenceEqual(copy.Data) || memo is not null && !memo.AsSpan().SequenceEqual(PokedexMemo.Read(sav)))
                return true;
            // Some formats keep their working data in separate buffers until it is written out.
            return sav switch
            {
                SAV3 a when copy is SAV3 b => !a.Small.SequenceEqual(b.Small) || !a.Large.SequenceEqual(b.Large) || !a.Storage.SequenceEqual(b.Storage),
                SAV4 { State.Exportable: false } blank => BlankGen4Differs(blank, (SAV4)copy),
                SAV3RSBox or SAV4BR => !sav.Clone().Write().Span.SequenceEqual(copy.Clone().Write().Span),
                _ => false,
            };
        }
    }

    // Loaded Gen 4 saves use slices of Data. Blank saves have detached buffers and no file to serialize.
    private static bool BlankGen4Differs(SAV4 current, SAV4 previous)
    {
        if (!current.General.SequenceEqual(previous.General) || current.CurrentBox != previous.CurrentBox ||
            !current.BoxFlags.AsSpan().SequenceEqual(previous.BoxFlags))
            return true;
        if (current is SAV4HGSS hg && previous is SAV4HGSS old && hg.FlagsBoxContentChanged != old.FlagsBoxContentChanged)
            return true;
        for (int box = 0; box < current.BoxCount; box++)
        {
            if (((IBoxDetailName)current).GetBoxName(box) != ((IBoxDetailName)previous).GetBoxName(box) ||
                ((IBoxDetailWallpaper)current).GetBoxWallpaper(box) != ((IBoxDetailWallpaper)previous).GetBoxWallpaper(box))
                return true;
        }
        Span<byte> left = stackalloc byte[current.SIZE_BOXSLOT];
        Span<byte> right = stackalloc byte[current.SIZE_BOXSLOT];
        for (int slot = 0; slot < current.SlotCount; slot++)
        {
            current.GetBoxSlotRaw(slot, left);
            previous.GetBoxSlotRaw(slot, right);
            if (!left.SequenceEqual(right))
                return true;
        }
        return false;
    }
}

/// <summary>One undo timeline shared by slot edits and whole-page edits.</summary>
public sealed class History(Session session)
{
    private const int MaxSnapshots = 24;
    public sealed record Entry(string Label, SaveSnapshot? Before, SaveSnapshot? After)
    {
        internal SlotDelta? Slots { get; init; }
        public bool IsSlot => Slots is not null;
    }

    private readonly LinkedList<Entry> _undo = [];
    private readonly Stack<Entry> _redo = new();
    private int _snapshots;

    public bool CanUndo => _undo.Count != 0;
    public bool CanRedo => _redo.Count != 0;
    public string? UndoLabel => _undo.Last?.Value.Label;
    public string? RedoLabel => _redo.TryPeek(out var e) ? e.Label : null;
    public Entry? Latest => _undo.Last?.Value;

    internal SaveSnapshot Capture()
    {
        // Save/export and live tool fields can change bytes outside history. Check before reusing.
        var previous = Latest?.After;
        return previous is not null && !previous.Differs(session.Sav)
            ? previous : SaveSnapshot.Take(session.Sav, previous);
    }

    public void Clear() { _undo.Clear(); _redo.Clear(); _snapshots = 0; }
    internal void PushSlots(string label, SlotDelta changes) => Push(new Entry(label, null, null) { Slots = changes });
    internal void PushSnapshot(string label, SaveSnapshot before, SaveSnapshot after) => Push(new Entry(label, before, after));

    private void Push(Entry e)
    {
        _undo.AddLast(e);
        _redo.Clear();
        // Dropping a snapshot also invalidates the slot history preceding it.
        if (!e.IsSlot && ++_snapshots > MaxSnapshots)
        {
            _snapshots--;
            while (_undo.First is { } first)
            {
                _undo.RemoveFirst();
                if (!first.Value.IsSlot)
                    break;
            }
        }
    }

    // A toast can outlive its history entry, especially after a keyboard undo or a file change.
    public Action UndoCurrent()
    {
        var expected = _undo.Last;
        return () =>
        {
            session.FlushPage?.Invoke();
            if (expected is not null && ReferenceEquals(expected, _undo.Last)) Undo();
            else Dialogs.Toast("History has changed. Use Undo in the toolbar to review the latest edit.", "info");
        };
    }

    public void Undo()
    {
        session.FlushPage?.Invoke();
        if (_undo.Last is not { } node)
            return;
        _undo.RemoveLast();
        var e = node.Value;
        _redo.Push(e);
        if (e.Slots is { } changes)
        {
            var slots = session.Slots.Changelog.Undo();
            changes.Undo(session.Sav);
            session.NotifySlots(slots, SlotTouchType.Undo);
        }
        else { _snapshots--; e.Before!.RestoreTo(session.Sav); session.ReloadAll(); }
    }

    public void Redo()
    {
        session.FlushPage?.Invoke();
        if (!_redo.TryPop(out var e))
            return;
        _undo.AddLast(e);
        if (e.Slots is { } changes)
        {
            var slots = session.Slots.Changelog.Redo();
            changes.Redo(session.Sav);
            session.NotifySlots(slots, SlotTouchType.Redo);
        }
        else { _snapshots++; e.After!.RestoreTo(session.Sav); session.ReloadAll(); }
    }
}
