using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using Hexify.Theme;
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
        var portrait = new SpriteView(null, 116, 94) { Zoom = 1.9 };
        var art = new Border
        {
            CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Width = 128, Height = 108, Child = new Panel { Children = { portrait, f.When(Ui.Ico("plus", 32).Center().Mid().Res(Icon.ForegroundProperty, "AccentText"), () => ed.Pk.Species == 0) } }, Cursor = new Cursor(StandardCursorType.Hand),
        }.Res(Border.BorderBrushProperty, "Outline");
        string? shown = null;
        f.Track(art, b =>
        {
            var next = ed.Pk.Species == 0 ? null : SpriteArt.Of(Sprite.KeyOf(ed.Pk), 5);
            var key = ed.Pk.Species == 0 ? "" : $"{Sprite.KeyOf(ed.Pk)}";
            if (shown is null || key == shown) { shown = key; Paint(b, next); return; }
            shown = key;
            // One Pokémon makes room for the next.
            Motion.Swap(b, MotionPart.Slots, () => Paint(b, next), 0, 0, 140);
            Motion.Enter(portrait, MotionPart.Slots, 0, 4, 200);
        });
        void Paint(Border b, SpriteArt? next)
        {
            portrait.Art = next;
            // A soft tint of the Pokémon's types gives the portrait depth without another colour in the interface.
            var pi = ed.Pk.PersonalInfo;
            var (a, z) = (GameColors.Type(pi.Type1), GameColors.Type(pi.Type2));
            b.Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(0x3C, a.R, a.G, a.B), 0), new GradientStop(Color.FromArgb(0x3C, z.R, z.G, z.B), 1) },
            };
        }
        art.Tip("Drag to a slot or to your desktop");
        DragOut(art, ed);

        var name = f.Label(() => ed.Pk.Species == 0 ? Loc.Text("Add Pokémon") : ed.Pk.IsNicknamed || ed.Pk.IsEgg ? ed.Pk.Nickname : str.Species[ed.Pk.Species], "h2").Also(t => { t.FontSize = 21; t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxWidth = 204; });
        var gender = f.Track(new ContentControl(), c => c.Content = ed.Pk.Species == 0 || ed.Pk.Format == 1 ? null : PreviewCard.GenderMark(ed.Pk.Gender, 17));
        var shiny = f.Track(Ui.Ico("sparkles", 16), i => { Motion.Show(i, ed.Pk.Species != 0 && ed.Pk.IsShiny); i.Foreground = Brushes.Goldenrod; }).Tip(Loc.Text("Shiny"));
        var origin = f.Track(Ui.Img(null, 18, 18), i => { i.Source = ed.Pk.Species != 0 && ed.Pk.Format >= 6 ? Sprite.Themed(Sprite.OriginMarkName(ed.Pk)) : null; i.IsVisible = i.Source is not null; });
        var sub = f.Label(() =>
        {
            var pk = ed.Pk;
            if (pk.Species == 0)
                return ed.Target is { } t ? $"Empty slot  ·  {S.Describe(t)}" : "Pick a species to begin";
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
        var ball = f.Track(Ui.Img(null, 20, 20), i => { i.IsVisible = ed.Pk.Species != 0 && ed.Pk.Format >= 3; i.Source = Sprite.Ball(ed.Pk.Ball); });

        var legal = f.Track(new Button { Padding = new Thickness(0), MinHeight = 24, HorizontalAlignment = HorizontalAlignment.Left }.Cls("ghost").Id("legality-badge"), b =>
        {
            b.IsVisible = !Session.HaX && ed.Pk.Species != 0;
            if (ed.Legality is not { } la)
                return;
            b.Content = LegalityView.Badge(la);
            b.Named("View encounter notes");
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

    /// <summary>Says why the fields are off, and how to get an editable copy.</summary>
    public static Control BuildReadOnlyNote(EntityEditor ed) => ed.F.When(new Border
    {
        Margin = new Thickness(14, 0, 14, 8), Padding = new Thickness(11, 8),
        Child = Ui.Row("Auto,*", 9, Ui.Ico("lock", 14).Res(Icon.ForegroundProperty, "Muted"), Ui.Txt("View only: the game manages this slot. To edit this Pokémon, copy it and paste it into a box.", "muted small wrap")),
    }.Cls("inset").Id("entity-readonly"), () => ed.IsReadOnly);

    public static Control BuildFooter(EntityEditor ed)
    {
        var f = ed.F;
        var apply = Ui.Btn(Loc.Text("Apply"), () => ed.Apply().Forget(), "check", "primary").Id("entity-apply").Stretch();
        var copy = Ui.Btn(Loc.Text("Copy"), () => SlotActions.Copy(ed.PreparePKM()), "copy", "ghost").Id("entity-copy").Stretch();
        var paste = Ui.Btn(Loc.Text("Paste"), () => { if (ed.Target is { } t) SlotActions.Paste(t).Forget(); }, "clipboard-paste", "ghost").Id("entity-paste").Stretch();
        var remove = Ui.Btn(Loc.Text("Remove"), () => { if (ed.Target is { } t) SlotActions.Delete(t).Forget(); }, "trash-2", "ghost danger").Id("entity-remove").Stretch();
        var save = Ui.Btn(Loc.Text("Apply & save"), async () =>
        {
            var sav = S.Sav;
            if (await ed.Apply() && ReferenceEquals(sav, S.Sav))
                await Files.Save();
        }, "save").Id("entity-apply-save").Tip("Apply this edit and save all changes to the file");
        void Update()
        {
            bool write = ed.Target?.CanWriteTo(S.Sav) == true;
            bool changed = ed.HasUnappliedChanges;
            copy.IsEnabled = ed.EditsComplete;
            paste.IsEnabled = write && SlotActions.CanPaste;
            paste.Tip(SlotActions.CopiedName is { } copied
                ? $"Paste {copied} here" + (ed.IsNew && !changed ? "" : " (asks before replacing)")
                : "Copy a Pokémon first");
            remove.IsEnabled = write && !ed.IsNew;
            apply.IsEnabled = write && ed.EditsComplete && changed;
            Motion.Show(save, S.HasRealSave && apply.IsEnabled);
            var where = ed.Target switch
            {
                null => Loc.Text("Select an empty slot"),
                SlotInfoParty p => $"{Loc.Text("Party")} · {p.Slot + 1}",
                var target => S.Describe(target),
            };
            var action = !write ? ed.Target is null ? "" : "Read-only  ·  " : ed.IsNew ? "Add to " : changed ? "Apply to " : "In ";
            var label = action + where;
            if (Loc.UiLanguage != "en" && ed.Target is not null)
            {
                var verb = !write ? "Read-only" : ed.IsNew ? "Add" : changed ? "Apply" : null;
                label = verb is null ? where : $"{Loc.Text(verb)} · {where}";
            }
            apply.Content = Ui.Hz(7, Ui.Ico(ed.IsReadOnly ? "lock" : ed.IsNew ? "plus" : changed ? "check" : "circle-check", 16), Ui.Txt(label).MaxW(save.IsVisible ? 194 : 310).Also(t => t.TextTrimming = TextTrimming.CharacterEllipsis));
            apply.Named(label);
            apply.Classes.Set("primary", write && changed);
        }
        f.Track(apply, _ => Update());
        apply.AttachedToVisualTree += (_, _) => { SlotActions.ClipboardChanged += Update; Update(); };
        apply.DetachedFromVisualTree += (_, _) => SlotActions.ClipboardChanged -= Update;

        var more = Ui.MenuBtn(null, "ellipsis", () =>
        [
            Ui.Item("Import Showdown set", () => Files.ImportShowdown().Forget(), "clipboard-paste"),
            Ui.Item("Copy as Showdown set", () => Files.CopyShowdown([ed.PreparePKM()]).Forget(), "clipboard-copy"),
            Ui.Sep(),
            Ui.Item("Save as file…", () => Files.SavePokemon(ed.PreparePKM()).Forget(), "file-down"),
            Ui.Item("Show QR code", () => QrView.Show(ed.PreparePKM()).Forget(), "qr-code"),
            Ui.Item("Read QR code…", () => QrView.Import().Forget(), "scan-line"),
            Ui.Sep(),
            Ui.Item("Fill this box with copies", () => CloneToBox(ed).Forget(), "copy", enabled: S.Sav.HasBox),
            Ui.Item("Undo edits", ed.ReloadTarget, "rotate-ccw", enabled: ed.Target is not null && !ed.IsReadOnly),
            Ui.Item("Start from scratch", () => ed.Replace(Template()), "file-plus"),
        ], "", "More actions").Id("entity-more");
        return new Border
        {
            Padding = new Thickness(14, 10), BorderThickness = new Thickness(0, 1, 0, 0), Child = Ui.V(6, Ui.Row("*,*,*,Auto", 4, copy, paste, remove, more), Ui.Row("*,Auto", 0, apply, save.Pad(6, 0, 0, 0))),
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
        if (S.Sav.IsAnySlotLockedInBox(box, box))
        {
            await Dialogs.Alert("This box contains locked slots.");
            return;
        }
        if (!await Dialogs.Confirm($"Fill {S.BoxName(box)} with copies?", "Every slot in the box is replaced with this Pokémon.", "Fill box", danger: true))
            return;
        var pk = ed.PreparePKM();
        var changed = S.Edit($"Fill {S.BoxName(box)}", () => S.Sav.SetBoxData([.. Enumerable.Repeat(pk, S.Sav.BoxSlotCount)], box));
        Dialogs.Toast(changed ? $"Filled {S.BoxName(box)}" : "The box already holds these copies", changed ? "copy" : "info", changed ? "Undo" : null, S.History.UndoCurrent());
    }
}
