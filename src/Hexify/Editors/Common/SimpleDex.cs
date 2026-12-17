using Avalonia.Controls;
using Hexify.Controls;
using PKHeX.Core;

namespace Hexify.Editors.Common;

/// <summary>Generations 1 to 3 only remember "seen" and "caught".</summary>
public sealed class SimpleDex : DexEditor
{
    protected override IReadOnlyList<DexRow> Rows() => National(Sav.MaxSpeciesID);
    protected override bool Seen(DexRow r) => Sav.GetSeen(r.Species);
    protected override bool Caught(DexRow r) => Sav.GetCaught(r.Species);

    private void Set(ushort species, bool seen, bool caught)
    {
        Sav.SetSeen(species, seen);
        // Virtual Console FireRed/LeafGreen can't own Pokémon that never reached those games.
        Sav.SetCaught(species, caught && !(Sav is SAV3FRLG { IsVirtualConsole: true } && species > 150 && Legal.IsForeignFRLG(species)));
    }

    internal override void CompleteAll()
    {
        Each(_ => (true, true));
        if (Sav is SAV3 gen3)
        {
            gen3.NationalDex = true;
            // Received Pokédex / menu unlock, from the engine's event flag tables.
            gen3.SetEventFlag(gen3 switch { SAV3RS => 0x801, SAV3E => 2145, _ => 2089 }, true);
            if (gen3 is SAV3E) gen3.SetEventFlag(2276, true); // Received Pokédex, separate from the menu
        }
    }

    private void Finish() => (Sav as SAV3)?.MirrorSeenFlags();

    private void Each(Func<ushort, (bool Seen, bool Caught)> value)
    {
        for (ushort i = 1; i <= Sav.MaxSpeciesID; i++)
        {
            var (s, c) = value(i);
            Set(i, s, c);
        }
        Finish();
    }

    protected override Control Detail(Form f, DexRow r)
    {
        void One(bool seen, bool caught) { Set(r.Species, seen, caught); Finish(); }
        return Ui.V(14, Title(f, r, () => One(true, true), () => One(false, false)), Ui.Section("Progress",
            f.Row("Seen", f.Toggle(null, () => Seen(r), v => One(v, v && Caught(r)))),
            f.Row("Caught", f.Toggle(null, () => Caught(r), v => One(v || Seen(r), v)))));
    }

    protected override IEnumerable<Control> Bulk() =>
    [
        Mark("Everyone caught", () => Each(_ => (true, true)), "circle-check"), Mark("Everyone seen", () => Each(s => (true, Sav.GetCaught(s))), "eye"), Ui.Sep(),
        Mark("Nobody caught", () => Each(s => (Sav.GetSeen(s), false)), "circle-x"), Mark("Nobody seen", () => Each(_ => (false, false)), "eye-off"),
    ];
}
