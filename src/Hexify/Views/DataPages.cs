using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Editors;
using Hexify.Editors.Common;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views;

/// <summary>A page with a search row on top and a table below.</summary>
public abstract class TablePage : AppPage
{
    protected static Session S => Session.Current;
    protected Form F { get; } = new();
    public override bool ShowsEntity => false;

    protected void Layout(Control top, Control table, TextBlock? status = null)
        => Content = Ui.G("*", "Auto,Auto,*", top.Pad(24, 8, 24, 12).At(0), (status ?? new TextBlock()).Pad(24, 0, 24, 8).At(1), table.Pad(24, 0, 24, 24).At(2));

    protected static TextBlock Cell(string? text, string cls = "") => Ui.Txt(text, cls).Also(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.Tip(text); });

    protected static string Where(PKM pk) { var s = GameInfo.Strings; return string.Join(", ", new[] { pk.Move1, pk.Move2, pk.Move3, pk.Move4 }.Where(m => m != 0 && m < s.Move.Count).Select(m => s.Move[m])); }
}

/// <summary>Everyone in the boxes and party as a sortable table, with CSV export.</summary>
public sealed class ReportPage : TablePage
{
    private sealed class Row(PKM pk, string where) : EntitySummary(pk, GameInfo.Strings) { public override string Position => where; }
    private List<Row> _all = [];
    private IReadOnlyList<Row> _shown = [];
    private readonly TextBox _search = new() { PlaceholderText = "Search, e.g. shiny, pikachu, lv50" };
    private int _sort;
    public override string Title => Loc.Text("Box report");
    public override IEnumerable<Control> Actions => [Ui.Btn("Export CSV…", () => Export().Forget(), "file-down", "small")];

    public ReportPage()
    {
        var sort = F.Pick(["Position", "Species", "Level", "IV total", "Notes first"], () => _sort, v => { _sort = v; Update(); }, 160);
        _search.TextChanged += (_, _) => { Update(); F.Refresh(); };
        Load();
        Layout(Ui.Row("*,Auto,Auto", 10, _search, Ui.Txt("Sort by", "muted"), sort), Lists.Table<Row>(F, () => _shown, double.NaN,
            new("", "40", (rf, r) => Parts.Mini(r.Entity.Species, r.Entity.Form, r.Entity.Context, r.Entity.IsShiny)), new("Where", "110", (rf, r) => Cell(r.Position, "muted")), new("Nickname", "*", (rf, r) => Cell(r.Nickname)), new("Species", "*", (rf, r) => Cell(r.Species)),
            new("Lv.", "40", (rf, r) => Cell(r.Level.ToString(), "num")), new("Nature", "80", (rf, r) => Cell(r.Nature)), new("Ability", "*", (rf, r) => Cell(r.Ability)), new("IVs", "130", (rf, r) => Cell($"{r.IV_HP}/{r.IV_ATK}/{r.IV_DEF}/{r.IV_SPA}/{r.IV_SPD}/{r.IV_SPE}", "num small")),
            new("Moves", "2*", (rf, r) => Cell(Where(r.Entity), "small")), new("OT", "80", (rf, r) => Cell(r.OT)), new("Notes", "60", (rf, r) => Ui.Ico(r.Legal == "True" ? "circle-check" : "info", 16).Res(Icon.ForegroundProperty, r.Legal == "True" ? "Ok" : "AccentText")),
            new("", "32", (rf, r) => Ui.IconBtn("pencil", "Open", () => Files.OpenPokemon(r.Entity.Clone()).Forget(), "ghost small"))), F.Label(() => _all.Count == 0 ? "There are no Pokémon in this save." : $"{_shown.Count:N0} of {_all.Count:N0} Pokémon", "muted"));
        AttachedToVisualTree += (_, _) => S.Reloaded += Load;
        DetachedFromVisualTree += (_, _) => S.Reloaded -= Load;
    }

    private void Load()
    {
        _all = [];
        if (S.Sav.HasParty) for (int i = 0; i < S.Sav.PartyCount; i++) Add(S.Sav.GetPartySlotAtIndex(i), $"Party {i + 1}");
        if (S.Sav.HasBox) for (int b = 0; b < S.Sav.BoxCount; b++) for (int i = 0; i < S.Sav.BoxSlotCount; i++) Add(S.Sav.GetBoxSlotAtIndex(b, i), $"{S.BoxName(b)} {i + 1}");
        Update();
        F.Refresh();
        void Add(PKM pk, string where) { if (pk.Species != 0 && pk.Valid) _all.Add(new Row(pk, where)); }
    }

    private void Update()
    {
        var match = PkmSearch.Parse(_search.Text);
        var rows = _all.Where(r => match?.Invoke(r.Entity) != false);
        _shown = [.. _sort switch { 1 => rows.OrderBy(r => r.Species), 2 => rows.OrderByDescending(r => r.Level), 3 => rows.OrderByDescending(r => r.Entity.IVTotal), 4 => rows.OrderBy(r => r.Legal), _ => rows }];
    }

    private async Task Export()
    {
        var props = typeof(EntitySummary).GetProperties().Where(p => p.GetIndexParameters().Length == 0 && !p.PropertyType.IsByRefLike && p.Name != "Entity" && !(Privacy.Hidden && Privacy.IsSecret(p.Name))).ToArray();
        static string Quote(object? v) { var s = v?.ToString() ?? ""; return s.AsSpan().IndexOfAny(",\"\n") >= 0 ? $"\"{s.Replace("\"", "\"\"")}\"" : s; }
        var text = string.Join('\n', _shown.Select(r => string.Join(',', props.Select(p => Quote(p.GetValue(r))))).Prepend(string.Join(',', props.Select(p => p.Name))));
        if (await Files.SaveBytes("Export report", "boxes.csv", "csv", [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(text)]))
            Dialogs.Toast("Exported the report", "file-down");
    }
}

/// <summary>Ways to obtain a Pokémon, each of which can be turned into a legal one.</summary>
public sealed class EncountersPage : TablePage
{
    private IReadOnlyList<IEncounterable> _found = [];
    private int _species, _run;
    private string _status = "Choose a Pokémon to see every way to get it.";
    public override string Title => Loc.Text("Encounters");

    public EncountersPage()
    {
        _species = S.Sav.HasParty && S.Sav.PartyCount > 0 ? S.Sav.GetPartySlotAtIndex(0).Species : 25;
        var pick = Parts.Species(F, () => _species, v => { _species = v; Find().Forget(); }, S.Sav.Context, 260).Id("enc-species");
        Layout(Ui.Hz(10, Ui.Txt("Pokémon", "muted"), pick), Lists.Table<IEncounterable>(F, () => _found, double.NaN,
            new("", "40", (rf, e) => Parts.Mini(e.Species, e.Form, e.Context, e.IsShiny)), new("Type", "*", (rf, e) => Cell(e.LongName)), new("Game", "110", (rf, e) => Cell(Loc.Game(e.Version))),
            new("Level", "80", (rf, e) => Cell(e.LevelMin == e.LevelMax ? $"{e.LevelMin}" : $"{e.LevelMin}–{e.LevelMax}", "num")), new("Place", "*", (rf, e) => Cell(e is ILocation l ? l.GetEncounterLocation(e.Generation, e.Version) ?? "" : "")),
            new("", "110", (rf, e) => Ui.Btn("Create", () => Create(e).Forget(), "plus", "small"))), F.Label(() => _status, "muted"));
        Find().Forget();
    }

    private static async Task Create(IEncounterable e)
    {
        try { await Files.OpenPokemon(e.ConvertToPKM(S.Sav)); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException) { await Dialogs.Error("Couldn't create this Pokémon", ex.Message); }
    }

    private async Task Find()
    {
        var (run, species, sav) = (++_run, (ushort)_species, S.Sav);
        if (species == 0) return;
        _status = "Searching…";
        F.Refresh();
        var found = await Task.Run(() =>
        {
            var list = new List<IEncounterable>();
            var forms = Math.Max(1, (int)sav.Personal[species].FormCount);
            for (byte form = 0; form < forms; form++)
            {
                var pk = sav.BlankPKM;
                (pk.Species, pk.Form) = (species, form);
                pk.Gender = pk.GetSaneGender();
                list.AddRange(EncounterMovesetGenerator.GenerateEncounters(pk, sav, ReadOnlyMemory<ushort>.Empty).Take(400));
            }
            return list.Distinct().OrderByDescending(e => e.Version == sav.Version).ThenByDescending(e => e.Generation).ThenBy(e => e.LevelMin).ToList();
        });
        if (run != _run) return; // a newer search replaced this one
        _found = found;
        _status = found.Count == 0 ? "No encounters for this save's game." : $"{found.Count:N0} encounters. Those from your own game come first.";
        F.Refresh();
    }
}

/// <summary>Every event gift PKHeX knows about.</summary>
public sealed class GiftDatabasePage : TablePage
{
    private readonly IReadOnlyList<MysteryGift> _all;
    private IReadOnlyList<MysteryGift> _shown = [];
    private bool _mine = true;
    private readonly TextBox _search = new() { PlaceholderText = "Pokémon, item or card title" };
    public override string Title => Loc.Text("Gift database");

    public GiftDatabasePage()
    {
        _all = [.. EncounterEvent.GetAllEvents(false).Where(g => !g.IsEmpty)];
        _mine = _all.Any(g => g.Generation == S.Sav.Generation);
        _search.TextChanged += (_, _) => { Update(); F.Refresh(); };
        Update();
        Layout(Ui.Row("*,Auto", 14, _search, F.Toggle("Only for this save's games", () => _mine, v => { _mine = v; Update(); })), Lists.Table<MysteryGift>(F, () => _shown, double.NaN,
            new("", "44", (rf, g) => Ui.Img(Sprite.Gift(g), 40, 33)), new("Card", "2*", (rf, g) => Cell(g.CardHeader)), new("Contents", "*", (rf, g) => Cell(Contents(g))), new("Level", "50", (rf, g) => Cell(g.IsEntity ? g.Level.ToString() : "", "num")), new("OT", "100", (rf, g) => Cell(g.OriginalTrainerName)),
            new("", "230", (rf, g) => Ui.Hz(6, g.IsEntity ? Ui.Btn("Create", () => Files.OpenPokemon(g.ConvertToPKM(S.Sav)).Forget(), "plus", "small") : null,
                g is DataMysteryGift d && S.Sav is IMysteryGiftStorageProvider && S.HasRealSave && d.Generation == S.Sav.Generation ? Ui.Btn("Add card", () => GiftsEditor.AddToSave(d).Forget(), "gift", "small") : null))), F.Label(() => $"{_shown.Count:N0} gifts", "muted"));
    }

    private static string Contents(MysteryGift g)
    {
        var s = GameInfo.Strings;
        if (g.IsEntity) return g.IsEgg ? $"{s.Species[g.Species]} egg" : s.Species[g.Species];
        return g.IsItem && g.ItemID > 0 && g.ItemID < s.Item.Count ? s.Item[g.ItemID] : "";
    }

    private void Update()
    {
        var q = Picker.Fold((_search.Text ?? "").Trim());
        _shown = [.. _all.Where(g => (!_mine || g.Generation == S.Sav.Generation) && (q.Length == 0 || Picker.Fold(Contents(g)).Contains(q) || Picker.Fold(g.CardHeader).Contains(q)))];
    }
}

/// <summary>A folder of Pokémon files kept outside any save.</summary>
public sealed class DatabasePage : TablePage
{
    private sealed record Entry(string Path, PKM Pk);
    private List<Entry> _all = [];
    private IReadOnlyList<Entry> _shown = [];
    private readonly TextBox _search = new() { PlaceholderText = "Search, e.g. shiny, pikachu, lv50" };
    private static string Folder => AppPaths.Ensure(S.Settings.LocalResources.GetDatabasePath());
    public override string Title => Loc.Text("Pokémon database");
    public override IEnumerable<Control> Actions => [Ui.Btn("Add files…", () => Add().Forget(), "file-up", "small"), Ui.Btn("Add my boxes", AddBoxes, "box", "small")];

    public DatabasePage()
    {
        _search.TextChanged += (_, _) => { Update(); F.Refresh(); };
        Load();
        Layout(_search, Lists.Table<Entry>(F, () => _shown, double.NaN,
            new("", "40", (rf, r) => Parts.Mini(r.Pk.Species, r.Pk.Form, r.Pk.Context, r.Pk.IsShiny)), new("Nickname", "*", (rf, r) => Cell(r.Pk.Nickname)), new("Species", "*", (rf, r) => Cell(GameInfo.Strings.Species[r.Pk.Species])), new("Lv.", "40", (rf, r) => Cell(r.Pk.CurrentLevel.ToString(), "num")),
            new("Format", "70", (rf, r) => Cell(r.Pk.GetType().Name, "muted")), new("Moves", "2*", (rf, r) => Cell(Where(r.Pk), "small")), new("OT", "90", (rf, r) => Cell(r.Pk.OriginalTrainerName)),
            new("", "76", (rf, r) => Ui.Hz(4, Ui.IconBtn("pencil", "Open", () => Files.OpenPokemon(r.Pk.Clone()).Forget(), "ghost small"), Ui.IconBtn("trash-2", "Delete", () => Delete(r).Forget(), "ghost small")))),
            F.Label(() => _all.Count == 0 ? "The database is empty. Add .pk files, or copy everyone from your boxes." : $"{_shown.Count:N0} of {_all.Count:N0} Pokémon", "muted"));
    }

    private void Load()
    {
        _all = [];
        foreach (var path in Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories))
        {
            var info = new FileInfo(path);
            if (EntityDetection.IsSizePlausible(info.Length) && EntityFormat.GetFromBytes(File.ReadAllBytes(path), EntityFileExtension.GetContextFromExtension(info.Extension)) is { Species: not 0, Valid: true } pk)
                _all.Add(new Entry(path, pk));
        }
        Update();
        F.Refresh();
    }

    private void Update() { var match = PkmSearch.Parse(_search.Text); _shown = [.. _all.Where(r => match?.Invoke(r.Pk) != false).OrderBy(r => r.Pk.Species)]; }

    private static bool Store(PKM pk)
    {
        var path = Path.Combine(Folder, PathUtil.CleanFileName(pk.FileName));
        if (File.Exists(path)) return false;
        var data = new byte[pk.SIZE_PARTY];
        pk.WriteDecryptedDataParty(data);
        File.WriteAllBytes(path, data);
        return true;
    }

    private void AddBoxes()
    {
        int n = S.Sav.HasBox ? S.Sav.BoxData.Concat(S.Sav.HasParty ? S.Sav.PartyData : []).Count(p => p.Species != 0 && Store(p)) : 0;
        Load();
        Dialogs.Toast(n == 0 ? "Everyone is already here" : $"Added {n:N0} Pokémon", "check");
    }

    private async Task Add()
    {
        if (await Files.PickFile("Add a Pokémon file") is not { } path) return;
        if (new FileInfo(path).Length > 1000 || EntityFormat.GetFromBytes(await File.ReadAllBytesAsync(path), EntityFileExtension.GetContextFromExtension(Path.GetExtension(path))) is not { Species: not 0 } pk) { await Dialogs.Error("That isn't a Pokémon file", path); return; }
        Store(pk);
        Load();
    }

    private async Task Delete(Entry r)
    {
        if (!await Dialogs.Confirm($"Delete {r.Pk.Nickname}?", "The file will be removed from the database. Your save isn't affected.", "Delete", danger: true)) return;
        File.Delete(r.Path);
        Load();
    }
}

/// <summary>Changes many Pokémon at once with PKHeX's batch instructions.</summary>
public sealed class BatchPage : AppPage
{
    private static Session S => Session.Current;
    private readonly TextBox _text = new() { AcceptsReturn = true, MinHeight = 200, PlaceholderText = "=Species=25\n.CurrentLevel=50", FontFamily = new FontFamily("Menlo,Consolas,monospace"), VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Top };
    private readonly TextBlock _result = Ui.Txt("", "muted wrap");
    public override string Title => Loc.Text("Batch editor");
    public override bool ShowsEntity => false;

    public BatchPage()
    {
        _text.Id("batch-text");
        bool boxes = true;
        var f = new Form();
        string property = "CurrentLevel"; int kind = 0;
        var names = EntityBatchEditor.Instance.Properties[0].Order(StringComparer.Ordinal).ToArray();
        var value = new TextBox { Width = 150, PlaceholderText = "Value" };
        string[] kinds = ["Set", "Only if equal", "Only if different"];
        var builder = Ui.Wrap(8, f.Pick(kinds, () => kind, v => kind = v, 150), f.Pick(names, () => Array.IndexOf(names, property), v => property = names[v], 240), value,
            Ui.Btn("Add line", () => _text.Text = ((_text.Text ?? "").TrimEnd() + "\n" + "." [..(kind == 0 ? 1 : 0)] + (kind == 1 ? "=" : kind == 2 ? "!" : "") + property + "=" + value.Text).TrimStart(), "plus", "small"));
        void Example(string text) => _text.Text = text;
        Content = Ui.Scroll(Ui.V(16, Ui.Section("Instructions", Ui.Txt("Lines that start with = or ! choose which Pokémon to change; lines that start with . change them. Undo brings everyone back.", "muted wrap"), builder, _text,
                f.Row("Change", f.Pick(["Boxes", "Party"], () => boxes ? 0 : 1, v => boxes = v == 0, 150)), Ui.Btn("Run", () => Run(boxes), "play", "primary").Left().Id("batch-run"), _result),
            Ui.Section("Examples", Ui.Wrap(8, Ui.Btn("Everyone to level 100", () => Example(".CurrentLevel=100"), null, "small"), Ui.Btn("Perfect IVs", () => Example(string.Join('\n', new[] { "HP", "ATK", "DEF", "SPA", "SPD", "SPE" }.Select(s => $".IV_{s}=31"))), null, "small"), Ui.Btn("Max friendship", () => Example(".OriginalTrainerFriendship=255"), null, "small"),
                Ui.Btn("Suggested moves", () => Example(".Moves=$suggest"), null, "small"), Ui.Btn("Make shiny", () => Example(".PID=$shiny"), null, "small")))).Pad(24, 8, 24, 32).MaxW(900));
    }

    /// <summary>The edit would break the party or an ID, so none of it is kept.</summary>
    private sealed class RefusedException(string message) : Exception(message);

    private void Run(bool boxes)
    {
        IReadOnlyList<StringInstructionSet> sets;
        try { sets = BatchScript.Parse(_text.Text, S.Sav); }
        catch (FormatException ex) { _result.Text = $"{ex.Message}\nNothing was changed."; return; }
        if (sets.Count == 0) { _result.Text = "Add at least one line that starts with a dot."; return; }
        var work = new EntityBatchProcessor();
        var sav = S.Sav;
        int changed = 0;
        try
        {
            S.Edit("Batch edit", () =>
            {
                bool couldBattle = CanBattle(sav);
                foreach (var set in sets)
                {
                    if (boxes && sav.HasBox)
                    {
                        for (int b = 0; b < sav.BoxCount; b++)
                            for (int i = 0; i < sav.BoxSlotCount; i++)
                            {
                                var pk = sav.GetBoxSlotAtIndex(b, i);
                                if (pk.Species == 0) continue;
                                if (sav.IsBoxSlotOverwriteProtected(b, i)) { work.AddSkipped(); continue; }
                                // Let's Go keeps its party in the boxes.
                                if (Process(set, pk, sav.GetBoxSlotFlags(b, i).IsParty() >= 0)) { sav.SetBoxSlotAtIndex(pk, b, i, EntityImportSettings.None); changed++; }
                            }
                    }
                    else if (!boxes && sav.HasParty)
                    {
                        // Writing an empty Pokémon would cut the party short, so the count can't change in here.
                        int count = Math.Clamp(sav.PartyCount, 0, 6);
                        for (int i = 0; i < count; i++)
                        {
                            var pk = sav.GetPartySlotAtIndex(i);
                            if (Process(set, pk, true)) { sav.SetPartySlotAtIndex(pk, i, EntityImportSettings.None); changed++; }
                        }
                    }
                }
                if (couldBattle && !CanBattle(sav))
                    throw new RefusedException("The party needs at least one Pokémon that isn't an egg.");
            });
        }
        catch (RefusedException ex) { _result.Text = $"{ex.Message} Nothing was changed."; return; }
        _result.Text = $"Changed {changed:N0} Pokémon. {work.GetEditorResults(sets)}";

        bool Process(StringInstructionSet set, PKM pk, bool party)
        {
            if (!BatchScript.CanCompare(set, pk)) { work.AddSkipped(); return false; }
            var species = pk.Species;
            var effects = new BatchEffects(pk);
            if (!work.Process(pk, set.Filters, set.Instructions)) return false;
            if (party && pk.Species != species && (pk.Species == 0 || pk.Species > sav.MaxSpeciesID))
                throw new RefusedException("That would leave a party slot without a Pokémon this game has.");
            if (effects.CheckIds(pk, set.Instructions) is { } problem)
                throw new RefusedException(problem);
            effects.UpdateStats(pk, set.Instructions, party);
            return true;
        }
    }

    private static bool CanBattle(SaveFile sav)
    {
        var party = sav.HasParty ? sav.PartyData
            : Enumerable.Range(0, sav.HasBox ? sav.SlotCount : 0).Where(i => sav.GetBoxSlotFlags(i).IsParty() >= 0).Select(i => sav.GetBoxSlotAtIndex(i));
        return party.Any(pk => pk.Species != 0 && !pk.IsEgg);
    }
}
