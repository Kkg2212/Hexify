using System;

namespace PKHeX.Core;

/// <summary>
/// Logic for creating a PID, mostly for originating in Generations 3-5.
/// </summary>
public static class EntityPID
{
    /// <summary>
    /// Gets a random PID according to specifications.
    /// </summary>
    /// <param name="rnd">RNG to use</param>
    /// <param name="species">National Dex ID</param>
    /// <param name="gender">Current Gender</param>
    /// <param name="origin">Origin Generation</param>
    /// <param name="nature">Nature</param>
    /// <param name="form">Form</param>
    /// <param name="oldPID">Current PID</param>
    /// <remarks>Used to retain ability bits.</remarks>
    /// <returns>Rerolled PID.</returns>
    public static uint GetRandomPID(Random rnd, ushort species, byte gender, GameVersion origin, Nature nature, byte form, uint oldPID)
    {
        // Gen6+ (and VC) PIDs do not tie PID to Nature/Gender/Ability
        if (origin is 0 or >= GameVersion.X)
            return rnd.Rand32();

        // Below logic handles Gen3-5.
        // No need to get form specific entry, as Gen3-5 do not have that feature.
        var gt = PersonalTable.B2W2[species].Gender;
        bool g34 = origin.IsGen3() || origin.IsGen4();
        uint abilBitVal = g34 ? oldPID & 0x0000_0001 : oldPID & 0x0001_0000;

        bool g3unown = origin is GameVersion.FR or GameVersion.LG && species == (int)Species.Unown;
        bool singleGender = PersonalInfo.IsSingleGender(gt); // single gender, skip gender check
        // Hexify, 2026-12-18: reject impossible conditions before entering the retry loop.
        if (!singleGender && gender > 1)
            throw new ArgumentOutOfRangeException(nameof(gender));
        if (g34 && (byte)nature >= 25)
            throw new ArgumentOutOfRangeException(nameof(nature));
        if (g3unown && form >= 28)
            throw new ArgumentOutOfRangeException(nameof(form));
        while (true) // Loop until we find a suitable PID
        {
            uint pid = rnd.Rand32();

            // Gen 3/4: Nature derived from PID
            if (g34 && pid % 25 != (byte)nature)
                continue;

            // Gen 3 Unown: Letter/form derived from PID
            if (g3unown)
            {
                var pidLetter = GetUnownForm3(pid);
                if (pidLetter != form)
                    continue;
            }
            else if (g34)
            {
                if (abilBitVal != (pid & 0x0000_0001)) // keep ability bits
                    continue;
            }
            else
            {
                if (abilBitVal != (pid & 0x0001_0000)) // keep ability bits
                    continue;
            }

            if (singleGender) // Set Gender(less)
                return pid; // PID can be anything

            // Gen 3/4/5: Gender derived from PID
            if (gender == EntityGender.GetFromPIDAndRatio(pid, gt))
                return pid;
        }
    }

    // Hexify, 2026-12-18: once the shiny XOR and low half are known the high half is fixed.
    // Some transferred Unown letters have no matching square/star PID for a given trainer.
    internal static bool TryGetShinyPID(PKM pk, Shiny type, out uint result)
    {
        var origin = pk.Version;
        bool legacy = origin is > 0 and < GameVersion.X;
        bool g34 = origin.IsGen3() || origin.IsGen4();
        bool unown = origin is GameVersion.FR or GameVersion.LG && pk.Species == (int)Species.Unown;
        uint mask = g34 ? 1u : 0x10000u;
        byte ratio = legacy ? PersonalTable.B2W2[pk.Species].Gender : (byte)0;
        bool checkGender = legacy && !PersonalInfo.IsSingleGender(ratio);
        uint xorCount = legacy || pk.Format < 6 ? 8u : 16u;
        uint first = type switch
        {
            Shiny.AlwaysSquare => 0,
            Shiny.AlwaysStar => 1,
            _ => Util.Rand32() % xorCount,
        };
        uint attempts = type is Shiny.AlwaysSquare or Shiny.AlwaysStar ? 1u : xorCount;
        uint start = Util.Rand32();
        uint step = Util.Rand32() | 1; // odd steps visit every low half exactly once
        for (uint i = 0; i < attempts; i++)
        {
            uint xor = (first + i) % xorCount;
            for (uint j = 0; j <= ushort.MaxValue; j++)
            {
                uint pid = ShinyUtil.GetShinyPID(pk.TID16, pk.SID16, unchecked(start + j * step), xor);
                if (g34 && pid % 25 != (byte)pk.Nature)
                    continue;
                if (unown ? GetUnownForm3(pid) != pk.Form : legacy && ((pid ^ pk.PID) & mask) != 0)
                    continue;
                if (checkGender && EntityGender.GetFromPIDAndRatio(pid, ratio) != pk.Gender)
                    continue;
                result = pid;
                return true;
            }
        }
        result = pk.PID;
        return false;
    }

    /// <summary>
    /// Gets the Unown Form ID from PID.
    /// </summary>
    /// <param name="pid">Personality ID</param>
    /// <remarks>Should only be used for FireRed/LeafGreen origin Unown.</remarks>
    public static byte GetUnownForm3(uint pid)
    {
        var value = ((pid & 0x3000000) >> 18) | ((pid & 0x30000) >> 12) | ((pid & 0x300) >> 6) | (pid & 0x3);
        return (byte)(value % 28);
    }
}
