using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Editors;

/// <summary>Pieces shared by many save tools.</summary>
public static class Parts
{
    /// <summary>A value that a damaged save may not be able to give (an impossible date, say); null then.</summary>
    public static T? TryRead<T>(Func<T?> get) where T : struct
    {
        try { return get(); }
        catch (Exception ex) when (ex is ArgumentException or OverflowException) { return null; }
    }

    /// <summary>Number with a button that jumps to the maximum.</summary>
    public static Control MaxNum(Form f, Func<decimal> get, Action<decimal> set, decimal max, double width = double.NaN)
        => Ui.Row("*,Auto", 8, f.Num(get, set, 0, max, width), Ui.Btn("Max", () => f.Set(() => set(max)), null, "small"));

    // Some games count play time in seconds; a damaged count is too long to split into hours and shows as zero.
    public static Control PlayTime(Form f, SaveFile sav) => Ui.Row("1.3*,Auto,*,Auto,*,Auto", 6,
        f.Num(() => TryRead(() => (int?)sav.PlayedHours) ?? 0, v => sav.PlayedHours = v, 0, ushort.MaxValue).Named("Hours"), Ui.Txt("h", "faint"),
        f.Num(() => TryRead(() => (int?)sav.PlayedMinutes) ?? 0, v => sav.PlayedMinutes = v, 0, 59).Named("Minutes"), Ui.Txt("m", "faint"),
        f.Num(() => TryRead(() => (int?)sav.PlayedSeconds) ?? 0, v => sav.PlayedSeconds = v, 0, 59).Named("Seconds"), Ui.Txt("s", "faint"));

    /// <summary>Date and time stored as seconds since 1 January 2000.</summary>
    public static Control Since2000(Form f, Func<uint> get, Action<uint> set)
    {
        static DateTime Read(uint s) { DateUtil.GetDateTime2000(s, out var d, out var t); return d.Date + t.TimeOfDay; }
        static uint Write(DateTime d) => (uint)Math.Max(0, DateUtil.GetSecondsFrom2000(d, d));
        return When(f, () => Read(get()), v => set(Write(v)));
    }

    /// <summary>Date plus hours and minutes (and seconds).</summary>
    public static Control When(Form f, Func<DateTime> read, Action<DateTime> set, bool seconds = true, DateTime? min = null)
    {
        DateTime get() { try { return read(); } catch (ArgumentOutOfRangeException) { return new DateTime(2000, 1, 1); } } // never set
        static DateTime With(DateTime d, int h, int m, int s) => new(d.Year, d.Month, d.Day, h, m, s, d.Kind);
        return Ui.Hz(6, f.Date(() => get(), v => { var d = v ?? get(); var o = get(); set(With(d, o.Hour, o.Minute, o.Second)); }, min).W(140),
            f.Num(() => get().Hour, v => set(With(get(), v, get().Minute, get().Second)), 0, 23, 46, 2).Named("Hour"), Ui.Txt(":", "faint"),
            f.Num(() => get().Minute, v => set(With(get(), get().Hour, v, get().Second)), 0, 59, 46, 2).Named("Minute"),
            seconds ? Ui.Txt(":", "faint") : null, seconds ? f.Num(() => get().Second, v => set(With(get(), get().Hour, get().Minute, v)), 0, 59, 46, 2).Named("Second") : null);
    }

    /// <summary>Round toggles for gym badges stored as bits.</summary>
    public static Control Badges(Form f, Func<int> get, Action<int> set, params ReadOnlySpan<string> names)
    {
        var row = Ui.Wrap(8);
        var count = names.Length;
        for (int i = 0; i < count; i++)
        {
            var bit = 1 << i;
            row.Children.Add(f.Pill(Ui.Hz(6, Ui.Ico("badge-check", 15), Ui.Txt(names[i])), () => (get() & bit) != 0, _ => set(get() ^ bit), names[i]));
        }
        var all = (1 << count) - 1;
        var progress = f.Label(() => $"{System.Numerics.BitOperations.PopCount((uint)(get() & all))} of {count} earned", "strong num accent");
        return Ui.V(10, row, Ui.Hz(8, progress, Ui.Btn("All", () => f.Set(() => set(get() | all)), null, "small"), Ui.Btn("None", () => f.Set(() => set(get() & ~all)), null, "small")));
    }

    public static Control Badges(Form f, int count, Func<int> get, Action<int> set)
        => Badges(f, get, set, [.. Enumerable.Range(1, count).Select(i => $"Badge {i}")]);

    /// <summary>All of a trainer's counters, with search.</summary>
    public static Border Records(Form f, ITrainerStatRecord r, IReadOnlyDictionary<int, string> names, double height = 420, Func<int, string?>? note = null)
    {
        var search = new TextBox { PlaceholderText = "Filter records" };
        var all = Enumerable.Range(0, r.RecordCount).Select(i => (Index: i, Name: names.GetValueOrDefault(i, $"Record {i:000}"), Known: names.ContainsKey(i))).OrderByDescending(z => z.Known).ToList();
        IReadOnlyList<(int Index, string Name, bool Known)> shown = all;
        search.TextChanged += (_, _) =>
        {
            var q = Picker.Fold(search.Text ?? "");
            shown = q.Length == 0 ? all : [.. all.Where(a => Picker.Fold(a.Name).Contains(q))];
            f.Refresh();
        };
        var table = Lists.Table<(int Index, string Name, bool Known)>(f, () => shown, height,
            new("Record", "*", (rf, i) => Ui.V(0, Ui.Txt(i.Name, i.Known ? "" : "faint").Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis), note?.Invoke(i.Index) is { } n ? rf.Label(() => note(i.Index), "faint caption") : null).Mid()),
            new("Value", "120", (rf, i) => rf.Num(() => r.GetRecord(i.Index), v => r.SetRecord(i.Index, v), 0, Math.Max(r.GetRecord(i.Index), r.GetRecordMax(i.Index))).Cls("compact").Named(i.Name)));
        return Ui.Section("Records", search, table);
    }

    /// <summary>Name, gender and ID: the part every trainer page starts with.</summary>
    public static Border Identity(Form f, SaveFile sav, Action<byte>? setGender, params IEnumerable<Control?> more)
    {
        var name = f.Text(() => sav.OT, v => { if (v != sav.OT) sav.OT = v; }, sav.MaxStringLengthTrainer).Id("trainer-name");
        return Ui.Section("Trainer profile", [
            f.Row(Loc.T("SAV_SimpleTrainer.L_TrainerName", "Name"), Ui.Row("*,Auto", 8, name, sav.Generation > 1 ? Views.Entity.MainTab.GenderPicker(f, () => sav.Gender, setGender ?? (v => sav.Gender = v)) : null)),
            f.Row("ID", Views.Entity.OtTab.IdRow(f, () => sav, sav.Generation)),
            .. more]);
    }

    public static Control GameRow(Form f, SaveFile sav, params GameVersion[] versions)
        => f.Row("Game", f.Pick([.. versions.Select(v => new ComboItem(Loc.Game(v), (int)v))], () => (int)sav.Version, v => sav.Version = (GameVersion)v));

    /// <summary>Country and region rows for saves that store them.</summary>
    public static Control Region3DS(Form f, IRegionOrigin r)
    {
        var (country, region) = Views.Entity.OtTab.Places(f, () => r.Country, v => r.Country = (byte)v, () => r.Region, v => r.Region = (byte)v);
        return Ui.V(8, f.Row("Country", country), f.Row("Region", region), f.Row("3DS region", f.Pick(GameInfo.Sources.Regions, () => r.ConsoleRegion, v => r.ConsoleRegion = (byte)v)));
    }

    public static Control TrainerCards(IEnumerable<Control?> left, IEnumerable<Control?> right)
    {
        var cards = left.OfType<Control>().ToList();
        cards.InsertRange(Math.Min(1, cards.Count), right.OfType<Control>());
        foreach (var card in cards.OfType<Border>())
        {
            card.Padding = new Thickness(16, 14);
            if (card.Child is StackPanel panel) panel.Spacing = 9;
        }
        return AdaptiveGrid.Create(486, 3, cards, balance: true);
    }

    /// <summary>Two independent columns of cards.</summary>
    public static Control Two(IEnumerable<Control?> left, IEnumerable<Control?> right) => Ui.Row("*,*", 16, Ui.V(16, left).Top(), Ui.V(16, right).Top());

    public static Control Coordinate(Form f, Func<float> get, Action<float> set, double width = 150) => f.Dec(get, set, -1e9f, 1e9f, 4, width);

    /// <summary>Direction stored as the Z and W parts of a quaternion, edited in degrees.</summary>
    public static Control Facing(Form f, Func<(float Z, float W)> get, Action<float, float> set)
        => f.Dec(() => (float)(Math.Atan2(get().Z, get().W) * 360.0 / Math.PI), v => { var a = v * Math.PI / 360.0; set((float)Math.Sin(a), (float)Math.Cos(a)); }, -360, 360, 2, 150);

    /// <summary>A picture from the save with a button to export it.</summary>
    public static Control Picture(string title, byte[] bgra, int width, int height, string file)
    {
        var bmp = SpriteStore.FromBgra(bgra, width, height);
        return Ui.V(8, Ui.Txt(title, "muted"), new Border { Child = Ui.Img(bmp, Math.Min(width, 320), Math.Min(height, 240)) }.Cls("inset").Left(),
            Ui.Btn("Save PNG", () => { using var ms = new MemoryStream(); bmp.Save(ms, new Avalonia.Media.Imaging.PngBitmapEncoderOptions()); Files.SaveBytes("Save picture", file + ".png", "png", ms.ToArray()).Forget(); }, "file-down", "small"));
    }

    public static Control Money(Form f, SaveFile sav) => MaxNum(f, () => sav.Money, v => sav.Money = (uint)v, sav.MaxMoney);

    public static Control LanguageRow(Form f, SaveFile sav) => f.Row("Language", f.Pick(GameInfo.LanguageDataSource(sav.Generation, sav.Context), () => sav.Language, v => sav.Language = v));

    /// <summary>Species picker with pictures.</summary>
    public static Picker Species(Form f, Func<int> get, Action<int> set, EntityContext context, double width = double.NaN, IReadOnlyList<ComboItem>? items = null)
        => f.Pick(items ?? GameInfo.FilteredSources.Species, get, set, v => v <= 0 ? null : SpriteArt.Of((ushort)v, context: context, scale: 2)?.Image, true, width);

    public static Picker Item(Form f, Func<int> get, Action<int> set, EntityContext context, double width = double.NaN, IReadOnlyList<ComboItem>? items = null)
        => f.Pick(items ?? GameInfo.FilteredSources.Items, get, set, v => Sprite.Item(v, context), false, width);

    public static Picker Move(Form f, Func<int> get, Action<int> set, EntityContext context, double width = double.NaN)
        => f.Pick(GameInfo.FilteredSources.Moves, get, set, v => v <= 0 ? null : Sprite.TypeIcon(MoveInfo.GetType((ushort)v, context)), true, width);

    private static readonly Dictionary<(ushort, EntityContext, string), IReadOnlyList<ComboItem>> FormCache = [];
    public static IReadOnlyList<ComboItem> FormItems(ushort species, EntityContext context)
    {
        var key = (species, context, Loc.Language);
        if (FormCache.TryGetValue(key, out var list))
            return list;
        var s = GameInfo.Strings;
        var names = FormConverter.GetFormList(species, s.types, s.forms, GameInfo.GenderSymbolUnicode, context);
        return FormCache[key] = [.. names.Select((n, i) => new ComboItem(n.Length == 0 ? "Normal" : n, i))];
    }

    /// <summary>Form picker that hides itself for Pokémon with a single form.</summary>
    public static Control FormRow(Form f, Func<ushort> species, Func<byte> form, Action<byte> set, EntityContext context)
        => f.Row("Form", f.Pick(() => FormItems(species(), context), () => form(), v => set((byte)v), v => SpriteArt.Of(species(), (byte)v, context: context, scale: 2)?.Image), () => FormItems(species(), context).Count > 1);

    /// <summary>Live sprite that follows the species, form and colour being edited.</summary>
    public static SpriteView Live(Form f, Func<(ushort Species, byte Form, byte Gender, bool Shiny)> get, EntityContext context, double w = 96, double h = 80)
        => f.Track(new SpriteView(null, w, h) { Zoom = 3 }, v => { var (s, form, g, shiny) = get(); v.Art = SpriteArt.Of(s, form, (byte)(g > 1 ? 0 : g), shiny, context); });

    public static Control Four(Form f, EntityContext context, params (Func<ushort> Get, Action<ushort> Set)[] moves)
        => Ui.V(6, moves.Select(m => (Control)Move(f, () => m.Get(), v => m.Set((ushort)v), context)));

    /// <summary>Small sprite for lists.</summary>
    public static SpriteView Mini(ushort species, byte form = 0, EntityContext context = EntityContext.None, bool shiny = false)
        => new(SpriteArt.Of(species, form, 0, shiny, context, 2), 36, 28) { Zoom = 1.8 };

    /// <summary>A read-only picture of a Pokémon with its name, for lists.</summary>
    public static Control Mon(ushort species, byte form = 0, bool shiny = false, EntityContext context = EntityContext.None, string? text = null, string? sub = null)
        => Ui.Hz(8, new SpriteView(SpriteArt.Of(species, form, 0, shiny, context, 2), 34, 28) { Zoom = 1.8 }, Ui.V(0, Ui.Txt(text ?? (species < GameInfo.Strings.Species.Count ? GameInfo.Strings.Species[species] : $"#{species}")), sub is null ? null : Ui.Txt(sub, "faint caption")).Mid());

    /// <summary>Import and export buttons for a raw piece of the save.</summary>
    public static Control Transfer(Form f, string name, string extension, Func<byte[]> read, Func<byte[], bool> write) => Ui.Hz(6,
        Ui.Btn("Import…", async () =>
        {
            if (await Files.PickFile($"Import {name}") is not { } path)
                return;
            var data = await File.ReadAllBytesAsync(path);
            if (f.ReadOnly?.Invoke() == true)
                return;
            // A file that doesn't fit changes nothing, so the save isn't marked as changed either.
            if (!write(data))
            {
                await Dialogs.Error("That file doesn't fit", $"{Path.GetFileName(path)} is {data.Length:N0} bytes; {read().Length:N0} are needed.");
                return;
            }
            f.Set(() => { });
            Dialogs.Toast($"Imported {name}", "file-up");
        }, "file-up", "small"),
        Ui.Btn("Export…", () => Files.SaveBytes($"Export {name}", $"{name}.{extension}", extension, read()).Forget(), "file-down", "small"));
}
