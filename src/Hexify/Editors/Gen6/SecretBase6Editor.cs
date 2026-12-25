using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Views.Entity;
using PKHeX.Core;

namespace Hexify.Editors.Gen6;

public sealed class SecretBase6Editor : SaveEditor<SAV6AO>
{
    private const int FlagRecord = 80;
    private static int _base;
    private SecretBase6 Get(int i) => i == 0 ? Data.SecretBase.GetSecretBaseSelf() : Data.SecretBase.GetSecretBaseOther(i - 1);

    public override Control Build()
    {
        var all = Enumerable.Range(0, SecretBase6Block.OtherSecretBaseCount + 1).ToList();
        return Page(
            Ui.Section("Secret Base", F.Row("Flags captured", F.Num(() => Data.Records.GetRecord(FlagRecord), v => Data.Records.SetRecord(FlagRecord, v), 0, 9_999_999, 110)), Ui.Btn("Own every decoration", () => { Do(Data.SecretBase.GiveAllGoods); Dialogs.Toast("Added every decoration", "circle-check"); }, null, "small").Left()),
            Ui.Section("Bases", Lists.MasterDetail(F, () => all, (f, i) => Ui.Row("Auto,*", 8, i == 0 ? Ui.Ico("house", 14) : Ui.Txt($"{i:00}", "faint num small"), f.Label(() => Get(i).TrainerName is { Length: > 0 } n ? n : "Empty")), Detail, 210, 760, null, _base, i => _base = i)));
    }

    private Control Detail(Form f, int i)
    {
        var b = Get(i);
        var tools = Ui.Hz(8, Parts.Transfer(f, "Secret Base", "sb6", () => b.Data.ToArray(), d =>
        {
            if (d.Length is not (SecretBase6.SIZE or SecretBase6Other.SIZE) || SecretBase6.Read(d) is not { } other) return false;
            b.Load(other);
            return true;
        }), i == 0 ? null : Ui.Btn("Delete", async () => { if (await Dialogs.Confirm($"Delete {(b.TrainerName.Length == 0 ? "this" : b.TrainerName + "'s")} Secret Base?", "", "Delete", danger: true)) f.Set(() => Data.SecretBase.DeleteOther(i - 1)); }, "trash-2", "small danger"));
        var spots = Enumerable.Range(0, SecretBase6.COUNT_GOODS).ToList();
        return Ui.V(14, tools, PropertyPanel.Build(f, () => b, null, 2, "", 170),
            new Expander
            {
                Header = "Placed decorations", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                Content = Lists.Table<int>(f, () => spots, 360, new("No.", "40", (_, s) => Ui.Txt($"{s + 1}", "faint num")), new("Decoration", "*", (rf, s) => rf.Num(() => b.GetPlacement(s).Good, v => b.GetPlacement(s).Good = (ushort)v, 0, ushort.MaxValue)),
                    new("X", "*", (rf, s) => rf.Num(() => b.GetPlacement(s).X, v => b.GetPlacement(s).X = (ushort)v, 0, ushort.MaxValue)), new("Y", "*", (rf, s) => rf.Num(() => b.GetPlacement(s).Y, v => b.GetPlacement(s).Y = (ushort)v, 0, ushort.MaxValue)), new("Turn", "*", (rf, s) => rf.Num(() => b.GetPlacement(s).Rotation, v => b.GetPlacement(s).Rotation = (byte)v, 0, 255))),
            }, b is SecretBase6Other o ? Ui.V(12, Enumerable.Range(0, SecretBase6Other.COUNT_TEAM).Select(n => Member(f, o, n))) : null);
    }

    private Control Member(Form f, SecretBase6Other o, int n)
    {
        const EntityContext ctx = EntityContext.Gen6;
        SecretBase6PKM P() => o.GetParticipant(n);
        void Set(Action<SecretBase6PKM> change) { var p = P(); change(p); o.SetParticipant(n, p); }
        Control Stats(string label, (Func<SecretBase6PKM, int> Get, Action<SecretBase6PKM, int> Set)[] s, int max) => f.Row(label, Ui.Hz(4, s.Select((x, i) => (Control)f.Num(() => x.Get(P()), v => Set(p => x.Set(p, v)), 0, max, 50).Cls("compact").Named($"{label} {StatNames[i]}"))), tip: "HP, Attack, Defense, Sp. Atk, Sp. Def, Speed", labelWidth: 80);
        IReadOnlyList<ComboItem> Abilities() { var pi = PersonalTable.AO.GetFormEntry(P().Species, P().Form); return [.. GameInfo.FilteredSources.GetAbilityList(pi).Select((a, i) => new ComboItem(a.Text, i))]; }
        return Ui.Section($"Team member {n + 1}", Ui.Row("Auto,*,*", 16, Parts.Live(f, () => (P().Species, P().Form, P().Gender, P().IsShiny), ctx).Top(), Ui.V(8,
            f.Row("Pokémon", Parts.Species(f, () => P().Species, v => Set(p => { p.Species = (ushort)v; p.Form = 0; var pi = Data.Personal[v]; if (!pi.IsDualGender) p.Gender = pi.FixedGender(); p.Ability = pi.GetAbilityAtIndex(0); p.AbilityNumber = 1; }), ctx), labelWidth: 80), Parts.FormRow(f, () => P().Species, () => P().Form, v => Set(p => p.Form = v), ctx),
            f.Row("Level", Ui.Hz(10, f.Num(() => P().CurrentLevel, v => Set(p => p.CurrentLevel = (byte)v), 0, 100, 56), MainTab.GenderPicker(f, () => P().Gender, v => Set(p => p.Gender = v), () => Data.Personal[P().Species]), f.Check("Shiny", () => P().IsShiny, v => Set(p => p.IsShiny = v))), labelWidth: 80),
            f.Row("Nature", f.Pick(GameInfo.FilteredSources.Natures, () => (int)P().Nature, v => Set(p => p.Nature = (Nature)v)), labelWidth: 80),
            f.Row("Ability", f.Pick(Abilities, () => P().AbilityNumber >> 1, v => Set(p => { p.AbilityNumber = 1 << v; p.Ability = Data.Personal.GetFormEntry(p.Species, p.Form).GetAbilityAtIndex(v); })), labelWidth: 80),
            f.Row("Item", Parts.Item(f, () => P().HeldItem, v => Set(p => p.HeldItem = v), ctx), labelWidth: 80), f.Row("Ball", f.Pick(GameInfo.FilteredSources.Balls, () => P().Ball, v => Set(p => p.Ball = (byte)v), v => Sprites.Sprite.Ball((byte)v)), labelWidth: 80)),
            Ui.V(8, Ui.V(6, MoveRow(() => P().Move1, (p, v) => p.Move1 = v, () => P().Move1_PPUps, (p, v) => p.Move1_PPUps = v), MoveRow(() => P().Move2, (p, v) => p.Move2 = v, () => P().Move2_PPUps, (p, v) => p.Move2_PPUps = v), MoveRow(() => P().Move3, (p, v) => p.Move3 = v, () => P().Move3_PPUps, (p, v) => p.Move3_PPUps = v), MoveRow(() => P().Move4, (p, v) => p.Move4 = v, () => P().Move4_PPUps, (p, v) => p.Move4_PPUps = v)),
                f.Row("Friendship", f.Num(() => P().CurrentFriendship, v => Set(p => p.CurrentFriendship = v), 0, 255, 60), labelWidth: 80), f.Row("EC", f.Hex(() => P().EncryptionConstant, v => Set(p => p.EncryptionConstant = (uint)v), 8, 96), Privacy.Shown, tip: "Encryption constant", labelWidth: 80))),
            Ui.Wrap(16, Stats("IVs", [(p => p.IV_HP, (p, v) => p.IV_HP = v), (p => p.IV_ATK, (p, v) => p.IV_ATK = v), (p => p.IV_DEF, (p, v) => p.IV_DEF = v), (p => p.IV_SPA, (p, v) => p.IV_SPA = v), (p => p.IV_SPD, (p, v) => p.IV_SPD = v), (p => p.IV_SPE, (p, v) => p.IV_SPE = v)], 31),
                Stats("EVs", [(p => p.EV_HP, (p, v) => p.EV_HP = v), (p => p.EV_ATK, (p, v) => p.EV_ATK = v), (p => p.EV_DEF, (p, v) => p.EV_DEF = v), (p => p.EV_SPA, (p, v) => p.EV_SPA = v), (p => p.EV_SPD, (p, v) => p.EV_SPD = v), (p => p.EV_SPE, (p, v) => p.EV_SPE = v)], 252)));

        Control MoveRow(Func<ushort> get, Action<SecretBase6PKM, ushort> set, Func<int> ups, Action<SecretBase6PKM, int> setUps)
            => Ui.Row("*,Auto", 6, Parts.Move(f, () => get(), v => Set(p => set(p, (ushort)v)), ctx), f.Num(ups, v => Set(p => setUps(p, v)), 0, 3, 42).Cls("compact").Tip("PP Ups").Named("PP Ups"));
    }

    private static readonly string[] StatNames = ["HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed"];
}
