using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views.Entity;

/// <summary>Top of the editor (portrait, name, legality) and the bar with Apply.</summary>
public static class EntityHeader
{
    private static Session S => Session.Current;

    public static Control Build(EntityEditor ed)
    {
        var f = ed.F;
        var str = GameInfo.Strings;
        var portrait = f.Track(new SpriteView(null, 132, 108) { Zoom = 1.9 }, v => v.Art = SpriteArt.Of(ed.Pk, 5));
        var art = new Border
        {
            CornerRadius = new CornerRadius(12), Width = 148, Height = 124, Child = portrait, Cursor = new Cursor(StandardCursorType.Hand),
        };
        f.Track(art, b =>
        {
            // A soft tint of the Pokémon's types gives the portrait depth without another colour in the interface.
            var pi = ed.Pk.PersonalInfo;
            var (a, z) = (GameColors.Type(pi.Type1), GameColors.Type(pi.Type2));
            b.Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(0x3C, a.R, a.G, a.B), 0), new GradientStop(Color.FromArgb(0x3C, z.R, z.G, z.B), 1) },
            };
        });
        art.Tip("Drag to a slot or to your desktop");
        DragOut(art, ed);

        var name = f.Label(() => ed.Pk.Species == 0 ? "No Pokémon" : ed.Pk.IsNicknamed || ed.Pk.IsEgg ? ed.Pk.Nickname : str.Species[ed.Pk.Species], "h2").Also(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxWidth = 190; });
        var gender = f.Track(new ContentControl(), c => c.Content = ed.Pk.Format == 1 ? null : PreviewCard.GenderMark(ed.Pk.Gender, 17));
        var shiny = f.Track(Ui.Ico("sparkles", 16), i => { i.IsVisible = ed.Pk.IsShiny; i.Foreground = Brushes.Goldenrod; }).Tip("Shiny");
        var origin = f.Track(Ui.Img(null, 18, 18), i => { i.Source = ed.Pk.Format >= 6 ? Sprite.Themed(Sprite.OriginMarkName(ed.Pk)) : null; i.IsVisible = i.Source is not null; });
        var sub = f.Label(() =>
        {
            var pk = ed.Pk;
            if (pk.Species == 0)
                return "Pick a species to begin";
            var species = str.Species[pk.Species];
            var form = FormName(pk);
            return pk.IsEgg ? $"{species} egg" : $"{(pk.IsNicknamed ? species + " · " : "")}{(form.Length == 0 ? "" : form + " · ")}Level {pk.CurrentLevel}";
        }, "muted");
        var types = f.Track(Ui.Hz(5), p =>
        {
            p.Children.Clear();
            if (ed.Pk.Species == 0)
                return;
            var pi = ed.Pk.PersonalInfo;
            p.Children.Add(Ui.Img(Sprite.TypeWide(pi.Type1, ed.Pk.Format), 70, 14));
            if (pi.Type2 != pi.Type1)
                p.Children.Add(Ui.Img(Sprite.TypeWide(pi.Type2, ed.Pk.Format), 70, 14));
        });
        var ball = f.Track(Ui.Img(null, 20, 20), i => { i.IsVisible = ed.Pk.Format >= 3; i.Source = Sprite.Ball(ed.Pk.Ball); });

        var legal = f.Track(new Button { Padding = new Thickness(0), MinHeight = 24, HorizontalAlignment = HorizontalAlignment.Left }.Cls("ghost").Id("legality-badge"), b =>
        {
            b.IsVisible = !Session.HaX && ed.Pk.Species != 0;
            if (ed.Legality is not { } la)
                return;
            var problems = LegalityView.CountProblems(la);
            b.Content = la.Valid ? Ui.Chip("Legal", "ok", "shield-check") : Ui.Chip(problems <= 1 ? "1 problem" : $"{problems} problems", "bad", "shield-alert");
            b.Named(la.Valid ? "Legal" : $"{problems} legality problems");
        });
        legal.Click += (_, _) => ed.SelectTab("legality");

        var info = Ui.V(7, Ui.Hz(6, name, gender, shiny, origin), sub, Ui.Hz(8, ball, types), legal).Mid();
        return Ui.Row("Auto,*", 14, art, info).Pad(16, 14, 16, 12);
    }

    public static string FormName(PKM pk)
    {
        if (!FormInfo.HasFormSelection(pk.PersonalInfo, pk.Species, pk.Format))
            return "";
        var s = GameInfo.Strings;
        var forms = FormConverter.GetFormList(pk.Species, s.types, s.forms, GameInfo.GenderSymbolUnicode, pk.Context);
        return pk.Form < forms.Length && forms.Length > 1 ? forms[pk.Form] : "";
    }

    private static void DragOut(Control art, EntityEditor ed)
    {
        PointerPressedEventArgs? press = null;
        Point at = default;
        art.PointerPressed += (_, e) => { press = e; at = e.GetPosition(art); };
        art.PointerReleased += (_, _) => press = null;
        art.PointerMoved += async (_, e) =>
        {
            if (press is not { } p)
                return;
            var d = e.GetPosition(art) - at;
            if (Math.Abs(d.X) < 6 && Math.Abs(d.Y) < 6 || ed.Pk.Species == 0)
                return;
            press = null;
            try
            {
                if (TopLevel.GetTopLevel(art)?.StorageProvider is { } storage && await storage.TryGetFileFromPathAsync(new Uri(SlotActions.ExportTemp(ed.PreparePKM()))) is { } file)
                {
                    var data = new DataTransfer();
                    data.Add(DataTransferItem.CreateFile(file));
                    await DragDrop.DoDragDropAsync(p, data, DragDropEffects.Copy);
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException) { Dialogs.Toast($"Drag failed: {ex.Message}", "triangle-alert", bad: true); }
        };
    }

    public static Control BuildFooter(EntityEditor ed)
    {
        var f = ed.F;
        var apply = Ui.Btn("Apply", () => _ = ed.Apply(), "check", "primary").Id("entity-apply");
        apply.HorizontalAlignment = HorizontalAlignment.Stretch;
        void Update()
        {
            var changed = ed.HasUnappliedChanges;
            apply.IsEnabled = ed.Target is not null && ed.Pk.Species != 0 && ed.EditsComplete;
            var where = ed.Target is null ? "Select a slot to apply" : changed ? $"Apply to {S.Describe(ed.Target)}" : $"In {S.Describe(ed.Target)}";
            apply.Content = Ui.Hz(7, Ui.Ico(ed.Target is null ? "mouse-pointer-click" : changed ? "check" : "circle-check", 15), Ui.Txt(where));
            apply.Classes.Set("primary", ed.Target is not null && changed);
        }
        f.Track(apply, _ => Update());

        var more = Ui.MenuBtn(null, "ellipsis", () =>
        [
            Ui.Item("Import Showdown set", () => _ = Files.ImportShowdown(), "clipboard-paste"),
            Ui.Item("Copy as Showdown set", () => _ = Files.CopyShowdown([ed.PreparePKM()]), "clipboard-copy"),
            Ui.Sep(),
            Ui.Item("Save as file…", () => _ = Files.SavePokemon(ed.PreparePKM()), "file-down"),
            Ui.Item("Show QR code", () => _ = QrView.Show(ed.PreparePKM()), "qr-code"),
            Ui.Item("Read QR code…", () => _ = QrView.Import(), "scan-line"),
            Ui.Sep(),
            Ui.Item("Fill this box with copies", () => _ = CloneToBox(ed), "copy", enabled: S.Sav.HasBox),
            Ui.Item("Undo edits", () => { if (ed.Target is { } t) ed.Replace(t.Read(S.Sav)); }, "rotate-ccw", enabled: ed.Target is not null),
            Ui.Item("Start from scratch", () => ed.Replace(Template()), "file-plus"),
        ], "", "More actions").Id("entity-more");
        return new Border
        {
            Padding = new Thickness(14, 10), BorderThickness = new Thickness(0, 1, 0, 0), Child = Ui.Row("*,Auto", 8, apply, more),
        }.Res(Border.BorderBrushProperty, "Line").Res(Border.BackgroundProperty, "Surface");
    }

    private static PKM Template()
    {
        var pk = S.Sav.BlankPKM;
        EntityTemplates.TemplateFields(pk, S.Sav);
        return pk;
    }

    private static async Task CloneToBox(EntityEditor ed)
    {
        if (!ed.EditsComplete)
            return;
        var box = S.Sav.CurrentBox;
        if (!await Dialogs.Confirm($"Fill {S.BoxName(box)} with copies?", "Every slot in the box is replaced with this Pokémon.", "Fill box", danger: true))
            return;
        var pk = ed.PreparePKM();
        S.Edit($"Fill {S.BoxName(box)}", () => S.Sav.SetBoxData([.. Enumerable.Repeat(pk, S.Sav.BoxSlotCount)], box));
        Dialogs.Toast($"Filled {S.BoxName(box)}", "copy", "Undo", S.History.Undo);
    }
}
