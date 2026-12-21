using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Editors.Gen7;

/// <summary>Let's Go trainer data, including the GO Park.</summary>
public sealed class Trainer7b : SaveEditor<SAV7b>
{
    private SAV7b A => Data;

    public override Control Build() => Page(Parts.TrainerCards(
        [
            Parts.Identity(F, A, null, F.Row("Rival", F.Text(() => A.Blocks.Misc.RivalName, v => A.Blocks.Misc.RivalName = v, A.MaxStringLengthTrainer, 190)),
                Parts.GameRow(F, A, GameVersion.GP, GameVersion.GE), Parts.LanguageRow(F, A), F.Row("Money", Parts.Money(F, A)), F.Row("Play time", Parts.PlayTime(F, A))),
            Ui.Section("Dates", F.Row("Adventure started", Parts.When(F, () => A.PlayerGeoLocation.AdventureBegin.Timestamp, v => A.PlayerGeoLocation.AdventureBegin.Timestamp = v, true, new DateTime(1970, 1, 1))),
                Parts.TryRead(() => A.Played.LastSavedDate) is null ? null : F.Row("Last saved", Parts.When(F, () => A.Played.LastSavedDate ?? new DateTime(2000, 1, 1), v => A.Played.LastSavedDate = v))),
        ],
        [
            Ui.Section("Unlock", Ui.Wrap(8, Ui.Btn("All trainer titles", () => Give("Unlocked every trainer title", A.Blocks.EventWork.UnlockAllTitleFlags), "award", "small"),
                Ui.Btn("All clothing", () => Give("Unlocked every outfit", () => { A.Blocks.FashionPlayer.UnlockAllAccessoriesPlayer(); A.Blocks.FashionStarter.UnlockAllAccessoriesStarter(); }), "shirt", "small"))),
            Position(),
        ]), Park());

    private void Give(string text, Action a) { Do(a); Dialogs.Toast(text, "circle-check"); }

    private Control Position()
    {
        var c = A.Coordinates;
        return Ui.Section("Position", F.Row("Map", F.Num(() => (decimal)c.M, v => c.M = (ulong)v, 0, ulong.MaxValue, 190)),
            F.Row("X", Parts.Coordinate(F, () => c.X, v => c.X = v)), F.Row("Y", Parts.Coordinate(F, () => c.Y, v => c.Y = v)), F.Row("Height", Parts.Coordinate(F, () => c.Z, v => c.Z = v)),
            F.Row("Scale X", Parts.Coordinate(F, () => c.SX, v => c.SX = v)), F.Row("Scale Y", Parts.Coordinate(F, () => c.SY, v => c.SY = v)), F.Row("Scale Z", Parts.Coordinate(F, () => c.SZ, v => c.SZ = v)),
            F.Row("Facing", Parts.Facing(F, () => (c.RZ, c.RW), (z, w) => (c.RX, c.RZ, c.RY, c.RW) = (0, z, 0, w))));
    }

    private static bool Unknown(GP1 entry) => entry.Species >= GameInfo.Strings.Species.Count;

    private static string Summary(GP1 entry, int index) => Unknown(entry)
        ? $"{index:000} Unknown species #{entry.Species}"
        : entry.Dump(GameInfo.Strings.Species, index);

    private static string FileName(GP1 entry) => Unknown(entry) ? $"unknown-{entry.Species}.gp1" : entry.FileName;

    private Control Park()
    {
        var park = A.Park;
        var slots = Enumerable.Range(0, GoParkStorage.Count).ToList();
        var list = Lists.MasterDetail(F, () => slots, (f, i) =>
        {
            var name = f.Label(() =>
            {
                var entry = park[i];
                if (entry.Species == 0) return "Empty";
                if (Unknown(entry)) return $"Unknown species #{entry.Species}";
                return entry.Nickname is { Length: > 0 } n ? n : GameInfo.Strings.Species[entry.Species];
            }, "");
            return Ui.Row("64,*", 8, Ui.Txt($"{(i / GoParkStorage.SlotsPerArea) + 1:00}-{(i % GoParkStorage.SlotsPerArea) + 1:00}", "faint small num"), name);
        }, Detail, 240, 420);
        return Ui.Section("GO Park", Ui.MenuBtn("Everyone", "ellipsis", () =>
        [
            Ui.Item("Copy a summary", () => Files.Copy(string.Join('\n', park.GetAllEntities().Select((entry, i) => entry.Species == 0 ? null : Summary(entry, i)).OfType<string>()), "Copied the summary").Forget(), "clipboard-copy"),
            Ui.Item("Export all files…", () => ExportAll().Forget(), "folder-open"), Ui.Item("Import a folder…", () => ImportFolder().Forget(), "file-up"), Ui.Sep(),
            Ui.Item("Delete everyone", async () => { if (await Dialogs.Confirm("Empty the GO Park?", "", "Delete", danger: true)) Do(park.DeleteAll); }, "trash-2"),
        ], "small"), list);

        Control Detail(Form f, int i) => Ui.V(12,
            f.When(Parts.Mini(Unknown(park[i]) ? (ushort)0 : park[i].Species, park[i].Form, EntityContext.Gen7b), () => park[i].Species != 0),
            f.Label(() => park[i].Species == 0 ? "This slot is empty." : Summary(park[i], i), "wrap"),
            Ui.Hz(6, Ui.Btn("Import…", async () => { if (await Files.PickFile("Import a GO Park Pokémon (.gp1)") is { } p) await Import(p, i, f); }, "file-up", "small"),
                f.When(Ui.Btn("Export…", () => Files.SaveBytes("Export GO Park Pokémon", FileName(park[i]), "gp1", park[i].Data.ToArray()).Forget(), "file-down", "small"), () => park[i].Species != 0),
                f.When(Ui.Btn("Delete", () => f.Set(() => park[i] = new GP1()), "trash-2", "small danger"), () => park[i].Species != 0)));
    }

    private async Task Import(string path, int slot, Form f)
    {
        var data = await File.ReadAllBytesAsync(path);
        if (data.Length != GP1.SIZE) { await Dialogs.Error("That isn't a GO Park file", $"{Path.GetFileName(path)} is {data.Length} bytes; {GP1.SIZE} are needed."); return; }
        f.Set(() => A.Park[slot] = new GP1(data));
    }

    private async Task ExportAll()
    {
        var all = A.Park.GetAllEntities().Where(z => z.Species != 0).ToArray();
        if (all.Length == 0) { Dialogs.Toast("The GO Park is empty", "info"); return; }
        if (await Files.PickFolder("Export GO Park Pokémon") is not { } folder) return;
        for (int i = 0; i < all.Length; i++)
        {
            var name = $"{i + 1:0000} - {PathUtil.CleanFileName(FileName(all[i]))}";
            await File.WriteAllBytesAsync(Path.Combine(folder, name), all[i].Data.ToArray());
        }
        Dialogs.Toast($"Exported {all.Length} files", "file-down");
    }

    private async Task ImportFolder()
    {
        if (await Files.PickFolder("Import GO Park Pokémon") is not { } folder) return;
        var files = Directory.EnumerateFiles(folder, "*.gp1").Where(p => new FileInfo(p).Length == GP1.SIZE).Order().ToArray();
        int added = 0;
        Do(() =>
        {
            int slot = 0;
            foreach (var file in files)
            {
                while (slot < GoParkStorage.Count && A.Park[slot].Species != 0) slot++;
                if (slot >= GoParkStorage.Count) break;
                A.Park[slot] = new GP1(File.ReadAllBytes(file));
                added++;
            }
        });
        Dialogs.Toast($"Imported {added} of {files.Length}", "file-up");
    }
}
