using Avalonia.Controls;
using Avalonia.Media;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Views.Entity;

/// <summary>Edit a private copy of a name field. Only Apply writes to the active Pokémon.</summary>
public static class TextBytesSheet
{
    public enum Target { Nickname, OT, HT }

    private static Span<byte> Field(PKM pk, Target target) => target switch
    {
        Target.Nickname => pk.NicknameTrash,
        Target.OT => pk.OriginalTrainerTrash,
        Target.HT => pk.HandlingTrainerTrash,
        _ => throw new ArgumentOutOfRangeException(nameof(target)),
    };

    internal static void ClearTrailing(PKM pk, Span<byte> bytes)
    {
        var end = pk.GetStringTerminatorIndex(bytes);
        if (end < 0) return;
        var start = (end + 1) * pk.GetBytesPerChar();
        if (start < bytes.Length)
            bytes[start..].Clear();
    }

    public static async Task Show(EntityEditor editor, Target target)
    {
        var pk = editor.Pk;
        var original = Field(pk, target).ToArray();
        if (original.Length == 0)
        {
            await Dialogs.Alert("This name isn't stored in this format.");
            return;
        }
        var result = await Dialogs.Show<byte[]>(close => Build(pk, target, original, close), 540);
        if (result is null || result.AsSpan().SequenceEqual(original) || !ReferenceEquals(editor.Pk, pk))
            return;
        editor.Change(current =>
        {
            var oldName = current.Nickname;
            result.CopyTo(Field(current, target));
            if (target == Target.Nickname && current.Nickname != oldName && current.Species != 0)
                current.IsNicknamed = current.Nickname != SpeciesName.GetSpeciesNameGeneration(current.Species, current.Language, current.Format);
        });
    }

    internal static Control Build(PKM pk, Target target, byte[] original, Action<byte[]?> close)
    {
        var title = target switch { Target.Nickname => "Nickname", Target.OT => "Original trainer", _ => "Handling trainer" };
        var bytes = original.ToArray();
        var max = target == Target.Nickname ? pk.MaxStringLengthNickname : pk.MaxStringLengthTrainer;
        var name = new TextBox { MaxLength = max, Text = pk.GetString(bytes) }.Id("name-text");
        var raw = new TextBox { TextWrapping = TextWrapping.Wrap, MinHeight = 64 }.Cls("mono").Id("name-bytes");
        var feedback = Ui.Txt("", "small muted wrap");
        var apply = Ui.Btn("Apply", () => close(bytes), "check", "primary").Id("apply-name");
        bool refreshing = false;
        void Refresh(bool updateText, bool updateHex)
        {
            refreshing = true;
            try
            {
                var decoded = pk.GetString(bytes);
                if (updateText) name.Text = decoded;
                if (updateHex) raw.Text = string.Join(" ", bytes.Select(b => b.ToString("X2")));
                apply.IsEnabled = true;
                feedback.Text = $"Stored name   {decoded}";
            }
            finally { refreshing = false; }
        }
        name.TextChanging += (_, _) =>
        {
            if (refreshing) return;
            pk.SetString(bytes, name.Text ?? "", max, StringConverterOption.None);
            Refresh(false, true);
        };
        raw.TextChanging += (_, _) =>
        {
            if (refreshing) return;
            var hex = string.Concat((raw.Text ?? "").Where(c => !char.IsWhiteSpace(c)));
            if (hex.Length != bytes.Length * 2 || !hex.All(Uri.IsHexDigit))
            {
                feedback.Text = $"Enter exactly {bytes.Length} hexadecimal bytes.";
                apply.IsEnabled = false;
                return;
            }
            bytes = Convert.FromHexString(hex);
            Refresh(true, false);
        };
        var symbols = Ui.Wrap(4);
        bool gameFont = pk.Context is EntityContext.Gen6 or EntityContext.Gen7 or EntityContext.Gen7b;
        if (gameFont)
            name.FontFamily = new FontFamily($"fonts:Hexify#Figtree, {SymbolFont}");
        foreach (var value in Symbols(pk.Context))
        {
            var button = Ui.Btn(null, () =>
            {
                var text = name.Text ?? "";
                var i = Math.Min(name.SelectionStart, name.SelectionEnd);
                var n = Math.Abs(name.SelectionEnd - name.SelectionStart);
                if (text.Length - n >= max) return;
                name.Text = text.Remove(i, n).Insert(i, value.ToString());
                name.Focus();
                name.CaretIndex = i + 1;
            }, null, "small icon").Tip($"U+{(int)value:X4}").Named($"Insert symbol U+{(int)value:X4}");
            var glyph = Ui.Txt(value.ToString()).Also(g => g.FontSize = 15);
            if (gameFont)
                glyph.FontFamily = new FontFamily(SymbolFont);
            button.Content = glyph;
            symbols.Children.Add(button);
        }
        Refresh(true, true);
        var reset = Ui.Btn("Reset", () => { bytes = original.ToArray(); Refresh(true, true); }, "rotate-ccw", "small");
        var clear = Ui.Btn("Clear trailing bytes", () => { ClearTrailing(pk, bytes); Refresh(true, true); }, null, "small");
        int species = pk.Species, language = pk.Language;
        var form = new Form();
        var under = Ui.Row("*,*,Auto", 8,
            form.Pick(GameInfo.Sources.SpeciesDataSource, () => species, v => species = v).Named("Earlier name's species"),
            form.Pick(GameInfo.LanguageDataSource(pk.Format, pk.Context), () => language, v => language = v).Named("Earlier name's language"),
            Ui.Btn("Put underneath", () =>
            {
                if (PutUnderneath(pk, bytes, SpeciesName.GetSpeciesNameGeneration((ushort)species, language, pk.Format))) Refresh(true, true);
                else feedback.Text = "The current name hides that one completely.";
            }, null, "small")).Tip("Leaves the end of an earlier name behind the current one, like the games do when a Pokémon is renamed");
        return Ui.V(12, Ui.Txt(title, "h2"), name, symbols.Children.Count > 0 ? symbols : null,
            Ui.Row("*,Auto,Auto", 8, Ui.Txt("Raw bytes", "strong"), clear, reset), raw, Ui.Txt("Earlier name", "strong"), under, feedback,
            Ui.Hz(8, Ui.Btn("Cancel", () => close(null)), apply).Right());
    }

    private const string SymbolFont = "avares://Hexify/Assets/Fonts#Hexify Symbols";

    /// <summary>Symbols the games can display but a keyboard can't type, as listed in PKHeX's TrashEditor.</summary>
    internal static string Symbols(EntityContext context) => context switch
    {
        EntityContext.Gen5 => Range(0x2460, 0x2484, 0x2469, 0x246B),
        EntityContext.Gen6 or EntityContext.Gen7 or EntityContext.Gen7b => Range(0xE081, 0xE0A5, 0xE08A, 0xE08C),
        _ when !context.IsEraPreSwitch => "…♂♀♠♣♥♦★◎○□△◇♪☀☁☂☃",
        _ => "",
    };

    private static string Range(int first, int last, int skipFrom, int skipTo)
        => new([.. Enumerable.Range(first, last - first + 1).Where(c => c < skipFrom || c > skipTo).Select(c => (char)c)]);

    /// <summary>Puts the tail of another name behind the current one, as the games do when a Pokémon is renamed.</summary>
    internal static bool PutUnderneath(PKM pk, Span<byte> bytes, string other)
    {
        var current = pk.GetString(bytes);
        var below = new byte[bytes.Length];
        var n = pk.SetString(below, other, other.Length, StringConverterOption.None);
        var above = new byte[bytes.Length];
        var keep = pk.SetString(above, current, current.Length, StringConverterOption.None);
        if (n <= keep)
            return false; // completely hidden by the current name
        below.AsSpan(keep, n - keep).CopyTo(bytes[keep..]);
        return true;
    }
}
