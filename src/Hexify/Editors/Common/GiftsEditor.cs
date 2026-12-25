using Avalonia.Controls;
using Avalonia.Input;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using Hexify.Views;
using PKHeX.Core;

namespace Hexify.Editors.Common;

/// <summary>Wonder Cards stored in the save, and which cards were already received.</summary>
public sealed class GiftsEditor : SaveEditor
{
    private const int LockCapsule = 11;
    private DataMysteryGift[] _album = [];
    private DataMysteryGift? _view;
    private static int _selected;

    private IMysteryGiftStorage Cards => ((IMysteryGiftStorageProvider)Sav).MysteryGiftStorage;

    private DataMysteryGift[] Load()
    {
        // Generation 5 decrypts its album in place while reading, so read from a copy and leave the open save alone.
        var copy = SaveSnapshot.Copy(Sav);
        var cards = ((IMysteryGiftStorageProvider)copy).MysteryGiftStorage;
        var list = Enumerable.Range(0, cards.GiftCountMax).Select(cards.GetMysteryGift).ToList();
        if (copy is SAV4HGSS hgss)
            list.Add(hgss.LockCapsuleSlot);
        return [.. list];
    }

    private HashSet<int> Received()
    {
        var copy = SaveSnapshot.Copy(Sav);
        return ((IMysteryGiftStorageProvider)copy).MysteryGiftStorage is IMysteryGiftFlags f ? [.. Enumerable.Range(1, f.MysteryGiftReceivedFlagMax - 1).Where(f.GetMysteryGiftReceivedFlag)] : [];
    }

    private void Store()
    {
        var cards = Cards;
        if (cards is MysteryBlock4 four)
        {
            four.IsDeliveryManActive = _album.Any(g => !g.IsEmpty);
            MysteryBlock4.UpdateSlotPGT(_album, Sav is SAV4HGSS);
            if (Sav is SAV4HGSS hgss)
                hgss.LockCapsuleSlot = (PCD)_album[^1];
        }
        for (int i = 0; i < cards.GiftCountMax; i++)
            cards.SetMysteryGift(i, _album[i]);
        (cards as MysteryBlock5)?.EndAccess();
    }

    /// <summary>
    /// Sets single flags. Never clears them all to write them back: around the flags the game keeps other things, and
    /// PKHeX's clear for Let's Go wipes the received gifts instead of the flags.
    /// </summary>
    private void SetReceived(bool value, params IEnumerable<int> ids)
    {
        var cards = Cards;
        if (cards is not IMysteryGiftFlags f)
            return;
        foreach (var i in ids.Where(i => i > 0 && i < f.MysteryGiftReceivedFlagMax))
            f.SetMysteryGiftReceivedFlag(i, value);
        (cards as MysteryBlock5)?.EndAccess();
    }

    public override IEnumerable<Control> Actions =>
    [
        Ui.Btn("Add from database", () => Files.GoTo("giftdb"), "gift", "small"),
        Ui.Btn("Import card…", () => Import().Forget(), "file-up", "small").Id("gift-import"),
    ];

    public override Control Build()
    {
        _album = Load();
        _selected = Math.Clamp(_selected, 0, _album.Length - 1);
        _view = _album[_selected];

        var tiles = Ui.Wrap(8);
        for (int i = 0; i < _album.Length; i++)
        {
            var n = i;
            var img = F.Pic(() => _album[n].IsEmpty ? null : Sprite.Gift(_album[n]), 72, 60);
            F.Track(img, x => x.Opacity = !_album[n].IsEmpty && _album[n] is not WR7 && _album[n].GiftUsed ? 0.35 : 1);
            var b = new Button { Content = Ui.V(2, img, Ui.Txt(Sav is SAV4HGSS && n == LockCapsule ? "Lock Capsule" : $"{n + 1}", "faint caption").Center()), Width = 92, Height = 92, Padding = new Avalonia.Thickness(2) }.Named($"Card {n + 1}").Id($"gift-{n}");
            F.Track(b, x => x.Classes.Set("on", _selected == n));
            b.Click += (_, _) => { _selected = n; _view = _album[n]; F.Refresh(); };
            b.PointerPressed += (_, e) => { if (e.GetCurrentPoint(b).Properties.IsRightButtonPressed) Menu(b, n); };
            DragDrop.SetAllowDrop(b, true);
            DragDrop.AddDropHandler(b, async (_, e) => { e.Handled = true; if (Files.LocalPaths(e.DataTransfer.TryGetFiles()) is { Count: > 0 } p) await Import(p[0], n); });
            tiles.Children.Add(b);
        }

        var detail = F.Track(new ContentControl { HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch }, c => c.Content = Detail());
        var left = Ui.V(16, Ui.Section("Cards in this save", Ui.MenuBtn(null, "ellipsis", AllMenu, "ghost small", "All cards"), tiles), ReceivedCard());
        return Ui.Scroll(Ui.Cols(2, 16, left, detail).Pad(24, 8, 24, 32));
    }

    private Control Detail()
    {
        if (_view is not { IsEmpty: false } g)
            return Ui.Section("Card", Ui.Txt("This slot is empty. Import a card, drop a file here, or pick one from the Mystery Gift database.", "muted wrap"));
        var lines = string.Join('\n', Privacy.Describe(g));
        var buttons = Ui.Wrap(6,
            g.IsEntity ? Ui.Btn("Open Pokémon", () => Files.OpenPokemon(g.ConvertToPKM(Sav)).Forget(), "pencil", "small") : null,
            Ui.Btn("Save as file…", () => Files.SaveBytes("Save card", g.FileName, g.Extension.TrimStart('.'), g.Write().ToArray()).Forget(), "file-down", "small"),
            Ui.Btn("QR code", () => GiftQr.Show(g).Forget(), "qr-code", "small"),
            Ui.Btn("Remove", () => Remove(_selected), "trash-2", "small danger"));
        Control? used = g is WR7 ? null : Ui.Hz(8, Ui.Txt("Already collected", "muted"), Toggle(g));
        return Ui.Section(g.CardHeader, Ui.Hz(14, Ui.Img(Sprite.Gift(g), 108, 90), used), new SelectableTextBlock { Text = lines, TextWrapping = Avalonia.Media.TextWrapping.Wrap, LineHeight = 20 }, buttons);
    }

    private Switch Toggle(DataMysteryGift g)
    {
        var s = new Switch { IsChecked = g.GiftUsed }.Named("Already collected");
        s.IsCheckedChanged += (_, _) => Do(() => { g.GiftUsed = s.IsChecked == true; Store(); });
        return s;
    }

    private Control? ReceivedCard()
    {
        if (Cards is not IMysteryGiftFlags flags)
            return null;
        // Read again on every refresh: adding a card marks its number too.
        var text = F.Label(() => Received() is { Count: > 0 } ids ? string.Join(", ", ids.Order().Select(i => i.ToString("0000"))) : "None", "muted wrap num").Id("gift-received");
        var box = new NumberBox { Min = 1, Max = flags.MysteryGiftReceivedFlagMax - 1, Value = 1, Width = 80 }.Named("Card number");
        return Ui.Section("Received card numbers", Ui.Txt("The game refuses a card whose number is listed here", "faint small wrap"), text, Ui.Hz(6, box,
            Ui.Btn("Add", () => Do(() => SetReceived(true, (int)box.Value)), null, "small").Id("gift-received-add"),
            Ui.Btn("Remove", () => Do(() => SetReceived(false, (int)box.Value)), null, "small").Id("gift-received-remove"),
            Ui.Btn("Clear all", () => Do(() => SetReceived(false, Received())), null, "small")));
    }

    private void Menu(Control at, int n) => Ui.OpenMenu(at,
    [
        Ui.Item("Import card here…", async () => { if (await Files.PickFile("Import a card") is { } p) await Import(p, n); }, "file-up"),
        Ui.Item("Remove", () => Remove(n), "trash-2", enabled: !_album[n].IsEmpty),
    ], PlacementMode.Pointer);

    private IEnumerable<Control> AllMenu() =>
    [
        Ui.Item("Mark every card as not collected", () => Do(() => { foreach (var g in _album) g.GiftUsed = false; Store(); }), "gift"),
        Ui.Item("Mark every card as collected", () => Do(() => { foreach (var g in _album) g.GiftUsed = true; Store(); }), "check"),
    ];

    /// <summary>Removes a card and closes the gap, as the game does.</summary>
    private void Remove(int index) => Do(() =>
    {
        _album[index].Clear();
        for (int i = index; i < _album.Length - 1 && !_album[i + 1].IsEmpty && _album[i + 1].Type == _album[i].Type; i++)
            (_album[i], _album[i + 1]) = (_album[i + 1], _album[i]);
        Store();
        _view = _album[_selected];
    });

    private async Task Import(string? path = null, int? slot = null)
    {
        path ??= await Files.PickFile("Import a Mystery Gift");
        if (path is null)
            return;
        if (MysteryGift.GetMysteryGift(await File.ReadAllBytesAsync(path), Path.GetExtension(path)) is not { } gift)
        {
            await Dialogs.Error("That isn't a Mystery Gift", path);
            return;
        }
        await Place(gift, slot ?? _selected);
    }

    /// <summary>Adds a card from outside this page, as one undo step.</summary>
    public static Task<bool> AddToSave(DataMysteryGift gift)
    {
        var editor = new GiftsEditor();
        editor._album = editor.Load();
        return editor.Place(gift, null);
    }

    /// <summary>Checks and stores a gift. Follows PKHeX's slot rules, including Generation 4's separate card kinds.</summary>
    private async Task<bool> Place(DataMysteryGift gift, int? requested)
    {
        if (!gift.IsCardCompatible(Sav, out var message))
        {
            await Dialogs.Error("This save can't hold that card", message);
            return false;
        }
        bool capsule = gift is PCD { IsLockCapsule: true } && Sav is SAV4HGSS;
        bool Fits(int i) => (Sav is SAV4HGSS && i == LockCapsule) == capsule &&
            (_album[i].Type == gift.Type || gift is PCD { CanConvertToPGT: true } && _album[i] is PGT);
        int empty = Enumerable.Range(0, _album.Length).FirstOrDefault(i => _album[i].IsEmpty && Fits(i), -1);
        int index = requested ?? empty;
        // HG/SS has a single Lock Capsule slot; a second capsule can only replace it (with confirmation below).
        if (capsule) index = LockCapsule;
        if (index < 0)
        {
            await Dialogs.Alert("No free card slot", "Remove a compatible card in Mystery Gifts before adding another.");
            return false;
        }
        if (empty >= 0 && (empty < index || !Fits(index))) index = empty;
        var other = _album[index];
        if (gift is PCD { CanConvertToPGT: true } pcd && other is PGT)
            gift = pcd.Gift;
        else if (gift.Type != other.Type || gift is PCD p && p.IsLockCapsule != (index == LockCapsule))
        {
            await Dialogs.Error("That slot holds a different kind of card", $"{gift.Type} ≠ {other.Type}");
            return false;
        }
        if (!other.IsEmpty && !await Dialogs.Confirm("Replace this card?", $"Card {index + 1} already contains {other.CardTitle}.", "Replace", danger: true))
            return false;
        if (!ReferenceEquals(Sav, S.Sav)) return false;
        void SaveCard()
        {
            _album[index] = gift.Clone();
            Store();
            SetReceived(true, gift.CardID);
            _selected = index;
            _view = _album[index];
        }
        if (requested.HasValue) Do(SaveCard);
        else S.Edit($"Add {gift.CardTitle}", SaveCard);
        Dialogs.Toast($"Added {gift.CardTitle}", "gift");
        return true;
    }
}

/// <summary>QR code for a Wonder Card.</summary>
public static class GiftQr
{
    public static async Task Show(DataMysteryGift g)
    {
        using var data = QRCoder.QRCodeGenerator.GenerateQrCode(QRMessageUtil.GetMessage(g), QRCoder.QRCodeGenerator.ECCLevel.Q);
        using var code = new QRCoder.PngByteQRCode(data);
        var png = code.GetGraphic(6, true);
        using var stream = new MemoryStream(png);
        var bmp = new Avalonia.Media.Imaging.Bitmap(stream);
        var size = Math.Min(360, bmp.PixelSize.Width / 2.0);
        var img = Ui.Img(bmp, size, size).Center().Named("QR code");
        Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(img, Avalonia.Media.Imaging.BitmapInterpolationMode.None);
        await Dialogs.Sheet("Mystery Gift QR code", Ui.V(12, img, Ui.Txt(g.CardTitle, "center muted").Center()), 460, "qr-code", Ui.Btn("Save PNG", () => Files.SaveBytes("Save QR code", $"{g.CardTitle}.png", "png", png).Forget(), "file-down"));
    }
}
