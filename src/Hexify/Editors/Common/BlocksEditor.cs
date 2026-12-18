using System.Reflection;
using System.Text;
using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Editors.Common;

/// <summary>
/// Every block of the save as the game stores it, for experts: named values and objects where PKHeX knows them,
/// the raw bytes otherwise, and import and export of single blocks.
/// </summary>
public sealed class BlocksEditor : SaveEditor
{
    private const int HexLimit = 4096;
    private static int _open;

    public override Control Build() => Sav switch
    {
        ISCBlockArray a => Hashed(a),
        _ when Accessor() is { } acc => Named(acc),
        _ => Simple(),
    };

    private ISaveBlockAccessor<BlockInfo>? Accessor() => Sav.GetType().GetProperty("Blocks", BindingFlags.Public | BindingFlags.Instance)?.GetValue(Sav) as ISaveBlockAccessor<BlockInfo>;

    private static Control Warning() => Ui.Txt("Changes here go straight into the save with no checks. Keep a backup.", "warn wrap");

    private static string Hex(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder();
        int n = Math.Min(data.Length, HexLimit);
        for (int i = 0; i < n; i++)
        {
            if (i % 16 == 0) sb.Append(i == 0 ? "" : "\n").Append($"{i:X4}  ");
            sb.Append($"{data[i]:X2} ");
        }
        if (data.Length > HexLimit) sb.Append($"\n… {data.Length - HexLimit:N0} more bytes. Export the block to see them all.");
        return sb.ToString();
    }

    private Control HexView(Form f, Func<byte[]> data) => new Expander
    {
        Header = "Bytes",
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
        Content = f.Track(new SelectableTextBlock { FontFamily = new Avalonia.Media.FontFamily("Menlo, Consolas, monospace"), FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.NoWrap }, t => t.Text = Hex(data())).Pad(0, 8, 0, 0),
    };

    // Sword and Shield, Legends: Arceus, Scarlet and Violet, Legends: Z-A
    private Control Hashed(ISCBlockArray a)
    {
        var meta = new SCBlockMetadata(a.Accessor, []);
        var all = meta.GetSortedBlockKeyList().ToList();
        var search = new TextBox { PlaceholderText = "Filter blocks by name or key" };
        IReadOnlyList<ComboItem> shown = all;
        search.TextChanged += (_, _) => { var q = Picker.Fold(search.Text ?? ""); shown = q.Length == 0 ? all : [.. all.Where(b => Picker.Fold(b.Text).Contains(q))]; F.Refresh(); };
        Control Detail(Form f, ComboItem item)
        {
            var block = a.Accessor.GetBlock((uint)item.Value);
            var name = meta.GetBlockName(block, out var obj);
            Control? editor = null;
            if (block.Type.IsBoolean())
            {
                editor = f.Row("Value", f.Pick(["Off", "On"], () => block.Type == SCTypeCode.Bool2 ? 1 : 0, v => block.ChangeBooleanType(v == 1 ? SCTypeCode.Bool2 : SCTypeCode.Bool1), 140));
            }
            else if (block.Type is not (SCTypeCode.Object or SCTypeCode.Array or SCTypeCode.None) && block.Data.Length != 0)
            {
                var type = block.GetValue().GetType();
                var (min, max) = Limits(type);
                editor = f.Row("Value", type == typeof(float) || type == typeof(double)
                    ? f.Dec(() => Convert.ToSingle(block.GetValue()), v => block.SetValue(Convert.ChangeType(v, type)), float.MinValue, float.MaxValue, 6, 200)
                    : f.Num(() => Convert.ToDecimal(block.GetValue()), v => block.SetValue(Convert.ChangeType(v, type)), min, max, 200));
            }
            else if (obj is not null && obj.GetType().GetProperties().Any(p => p.CanWrite))
            {
                editor = Ui.Section("Fields", PropertyPanel.Build(f, () => obj, null, 0, "", 200));
            }
            return Ui.V(12,
                Ui.Section(name ?? $"Block {block.Key:X8}",
                    f.Row("Key", Ui.Txt($"{block.Key:X8}", "mono")),
                    f.Row("Type", Ui.Txt(block.Type.IsBoolean() ? "On or off" : block.Type.ToString(), "muted")),
                    block.Type.IsBoolean() ? null : f.Row("Size", Ui.Txt($"{block.Data.Length:N0} bytes", "muted")),
                    block.Data.Length == 0 ? null : Parts.Transfer(f, $"block {block.Key:X8}", "bin", () => block.Data.ToArray(), d => { if (d.Length != block.Data.Length) return false; block.ChangeData(d); return true; })),
                editor,
                block.Data.Length == 0 ? null : HexView(f, () => block.Data.ToArray()));
        }
        var exportAll = Ui.Btn("Export every block…", () => ExportAll(a).Forget(), "file-down", "small");
        return Page(Ui.SectionWith("Blocks", exportAll, Warning(), search,
            Lists.MasterDetail(F, () => shown, (f, b) => Row(b.Text), Detail, 360, 640, null, _open, b => _open = all.IndexOf(b))));
    }

    /// <summary>
    /// The engine lists named blocks as "*Type Name" and others as "KEY - #### Type value"; shown here as the name
    /// or key, with the rest beside it.
    /// </summary>
    private static Control Row(string text)
    {
        string name, kind;
        if (text.StartsWith('*') && text.IndexOf(' ') is > 1 and var space)
            (name, kind) = (text[(space + 1)..], text[1..space] == "Bool" ? "On/off" : text[1..space]);
        else if (text.Length > 16 && text[8..11] == " - ")
            (name, kind) = (text[..8], text[16..]);
        else
            (name, kind) = (text, "");
        return Ui.Row("*,Auto", 8, Ui.Txt(name).Also(t => t.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis), Ui.Txt(kind, "faint caption").Mid());
    }

    private static (decimal Min, decimal Max) Limits(Type t) => Type.GetTypeCode(t) switch
    {
        TypeCode.Byte => (0, byte.MaxValue), TypeCode.SByte => (sbyte.MinValue, sbyte.MaxValue), TypeCode.UInt16 => (0, ushort.MaxValue), TypeCode.Int16 => (short.MinValue, short.MaxValue),
        TypeCode.UInt32 => (0, uint.MaxValue), TypeCode.Int32 => (int.MinValue, int.MaxValue), TypeCode.UInt64 => (0, ulong.MaxValue), _ => (long.MinValue, long.MaxValue),
    };

    private static async Task ExportAll(ISCBlockArray a)
    {
        if (await Files.PickFolder("Export every block") is not { } folder)
            return;
        int count = 0;
        foreach (var b in a.AllBlocks.Where(b => b.Data.Length != 0))
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, $"{b.Key:X8}.bin"), b.Data.ToArray());
            count++;
        }
        Dialogs.Toast($"Exported {count:N0} blocks", "file-down");
    }

    // Black, White, Black 2, White 2, X, Y, Omega Ruby, Alpha Sapphire, Sun, Moon, Ultra Sun, Ultra Moon and Let's Go
    private Control Named(ISaveBlockAccessor<BlockInfo> accessor)
    {
        var meta = new SaveBlockMetadata<BlockInfo>(accessor);
        var names = meta.GetSortedBlockList().ToList();
        Control Detail(Form f, string name)
        {
            var block = meta.GetBlock(name);
            return Ui.V(12,
                Ui.Section(Loc.Words(name),
                    f.Row("Size", Ui.Txt($"{block.Data.Length:N0} bytes", "muted")),
                    Parts.Transfer(f, name, "bin", () => block.Data.ToArray(), d => { if (d.Length != block.Data.Length) return false; d.CopyTo(block.Data); return true; })),
                Ui.Section("Fields", PropertyPanel.Build(f, () => block, null, 0, "", 200)),
                HexView(f, () => block.Data.ToArray()));
        }
        return Page(Ui.Section("Blocks", Warning(),
            Lists.MasterDetail(F, () => names, (_, n) => Ui.Txt(Loc.Words(n)), Detail, 260, 640, null, _open, n => _open = names.IndexOf(n))));
    }

    // Everything else: the save's own properties, as PKHeX's simple editor shows them. Only what this kind of save implements
    // itself is listed; the general defaults would accept a value and then lose it. The game and language decide where
    // everything else is stored in these older saves, so they are only shown here, never changed.
    // The game and language decide where everything else is kept; Stadium's trainer name and the Battle Revolution player
    // being edited aren't stored in the file at all.
    private static readonly string[] Locked = ["Version", "Language", "Japanese", "Korean", "Generation", "Context", "OT", "CurrentSlot", "ChecksumInfo", "ChecksumsValid"];

    private Control Simple()
    {
        var search = new TextBox { PlaceholderText = "Filter fields" };
        var host = new ContentControl { HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        void Fill() { var own = new Form(); own.Edited += () => Do(() => { }); host.Content = PropertyPanel.Build(own, () => Sav, null, 0, search.Text ?? "", 220, Locked, typeof(SaveFile)); }
        search.TextChanged += (_, _) => Fill();
        Fill();
        return Page(Ui.Section("Save details", Warning(), search, host),
            Ui.Section("Raw data", Ui.Txt($"{Sav.Data.Length:N0} bytes as they are kept in memory.", "muted"), HexView(F, () => Sav.Data.ToArray())));
    }
}
