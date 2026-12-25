using System.Runtime.CompilerServices;
using PKHeX.Core;

namespace Hexify.Services;

/// <summary>
/// Everything one slot edit changed in the save, as old and new bytes. PKHeX's slot history puts back only the slot itself,
/// but storing a Pokémon also registers it in the Pokédex and counts it in the game's records.
/// </summary>
internal sealed class SlotDelta
{
    private readonly record struct Run(int Buffer, int Start, byte[] Old, byte[] New);
    private const int Gap = 32; // bytes that may stay the same inside one run

    private readonly List<Run> _runs = [];
    private readonly List<(int Block, SCTypeCode Old, SCTypeCode New)> _switches = [];
    private int[][] _oldPointers = [], _newPointers = [];
    private int _oldParty, _newParty;
    private byte[]? _oldMemo, _newMemo;

    /// <summary>The save just before an edit.</summary>
    internal sealed class Mark(SaveFile sav)
    {
        private readonly byte[][] _buffers = [.. Buffers(sav).Select(b => b.ToArray())];
        private readonly SCTypeCode[] _types = sav is ISCBlockArray a ? [.. a.AllBlocks.Select(b => b.Type)] : [];
        private readonly int[][] _pointers = SavePointers.Copy(sav);
        private readonly int _party = (sav as SAV7b)?.Storage.PartyCount ?? 0;
        private readonly byte[]? _memo = PokedexMemo.Read(sav);

        /// <summary>What is different now.</summary>
        public SlotDelta Changes()
        {
            var delta = new SlotDelta
            {
                _oldPointers = _pointers, _newPointers = SavePointers.Copy(sav),
                _oldParty = _party, _newParty = (sav as SAV7b)?.Storage.PartyCount ?? 0,
                _oldMemo = _memo, _newMemo = PokedexMemo.Read(sav),
            };
            int index = 0;
            foreach (var now in Buffers(sav))
            {
                Compare(delta, index, _buffers[index], now.Span);
                index++;
            }
            for (int i = 0; i < _types.Length; i++)
            {
                var type = ((ISCBlockArray)sav).AllBlocks[i].Type;
                if (type != _types[i]) delta._switches.Add((i, _types[i], type));
            }
            return delta;
        }

        private static void Compare(SlotDelta delta, int buffer, ReadOnlySpan<byte> old, ReadOnlySpan<byte> now)
        {
            int at = 0;
            while (true)
            {
                at += old[at..].CommonPrefixLength(now[at..]);
                if (at == old.Length)
                    return;
                int end = at + 1;
                for (int i = end; i < old.Length && i - end < Gap; i++)
                    if (old[i] != now[i]) end = i + 1;
                delta._runs.Add(new Run(buffer, at, old[at..end].ToArray(), now[at..end].ToArray()));
                at = end;
            }
        }
    }

    public void Undo(SaveFile sav) => Apply(sav, true);
    public void Redo(SaveFile sav) => Apply(sav, false);

    private void Apply(SaveFile sav, bool undo)
    {
        if (_runs.Count != 0)
        {
            var buffers = Buffers(sav).ToArray();
            foreach (var run in _runs)
                (undo ? run.Old : run.New).CopyTo(buffers[run.Buffer][run.Start..]);
        }
        foreach (var (block, old, now) in _switches)
            ((ISCBlockArray)sav).AllBlocks[block].ChangeBooleanType(undo ? old : now);
        SavePointers.Restore(sav, undo ? _oldPointers : _newPointers);
        if (sav is SAV7b letsGo)
            letsGo.Storage.PartyCount = undo ? _oldParty : _newParty;
        PokedexMemo.Restore(sav, undo ? _oldMemo : _newMemo);
    }

    /// <summary>Where a save keeps its working data. The file itself is assembled from these when it is written.</summary>
    private static IEnumerable<Memory<byte>> Buffers(SaveFile sav) => sav switch
    {
        ISCBlockArray blocks => blocks.AllBlocks.Select(b => b.Raw),
        SAV1 one => [one.Buffer, SaveSnapshot.Slots(one)],
        SAV2 two => [two.Buffer, SaveSnapshot.Slots(two)],
        SAV3 three => [three.SmallBuffer, three.LargeBuffer, three.StorageBuffer],
        SAV4 four => [General(four), Storage(four)],
        _ => [sav.Buffer],
    };

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "GeneralBuffer")]
    private static extern ref readonly Memory<byte> General(SAV4 sav);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "StorageBuffer")]
    private static extern ref readonly Memory<byte> Storage(SAV4 sav);
}

/// <summary>
/// References from a team or party to box slots. Let's Go, Sun/Moon and Brilliant Diamond/Shining Pearl keep these outside
/// the save's data until it is written, so moving Pokémon back without them would leave a team pointing at someone else.
/// </summary>
internal static class SavePointers
{
    public static int[][] Copy(SaveFile sav) => [.. Lists(sav).Select(l => l.ToArray())];

    public static bool Match(SaveFile sav, int[][] saved) => Lists(sav).Zip(saved).All(p => p.First.SequenceEqual(p.Second));

    public static void Restore(SaveFile sav, int[][] saved)
    {
        foreach (var (list, old) in Lists(sav).Zip(saved))
            for (int i = 0; i < old.Length; i++)
                list[i] = old[i];
    }

    private static IList<int>[] Lists(SaveFile sav) => sav switch
    {
        SAV7b s => [Party(s.Storage)],
        SAV7 s => [s.BoxLayout.TeamSlots],
        SAV8BS s => [s.BoxLayout.TeamSlots],
        _ => [],
    };

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "PokeListInfo")]
    private static extern ref readonly int[] Party(PokeListHeader storage);
}

/// <summary>Colosseum's Pokédex, the Strategy Memo, is unpacked into a list that is packed again only when the save is written.</summary>
internal static class PokedexMemo
{
    public static byte[]? Read(SaveFile sav) => sav is SAV3Colosseum colo ? Memo(colo).Write() : null;

    public static void Restore(SaveFile sav, byte[]? data)
    {
        if (sav is not SAV3Colosseum colo || data is null)
            return;
        var entries = Entries(Memo(colo));
        entries.Clear();
        entries.AddRange(Entries(new StrategyMemo(data, xd: false)));
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "StrategyMemo")]
    private static extern ref readonly StrategyMemo Memo(SAV3Colosseum sav);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "Entries")]
    private static extern ref readonly List<StrategyMemoEntry> Entries(StrategyMemo memo);
}
