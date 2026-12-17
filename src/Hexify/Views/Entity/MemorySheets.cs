using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views.Entity;

/// <summary>Memories, affection, travels and Super Training.</summary>
public static class MemorySheets
{
    private static (byte Memory, byte Intensity, byte Feeling, ushort Variable) Read(ITrainerMemories m, bool ot) => ot
        ? (m.OriginalTrainerMemory, m.OriginalTrainerMemoryIntensity, m.OriginalTrainerMemoryFeeling, m.OriginalTrainerMemoryVariable)
        : (m.HandlingTrainerMemory, m.HandlingTrainerMemoryIntensity, m.HandlingTrainerMemoryFeeling, m.HandlingTrainerMemoryVariable);

    private static void Write(ITrainerMemories m, bool ot, byte memory, byte intensity, byte feeling, ushort variable)
    {
        if (memory == 0)
            (intensity, feeling, variable) = (0, 0, 0);
        if (ot)
            (m.OriginalTrainerMemory, m.OriginalTrainerMemoryIntensity, m.OriginalTrainerMemoryFeeling, m.OriginalTrainerMemoryVariable) = (memory, intensity, feeling, variable);
        else
            (m.HandlingTrainerMemory, m.HandlingTrainerMemoryIntensity, m.HandlingTrainerMemoryFeeling, m.HandlingTrainerMemoryVariable) = (memory, intensity, feeling, variable);
    }

    private static int GenOf(PKM pk, bool ot) => ot && pk.Generation != 0 ? pk.Generation : pk.Format;

    /// <summary>The memory as the game tells it.</summary>
    public static string Sentence(PKM pk, bool ot, MemoryStrings strings)
    {
        if (pk is not ITrainerMemories m)
            return "";
        var (memory, intensity, feeling, variable) = Read(m, ot);
        var text = GameInfo.Strings.memories;
        if (memory == 0)
            return string.Format(text[0], pk.Nickname);
        if (memory >= text.Length)
            return $"Memory {memory}";
        var gen = GenOf(pk, ot);
        var args = strings.GetArgumentStrings(PKHeX.Core.Memories.GetMemoryArgType(memory, gen), gen);
        var arg = args.Find(a => a.Value == variable)?.Text ?? "";
        var feelings = strings.GetMemoryFeelings(gen);
        var qualities = strings.GetMemoryQualities();
        return string.Format(text[memory], pk.Nickname, ot ? pk.OriginalTrainerName : pk.HandlingTrainerName, arg,
            feeling < feelings.Length ? feelings[feeling] : "", intensity < qualities.Length ? qualities[intensity] : "");
    }

    public static string Summary(PKM pk)
    {
        if (pk.IsEgg || pk is not ITrainerMemories m)
            return "None";
        var s = new MemoryStrings(GameInfo.Strings);
        var ot = pk.CurrentHandler == 0 || pk.HandlingTrainerName.Length == 0;
        return Read(m, ot).Memory == 0 ? "No memories yet" : Sentence(pk, ot, s);
    }


    public static Task Memories(EntityEditor ed)
    {
        var f = new Form();
        f.Edited += () => ed.Change(_ => { });
        var strings = new MemoryStrings(GameInfo.Strings);

        Control Person(bool ot)
        {
            var gen = GenOf(ed.Pk, ot);
            bool usable = !ed.Pk.IsEgg && (ot ? ed.Pk.Generation >= 6 : ed.Pk.HandlingTrainerName.Length != 0);
            var friendship = ot ? f.Num(() => ed.Pk.OriginalTrainerFriendship, v => ed.Pk.OriginalTrainerFriendship = (byte)v, 0, 255, 64)
                : f.Num(() => ed.Pk.HandlingTrainerFriendship, v => ed.Pk.HandlingTrainerFriendship = (byte)v, 0, 255, 64);
            Control? affection = ed.Pk is IAffection && ed.Pk.Format <= 7 ? f.Row("Affection", (ot
                ? f.Num(() => ((IAffection)ed.Pk).OriginalTrainerAffection, v => ((IAffection)ed.Pk).OriginalTrainerAffection = (byte)v, 0, 255, 64)
                : f.Num(() => ((IAffection)ed.Pk).HandlingTrainerAffection, v => ((IAffection)ed.Pk).HandlingTrainerAffection = (byte)v, 0, 255, 64)).Left()) : null;
            Control? memory = null;
            if (ed.Pk is ITrainerMemories)
            {
                ITrainerMemories M() => (ITrainerMemories)ed.Pk;
                MemoryArgType Arg() => PKHeX.Core.Memories.GetMemoryArgType(Read(M(), ot).Memory, gen);
                bool Some() => Read(M(), ot).Memory != 0;
                var pick = f.Pick(strings.Memory, () => Read(M(), ot).Memory, v => { var r = Read(M(), ot); Write(M(), ot, (byte)v, Math.Max((byte)1, r.Intensity), r.Feeling, 0); });
                pick.DropWidth = 520;
                var arg = f.Pick(() => strings.GetArgumentStrings(Arg(), gen), () => Read(M(), ot).Variable, v => { var r = Read(M(), ot); Write(M(), ot, r.Memory, r.Intensity, r.Feeling, (ushort)v); });
                var intensity = f.Pick([.. strings.GetMemoryQualities()], () => Read(M(), ot).Intensity, v => { var r = Read(M(), ot); Write(M(), ot, r.Memory, (byte)v, r.Feeling, r.Variable); });
                var feeling = f.Pick([.. strings.GetMemoryFeelings(gen)], () => Read(M(), ot).Feeling, v => { var r = Read(M(), ot); Write(M(), ot, r.Memory, r.Intensity, (byte)v, r.Variable); });
                memory = Ui.V(8, f.Row("Memory", pick),
                    f.Row("About", arg, () => Some() && strings.GetArgumentStrings(Arg(), gen).Count > 1),
                    f.Row("Strength", intensity, Some), f.Row("Feeling", feeling, Some),
                    new Border { Padding = new Avalonia.Thickness(12, 10), Child = f.Label(() => Sentence(ed.Pk, ot, strings), "muted wrap") }.Cls("inset"));
                memory.IsEnabled = usable;
            }
            var note = usable ? null : Ui.Txt(ed.Pk.IsEgg ? "Eggs have no memories." : ot ? "This Pokémon is from a game without memories." : "It has never been traded.", "faint small wrap");
            var title = ot ? $"With {ed.Pk.OriginalTrainerName} (original trainer)" : ed.Pk.HandlingTrainerName.Length == 0 ? "With another trainer" : $"With {ed.Pk.HandlingTrainerName}";
            return Ui.Section(title, f.Row("Friendship", friendship.Left()), affection, memory, note);
        }

        var parts = new List<Control?> { Ui.Cols(2, 14, Person(true), Person(false)) };
        if (ed.Pk is IGeoTrack)
            parts.Add(Travels(ed, f));
        var misc = new List<Control?>();
        if (ed.Pk is IFullnessEnjoyment)
        {
            misc.Add(f.Row("Fullness", f.Num(() => ((IFullnessEnjoyment)ed.Pk).Fullness, v => ((IFullnessEnjoyment)ed.Pk).Fullness = (byte)v, 0, 255, 64).Left()));
            misc.Add(f.Row("Enjoyment", f.Num(() => ((IFullnessEnjoyment)ed.Pk).Enjoyment, v => ((IFullnessEnjoyment)ed.Pk).Enjoyment = (byte)v, 0, 255, 64).Left()));
        }
        if (ed.Pk is ISociability)
            misc.Add(f.Row("Sociability", f.Num(() => Math.Min(255, ((ISociability)ed.Pk).Sociability), v => ((ISociability)ed.Pk).Sociability = (uint)v, 0, 255, 64).Left()));
        if (misc.Count != 0)
            parts.Add(Ui.Section("Mood", Ui.Cols(2, 12, misc)));
        return Dialogs.Sheet("Memories", Ui.Scroll(Ui.V(14, parts)).Also(s => s.MaxHeight = 560), 860, "heart");
    }

    private static Control Travels(EntityEditor ed, Form f)
    {
        IGeoTrack G() => (IGeoTrack)ed.Pk;
        (Func<byte> C, Action<byte> SC, Func<byte> R, Action<byte> SR)[] slots =
        [
            (() => G().Geo1_Country, v => G().Geo1_Country = v, () => G().Geo1_Region, v => G().Geo1_Region = v),
            (() => G().Geo2_Country, v => G().Geo2_Country = v, () => G().Geo2_Region, v => G().Geo2_Region = v),
            (() => G().Geo3_Country, v => G().Geo3_Country = v, () => G().Geo3_Region, v => G().Geo3_Region = v),
            (() => G().Geo4_Country, v => G().Geo4_Country = v, () => G().Geo4_Region, v => G().Geo4_Region = v),
            (() => G().Geo5_Country, v => G().Geo5_Country = v, () => G().Geo5_Region, v => G().Geo5_Region = v),
        ];
        var rows = slots.Select((s, i) =>
        {
            var (country, region) = OtTab.Places(f, () => s.C(), v => s.SC((byte)v), () => s.R(), v => s.SR((byte)v));
            return f.Row(i == 0 ? "Latest" : $"Before ({i})", Ui.Row("*,*", 8, country, region));
        });
        var clear = Ui.Btn("Clear", () => f.Set(() => { foreach (var s in slots) { s.SC(0); s.SR(0); } }), null, "small");
        return Ui.Section("Where it has been", clear, rows);
    }

    public static Task SuperTraining(EntityEditor ed)
    {
        var f = new Form();
        f.Edited += () => ed.Change(_ => { });
        ISuperTrainRegimen T() => (ISuperTrainRegimen)ed.Pk;
        static string Name(string id) => Loc.Raw($"SuperTrainingEditor.CHK_{id}") ?? Loc.Words(id);
        var regular = Enumerable.Range(0, SuperTrainRegimenExtensions.CountRegimen).Select(i => new FlagItem(i, Name(SuperTrainRegimenExtensions.GetRegimenName(i)))).ToList();
        var event_ = Enumerable.Range(0, SuperTrainRegimenExtensions.CountRegimenDistribution).Select(i => new FlagItem(i, Name(SuperTrainRegimenExtensions.GetRegimenNameDistribution(i)))).ToList();
        var left = Ui.V(8, Ui.Txt("Regimens", "h3"), Lists.Flags(f, regular, T().GetRegimenState, (i, v) => T().SetRegimenState(i, v), 360));
        var right = Ui.V(10, Ui.Txt("Event regimens", "h3"), Lists.Flags(f, event_, T().GetRegimenStateDistribution, (i, v) => T().SetRegimenStateDistribution(i, v), 200));
        if (ed.Pk is PK6)
        {
            var bags = GameInfo.Strings.trainingbags;
            right.Children.Add(f.Toggle("Secret Super Training unlocked", () => T().SecretSuperTrainingUnlocked, v => T().SecretSuperTrainingUnlocked = v));
            right.Children.Add(f.Toggle("Supremely trained", () => T().SuperTrainSupremelyTrained, v => T().SuperTrainSupremelyTrained = v));
            right.Children.Add(f.Row("Training bag", f.Pick([new("None", 0), .. bags.Select((b, i) => new ComboItem(b, i)).Skip(1)], () => ((PK6)ed.Pk).TrainingBag, v => ((PK6)ed.Pk).TrainingBag = (byte)v)));
            right.Children.Add(f.Row("Hits left", f.Num(() => ((PK6)ed.Pk).TrainingBagHits, v => ((PK6)ed.Pk).TrainingBagHits = (byte)v, 0, 255, 64).Left()));
        }
        return Dialogs.Sheet("Super Training", Ui.Cols(2, 18, left, right), 900, "medal");
    }
}
