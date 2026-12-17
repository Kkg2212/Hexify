using System.Buffers.Binary;
using System.Reflection;
using PKHeX.Core;

namespace Hexify.Tests;

/// <summary>
/// Saves for games we have no real file for. The newest games keep their data in typed blocks, and PKHeX's blank saves leave the types out,
/// so this fills in plausible types and values. Enough to exercise every page; not a save the game would accept.
/// </summary>
public static class SampleSaves
{
    private static readonly ConstructorInfo NewBlock = typeof(SCBlock).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, [typeof(uint), typeof(SCTypeCode), typeof(Memory<byte>)])!;
    private static SCBlock Block(uint key, SCTypeCode type, byte[] data) => (SCBlock)NewBlock.Invoke([key, type, new Memory<byte>(data)]);

    public static SaveFile Make(GameVersion v)
    {
        var sav = v switch
        {
            GameVersion.StadiumJ => BlankSaveFile.Get(SaveFileType.Stadium1J, v, "Hexify", LanguageID.Japanese),
            GameVersion.Stadium => BlankSaveFile.Get(SaveFileType.Stadium1, v, "Hexify"),
            GameVersion.Stadium2 => BlankSaveFile.Get(SaveFileType.Stadium2, v, "Hexify"),
            GameVersion.COLO => BlankSaveFile.Get(SaveFileType.Colosseum, v, "Hexify"),
            GameVersion.XD => BlankSaveFile.Get(SaveFileType.XD, v, "Hexify"),
            GameVersion.RSBOX => BlankSaveFile.Get(SaveFileType.RSBox, v, "Hexify"),
            GameVersion.BATREV => BlankSaveFile.Get(SaveFileType.BattleRevolution, v, "Hexify"),
            _ => BlankSaveFile.Get(v, "Hexify"),
        };
        if (sav is ISCBlockArray blocks)
            sav = Fill(sav, blocks, v);
        // Blank saves leave out the Pokédex signature that real ones start with.
        if (sav is SAV7 s7) BinaryPrimitives.WriteUInt32LittleEndian(s7.Zukan.Data, 0x2F120F17);
        if (sav is SAV7b gg) BinaryPrimitives.WriteUInt32LittleEndian(gg.Blocks.Zukan.Data, 0x2F120F17);
        if (sav.HasParty && sav is not SAV4BR)
        {
            var pk = sav.BlankPKM;
            (pk.Species, pk.CurrentLevel, pk.OriginalTrainerName, pk.Language) = (25, 20, sav.OT, Math.Max(sav.Language, 2));
            pk.Version = sav.Version;
            pk.ResetPartyStats();
            sav.SetPartySlotAtIndex(pk, 0);
        }
        sav.State.Edited = false;
        return sav;
    }

    private static SaveFile Fill(SaveFile blank, ISCBlockArray source, GameVersion v)
    {
        var accessor = blank switch { SAV8SWSH => typeof(SaveBlockAccessor8SWSH), SAV8LA => typeof(SaveBlockAccessor8LA), SAV9SV => typeof(SaveBlockAccessor9SV), _ => typeof(SaveBlockAccessor9ZA) };
        var known = accessor.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Where(f => f.IsLiteral && f.FieldType == typeof(uint)).GroupBy(f => (uint)f.GetRawConstantValue()!).ToDictionary(g => g.Key, g => g.First().Name);
        var all = new SortedDictionary<uint, SCBlock>();
        foreach (var b in source.AllBlocks)
        {
            var type = known.TryGetValue(b.Key, out var n) && TypeOf(n, blank) is var t && t is not (SCTypeCode.Bool1 or SCTypeCode.Object) && t.GetTypeSize() == b.Data.Length ? t : SCTypeCode.Object;
            all[b.Key] = Block(b.Key, b.Data.Length == 0 ? SCTypeCode.Bool1 : type, b.Data.ToArray());
        }
        foreach (var (key, name) in known)
        {
            if (all.ContainsKey(key))
                continue;
            var type = TypeOf(name, blank);
            byte[] data = type switch { SCTypeCode.Bool1 => [], SCTypeCode.Object => new byte[0x20000], _ => new byte[type.GetTypeSize()] };
            if (name.EndsWith("Width", StringComparison.Ordinal) || name.EndsWith("Height", StringComparison.Ordinal)) data[0] = 64;
            all[key] = Block(key, type, data);
        }
        foreach (var name in (string[])["FSYS_RIDE_DASH_ENABLE", "FSYS_RIDE_SWIM_ENABLE", "FSYS_RIDE_HIJUMP_ENABLE", "FSYS_RIDE_GLIDE_ENABLE", "FSYS_RIDE_CLIMB_ENABLE", "FSYS_RIDE_FLIGHT_ENABLE"])
        {
            var key = (uint)FnvHash.HashFnv1a_64(name);
            if (blank is SAV9SV) all.TryAdd(key, Block(key, SCTypeCode.Bool1, []));
        }
        var raw = SwishCrypto.Encrypt([.. all.Values]).ToArray();
        SaveFile sav = blank switch { SAV8SWSH => new SAV8SWSH(raw), SAV8LA => new SAV8LA(raw), SAV9SV => new SAV9SV(raw), _ => new SAV9ZA(raw) };
        (sav.Version, sav.OT, sav.Language) = (v, "Hexify", 2);
        sav.SetDisplayID(123456, 1234);
        return sav;
    }

    private static SCTypeCode TypeOf(string name, SaveFile sav) => name switch
    {
        "KCurrentBox" or "KBoxesUnlocked" => SCTypeCode.Byte,
        "KGameLanguage" when sav is SAV9SV => SCTypeCode.Int32,
        "KSaveRevision" => SCTypeCode.UInt64,
        "KPlayTimeOverworld" or "KPlayedSeconds" => SCTypeCode.Double,
        "KTimeSecondsPastMidnight" => SCTypeCode.Single,
        _ when name.EndsWith("Streak", StringComparison.Ordinal) && sav is SAV8SWSH => SCTypeCode.UInt16,
        _ when name.StartsWith("KPicture", StringComparison.Ordinal) && !name.EndsWith("Width", StringComparison.Ordinal) && !name.EndsWith("Height", StringComparison.Ordinal) && !name.EndsWith("Size", StringComparison.Ordinal) => SCTypeCode.Object,
        _ when name.StartsWith("KCaptured", StringComparison.Ordinal) || name.StartsWith("KDisappeared", StringComparison.Ordinal) || name.StartsWith("KReceived", StringComparison.Ordinal) || name.StartsWith("KUnlocked", StringComparison.Ordinal) || !name.StartsWith('K') => SCTypeCode.Bool1,
        _ when name.StartsWith("KFused", StringComparison.Ordinal) || name.StartsWith("KSurprise", StringComparison.Ordinal) || name.StartsWith("KFashion", StringComparison.Ordinal) || name.StartsWith("KHairMake", StringComparison.Ordinal) => SCTypeCode.Object,
        _ => SCTypeCode.UInt32,
    };
}
