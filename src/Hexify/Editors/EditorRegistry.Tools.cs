using Hexify.Editors.Common;
using Hexify.Editors.Gen4;
using Hexify.Editors.Gen6;
using Hexify.Editors.Gen7;
using Hexify.Editors.Gen8;
using Hexify.Editors.Gen9;
using PKHeX.Core;

namespace Hexify.Editors;

public static partial class EditorRegistry
{
    private static SaveFile Now => Services.Session.Current.Sav;

    static partial void RegisterCommon()
    {
        Add("trainer", "Trainer", "user", Player, "Name, ID, money, play time, badges and records", s => s.HasParty || s is SAV7b, () => Now switch
        {
            SAV6 => new Trainer6(), SAV7 => new Trainer7(), SAV7b => new Trainer7b(), SAV8SWSH => new Trainer8(), SAV8LA => new Trainer8a(), SAV8BS => new Trainer8b(), SAV9SV => new Trainer9(), SAV9ZA => new Trainer9a(), SAV4BR => new Trainer4BR(), _ => new SimpleTrainer(),
        }, "B_OpenTrainerInfo");
        Add("bag", "Bag", "backpack", Player, "Items and quantities in each pocket", s => (s.HasParty && s is not SAV4BR) || s is SAV7b, () => new BagEditor(), "B_OpenItemPouch");
        Add("pokedex", "Pokédex", "book-open", Player, "Seen, caught, forms and languages", s => s.HasPokeDex && (s.Generation <= 6 || s is SAV7 or SAV7b or SAV8SWSH or SAV8BS or SAV8LA or SAV9SV or SAV9ZA), () => Now switch { SAV4 => new Dex4(), SAV5 or SAV6 => new RegionDex(), SAV7 or SAV7b => new Dex7(), { Generation: >= 8 } => new SwitchDex(), _ => new SimpleDex() }, "B_OpenPokedex");
        Add("box-layout", "Box layout", "layout-grid", Player, "Box names, wallpapers and order", s => s is IBoxDetailName, () => new BoxLayoutEditor(), "B_OpenBoxLayout");
        Add("hall-of-fame", "Hall of Fame", "trophy", Player, "Teams recorded after each championship", s => s is ISaveBlock6Main or SAV7 or SAV1 or SAV3 { IsMisconfiguredSize: false }, () => Now switch { SAV1 => new HallOfFame1(), SAV3 => new HallOfFame3(), SAV6 => new HallOfFame6Editor(), _ => new HallOfFame7Editor() }, "B_OpenHallofFame");

        Add("events", "Event flags", "flag", World, "Story progress the game checks, as flags and values", s => s is IEventFlag37 or IEventFlagProvider37 or SAV1 or SAV2 or SAV7b or SAV8BS or SAV9ZA, () => Now switch
        {
            SAV9ZA => new Gen9.Events9a(),
            SAV1 s => Gen12.Overworld1.Create(s),
            SAV7b => new Gen7.Events7b(),
            SAV8BS => new Gen8.Events8b(),
            SAV2 s => new EventFlagsEditor<SAV2, byte>(s, s.Version),
            IEventFlagProvider37 p => new EventFlagsEditor<IEventFlag37, ushort>(p.EventWork, Now.Version, () => (p.EventWork as EventWork7)?.UpdateQrConstants()),
            var s => new EventFlagsEditor<IEventFlag37, ushort>((IEventFlag37)s, s.Version),
        }, "B_OpenEventFlags");

        Add("gifts", "Mystery Gifts", "gift", Online, "Add, remove or export Wonder Cards", s => s is IMysteryGiftStorageProvider, () => new GiftsEditor(), "B_OpenWondercards");

        bool Six(SaveFile s) => s is ISaveBlock6Main;
        Add("opowers", "O-Powers", "zap", Extras, "Unlocked powers and their levels", Six, () => new OPowers(), "B_OpenOPowers");
        Add("puffs", "Poké Puffs", "cake", Extras, "Pokémon-Amie treats", Six, () => new Puffs(), "B_OpenPokepuffs");
        Add("super-training", "Super Training", "dumbbell", Extras, "Regimens, best times and training bags", Six, () => new SuperTraining(), "B_OpenSuperTraining");
        Add("link", "Pokémon Link", "link", Online, "The gift waiting to be picked up", Six, () => new Link6(), "B_OpenLinkInfo");
        Add("passerby", "Player Search System", "users", Online, "Friends, acquaintances, passers-by and the saved picture", Six, () => new Passerby(), "B_OUTPasserby");
        Add("berry-field", "Berry field", "sprout", World, "What grows in each berry plot", s => s is SAV6XY, () => new BerryField(), "B_OpenBerryField");
        Add("friend-safari", "Friend Safari", "trees", World, "Open the third Pokémon slot in every friend's Safari", s => s is SAV6XY, () => new FriendSafari(), "B_OpenFriendSafari");
        Add("roamer6", "Roaming bird", "bird", World, "Articuno, Zapdos or Moltres", s => s is SAV6XY, () => new Roamer(), "B_Roamer");
        Add("pokeblocks6", "Pokéblocks", "candy", Extras, "Contest treats and berry plots", s => s is SAV6AO, () => new Pokeblocks(), "B_OpenPokeblocks");
        Add("secret-base6", "Secret Base", "tent", World, "Your base and those you registered", s => s is SAV6AO, () => new SecretBase6Editor(), "B_OpenSecretBase");
    }
}
