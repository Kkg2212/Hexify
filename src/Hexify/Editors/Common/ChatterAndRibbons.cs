using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;

namespace Hexify.Editors.Common;

/// <summary>The sound Chatot learns with Chatter (Generations 4 and 5).</summary>
public sealed class ChatterEditor : SaveEditor
{
    private IChatter Chatter => Sav is SAV5 s5 ? s5.Chatter : ((SAV4)Sav).Chatter;

    public override Control Build()
    {
        bool HasSound() => Chatter.Initialized || Chatter.Recording.ContainsAnyExcept<byte>(0);
        return Page(Ui.Section("Chatot's recording",
            Ui.Txt("Chatot repeats a short sound you record. In battle, a louder recording makes Chatter more likely to confuse.", "muted wrap"),
            F.Row("Recorded", F.Toggle(null, () => Chatter.Initialized, v => Chatter.Initialized = v), tip: "Turn off to go back to Chatot's normal cry"),
            F.Row("Confusion chance", F.Label(() => $"{Chatter.ConfusionChance}%", "strong num")),
            Ui.Wrap(8,
                F.EnabledWhen(Ui.Btn("Play", Play, "play", "small"), HasSound),
                Ui.Btn("Import PCM…", () => Import().Forget(), "file-up", "small"),
                Ui.Btn("Export PCM…", () => Files.SaveBytes("Export recording", "Recording.pcm", "pcm", Chatter.Recording.ToArray()).Forget(), "file-down", "small"),
                Ui.Btn("Export WAV…", () => Files.SaveBytes("Export recording", "Recording.wav", "wav", ToWav(Chatter.Recording)).Forget(), "file-down", "small"))));
    }

    private void Play()
    {
        var path = Path.Combine(Path.GetTempPath(), "hexify-chatter.wav");
        File.WriteAllBytes(path, ToWav(Chatter.Recording));
        Cries.PlayFile(path);
    }

    private async Task Import()
    {
        if (await Files.PickFile("Import recording") is not { } path)
            return;
        var data = await File.ReadAllBytesAsync(path);
        if (data.Length != IChatter.SIZE_PCM)
        {
            await Dialogs.Error("That recording doesn't fit", $"It is {data.Length:N0} bytes; {IChatter.SIZE_PCM:N0} are needed.");
            return;
        }
        Do(() => { data.CopyTo(Chatter.Recording); Chatter.Initialized = true; });
        Dialogs.Toast("Imported the recording", "music");
    }

    /// <summary>Four-bit samples at 2000 Hz, widened to eight bits with a WAV header.</summary>
    public static byte[] ToWav(ReadOnlySpan<byte> pcm)
    {
        var result = new byte[44 + (pcm.Length * 2)];
        void Text(int at, string s) { for (int i = 0; i < 4; i++) result[at + i] = (byte)s[i]; }
        void U32(int at, int v) => System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(at), v);
        void U16(int at, short v) => System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(at), v);
        Text(0, "RIFF"); U32(4, result.Length - 8); Text(8, "WAVE");
        Text(12, "fmt "); U32(16, 16); U16(20, 1); U16(22, 1); U32(24, 2000); U32(28, 2000); U16(32, 1); U16(34, 8);
        Text(36, "data"); U32(40, pcm.Length * 2);
        int o = 44;
        foreach (var b in pcm)
        {
            result[o++] = (byte)((b & 0x0F) << 4);
            result[o++] = (byte)(b & 0xF0);
        }
        return result;
    }
}

/// <summary>Ribbons given out at events, waiting to be put on Pokémon (Generations 3 and 4).</summary>
public sealed class GiftRibbonsEditor : SaveEditor
{
    public override Control Build()
    {
        var block = (IGiftRibbons)Sav;
        int count = block.GiftRibbons.Length;
        var max = count == IGiftRibbons.SIZE_3 ? IGiftRibbons.MAX_3 : IGiftRibbons.MAX_4;
        var rows = Enumerable.Range(0, count).ToList();
        string Name(int i) => GameInfo.Strings.Ribbons.GetName(IGiftRibbons.Index[i].PropertyName);
        void Legal() => Do(() =>
        {
            block.GiftRibbonsClear();
            if (Sav.Generation == 3)
            {
                block.GiftRibbonSet(RibbonIndex.Country, 32);
                block.GiftRibbonSet(RibbonIndex.National, 44);
                block.GiftRibbonSet(RibbonIndex.Earth, 45);
                block.GiftRibbonSet(RibbonIndex.World, 32);
            }
            else
            {
                block.GiftRibbonSet(RibbonIndex.Classic, 64);
                block.GiftRibbonSet(RibbonIndex.Premier, 59);
            }
        });
        return Page(Ui.SectionWith("Gift ribbons", Ui.Hz(6, Ui.Btn("Ones given out in real events", Legal, "award", "small").Id("gift-ribbons-legal"), Ui.Btn("Clear", () => Do(block.GiftRibbonsClear), "x", "small")),
            Ui.Txt("Each number picks the description the ribbon carries. 0 means the ribbon hasn't been received.", "muted wrap"),
            Lists.Table<int>(F, () => rows, double.NaN,
                new("Ribbon", "*", (_, i) => Ui.Hz(8, Ui.Img(Sprites.Sprite.Ribbon(IGiftRibbons.Index[i].PropertyName), 26, 26), Ui.Txt(Name(i)))),
                new("Description", "120", (rf, i) => rf.Num(() => block.GiftRibbons[i], v => block.GiftRibbons[i] = (byte)v, 0, max).Cls("compact").Named(Name(i))))));
    }
}
