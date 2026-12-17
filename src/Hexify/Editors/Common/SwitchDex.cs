using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Editors.Common;

/// <summary>Regional entries and completion for the Switch games.</summary>
public sealed partial class SwitchDex : DexEditor
{
    protected override IReadOnlyList<DexRow> Rows() => [.. National(Sav.MaxSpeciesID).Where(r => Includes(Sav, r.Species))];
    protected override bool Seen(DexRow r) => Sav.GetSeen(r.Species);
    protected override bool Caught(DexRow r) => Sav.GetCaught(r.Species);
    protected override IEnumerable<Control> Bulk() => Sav switch
    {
        SAV8SWSH sw => Marks(sw.Zukan.SeenAll, sw.Zukan.CaughtAll, sw.Zukan.CaughtNone, sw.Zukan.SeenNone),
        SAV8BS bd => Marks(bd.Zukan.SeenAll, bd.Zukan.CaughtAll, bd.Zukan.CaughtNone, bd.Zukan.SeenNone),
        SAV9SV sv => Marks(sv.Zukan.SeenAll, sv.Zukan.CaughtAll, sv.Zukan.CaughtNone, sv.Zukan.SeenNone),
        SAV9ZA za => Marks(za.Zukan.SeenAll, za.Zukan.CaughtAll, za.Zukan.CaughtNone, za.Zukan.SeenNone),
        _ => [],
    };

    private IEnumerable<Control> Marks(Action<bool> seenAll, Action<bool> caughtAll, Action caughtNone, Action seenNone) =>
    [
        ShinyOption,
        Mark("Mark everything seen", () => seenAll(Shinies), "eye"),
        Mark("Mark everything caught", () => caughtAll(Shinies), "circle-check"),
        Ui.Sep(),
        Mark("Clear everything caught", caughtNone, "x"),
        Mark("Clear everything", seenNone, "trash-2"),
    ];

    internal override void CompleteAll()
    {
        switch (Sav)
        {
            case SAV8SWSH sw:
                foreach (ushort id in sw.Zukan.DexLookup.Keys)
                {
                    // CompleteDex chooses random display genders. Preserve the player's choice.
                    bool seen = sw.GetSeen(id);
                    var gender = sw.Zukan.GetGenderDisplayed(id);
                    var shiny = sw.Zukan.GetDisplayShiny(id);
                    sw.Zukan.SetDexEntryAll(id, true);
                    if (!seen) continue;
                    sw.Zukan.SetGenderDisplayed(id, gender);
                    sw.Zukan.SetDisplayShiny(id, shiny);
                }
                sw.TrainerCard.PokeDexComplete = true;
                if (sw.Zukan.GetRevision() >= 1) sw.TrainerCard.ArmorDexComplete = true;
                if (sw.Zukan.GetRevision() >= 2) sw.TrainerCard.CrownDexComplete = true;
                break;
            case SAV8BS bd:
                bd.Zukan.CompleteDex(true);
                bd.Zukan.HasRegionalDex = bd.Zukan.HasNationalDex = true;
                bd.FlagWork.SetSystemFlag(5, true); // National Pokédex
                break;
            case SAV9SV sv:
                foreach (var r in Rows()) CompleteEntry(sv, r.Species);
                break;
            case SAV9ZA za:
                foreach (var r in Rows())
                {
                    var id = r.Species;
                    var entry = za.Zukan.GetEntry(id);
                    var gender = entry.DisplayGender;
                    bool seen = za.GetSeen(id);
                    za.Zukan.SetDexEntryAll(id, true);
                    if (seen) entry.DisplayGender = gender;
                }
                break;
            case SAV8LA la:
                CompleteResearch(la);
                break;
        }
    }

    private static void CompleteEntry(SAV9SV sav, ushort id)
    {
        var dex = sav.Zukan;
        if (!sav.GetSeen(id))
        {
            dex.SetDexEntryAll(id, true);
            return;
        }
        if (sav.SaveRevision == 0)
        {
            var gender = dex.DexPaldea.GetGenderDisplayed(id);
            dex.SetDexEntryAll(id, true);
            dex.DexPaldea.SetGenderDisplayed(id, (int)gender);
            return;
        }
        var entry = dex.DexKitakami.Get(id);
        var saved = (entry.DisplayedPaldeaGender, entry.DisplayedKitakamiGender, entry.DisplayedBlueberryGender);
        dex.SetDexEntryAll(id, true);
        (entry.DisplayedPaldeaGender, entry.DisplayedKitakamiGender, entry.DisplayedBlueberryGender) = saved;
    }

    // Research level 10 and the six completion flags. Preserve higher research,
    // quest state, path of solitude and the separate perfect-research distinction.
    private static void CompleteResearch(SAV8LA sav, IReadOnlyList<ushort>? only = null)
    {
        const uint zukan = 0x02168706; // SaveBlockAccessor8LA.KZukan
        var data = new PokedexSaveData(sav.Accessor.GetBlock(zukan).Raw);
        foreach (var id in only ?? [.. Enumerable.Range(1, sav.MaxSpeciesID).Select(i => (ushort)i)])
        {
            int index = PokedexSave8a.GetDexIndex(PokedexType8a.Hisui, id);
            if (index == 0) continue;
            var entry = data.GetResearchEntry(id);
            sav.PokedexSave.SetPokeHasBeenUpdated(id);
            entry.HasAnyReport = true;
            if (entry.NumObtained == 0) entry.NumObtained = 1;
            for (byte form = 0; form < sav.Personal[id].FormCount; form++)
            {
                if (!data.TryGetStatisticsEntry(id, form, out var stats)) continue;
                var pi = sav.Personal.GetFormEntry(id, form);
                byte flags = pi.OnlyFemale ? (byte)0x22 : pi.IsDualGender ? (byte)0x33 : (byte)0x11;
                stats.SeenInWildFlags |= flags;
                stats.ObtainFlags |= flags;
                stats.CaughtInWildFlags |= flags;
            }
            var tasks = PokedexConstants8a.ResearchTasks[index - 1];
            for (int i = 0; i < tasks.Length; i++)
            {
                var task = tasks[i];
                int level = Math.Max(1, entry.GetReportedResearchProgress(i));
                while (level <= task.TaskThresholds.Length && (entry.ResearchRate < 100 || level == 1 && task.RequiredForCompletion))
                {
                    // Story tasks and obtained form counts have no editable task counter.
                    if (task.Task is not (PokedexResearchTaskType8a.ObtainForms or PokedexResearchTaskType8a.PartOfArceus or PokedexResearchTaskType8a.SpeciesQuest))
                    {
                        var old = entry.GetCurrentResearchLevel(task.Task, task.Index);
                        entry.SetCurrentResearchLevel(task.Task, task.Index, Math.Max(old, task.TaskThresholds[level - 1]));
                    }
                    entry.ResearchRate += (ushort)(task.PointsSingle + task.PointsBonus);
                    level++;
                }
                entry.SetReportedResearchProgress(i, level);
            }
        }
        if (only is not null)
            return; // one entry doesn't complete the whole Pokédex
        for (var region = PokedexType8a.Hisui; region < PokedexType8a.Count; region++)
            data.SetPokedexCompleted(region);
    }
}
