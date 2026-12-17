using Hexify.Editors.Common;
using Hexify.Editors.Gen12;
using Hexify.Editors.Gen3;
using Hexify.Editors.Gen4;
using Hexify.Editors.Gen5;
using PKHeX.Core;

namespace Hexify.Editors;

public static partial class EditorRegistry
{
    static partial void RegisterClassic()
    {
        // Generations 1 and 2
        Add("extras2", "Clock and extras", "clock", World, "Reset the clock, the GS Ball event and decorations", s => s is SAV2, () => new Extras2());
        Add("stadium-teams", "Registered teams", "users", Player, "Teams saved in Pokémon Stadium", s => s is SAV_STADIUM, () => new StadiumTeams(), "B_OtherSlots");
        Add("mail", "Mail", "mail", Player, "Letters held by your party and kept in the PC", s => s is SAV2 or SAV2Stadium or SAV3 or SAV4 or SAV5, () => new MailBoxEditor(), "B_MailBox");

        // Generation 3
        static bool Hoenn(SaveFile s) => s is SAV3 { LargeBlock: ISaveBlock3LargeHoenn };
        Add("records3", "Records and coins", "list-checks", Player, "Coins, Battle Points and every counter the game keeps", s => s is SAV3, () => new Records3());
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

        // Generation 4
        static bool Sinnoh(SaveFile s) => s is SAV4Sinnoh;
        static bool Johto(SaveFile s) => s is SAV4HGSS;
        Add("progress4", "Coins, points and travel", "coins", World, "Coins, Battle Points and places you can fly to", s => s is SAV4, () => new Progress4());
        Add("records4", "Records", "list-checks", Player, "Every counter the game keeps", s => s is SAV4, () => new Records4());
        Add("poketch4", "Pokétch", "clock", Player, "Apps, the step counter and the Dot Artist picture", Sinnoh, () => new Poketch4());
        Add("frontier4", "Battle Frontier", "castle", Extras, "Streaks, prints, Hall ranks and Castle ranks", s => s is SAV4, () => new Frontier4());
        Add("walker4", "Pokéwalker", "footprints", Extras, "Watts, steps and routes", Johto, () => new Walker4());
        Add("seals4", "Seals", "sticker", Extras, "Stickers for Ball Capsules", s => s is SAV4, () => new Seals4());
        Add("accessories4", "Accessories and backdrops", "shirt", Extras, "Dress-up accessories and backdrops", s => s is SAV4, () => new Accessories4());
        Add("poffins4", "Poffins", "cookie", Extras, "Poffins in the Poffin Case", Sinnoh, () => new Poffins4());
        Add("pokegear4", "Phone numbers", "phone", Player, "Numbers saved in the Pokégear", Johto, () => new PokeGear4());
        Add("honey4", "Honey trees", "trees", World, "What is waiting in each honey tree", Sinnoh, () => new HoneyTrees4(), "B_OpenHoneyTreeEditor");
        Add("underground4", "Underground", "pickaxe", World, "Goods, spheres, traps, treasures and counters", Sinnoh, () => new Underground4(), "B_OpenUGSEditor");
        Add("geonet4", "Globe", "globe", Online, "Places you traded or battled with over Wi-Fi", s => s is SAV4, () => new Geonet4Editor(), "B_OpenGeonetEditor");
        Add("apricorns4", "Apricorns", "apple", Extras, "Apricorns for Kurt's Poké Balls", Johto, () => new Apricorns4(), "B_OpenApricorn");
        Add("safari4", "Safari Zone", "trees", World, "Areas, objects and a friend's linked zone", Johto, () => new Safari4(), "B_OpenSafariZone");
        Add("pokeathlon4", "Pokéathlon", "medal", Extras, "Points, Data Cards, medals and records", Johto, () => new Pokeathlon4Editor(), "B_OpenPokeathlon");
        Add("videos4", "Battle videos", "circle-play", Online, "Import and export recorded battles", s => s is SAV4Pt or SAV4HGSS, () => new BattleVideos4(), "B_DLC");
        Add("korean4", "Korean or international", "languages", Advanced, "Move a save between Korean and other cartridges", s => s is SAV4, () => new Region4(), "B_ConvertKorean");
        Add("chatter", "Chatot's Chatter", "music", Extras, "The sound Chatot repeats", s => s is SAV4 or SAV5, () => new ChatterEditor(), "B_OpenChatterEditor");
        Add("gift-ribbons", "Gift ribbons", "award", Online, "Event ribbons waiting to be handed out", s => s is IGiftRibbons, () => new GiftRibbonsEditor(), "B_OpenGiftRibbons");
        Add("br-passes", "Battle Passes", "ticket", Player, "Your passes, rentals, friends and downloads", s => s is SAV4BR, () => new BattlePasses4(), "B_OpenBattlePass");
        Add("br-gear", "Trainer gear", "shirt", Player, "Clothes and accessories for your trainer", s => s is SAV4BR, () => new Gear4(), "B_OpenGear");

        // Generation 5
        static bool Gen5(SaveFile s) => s is SAV5;
        static bool B2W2(SaveFile s) => s is SAV5B2W2;
        Add("progress5", "Travel, keys and roamers", "map", World, "Fly destinations, the Key System and the roaming legendaries", Gen5, () => new Progress5());
        Add("subway5", "Battle Subway", "castle", Extras, "Battle Points and streaks", Gen5, () => new Subway5());
        Add("entralink5", "Entralink and Funfest", "orbit", Online, "Entralink levels, Pass Powers and Funfest Missions", Gen5, () => new Entralink5Editor());
        Add("forest5", "Entree Forest", "trees", Online, "Dream World Pokémon in the forest", Gen5, () => new Forest5());
        Add("musical5", "Musical", "music", Extras, "Props and the downloaded musical", Gen5, () => new Musical5Editor());
        Add("records5", "Records", "list-checks", Player, "Every counter the game keeps", Gen5, () => new Records5());
        Add("downloads5", "Downloads", "download", Online, "C-Gear and Pokédex skins, battle videos, Memory Link, PWT and movies", Gen5, () => new Downloads5(), "B_DLC");
        Add("globallink5", "Global Link", "link", Online, "Dream World uploads, items and furniture", Gen5, () => new GlobalLink5Editor(), "B_OpenGlobalLink");
        Add("unity5", "Unity Tower", "globe", Online, "Tower floors and the globe of players met", Gen5, () => new UnityTower5Editor(), "B_OpenUnityTowerEditor");
        Add("joinavenue5", "Join Avenue", "store", World, "Shops, visitors, fans and assistants", B2W2, () => new JoinAvenue5Editor(), "B_OpenJoinAvenueEditor");
        Add("medals5", "Medal Rally", "medal", Player, "Medals, rank and dates", B2W2, () => new Medals5Editor(), "B_OpenMedalsEditor");
    }
}
