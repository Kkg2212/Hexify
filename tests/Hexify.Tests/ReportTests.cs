using System.Text;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Hexify.Services;
using Hexify.Views;
using PKHeX.Core;
using SkiaSharp;

namespace Hexify.Tests;

[Trait("Suite", "Reports")]
public class ReportTests
{
    private static PK6 Example() => new() { Species = 25, Version = GameVersion.X, Nickname = "Pikachu", PID = 0x12345678, EXP = 1000 };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void QrPayloadRoundTripsWithoutChangingTheOriginal(bool gen7)
    {
        PKM pk = gen7 ? new PK7 { Species = 25, Version = GameVersion.SN, PID = 0x87654321 } : Example();
        var original = pk.Data.ToArray();
        var payload = QrView.Payload(pk);
        Assert.True(pk.Data.SequenceEqual(original));
        var decoded = QRMessageUtil.GetPKM(Encoding.Latin1.GetString(payload), pk.Context);
        Assert.NotNull(decoded);
        Assert.Equal(pk.Species, decoded.Species);
        Assert.Equal(pk.PID, decoded.PID);
        var png = QrView.Png(payload);
        using var stream = new MemoryStream(png);
        var scanned = QrView.Read(stream, pk.Context);
        Assert.NotNull(scanned);
        Assert.Equal(pk.PID, scanned.PID);
        Assert.Equal(pk.Species, scanned.Species);
        using var image = SKBitmap.Decode(png);
        Assert.Equal(image.Width, image.Height);
        Assert.Equal(SKColors.White, image.GetPixel(0, 0));
    }

    [Fact]
    public Task ReportsOpenAndCloseWithKeyboardAccessibleControls() => Ux.Run(async () =>
    {
        var originalLayer = Dialogs.Layer;
        var layer = new Grid();
        var window = Ux.Show(layer, 850, 700);
        Dialogs.Layer = layer;
        try
        {
            await Ux.Settle();
            var pk = Example();
            var check = new LegalityAnalysis(pk);
            var report = LegalityView.ShowReport(check);
            await Ux.Settle();
            var text = layer.GetVisualDescendants().OfType<SelectableTextBlock>().Single();
            Assert.Equal(LegalityView.Notes(check), text.Text);
            Assert.DoesNotContain("Invalid", text.Text);
            Assert.Contains("differ", text.Text);
            layer.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked = true;
            Assert.Equal(check.Report(Loc.Language, true), text.Text);
            Assert.StartsWith(text.Text!, LegalityView.Export(check, text.Text!));
            await Ux.Shot(window, "legality-report", 1);
            Dialogs.CloseTop();
            await report;
            await Ux.Settle(15); // it fades out first

            var qr = QrView.Show(pk);
            await Ux.Shot(window, "qr-export", 1);
            Assert.Single(layer.GetVisualDescendants().OfType<Image>());
            Dialogs.CloseTop();
            await qr;
            Assert.False(Dialogs.AnyOpen);
        }
        finally
        {
            Dialogs.CloseAll();
            Dialogs.Layer = originalLayer;
            window.Close();
        }
    });
}
