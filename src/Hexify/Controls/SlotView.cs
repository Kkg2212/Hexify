using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Controls;

/// <summary>One Pokémon slot. Paints itself so hundreds can be shown at once.</summary>
public sealed class SlotView : Control
{
    public ISlotInfo? Slot { get; private set; }
    public PKM? Entity { get; private set; }
    /// <summary>Extra text under the sprite, e.g. "Daycare 1".</summary>
    public string? Caption { get; set; }
    public bool OnWallpaper { get; init; }
    public bool Compact { get; init; }
    public bool ReadOnly { get; init; }

    private SpriteArt? _sprite;
    private bool? _legal;
    private bool _dim;
    private StorageSlotSource _flags;
    private bool _selected, _hover, _drop;
    private Color? _encounterTint;

    public bool IsEmpty => Entity is null or { Species: 0 };
    public bool IsBroken => Entity is { Species: not 0 } pk && (!pk.Valid || pk.Species >= GameInfo.Strings.Species.Count);

    public bool IsSelected { get => _selected; set => SetState(ref _selected, value); }
    public bool IsDropTarget { get => _drop; set => SetState(ref _drop, value); }

    private void SetState<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        InvalidateVisual();
    }

    public SlotView()
    {
        Focusable = true;
        FocusAdorner = null;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public void Load(ISlotInfo slot, SaveFile sav)
    {
        Slot = slot;
        LoadEntity(slot.Read(sav), sav);
        _flags = slot is SlotInfoBox b ? sav.GetBoxSlotFlags(b.Box, b.Slot) : 0;
        AutomationProperties.SetName(this, Describe());
    }

    public void LoadEntity(PKM pk, SaveFile sav)
    {
        Entity = pk;
        _legal = null;
        _encounterTint = null;
        // Slots draw their own scalable badge. Keep the shiny palette on the underlying sprite.
        _sprite = IsEmpty || IsBroken ? null : SpriteArt.Of(pk, Compact ? 2 : 3);
        _dim = _sprite is not null && Session.Current.Filter is { } f && !f(pk);
        InvalidateVisual();
    }

    private string Describe()
    {
        var where = Slot is null ? "" : Session.Current.Describe(Slot);
        if (Entity is not { Species: not 0 } pk)
            return !ReadOnly && Slot?.CanWriteTo(Session.Current.Sav) == true ? $"{where}, empty, add Pokémon" : $"{where}, empty";
        if (IsBroken)
            return $"{where}, damaged Pokémon data";
        return $"{where}, {GameInfo.Strings.Species[pk.Species]}, level {pk.CurrentLevel}";
    }

    /// <summary>Checks legality off the UI thread. Call <see cref="ApplyLegality"/> with the result.</summary>
    public (bool Legal, Color? Tint) Analyze(SaveFile sav)
    {
        var pk = Entity!;
        var type = Slot?.Type ?? StorageSlotType.None;
        var la = pk.GetType() == sav.PKMType ? new LegalityAnalysis(pk, sav.Personal, type) : new LegalityAnalysis(pk, pk.PersonalInfo, type);
        return (la.Valid, GameColors.Encounter(la.EncounterOriginal));
    }

    public void ApplyLegality(PKM analysed, bool legal, Color? tint)
    {
        if (!ReferenceEquals(analysed, Entity))
            return; // the slot changed meanwhile
        _encounterTint = tint;
        _legal = legal;
        InvalidateVisual();
    }

    protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); SetState(ref _hover, true); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); SetState(ref _hover, false); }
    protected override void OnGotFocus(FocusChangedEventArgs e) { base.OnGotFocus(e); InvalidateVisual(); }
    protected override void OnLostFocus(FocusChangedEventArgs e) { base.OnLostFocus(e); InvalidateVisual(); }

    private IBrush Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Transparent;

    private static readonly IBrush Gold = new ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x33));
    private static readonly IBrush Ink = new ImmutableSolidColorBrush(Color.FromArgb(0xB0, 0x10, 0x12, 0x18));
    private static readonly IBrush White = Brushes.White;
    private static readonly IBrush Amber = new ImmutableSolidColorBrush(Color.FromRgb(0xF4, 0xBC, 0x4F));
    private static readonly IBrush AmberInk = new ImmutableSolidColorBrush(Color.FromRgb(0x3A, 0x2A, 0x05));

    public override void Render(DrawingContext g)
    {
        var settings = Session.Current.Settings;
        var r = new Rect(Bounds.Size).Deflate(1);
        double radius = Compact ? 4 : 6;
        // Fill and outline share the control's own edge, which layout rounding keeps on whole pixels.
        var edge = new Rect(Bounds.Size);
        bool drop = _drop;
        var fill = _selected || drop ? Brush("AccentSoft") : _hover && !Compact ? Brush(OnWallpaper ? "SlotBg" : "Hover") : OnWallpaper ? Brush("SlotBg") : Brush("Field");
        if (OnWallpaper && (_selected || drop))
            g.DrawRectangle(Brush("SlotBg"), null, edge, radius, radius);
        g.DrawRectangle(IsBroken ? Brush("BadSoft") : fill, null, edge, radius, radius);

        double captionHeight = Caption is null ? 0 : 20;
        var area = r.Deflate(Compact ? 1 : 3);
        area = area.WithHeight(Math.Max(1, area.Height - captionHeight));

        if (Entity is { Species: not 0 } pk && _sprite is not null)
        {
            using (_dim ? g.PushOpacity(settings.Sprite.FilterMismatchOpacity / 100.0) : default(DrawingContext.PushedState?))
            {
                using var clip = g.PushClip(new RoundedRect(edge, radius));
                if (pk is ITeraType t && TeraTypeUtil.IsOverrideValid((byte)t.TeraType))
                    Stripe(g, r, settings.Sprite.ShowTeraType, GameColors.Tera((byte)t.TeraType));
                if (_encounterTint is { } tint)
                    Stripe(g, r, settings.Sprite.ShowEncounterColorPKM, tint);
                _sprite.Draw(g, area.Deflate(Compact ? 0 : 2));
                if (settings.Sprite.ShowExperiencePercent)
                    Experience(g, r, pk);
            }
            DrawBadges(g, r, pk, settings);
        }
        else if (IsBroken)
        {
            Icon.Draw(g, "triangle-alert", new Rect(r.Center.X - 10, r.Center.Y - 10, 20, 20), Brush("Bad"));
        }

        // An empty slot is just empty, as in the games. The plus appears where it can be used: under the pointer, on the selected slot and with the keyboard.
        else if (IsEmpty && !ReadOnly && (_hover || _selected || IsFocused || drop) && Slot?.CanWriteTo(Session.Current.Sav) == true)
        {
            var size = Math.Min(Compact ? 14 : 22, area.Height * 0.55);
            Icon.Draw(g, "plus", new Rect(area.Center.X - size / 2, area.Center.Y - size / 2, size, size), Brush(_selected ? "AccentText" : "Muted"));
        }

        if (Caption is { } caption)
        {
            var ft = new FormattedText(caption, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this)), 12, Brush("Muted")) { MaxTextWidth = r.Width - 8, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            g.DrawText(ft, new Point(r.Center.X - ft.Width / 2, r.Bottom - 20));
        }

        double width = _selected || drop ? 2 : 1;
        var line = new Pen(Brush(_selected || drop || IsFocused || _hover ? "Accent" : OnWallpaper ? "SlotLine" : "Line"), width);
        g.DrawRectangle(null, line, edge.Deflate(width / 2), radius - width / 2, radius - width / 2);
    }

    private static void Stripe(DrawingContext g, Rect r, StripeMode mode, Color c)
    {
        switch (mode)
        {
            case StripeMode.BottomStripe: g.FillRectangle(new ImmutableSolidColorBrush(c, 0.85), new Rect(r.X, r.Bottom - 5, r.Width, 5)); break;
            case StripeMode.TopStripe: g.FillRectangle(new ImmutableSolidColorBrush(c, 0.85), new Rect(r.X, r.Y, r.Width, 5)); break;
            case StripeMode.FullBackground: g.FillRectangle(new ImmutableSolidColorBrush(c, 0.28), r); break;
        }
    }

    private static void Experience(DrawingContext g, Rect r, PKM pk)
    {
        var level = pk.CurrentLevel;
        var pct = level == PKHeX.Core.Experience.MaxLevel ? 1 : PKHeX.Core.Experience.GetEXPToLevelUpPercentage(level, pk.EXP, pk.PersonalInfo.EXPGrowth);
        g.FillRectangle(level == PKHeX.Core.Experience.MaxLevel ? Brushes.LimeGreen : Brushes.DodgerBlue, new Rect(r.X, r.Bottom - 3, r.Width * pct, 3));
    }

    private void DrawBadges(DrawingContext g, Rect r, PKM pk, AppSettings settings)
    {
        double s = Compact ? 10 : 18, m = Compact ? 1 : 4;
        if (pk.IsShiny)
            Badge(g, new Rect(r.X + m, r.Y + m, s, s), ShinyExtensions.GetType(pk) == Shiny.AlwaysSquare ? "square" : "sparkles", Ink, Gold);
        if (_legal == false && settings.Display.FlagIllegal && !Session.HaX)
            Badge(g, new Rect(r.X + m, r.Bottom - m - s - (Caption is null ? 0 : 20), s, s), "info", Amber, AmberInk);

        double x = r.Right - m - s;
        void Right(string icon, IBrush back, IBrush fore) { Badge(g, new Rect(x, r.Y + m, s, s), icon, back, fore); x -= s + 2; }
        if (_flags.HasFlag(StorageSlotSource.Locked)) Right("lock", Ink, White);
        if (_flags.IsBattleTeam() >= 0) Right("swords", Ink, White);
        if (_flags.IsParty() >= 0) Right("users", Ink, White);
        if (_flags.HasFlag(StorageSlotSource.Starter)) Right("star", Ink, Gold);
    }

    private static void Badge(DrawingContext g, Rect at, string icon, IBrush back, IBrush fore)
    {
        g.DrawEllipse(back, null, at);
        Icon.Draw(g, icon, at.Deflate(at.Width * 0.2), fore, 2.6);
    }
}
