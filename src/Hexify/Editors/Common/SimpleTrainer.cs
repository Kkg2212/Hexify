using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Views.Entity;
using PKHeX.Core;

namespace Hexify.Editors.Common;

/// <summary>Trainer page for Generations 1 to 5 and the GameCube games.</summary>
public sealed class SimpleTrainer : SaveEditor
{
    private static readonly string[] Speeds12 = ["0 (Instant)", "1 (Fast)", "2", "3 (Normal)", "4", "5 (Slow)", "6", "7"];
    private static readonly string[] Speeds3 = ["0 (Slow)", "1 (Mid)", "2 (Fast)", "3", "4", "5", "6", "7"];
    private static readonly string[] Kanto = ["Boulder", "Cascade", "Thunder", "Rainbow", "Soul", "Marsh", "Volcano", "Earth"];
    private static readonly string[] Johto = ["Zephyr", "Hive", "Plain", "Fog", "Mineral", "Storm", "Glacier", "Rising"];
    private static readonly string[] Hoenn = ["Stone", "Knuckle", "Dynamo", "Heat", "Balance", "Feather", "Mind", "Rain"];
    private static readonly string[] Sinnoh = ["Coal", "Forest", "Cobble", "Fen", "Relic", "Mine", "Icicle", "Beacon"];
    private static readonly string[] Unova1 = ["Trio", "Basic", "Insect", "Bolt", "Quake", "Jet", "Freeze", "Legend"];
    private static readonly string[] Unova2 = ["Basic", "Toxic", "Insect", "Bolt", "Quake", "Jet", "Legend", "Wave"];

    public override Control Build()
    {
        bool simple = Sav is SAV3Colosseum or SAV3XD;
        var identity = Parts.Identity(F, Sav, null,
            F.Row("Money", Parts.Money(F, Sav)), Sav switch
            {
                SAV1 s => F.Row("Coins", Parts.MaxNum(F, () => s.Coin, v => s.Coin = (ushort)v, Sav.MaxCoins)),
                SAV2 s => F.Row("Coins", Parts.MaxNum(F, () => s.Coin, v => s.Coin = (ushort)v, Sav.MaxCoins)),
                SAV5 s => F.Row("Battle Points", Parts.MaxNum(F, () => s.BattleSubway.BP, v => s.BattleSubway.BP = (ushort)v, Sav.MaxCoins)),
                _ => null,
            },
            simple ? null : F.Row("Play time", Parts.PlayTime(F, Sav)), Place());
        return Page(Parts.TrainerCards([identity, Dates(), Options()], [BadgeCard(), Pikachu(), Kanto3(), Map()]));
    }

    /// <summary>FireRed and LeafGreen keep the rival's name and the Pokémon drawn on the back of the trainer card.</summary>
    private Control? Kanto3()
    {
        if (Sav is not SAV3FRLG s)
            return null;
        const int FirstCardWork = 0x43;
        Control Card(int i) => Parts.Species(F, () => SpeciesConverter.GetNational3(s.GetWork(FirstCardWork + i)), v => s.SetWork(FirstCardWork + i, SpeciesConverter.GetInternal3((ushort)v)), EntityContext.Gen3).Named($"Trainer card Pokémon {i + 1}");
        return Ui.Section("Rival and trainer card",
            F.Row("Rival", F.Text(() => s.RivalName, v => { if (v != s.RivalName) s.RivalName = v; }, 7, 190)),
            Ui.Txt("Pokémon shown on the back of your trainer card", "muted"),
            Ui.Cols(2, 8, Enumerable.Range(0, 6).Select(Card)));
    }

    private Control? Place()
    {
        if (Sav is SAV4 a)
        {
            var (c, r) = OtTab.Places(F, () => a.Country, v => a.Country = v, () => a.Region, v => a.Region = v, "gen4_");
            return Ui.V(12, F.Row("Country", c), F.Row("Region", r));
        }
        if (Sav is SAV5 b)
        {
            var (c, r) = OtTab.Places(F, () => b.Country, v => b.Country = v, () => b.Region, v => b.Region = v, "gen5_");
            return Ui.V(12, F.Row("Country", c), F.Row("Region", r));
        }
        return null;
    }

    private Control? Dates() => Sav is not (SAV4 or SAV5) ? null : Ui.Section("Dates",
        F.Row("Adventure started", Parts.Since2000(F, () => Sav.SecondsToStart, v => Sav.SecondsToStart = v)),
        F.Row("Hall of Fame", Parts.Since2000(F, () => Sav.SecondsToFame, v => Sav.SecondsToFame = v)));

    private Control? BadgeCard()
    {
        Control? pills = Sav switch
        {
            SAV1 s => Parts.Badges(F, () => s.Badges, v => s.Badges = v, Kanto),
            // Bits 4 and 5 are Mineral and Storm in the reverse of gym order, like PKHeX shows them.
            SAV2 s => Ui.V(14, Ui.Txt("Johto", "muted"), Parts.Badges(F, () => Swap(s.Badges & 0xFF), v => s.Badges = (s.Badges & 0xFF00) | Swap(v), Johto), Ui.Txt("Kanto", "muted"), Parts.Badges(F, () => s.Badges >> 8, v => s.Badges = (s.Badges & 0xFF) | (v << 8), Kanto)),
            SAV3Colosseum or SAV3XD or SAV3RSBox => null,
            SAV3FRLG s => Parts.Badges(F, () => s.Badges, v => s.Badges = v, Kanto),
            SAV3 s => Parts.Badges(F, () => s.Badges, v => s.Badges = v, Hoenn),
            SAV4HGSS s => Ui.V(14, Ui.Txt("Johto", "muted"), Parts.Badges(F, () => s.Badges, v => s.Badges = (byte)v, Johto), Ui.Txt("Kanto", "muted"), Parts.Badges(F, () => s.Badges16, v => s.Badges16 = v, Kanto)),
            SAV4Sinnoh s => Parts.Badges(F, () => s.Badges, v => s.Badges = (byte)v, Sinnoh),
            SAV5 s => Parts.Badges(F, () => s.Misc.Badges, v => s.Misc.Badges = v, Sav is SAV5B2W2 ? Unova2 : Unova1),
            _ => null,
        };
        return pills is null ? null : Ui.Section("Badges", pills);

        static int Swap(int v) => (v & ~0b110000) | ((v & 0b010000) << 1) | ((v & 0b100000) >> 1);
    }

    private Control? Pikachu() => Sav is not SAV1 s || !s.Version.Contains(GameVersion.YW) ? null : Ui.Section("Pikachu",
        F.Row("Friendship", F.Num(() => s.PikaFriendship, v => s.PikaFriendship = (byte)v, 0, 255, 80)),
        F.Row("Beach score", F.Num(() => s.PikaBeachScore, v => s.PikaBeachScore = (ushort)v, 0, 9999, 80), tip: "Pikachu's Beach minigame"));

    private Control? Map()
    {
        if (Sav is SAV4 a)
            return Ui.Section("Position", F.Row("Map", F.Num(() => a.M, v => a.M = v, 0, ushort.MaxValue, 110)), F.Row("X", F.Num(() => a.X, v => a.X = v, 0, ushort.MaxValue, 110)), F.Row("Y", F.Num(() => a.Y, v => a.Y = v, 0, ushort.MaxValue, 110)), F.Row("Height", F.Num(() => a.Z, v => a.Z = v, 0, ushort.MaxValue, 110)));
        if (Sav is SAV5 b)
            return Ui.Section("Position", F.Row("Map", F.Num(() => b.PlayerPosition.M, v => b.PlayerPosition.M = v, 0, ushort.MaxValue, 110)), F.Row("X", F.Num(() => b.PlayerPosition.X, v => b.PlayerPosition.X = v, 0, ushort.MaxValue, 110)), F.Row("Y", F.Num(() => b.PlayerPosition.Y, v => b.PlayerPosition.Y = v, 0, ushort.MaxValue, 110)), F.Row("Height", F.Num(() => b.PlayerPosition.Z, v => b.PlayerPosition.Z = v, 0, ushort.MaxValue, 110)));
        return null;
    }

    private Control? Options()
    {
        Control Row(string label, string[] names, Func<int> get, Action<int> set) => F.Row(label, F.Pick(names, get, set, 160));
        return Sav switch
        {
            SAV1 s => Ui.Section("Game options",
                F.Row("Battle scenes", F.Toggle(null, () => s.BattleEffects, v => s.BattleEffects = v)),
                Row("Battle style", ["Shift", "Set"], () => s.BattleStyleSwitch ? 0 : 1, v => s.BattleStyleSwitch = v == 0),
                s.Version.Contains(GameVersion.YW) ? Row("Sound", ["Mono", "Stereo", "Left", "Right"], () => s.Sound, v => s.Sound = v) : null,
                Row("Text speed", Speeds12, () => s.TextSpeed, v => s.TextSpeed = v)),
            SAV2 s => Ui.Section("Game options",
                F.Row("Battle scenes", F.Toggle(null, () => s.BattleEffects, v => s.BattleEffects = v)),
                Row("Battle style", ["Shift", "Set"], () => s.BattleStyleSwitch ? 0 : 1, v => s.BattleStyleSwitch = v == 0),
                Row("Sound", ["Mono", "Stereo"], () => s.Sound > 0 ? 1 : 0, v => s.Sound = v > 0 ? 2 : 0),
                Row("Text speed", Speeds12, () => s.TextSpeed, v => s.TextSpeed = v)),
            SAV3Colosseum or SAV3XD or SAV3RSBox => null,
            SAV3 s => Ui.Section("Game options",
                F.Row("Battle scenes", F.Toggle(null, () => !s.SmallBlock.OptionBattleScene, v => s.SmallBlock.OptionBattleScene = !v)),
                Row("Battle style", ["Shift", "Set"], () => s.SmallBlock.OptionBattleStyle ? 1 : 0, v => s.SmallBlock.OptionBattleStyle = v == 1),
                Row("Sound", ["Mono", "Stereo"], () => s.SmallBlock.OptionSound ? 1 : 0, v => s.SmallBlock.OptionSound = v == 1),
                Row("Text speed", Speeds3, () => s.SmallBlock.TextSpeed, v => s.SmallBlock.TextSpeed = v)),
            _ => null,
        };
    }
}
