using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Views.Entity;
using PKHeX.Core;

namespace Hexify.Editors.Common;

public sealed class HallOfFame1 : SaveEditor<SAV1>
{
    private SAV1 A => Data;

    public override Control Build()
    {
        var teams = Enumerable.Range(0, HallOfFameReader1.TeamCount).ToList();
        return Page(Ui.Section("Champion teams", F.Row("Times cleared", F.Num(() => A.HallOfFameCount, v => A.HallOfFameCount = (byte)v, 0, 255, 70)),
            Lists.MasterDetail(F, () => teams, (f, t) => Ui.Row("*,Auto", 8, Ui.Txt($"Team {t + 1}"), f.Label(() => A.HallOfFame.GetTeamMemberCount(t) is 0 ? "Empty" : $"{A.HallOfFame.GetTeamMemberCount(t)} of 6", "faint small num")), Team, 190, 520)));
    }

    private Control Team(Form f, int team) => Ui.V(14,
        Ui.Hz(6, Ui.Btn("Use my party", () => f.Set(() => { for (int i = 0; i < 6; i++) { var e = A.HallOfFame.GetEntity(team, i); if (i < A.PartyCount) e.Register((PK1)A.GetPartySlotAtIndex(i)); else e.Clear(); } }), "copy", "small"),
            Ui.Btn("Remove team", () => f.Set(() => A.HallOfFame.Delete(team)), "trash-2", "small danger")),
        Ui.V(8, Enumerable.Range(0, 6).Select(i => Member(f, team, i))));

    private Control Member(Form f, int team, int i)
    {
        var species = Parts.Species(f, () => A.HallOfFame.GetEntity(team, i).Species, v =>
        {
            var e = A.HallOfFame.GetEntity(team, i);
            bool plain = e.Species == 0 || e.Nickname == SpeciesName.GetSpeciesNameGeneration(e.Species, A.Language, 1);
            if (v == 0) { e.Clear(); return; }
            e.Species = (ushort)v;
            if (plain) e.Nickname = SpeciesName.GetSpeciesNameGeneration((ushort)v, A.Language, 1);
            if (e.Level == 0) e.Level = 50;
        }, EntityContext.Gen1);
        return Ui.Row("*,Auto,*", 8, species.Named($"Member {i + 1}"), f.Num(() => A.HallOfFame.GetEntity(team, i).Level, v => { var e = A.HallOfFame.GetEntity(team, i); e.Level = (byte)v; }, 0, 100, 60).Named("Level"),
            f.Text(() => A.HallOfFame.GetEntity(team, i).Nickname, v => { var e = A.HallOfFame.GetEntity(team, i); e.Nickname = v; }, A.Japanese ? 5 : 10).Named("Nickname"));
    }
}

public sealed class HallOfFame3 : SaveEditor<SAV3>
{
    private HallFame3Entry[] _fame = [];

    public override Control Build()
    {
        _fame = HallFame3Entry.GetEntries(Data);
        var teams = Enumerable.Range(0, _fame.Length).ToList();
        return Page(Ui.Section("Champion teams", Lists.MasterDetail(F, () => teams, (f, t) => Ui.Row("*,Auto", 8, Ui.Txt($"Team {t + 1}"), f.Label(() => _fame[t].Team.Count(m => m.Species != 0) is 0 ? "Empty" : $"{_fame[t].Team.Count(m => m.Species != 0)} of 6", "faint small num")), Team, 190, 640)));
    }

    private void Store() => HallFame3Entry.SetEntries(Data, _fame);

    private Control Team(Form f, int team)
    {
        var tabs = Enumerable.Range(0, 6).Select(i => Member(f, _fame[team].Team[i], i));
        return Ui.V(14, Ui.Btn("Use my party", () => f.Set(() =>
        {
            var party = Enumerable.Range(0, 6).Select(i => i < Data.PartyCount ? Data.GetPartySlotAtIndex(i) : new PK3()).ToArray();
            _fame[team].CopyFrom(party);
            Store();
        }), "copy", "small").Left(), Ui.V(10, tabs));
    }

    private Control Member(Form f, HallFame3PKM m, int i)
    {
        void Set(Action a) { a(); Store(); }
        return new Border
        {
            Child = Ui.Row("Auto,*", 14, Parts.Live(f, () => (m.Species, m.DisplayForm(Data.Version), 0, m.IsShiny), EntityContext.Gen3, 64, 54).Top(), Ui.V(8,
                Ui.Row("*,Auto,*", 8, Parts.Species(f, () => m.Species, v => Set(() => m.Species = (ushort)v), EntityContext.Gen3).Named($"Member {i + 1}"), f.Num(() => m.Level, v => Set(() => m.Level = v), 0, 100, 60).Named("Level"), f.Text(() => m.Nickname, v => Set(() => m.Nickname = v), 10).Named("Nickname")),
                Ui.Hz(8, f.Secret(Ui.Hz(8, Ui.Txt("ID", "muted"), f.Num(() => m.TID16, v => Set(() => m.TID16 = (ushort)v), 0, 65535, 70, 5).Named("Trainer ID"), f.Num(() => m.SID16, v => Set(() => m.SID16 = (ushort)v), 0, 65535, 70, 5).Named("Secret ID"), Ui.Txt("PID", "muted"), f.Hex(() => m.PID, v => Set(() => m.PID = (uint)v), 8, 100).Named("PID"))),
                    f.When(Ui.Chip("Shiny", "warn", "sparkles"), () => m.Species != 0 && m.IsShiny)))),
        }.Cls("card");
    }
}

/// <summary>X/Y and Omega Ruby/Alpha Sapphire: the first clear plus the latest fifteen, in full detail.</summary>
public sealed class HallOfFame6Editor : SaveEditor<SAV6>
{
    private static int _entry;
    private HallOfFame6 Fame => ((ISaveBlock6Main)Data).HallOfFame;
    private HallFame6Index Index(int entry) => new(Fame.GetEntry(entry)[^HallFame6Index.SIZE..]);
    private HallFame6Entity Member(int entry, int i) => new(Fame.GetEntity(entry, i), Data.Language);

    private static DateTime Date(uint y, uint m, uint d) { try { return new DateTime((int)y + 2000, (int)m, (int)d); } catch (ArgumentOutOfRangeException) { return new DateTime(2000, 1, 1); } }

    public override Control Build()
    {
        var entries = Enumerable.Range(0, HallOfFame6.Entries).ToList();
        return Page(Ui.Section("Champion teams", Lists.MasterDetail(F, () => entries, (f, e) => Ui.Row("*,Auto", 8, f.Label(() => e == 0 ? "First clear" : Index(e).HasData ? $"Clear {Index(e).ClearIndex}" : $"Slot {e + 1}"),
            f.Label(() => { var x = Index(e); return x.HasData ? Date(x.Year, x.Month, x.Day).ToString("d") : "Empty"; }, "faint small num")), Team, 220, 720, null, _entry, e => _entry = e)));
    }

    private Control Team(Form f, int entry)
    {
        void Touch(Action<int> change) => change(entry);
        var head = Ui.Wrap(14,
            Ui.Hz(8, Ui.Txt("Clear number", "muted"), f.Num(() => (decimal)Index(entry).ClearIndex, v => Touch(e => { var x = Index(e); x.ClearIndex = (uint)v; x.HasData = true; }), 0, HallOfFame6.MaxComplete, 70).Named("Clear number")),
            Ui.Hz(8, Ui.Txt("Date", "muted"), f.Date(() => { var x = Index(entry); return Date(x.Year, x.Month, x.Day); }, v => { if (v is { } d) Touch(e => { var x = Index(e); (x.Year, x.Month, x.Day, x.HasData) = ((uint)d.Year - 2000, (uint)d.Month, (uint)d.Day, true); }); }).W(140).Named("Date")),
            Ui.Btn("Use my party", () => f.Set(() => FromParty(entry)), "copy", "small"),
            Ui.Btn("Copy as text", () => Files.Copy(Text(entry), "Copied the team").Forget(), "clipboard-copy", "small"),
            entry == 0 ? null : Ui.Btn("Delete", () => f.Set(() => Fame.ClearEntry(entry)), "trash-2", "small danger"));
        return Ui.V(14, head, f.When(Ui.Txt("This slot is empty. Copy your party here, or choose a Pokémon below.", "muted wrap"), () => !Index(entry).HasData),
            Ui.V(12, Enumerable.Range(0, HallOfFame6.PokeCount).Select(i => Card(f, entry, i))));
    }

    private Control Card(Form f, int entry, int i)
    {
        const EntityContext ctx = EntityContext.Gen6;
        void SetSpecies(int v)
        {
            var m = Member(entry, i);
            m.Species = (ushort)v;
            m.Form = 0;
            var pi = Data.Personal[v];
            m.Gender = pi.IsDualGender ? m.Gender & 1 : pi.FixedGender();
            if (!m.IsNicknamed) m.Nickname = v == 0 ? "" : SpeciesName.GetSpeciesNameGeneration((ushort)v, Data.Language, 6);
            if (v != 0 && m.OriginalTrainerName.Length == 0) (m.OriginalTrainerName, m.TID16, m.SID16, m.OriginalTrainerGender, m.Level) = (Data.OT, Data.TID16, Data.SID16, Data.Gender, 50);
            if (v != 0) { var x = Index(entry); if (!x.HasData) { x.HasData = true; var d = DateTime.Now; (x.Year, x.Month, x.Day) = ((uint)d.Year - 2000, (uint)d.Month, (uint)d.Day); } }
        }
        var left = Ui.V(8,
            f.Row("Pokémon", Parts.Species(f, () => Member(entry, i).Species, SetSpecies, ctx).Id($"hof-species-{i}"), labelWidth: 80),
            Parts.FormRow(f, () => Member(entry, i).Species, () => Member(entry, i).Form, v => { var m = Member(entry, i); m.Form = v; }, ctx),
            f.Row("Nickname", Ui.Row("*,Auto", 8, f.Text(() => Member(entry, i).Nickname, v => { var m = Member(entry, i); m.Nickname = v; m.IsNicknamed = m.Species != 0 && v != SpeciesName.GetSpeciesNameGeneration(m.Species, Data.Language, 6); }, 12),
                MainTab.GenderPicker(f, () => (byte)Member(entry, i).Gender, v => { var m = Member(entry, i); m.Gender = v; }, () => Data.Personal[Member(entry, i).Species])), labelWidth: 80),
            f.Row("Level", Ui.Hz(14, f.Num(() => (decimal)Member(entry, i).Level, v => { var m = Member(entry, i); m.Level = (uint)v; }, 0, 100, 60), f.Check("Shiny", () => Member(entry, i).IsShiny, v => { var m = Member(entry, i); m.IsShiny = v; })), labelWidth: 80),
            f.Row("Item", Parts.Item(f, () => Member(entry, i).HeldItem, v => { var m = Member(entry, i); m.HeldItem = (ushort)v; }, ctx), labelWidth: 80));
        var right = Ui.V(8,
            Parts.Four(f, ctx, (() => Member(entry, i).Move1, v => { var m = Member(entry, i); m.Move1 = v; }), (() => Member(entry, i).Move2, v => { var m = Member(entry, i); m.Move2 = v; }), (() => Member(entry, i).Move3, v => { var m = Member(entry, i); m.Move3 = v; }), (() => Member(entry, i).Move4, v => { var m = Member(entry, i); m.Move4 = v; })),
            f.Row("OT", Ui.Row("*,Auto", 8, f.Text(() => Member(entry, i).OriginalTrainerName, v => { var m = Member(entry, i); m.OriginalTrainerName = v; }, 12), MainTab.GenderPicker(f, () => (byte)Member(entry, i).OriginalTrainerGender, v => { var m = Member(entry, i); m.OriginalTrainerGender = v; })), labelWidth: 40),
            f.Secret(Ui.Hz(8, Ui.Txt("ID", "muted").W(40), f.Num(() => Member(entry, i).TID16, v => { var m = Member(entry, i); m.TID16 = (ushort)v; }, 0, 65535, 66, 5).Cls("tight").Named("Trainer ID"), f.Num(() => Member(entry, i).SID16, v => { var m = Member(entry, i); m.SID16 = (ushort)v; }, 0, 65535, 66, 5).Cls("tight").Named("Secret ID"), Ui.Txt("EC", "muted"), f.Hex(() => Member(entry, i).EncryptionConstant, v => { var m = Member(entry, i); m.EncryptionConstant = (uint)v; }, 8, 92).Named("Encryption constant"))));
        return new Border { Child = Ui.Row("Auto,*,*", 16, Parts.Live(f, () => { var m = Member(entry, i); return (m.Species, m.Form, (byte)m.Gender, m.IsShiny); }, ctx).Top(), left, right) }.Cls("card");
    }

    private void FromParty(int entry)
    {
        for (int i = 0; i < HallOfFame6.PokeCount; i++)
        {
            Fame.GetEntity(entry, i).Clear();
            if (i >= Data.PartyCount)
                continue;
            var pk = Data.GetPartySlotAtIndex(i);
            var m = Member(entry, i);
            (m.Species, m.Form, m.Gender, m.Level, m.IsShiny, m.HeldItem) = (pk.Species, pk.Form, pk.Gender, pk.CurrentLevel, pk.IsShiny, (ushort)pk.HeldItem);
            (m.Move1, m.Move2, m.Move3, m.Move4) = (pk.Move1, pk.Move2, pk.Move3, pk.Move4);
            (m.EncryptionConstant, m.TID16, m.SID16, m.OriginalTrainerGender) = (pk.EncryptionConstant, pk.TID16, pk.SID16, pk.OriginalTrainerGender);
            (m.IsNicknamed, m.Nickname, m.OriginalTrainerName) = (pk.IsNicknamed, pk.Nickname, pk.OriginalTrainerName);
        }
        var x = Index(entry);
        if (!x.HasData)
        {
            var d = DateTime.Now;
            (x.HasData, x.Year, x.Month, x.Day) = (true, (uint)d.Year - 2000, (uint)d.Month, (uint)d.Day);
        }
    }

    private string Text(int entry)
    {
        var x = Index(entry);
        if (!x.HasData)
            return "No records in this slot.";
        var s = GameInfo.Strings;
        var sb = new System.Text.StringBuilder($"Entry #{x.ClearIndex}\nDate: {Date(x.Year, x.Month, x.Day):yyyy/MM/dd}\n");
        for (int i = 0; i < HallOfFame6.PokeCount; i++)
        {
            var m = Member(entry, i);
            if (m.Species == 0) continue;
            sb.Append($"\nName: {m.Nickname} ({s.Species[m.Species]} {GameInfo.GenderSymbolUnicode[(int)Math.Min(m.Gender, 2)]})\nLevel: {m.Level}\nShiny: {(m.IsShiny ? "Yes" : "No")}\nHeld item: {s.Item[m.HeldItem]}\n");
            foreach (var move in (ushort[])[m.Move1, m.Move2, m.Move3, m.Move4]) sb.Append($"- {s.Move[move]}\n");
            sb.Append(Privacy.Hidden ? $"OT: {m.OriginalTrainerName}\n" : $"OT: {m.OriginalTrainerName} ({m.TID16:00000}/{m.SID16:00000})\n");
        }
        return sb.ToString();
    }
}

public sealed class HallOfFame7Editor : SaveEditor<SAV7>
{
    public override Control Build()
    {
        var fame = Data.EventWork.Fame;
        Control Team(string title, int start) => Ui.Section(title, Ui.Btn("Use my party", () => Do(() => { for (int i = 0; i < 6; i++) fame.SetEntry(start + i, i < Data.PartyCount ? Data.GetPartySlotAtIndex(i).Species : (ushort)0); }), "copy", "small"),
            Enumerable.Range(start, 6).Select(i => F.Row($"Member {i - start + 1}", Ui.Row("*,Auto", 10, Parts.Species(F, () => fame.GetEntry(i), v => fame.SetEntry(i, (ushort)v), EntityContext.Gen7), Parts.Live(F, () => (fame.GetEntry(i), 0, 0, false), EntityContext.Gen7, 44, 36)))));
        return Page(Parts.Two([Team("First team", 0)], [Team("Latest team", 6)]),
            Data is SAV7USUM uu ? Ui.Section("Starter", F.Row("Encryption constant", F.Hex(() => uu.Misc.StarterEncryptionConstant, v => uu.Misc.StarterEncryptionConstant = (uint)v, 8, 110), Privacy.Shown, tip: "Identifies the starter shown in the ending")) : null);
    }
}
