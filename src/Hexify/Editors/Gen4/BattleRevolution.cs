using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Editors.Gen4;

/// <summary>Battle Passes: your own teams, rentals and the passes of friends and download trainers (Pokémon Battle Revolution).</summary>
public sealed class BattlePasses4 : SaveEditor<SAV4BR>
{
    private static int _open;

    public override Control Build()
    {
        var passes = Data.BattlePasses;
        var list = Enumerable.Range(0, BattlePassAccessor.PASS_COUNT).ToList();
        string Kind(int i) => passes.GetPassType(i) switch
        {
            BattlePassType.Custom => "Your pass", BattlePassType.Rental => "Rental pass", BattlePassType.Friend => "Friend's pass", BattlePassType.Download => "Downloaded pass", _ => "Other pass",
        };
        string Label(int i) => passes[i].Name is { Length: > 0 } n ? n : "Empty";
        void Tell(string text, Action a) { Do(a); Dialogs.Toast(text, "ticket"); }
        return Page(Ui.SectionWith("Battle Passes", Ui.Hz(6,
                Ui.Btn("Unlock every pass of your own", () => Tell("Unlocked your passes", passes.UnlockAllCustomPasses), "lock-open", "small").Id("br-custom"),
                Ui.Btn("Unlock every rental pass", () => Tell("Unlocked the rental passes", passes.UnlockAllRentalPasses), "lock-open", "small")),
            Lists.MasterDetail(F, () => list, (f, i) => Ui.V(0, f.Label(() => Label(i)), Ui.Txt($"{Kind(i)} {i + 1}", "faint caption")), (f, i) => Detail(f, passes, i, list.Count), 240, 720, null, _open, i => _open = i)));
    }

    private Control Detail(Form f, BattlePassAccessor passes, int i, int count)
    {
        BattlePass P() => Data.BattlePasses[i];
        Control Member(Form mf, int n)
        {
            BK4 Mon() => ReadMember(P(), n);
            return Ui.Row("*,Auto", 8,
                mf.Track(new ContentControl(), c => { var pk = Mon(); c.Content = pk.Species == 0 ? Ui.Txt("Empty", "faint") : Parts.Mon(pk.Species, pk.Form, pk.IsShiny, EntityContext.Gen4, pk.Nickname, $"Level {pk.CurrentLevel}"); }),
                Ui.Hz(6,
                    mf.When(Ui.Btn("Open", () => Files.OpenPokemon(Mon()).Forget(), "pencil", "small").Named($"Open member {n + 1}"), () => Mon().Species != 0),
                    Ui.Btn("Use the editor's", () => SetMember(mf, i, n).Forget(), "arrow-down", "small").Named($"Set member {n + 1}").Tip("Put the Pokémon open in the editor here"),
                    mf.When(Ui.Btn(null, () => mf.Set(() => P().DeletePartySlot(n)), "trash-2", "small").Named($"Remove member {n + 1}").Tip("Remove"), () => Mon().Species != 0)));
        }
        var team = Ui.Section("Team", Ui.V(8, Enumerable.Range(0, BattlePass.Count).Select(n => Member(f, n))));
        var actions = Ui.Wrap(6,
            Ui.Btn("Import…", () => Import(f, i).Forget(), "file-up", "small"),
            Ui.Btn("Export…", () => Files.SaveBytes("Export Battle Pass", $"{PathUtil.CleanFileName(P().Name is { Length: > 0 } n ? n : "Trainer")}.bin", "bin", P().Data.ToArray()).Forget(), "file-down", "small"),
            i > 0 ? Ui.Btn("Move up", () => { f.Set(() => Data.BattlePasses.Swap(i, i - 1)); }, "arrow-up", "small") : null,
            i < count - 1 ? Ui.Btn("Move down", () => { f.Set(() => Data.BattlePasses.Swap(i, i + 1)); }, "arrow-down", "small") : null,
            Ui.Btn("Delete", () => Delete(f, i).Forget(), "trash-2", "small danger"));
        return Ui.V(14, actions, team, Ui.Section("Pass details", PropertyPanel.Build(f, () => P(), null, 0, "", 190)));
    }

    /// <summary>Same as the pass's own reader, without the four bytes of slot details after the Pokémon.</summary>
    private static BK4 ReadMember(BattlePass pass, int n)
    {
        var data = pass.Data.Slice(0x1FC + (BattlePass.PokeSize * n), BattlePass.PokeSize - 4).ToArray();
        PokeCrypto.Decrypt4BE(data);
        return new BK4(data);
    }

    private async Task SetMember(Form f, int pass, int n)
    {
        if (SlotActions.Editor?.PreparePKM() is not { Species: > 0 } pk)
        {
            await Dialogs.Alert("Open a Pokémon in the editor first");
            return;
        }
        var problems = Data.EvaluateCompatibility(pk);
        if (problems.Count != 0 && !await Dialogs.Confirm("Put this Pokémon on the pass anyway?", string.Join('\n', problems), "Continue"))
            return;
        if ((pk as BK4 ?? EntityConverter.ConvertToType(pk, typeof(BK4), out _) as BK4) is not { } member)
        {
            await Dialogs.Error("This Pokémon can't go on a Battle Pass");
            return;
        }
        f.Set(() =>
        {
            var p = Data.BattlePasses[pass];
            int at = WriteMember(p, member, n);
            switch (Data.BattlePasses.GetPassType(pass))
            {
                case BattlePassType.Custom:
                    var (box, slot) = Data.FindSlot(member);
                    p.SetPartySlotBoxSlot(at, box, slot);
                    break;
                case BattlePassType.Rental:
                    p.SetPartySlotBoxSlot(at, 255, 0);
                    break;
            }
        });
    }

    /// <summary>
    /// Puts a Pokémon on a pass, after any members before it, and returns where it went. The pass's own writer
    /// expects the longer party format and fails, so the stored bytes are written here.
    /// </summary>
    private static int WriteMember(BattlePass pass, BK4 pk, int n)
    {
        while (n > 0 && !pass.GetPartySlotPresent(n - 1))
            n--;
        pk.RefreshChecksum();
        pk.WriteEncryptedDataStored(pass.Data.Slice(0x1FC + (BattlePass.PokeSize * n), BattlePass.PokeSize - 4));
        pass.SetPartySlotPresent(n, pk.Species != 0);
        return n;
    }

    private async Task Import(Form f, int i)
    {
        if (await Files.PickFile("Import Battle Pass") is not { } path)
            return;
        var data = await File.ReadAllBytesAsync(path);
        if (data.Length != BattlePass.Size)
        {
            await Dialogs.Error("That isn't a Battle Pass", $"Battle Pass files are {BattlePass.Size:N0} bytes.");
            return;
        }
        f.Set(() => data.CopyTo(Data.BattlePasses[i].Data));
        Dialogs.Toast("Imported the Battle Pass", "file-up");
    }

    private async Task Delete(Form f, int i)
    {
        if (!await Dialogs.Confirm("Delete this Battle Pass?", "Its team and details are cleared. You can undo this.", "Delete", danger: true))
            return;
        f.Set(() => Data.BattlePasses.Delete(i));
    }
}

/// <summary>Clothes and accessories for your Battle Revolution trainer.</summary>
public sealed class Gear4 : SaveEditor<SAV4BR>
{
    private sealed record Item(int Index, string Who, string Category, string Name);

    public override Control Build()
    {
        var names = GameLanguage.GetStrings("gear", GameInfo.CurrentLanguage);
        var items = new List<Item>();
        for (var model = ModelBR.YoungBoy; model <= ModelBR.LittleGirl; model++)
        {
            for (GearCategory category = 0; (int)category < GearUnlock.CategoryCount; category++)
            {
                var (offset, count) = GearUnlock.GetOffsetCount(model, category);
                for (int i = 0; i < count; i++)
                {
                    int index = offset + i;
                    bool shared = category is GearCategory.Badges && i != 0;
                    items.Add(new Item(index, shared ? "Everyone" : Loc.Words(model.ToString()), Loc.Words(category.ToString()), index < names.Length ? names[index] : $"Gear {index}"));
                }
            }
        }
        var flags = items.Select(t => new FlagItem(t.Index, $"{t.Name} · {t.Category} · {t.Who}")).DistinctBy(t => t.Index).ToList();
        (string Name, Func<bool> Get, Action<bool> Set)[] outfits =
        [
            ("Shiny Groudon", () => Data.GearShinyGroudonOutfit, v => Data.GearShinyGroudonOutfit = v), ("Shiny Lucario", () => Data.GearShinyLucarioOutfit, v => Data.GearShinyLucarioOutfit = v),
            ("Shiny Electivire", () => Data.GearShinyElectivireOutfit, v => Data.GearShinyElectivireOutfit = v), ("Shiny Kyogre", () => Data.GearShinyKyogreOutfit, v => Data.GearShinyKyogreOutfit = v),
            ("Shiny Roserade", () => Data.GearShinyRoseradeOutfit, v => Data.GearShinyRoseradeOutfit = v), ("Shiny Pachirisu", () => Data.GearShinyPachirisuOutfit, v => Data.GearShinyPachirisuOutfit = v),
        ];
        return Page(Parts.TrainerCards(
            [Ui.SectionWith("Gear", Ui.Hz(6, Ui.Btn("Unlock everything", () => Do(() => Data.GearUnlock.UnlockAll()), "lock-open", "small").Id("br-gear-all"), Ui.Btn("Lock everything", () => Do(() => Data.GearUnlock.Clear()), "lock", "small")),
                Lists.Flags(F, flags, i => Data.GearUnlock.Get(i), (i, v) => Data.GearUnlock.Set(i, v), 520))],
            [Ui.Section("Special outfits", Ui.V(8, outfits.Select(o => F.Row(o.Name, F.Toggle(null, o.Get, o.Set), labelWidth: 150))))]));
    }
}
