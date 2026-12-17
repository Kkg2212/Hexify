using Hexify.Editors.Gen7;
using Hexify.Editors.Gen8;
using Hexify.Editors.Gen9;
using PKHeX.Core;

namespace Hexify.Editors;

public static partial class EditorRegistry
{
    static partial void RegisterModern()
    {
        // Generation 7
        Add("beans7", "Poké Beans", "bean", Extras, "Beans for Poké Pelago", s => s is SAV7, () => new PokeBeans7(), "B_OpenPokeBeans");
        Add("cells7", "Zygarde Cells", "hexagon", World, "Cells and Cores around Alola", s => s is SAV7, () => new ZygardeCells7(), "B_CellsStickers");
        Add("plaza7", "Festival Plaza", "party-popper", Online, "Coins, rank, phrases, prizes, facilities and the Battle Agency", s => s is SAV7, () => new FestivalPlaza7(), "B_FestivalPlaza");
        // Generation 8
        Add("raids8", "Max Raid dens", "swords", Online, "Raids in the Wild Area, the Isle of Armor and the Crown Tundra", s => s is SAV8SWSH, () => new Raids8(), "B_Raids");
        Add("unlocks8b", "Legendaries and unlocks", "sparkles", World, "Event legendaries, roamers, trainers and areas", s => s is SAV8BS, () => new Unlocks8b(), "B_OpenMiscEditor");
        Add("underground8b", "Grand Underground", "pickaxe", World, "Goods, statues, spheres and treasures", s => s is SAV8BS, () => new Underground8b(), "B_OpenUGSEditor");
        Add("stickers8b", "Ball stickers", "sticker", Extras, "Stickers for Ball Capsules", s => s is SAV8BS, () => new Stickers8b(), "B_OpenSealStickers");
        Add("poffins8b", "Poffins", "cookie", Extras, "Poffins in the Poffin Case", s => s is SAV8BS, () => new Poffins8b(), "B_Poffins");
        // Generation 9
        Add("raids9", "Tera Raids", "swords", Online, "Raids in Paldea, Kitakami and Blueberry Academy, and seven-star raids", s => s is SAV9SV, () => new Raids9(), "B_Raids");
        Add("fashion9", "Clothing", "shirt", Player, "Clothes you own, and hairstyles and make-up in Z-A", s => s is SAV9SV or SAV9ZA, () => new Fashion9(), "B_OpenFashion");
        Add("donuts9a", "Donuts", "donut", Extras, "Donuts made at Hotel Z", s => s is SAV9ZA { SaveRevision: >= 1 }, () => new Donuts9a(), "B_Donuts");
        Add("captures7b", "Capture records", "target", Player, "How many of each Pokémon you caught and sent", s => s is SAV7b, () => new Captures7b());
    }

    static partial void RegisterAdvanced()
    {
        Add("blocks", "Raw blocks", "binary", Advanced, "Every block of the save, with import and export, for experts", _ => true, () => new Common.BlocksEditor(), "B_Blocks");
    }
}
