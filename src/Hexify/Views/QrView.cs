using System.Text;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Hexify.Controls;
using Hexify.Services;
using PKHeX.Core;
using QRCoder;
using SkiaSharp;
using ZXing;

namespace Hexify.Views;

/// <summary>Generate a portable QR entirely on the device, without sending trainer data to a service.</summary>
public static class QrView
{
    public static async Task Import()
    {
        var sav = Session.Current.Sav;
        if (await Files.PickFile("Open a QR image", Avalonia.Platform.Storage.FilePickerFileTypes.ImageAll) is not { } file)
            return;
        PKM? entity;
        try
        {
            entity = await Task.Run(() =>
            {
                using var stream = File.OpenRead(file);
                return Read(stream, sav.Context);
            });
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            await Dialogs.Error("Couldn't read the QR image", ex.Message);
            return;
        }
        if (entity is null)
            await Dialogs.Alert("No Pokémon found", "Choose a clear image of a Pokémon QR code with its white border visible.");
        else if (sav == Session.Current.Sav)
            await Files.OpenPokemon(entity);
    }

    internal static PKM? Read(Stream stream, EntityContext context)
    {
        using var codec = SKCodec.Create(stream);
        if (codec is null)
            return null;
        var info = codec.Info;
        if ((long)info.Width * info.Height > 16_777_216)
            throw new InvalidDataException("Crop the image around the QR code before importing it.");
        using var bitmap = SKBitmap.Decode(codec, new SKImageInfo(info.Width, info.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (bitmap is null)
            return null;
        var reader = new BarcodeReaderGeneric
        {
            Options = { PossibleFormats = [BarcodeFormat.QR_CODE], CharacterSet = "ISO-8859-1", TryHarder = true },
        };
        var result = reader.Decode(bitmap.Bytes, bitmap.Width, bitmap.Height, RGBLuminanceSource.BitmapFormat.BGRA32);
        if (result is null)
            return null;
        // Interpret the payload locally. Never follow a URL embedded in a QR code.
        var type = result.Text.StartsWith("POKE", StringComparison.Ordinal) ? EntityContext.Gen7 : context;
        var pk = QRMessageUtil.GetPKM(result.Text, type);
        return pk is { Valid: true, Species: > 0 } && pk.Species <= pk.MaxSpeciesID ? pk : null;
    }

    internal static byte[] Payload(PKM entity)
    {
        var pk = entity.Clone();
        if (pk is PK7 gen7)
            return QR7.GenerateQRData(gen7);

        // Use the engine's offline Base64 format, including for Gen 6. This is data, not a URL.
        var bytes = new byte[pk.SIZE_STORED];
        pk.WriteEncryptedDataStored(bytes);
        return Encoding.ASCII.GetBytes(QRMessageUtil.GetMessageBase64(bytes, "null/#"));
    }

    internal static byte[] Png(byte[] payload)
    {
        using var data = QRCodeGenerator.GenerateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        using var code = new PngByteQRCode(data);
        return code.GetGraphic(8, drawQuietZones: true);
    }

    public static async Task Show(PKM pk)
    {
        if (pk.Species == 0 || pk.Species >= GameInfo.Strings.Species.Count)
        {
            await Dialogs.Alert("QR code unavailable", "Choose a Pokémon with a recognized species.");
            return;
        }
        var png = Png(Payload(pk));
        using var stream = new MemoryStream(png);
        using var bitmap = new Bitmap(stream);
        var size = bitmap.PixelSize.Width / 8 * 3;
        var image = Ui.Img(bitmap, size, size).Center().Named("Pokémon QR code");
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
        var body = Ui.Scroll(Ui.V(10, image, Ui.Txt(string.Join(Environment.NewLine, pk.GetQRLines()), "small wrap"),
            Ui.Txt("This code includes the original trainer’s details.", "muted small wrap")));
        var save = Ui.Btn("Save PNG", () => Files.SaveBytes("Save QR code", $"{pk.FileName}.png", "png", png).Forget(), "file-down");
        await Dialogs.Sheet("Pokémon QR code", body, 500, "qr-code", save);
    }
}
