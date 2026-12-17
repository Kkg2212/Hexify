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
        // These formats need backing sectors or a full container for clone, undo and export.
        if (sav is SAV3 third)
        {
            var data = new byte[SaveUtil.SIZE_G3RAW];
            for (int i = 0; i < 28; i++)
            {
                var sector = data.AsSpan(i * 0x1000);
                BinaryPrimitives.WriteUInt16LittleEndian(sector[0xFF4..], (ushort)(i % 14));
                BinaryPrimitives.WriteUInt32LittleEndian(sector[0xFF8..], 0x08012025);
            }
            third.WriteBothSaveSlots(data);
            sav = third switch { SAV3E => new SAV3E(data), SAV3RS => new SAV3RS(data), _ => new SAV3FRLG(data) };
            sav.Language = third.Language;
        }
        if (sav is SAV4 fourth)
        {
            var data = new byte[SaveUtil.SIZE_G4RAW];
            sav = fourth switch { SAV4DP => new SAV4DP(data), SAV4Pt => new SAV4Pt(data), _ => new SAV4HGSS(data) };
            sav.CopyChangesFrom(fourth);
        }
        if (sav is SAV4BR) sav = new SAV4BR(new byte[SaveUtil.SIZE_G4BR], decrypt: false);
        if (sav is SAV3XD xd) sav = MakeXD(xd);
        if (sav is SAV8BS bd)
            bd.System.TimestampStart = bd.System.TimestampLatest = new DateTime(2022, 1, 1, 12, 0, 0, DateTimeKind.Local);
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
        // A blank Let's Go save keeps its party list only in memory; write it out like a real save has it.
        if (sav is SAV7b lgpe)
            lgpe.Blocks.Storage.CompressStorage();
        sav.State.Edited = false;
        return sav;
    }

    private static SAV3XD MakeXD(SAV3XD blank)
    {
        var data = new byte[SaveUtil.SIZE_G3XD];
        var slot = XDCrypto.GetSlot(data, 0).Span;
        blank.Data[..slot.Length].CopyTo(slot);
        // Use the same aligned sub-block layout as the blank XD constructor.
        ReadOnlySpan<ushort> lengths = [0x88, 0x978, 0xBC50, 0x4A, 0xCC, 0x1774, 0x364, 0x2400, 0x6B4, 0xB, 0x400, 0x800, 0x1000, 0x2000, 0x2298, 0xC800];
        int offset = 0;
        for (int i = 0; i < lengths.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(slot[(0x20 + 2 * i)..], lengths[i]);
            BinaryPrimitives.WriteUInt16BigEndian(slot[(0x40 + 4 * i)..], (ushort)offset);
            BinaryPrimitives.WriteUInt16BigEndian(slot[(0x42 + 4 * i)..], (ushort)(offset >> 16));
            offset += (lengths[i] + 15) & ~15;
        }
        XDCrypto.EncryptSlot(slot);
        return new SAV3XD(data);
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
        if (blank is SAV8SWSH)
        {
            // The Diglett editor looks these flags up by name at runtime.
            void Add(string name, SCTypeCode type = SCTypeCode.Bool1)
            {
                var key = (uint)FnvHash.HashFnv1a_64(name);
                all[key] = Block(key, type, type == SCTypeCode.Bool1 ? [] : new byte[4]);
            }
            int[] zones = [201, 202, 203, 204, 205, 206, 207, 208, 209, 210, 211, 221, 222, 223, 224, 231];
            foreach (var zone in zones)
            {
                var prefix = $"z_wr{zone:0000}_F_DHIGUDA";
                Add(prefix);
                for (int i = 0; i <= 18; i++) Add($"{prefix}_{i}");
                Add($"WK_EV_R1_DHIG_WR{zone:0000}", SCTypeCode.UInt32);
            }
            Add("z_wr0223_F_TRIO");
            Add("FE_R1_DHIGUDA_TRIO");
            foreach (var key in new[] { "ADD", "COUNT", "PROGRESS" }) Add($"WK_EV_R1_DHIGUDA_{key}", SCTypeCode.UInt32);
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
        "KSecretBoxUnlocked" => SCTypeCode.Bool1,
        _ when name.StartsWith("KCanCraftTM", StringComparison.Ordinal) || name.StartsWith("KRemovedStake", StringComparison.Ordinal) => SCTypeCode.Bool1,
        _ when name.StartsWith("KShrineState", StringComparison.Ordinal) || name.StartsWith("KLegendaryState", StringComparison.Ordinal) => SCTypeCode.Int32,
        _ when name.StartsWith("KStakesRemoved", StringComparison.Ordinal) => SCTypeCode.UInt64,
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
