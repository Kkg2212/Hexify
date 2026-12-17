using Hexify.Editors.Common;
using Hexify.Editors.Gen12;
using Hexify.Editors.Gen3;
using PKHeX.Core;

namespace Hexify.Editors;

public static partial class EditorRegistry
{
    static partial void RegisterClassic()
    {
        // Generations 1 and 2
        Add("extras2", "Clock and extras", "clock", World, "Reset the clock, the GS Ball event and decorations", s => s is SAV2, () => new Extras2(), "B_OpenRTCEditor");
        Add("stadium-teams", "Registered teams", "users", Player, "Teams saved in Pokémon Stadium", s => s is SAV_STADIUM, () => new StadiumTeams(), "B_OtherSlots");
        Add("mail", "Mail", "mail", Player, "Letters held by your party and kept in the PC", s => s is SAV2 or SAV2Stadium or SAV3 or SAV4 or SAV5, () => new MailBoxEditor(), "B_MailBox");

        // Generation 3
        static bool Hoenn(SaveFile s) => s is SAV3 { LargeBlock: ISaveBlock3LargeHoenn };
        Add("records3", "Records and coins", "list-checks", Player, "Coins, Battle Points and every counter the game keeps", s => s is SAV3, () => new Records3(), "B_OpenMiscEditor");
        Add("joyful3", "Pokémon Jump and Berry Picking", "cherry", Extras, "Minigame high scores and Berry Powder", s => s is SAV3 { SmallBlock: ISaveBlock3SmallExpansion }, () => new Joyful3());
        Add("frontier3", "Battle Frontier", "castle", Extras, "Symbols, the Frontier Pass and every streak", s => s is SAV3E, () => new Frontier3());
        Add("islands3", "Ferry and islands", "map", World, "Event tickets, island visits and Mirage Island", s => s is SAV3E or SAV3 { SmallBlock: ISaveBlock3SmallHoenn }, () => new Islands3());
        Add("pokeblocks3", "Pokéblocks", "candy", Extras, "Pokéblocks in the Pokéblock Case", Hoenn, () => new Pokeblocks3());
        Add("decorations3", "Decorations", "house", World, "Furniture for your Secret Base", Hoenn, () => new Decorations3());
        Add("paintings3", "Museum paintings", "image", Extras, "Portraits from Master Rank contests", Hoenn, () => new Paintings3Editor());
        Add("secret-base3", "Secret Bases", "tent", World, "Bases you made or met, and their teams", Hoenn, () => new SecretBases3(), "B_OpenSecretBase");
        Add("roamer3", "Roaming Pokémon", "bird", World, "Latios, Latias or the legendary beasts", s => s is SAV3, () => new Roamer3Editor(), "B_Roamer");
        Add("clock3", "Clock", "clock", World, "The game clock and the berry growth fix", s => s is SAV3 { SmallBlock: ISaveBlock3SmallHoenn }, () => new Clock3(), "B_OpenRTCEditor");
        Add("wallpaper3", "My wallpaper", "image", Player, "The wallpaper you drew in Pokémon Box", s => s is SAV3RSBox, () => new Wallpaper3Box(), "B_MyWallpaper");
    }
}
