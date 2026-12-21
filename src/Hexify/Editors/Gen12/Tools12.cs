using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Editors.Common;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Editors.Gen12;

/// <summary>Red, Blue and Yellow: Pokémon that appear only once in the world, such as Mewtwo or the fossils.</summary>
public static class Overworld1
{
    /// <summary>The event flags with a friendlier first page for the one-time Pokémon.</summary>
    public static SaveEditor Create(SAV1 sav) => new EventFlagsEditor<SAV1, byte>(sav, sav.Version, null, ("One-time Pokémon", f => Build(f, sav)));

    private sealed record Spawn(string Key, ushort Species, string Name);

    private static List<Spawn> Spawns(SAV1 sav)
    {
        var list = new List<Spawn>();
        foreach (var pair in new G1OverworldSpawner(sav).GetFlagPairs())
        {
            var name = pair.Name[G1OverworldSpawner.FlagPropertyPrefix.Length..];
            var cut = name.IndexOf('_');
            var english = cut < 0 ? name : name[..cut];
            SpeciesName.TryGetSpecies(english, (int)LanguageID.English, out var species);
            var shown = species < GameInfo.Strings.Species.Count ? GameInfo.Strings.Species[species] : english;
            list.Add(new Spawn(pair.Name, species, cut < 0 ? shown : $"{shown} {name[(cut + 1)..]}"));
        }
        return [.. list.OrderBy(s => s.Name, StringComparer.CurrentCulture)];
    }

    /// <summary>Reads the flags fresh each time, so the page always shows what is stored.</summary>
    private static bool IsGone(SAV1 sav, string key) => new G1OverworldSpawner(sav).GetFlagPairs().First(p => p.Name == key).IsHidden;

    private static void SetGone(SAV1 sav, string key, bool gone)
    {
        var spawner = new G1OverworldSpawner(sav);
        var pair = spawner.GetFlagPairs().First(p => p.Name == key);
        if (pair.IsHidden == gone)
            return;
        pair.SetState(gone);
        spawner.Save();
    }

    private static Control Build(Form f, SAV1 sav)
    {
        var spawns = Spawns(sav);
        var count = f.Label(() => { int gone = spawns.Count(s => IsGone(sav, s.Key)); return gone == 0 ? "Every one of them is waiting in the world." : $"{gone} of {spawns.Count} are gone."; }, "muted");
        var bringBack = Ui.Btn("Bring them all back", () => f.Set(() => { foreach (var s in spawns) SetGone(sav, s.Key, false); }), "rotate-ccw", "small").Id("g1-reset-all");
        var table = Lists.Table<Spawn>(f, () => spawns, double.NaN,
            new("Pokémon", "*", (_, s) => Parts.Mon(s.Species, 0, false, EntityContext.Gen1, s.Name)),
            new("Status", "150", (rf, s) => rf.Label(() => IsGone(sav, s.Key) ? "Caught or gone" : "Waiting", "muted")),
            new("In the world", "110", (rf, s) => rf.Toggle(null, () => !IsGone(sav, s.Key), v => SetGone(sav, s.Key, !v)).Named($"{s.Name} in the world")));
        return Ui.G("*", "Auto,*", Ui.V(10, Ui.Txt("Legendary, gift and one-time Pokémon disappear once you catch or defeat them. Switch one back on to make it appear again.", "muted wrap"), Ui.Row("*,Auto", 8, count, bringBack)).Pad(0, 0, 0, 12).At(0), table.At(1));
    }
}

/// <summary>Gold, Silver and Crystal: the real-time clock, the GS Ball event and decorations.</summary>
public sealed class Extras2 : SaveEditor<SAV2>
{
    private const int FirstDecoration = 676, LastDecoration = 721;

    public override Control Build()
    {
        var s = Data;
        Control clock = Ui.Section("Clock",
            Ui.Txt("If the time in the game is wrong, or the battery was replaced, the game can ask you to set the clock again the next time it starts.", "muted wrap"),
            s.Japanese ? null : F.Row("Reset password", Ui.Txt(s.ResetKey.ToString("00000"), "strong num mono").Left(), tip: "Hold Down, Select and B on the title screen, then enter this to reset the clock yourself"),
            Ui.Btn("Ask for the time on next start", () => { Do(s.ResetRTC); Dialogs.Toast("The game will ask for the time when it starts", "clock"); }, "clock", "small").Left().Id("g2-rtc"));
        Control? gsBall = s.Version != GameVersion.C ? null : Ui.Section("GS Ball",
            Ui.Txt("In Crystal the GS Ball comes from a Mobile System event, and the Virtual Console release turns it on after the Elite Four. This turns it on now, for cartridge or Virtual Console saves.", "muted wrap"),
            F.Row("Event", F.Label(() => s.IsEnabledGSBallMobileEvent ? "Ready to receive at the Goldenrod Pokémon Center" : "Not available yet")),
            F.When(Ui.Btn("Make the GS Ball available", () => { Do(s.EnableGSBallMobileEvent); Dialogs.Toast("The GS Ball is waiting", "gift"); }, "gift", "small").Left().Id("g2-gsball"), () => !s.IsEnabledGSBallMobileEvent));
        bool AllDecorations() { for (int i = FirstDecoration; i <= LastDecoration; i++) if (!s.GetEventFlag(i)) return false; return true; }
        Control decorations = Ui.Section("Decorations",
            Ui.Txt("Furniture, dolls, posters and plants for your room", "muted wrap"),
            F.Row("Owned", F.Label(() => { int n = 0; for (int i = FirstDecoration; i <= LastDecoration; i++) if (s.GetEventFlag(i)) n++; return $"{n} of {LastDecoration - FirstDecoration + 1}"; })),
            F.When(Ui.Btn("Get every decoration", () => { Do(s.UnlockAllDecorations); Dialogs.Toast("Added every decoration", "circle-check"); }, null, "small").Left().Id("g2-decor"), () => !AllDecorations()));
        return Page(Parts.TrainerCards([clock, decorations], [gsBall]));
    }
}

/// <summary>Teams registered in Pokémon Stadium and Stadium 2. The game keeps them apart from the boxes, so they are shown here.</summary>
public sealed class StadiumTeams : SaveEditor<SAV_STADIUM>
{
    private static int _team;

    public override Control Build()
    {
        var teams = Data.GetRegisteredTeams();
        var list = Enumerable.Range(0, teams.Length).ToList();
        var context = Data.Context;
        Control Slot(PKM pk, int i) => pk.Species == 0
            ? new Border { Child = Ui.Txt("Empty", "faint"), MinHeight = 120 }.Cls("panel")
            : Ui.Panel(Ui.Row("Auto,*", 12, new SpriteView(SpriteArt.Of(pk.Species, pk.Form, pk.Gender, pk.IsShiny, context), 80, 64) { Zoom = 2.4 },
                Ui.V(4, Ui.Txt(pk.Nickname, "strong"), Ui.Txt($"{GameInfo.Strings.Species[pk.Species]} · level {pk.CurrentLevel}", "muted small"),
                    Ui.Txt(string.Join(", ", pk.Moves.Where(m => m != 0).Select(m => GameInfo.Strings.Move[m])), "faint small wrap"),
                    Ui.Btn("Open", () => Files.OpenPokemon(pk.Clone()).Forget(), "pencil", "small").Left().Named($"Open {pk.Nickname} {i + 1}")).Mid()));
        return Page(Ui.Section("Registered teams",
            Ui.Txt("Teams saved in Stadium's own lists. Open a Pokémon to look at it in the editor or copy it into a box.", "muted wrap"),
            Lists.MasterDetail(F, () => list,
                (f, i) => Ui.V(2, Ui.Txt(teams[i].GroupName.Replace('_', ' ').Replace("Poke ", "Poké ")), Ui.Txt($"{teams[i].Slots.Count(p => p.Species != 0)} Pokémon", "faint caption")),
                (f, i) => Ui.Cols(2, 10, teams[i].Slots.Select((p, n) => Slot(p, n))), 240, 560, null, _team, i => _team = i)));
    }
}
