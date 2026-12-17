using Hexify.Editors.Gen7;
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
        Add("captures7b", "Capture records", "target", Player, "How many of each Pokémon you caught and sent", s => s is SAV7b, () => new Captures7b());
    }

    static partial void RegisterAdvanced()
    {
    }
}
