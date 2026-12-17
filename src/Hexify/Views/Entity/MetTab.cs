using Avalonia.Controls;
using Hexify.Controls;
using Hexify.Services;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Views.Entity;

/// <summary>Where and when the Pokémon was met.</summary>
public static class MetTab
{
    private static Session S => Session.Current;

    public static Control Build(EntityEditor ed)
    {
        var f = ed.F;
        var format = ed.Pk.Format;
        var src = GameInfo.FilteredSources;

        var game = f.Pick(() => GameInfo.FilteredSources.Games, () => (int)ed.Pk.Version, v => SetVersion(ed, (GameVersion)v)).Id("origin-game");
        var battle = ed.Pk is IBattleVersion ? f.Pick(() => GameInfo.FilteredSources.Games, () => (int)((IBattleVersion)ed.Pk).BattleVersion, v => ((IBattleVersion)ed.Pk).BattleVersion = (GameVersion)v) : null;
        var location = f.Pick(() => Locations(ed, false), () => MetLocation(ed.Pk), v => SetMetLocation(ed.Pk, (ushort)v), null, true).Id("met-location");
        var ball = BallButton(ed);
        var level = format == 2
            ? f.Num(() => ((ICaughtData2)ed.Pk).MetLevel, v => ((ICaughtData2)ed.Pk).MetLevel = (byte)v, 0, 63, 64)
            : f.Num(() => ed.Pk.MetLevel, v => ed.Pk.MetLevel = (byte)v, 0, 127, 64);
        var date = f.Date(() => ed.Pk.MetDate?.ToDateTime(default), v => ed.Pk.MetDate = v is { } d ? DateOnly.FromDateTime(d) : null);
        var fateful = f.Toggle(Loc.T("Main.CHK_Fateful", "Fateful encounter"), () => ed.Pk.FatefulEncounter, v => ed.Pk.FatefulEncounter = v);

        var asEgg = f.Toggle(Loc.T("Main.CHK_AsEgg", "Received as an egg"), () => EncounterStateUtil.IsMetAsEgg(ed.Pk), v => EggLogic.SetMetAsEgg(ed, v)).Id("as-egg");
        var eggLocation = f.Pick(() => Locations(ed, true), () => ed.Pk.EggLocation, v => ed.Pk.EggLocation = (ushort)v, null, true);
        var eggDate = f.Date(() => ed.Pk.EggMetDate?.ToDateTime(default), v => ed.Pk.EggMetDate = v is { } d ? DateOnly.FromDateTime(d) : null);
        bool WasEgg() => EncounterStateUtil.IsMetAsEgg(ed.Pk);

        var suggest = Ui.Btn("Suggest", () => _ = Suggest(ed), "wand-sparkles", "small").Tip("Fill in a met location and level that match a standard encounter");
        return Ui.V(8,
            format >= 3 ? ed.Row("Label_OriginGame", "Origin game", game) : null,
            battle is null ? null : ed.Row("L_BattleVersion", "Battle version", battle),
            EntityEditor.Group("Encounter", suggest,
                ed.Row("Label_MetLocation", "Met location", location),
                format >= 3 ? ed.Row("Label_Ball", "Ball", ball) : null,
                ed.Row("Label_MetLevel", "Met level", level),
                format >= 4 ? ed.Row("Label_MetDate", "Met date", date) : null,
                format == 2 ? ed.Row("L_MetTimeOfDay", "Time of day", f.Pick(["Unknown", "Morning", "Day", "Night"], () => ((ICaughtData2)ed.Pk).MetTimeOfDay, v => ((ICaughtData2)ed.Pk).MetTimeOfDay = v)) : null,
                ed.Pk is IGroundTile ? ed.Row("Label_GroundTile", "Encountered on", f.Pick(src.G4GroundTiles, () => (int)((IGroundTile)ed.Pk).GroundTile, v => ((IGroundTile)ed.Pk).GroundTile = (GroundTileType)v), () => ed.Pk.Gen4 && ed.Pk.Format < 7) : null,
                ed.Pk is IObedienceLevel ? ObedienceRow(ed) : null,
                format >= 3 ? f.Row("", fateful) : null),
            format >= 4 ? EntityEditor.Group("Egg", f.Row("", asEgg),
                f.When(ed.Row("Label_EggLocation", "Location", eggLocation), WasEgg),
                f.When(ed.Row("Label_EggDate", "Date", eggDate), WasEgg)) : null,
            ed.Pk is PB7 ? ReceivedRow(ed) : null);
    }

    private static int MetLocation(PKM pk) => pk is ICaughtData2 c ? c.MetLocation : pk.MetLocation;
    private static void SetMetLocation(PKM pk, ushort value) { if (pk is ICaughtData2 c) c.MetLocation = value; else pk.MetLocation = value; }

    // Location lists are large; keep one per game group.
    private static readonly Dictionary<(GameVersion, EntityContext, bool, string), IReadOnlyList<ComboItem>> Cache = [];

    private static IReadOnlyList<ComboItem> Locations(EntityEditor ed, bool egg)
    {
        var context = ed.Pk.Context;
        var version = ed.Pk.Format == 2 ? GameVersion.C : ed.Pk.Version;
        var group = GameUtil.GetMetLocationVersionGroup(version);
        if (group is GameVersion.Invalid || version is GameVersion.Any or 0)
        {
            group = GameUtil.GetMetLocationVersionGroup(S.Sav.Version);
            version = group is GameVersion.Invalid ? context.GetSingleGameVersion() : S.Sav.Version;
        }
        var key = (group, context, egg, Loc.Language);
        if (!Cache.TryGetValue(key, out var list))
            Cache[key] = list = GameInfo.GetLocationList(version, context, egg);
        return list;
    }

    private static void SetVersion(EntityEditor ed, GameVersion version)
    {
        var pk = ed.Pk;
        var before = GameUtil.GetMetLocationVersionGroup(pk.Version);
        pk.Version = version;
        if (pk is IGroundTile g && !pk.Gen4)
            g.GroundTile = GroundTileType.None;
        if (before == GameUtil.GetMetLocationVersionGroup(version))
            return;
        // The old location belongs to another game's list.
        pk.MetLocation = EncounterSuggestion.TryGetSuggestedTransferLocation(pk);
        pk.EggLocation = EncounterStateUtil.IsMetAsEgg(pk) ? EncounterSuggestion.GetSuggestedEncounterEggLocationEgg(pk, true) : LocationEdits.GetNoneLocation(pk);
    }

    private static Control ObedienceRow(EntityEditor ed)
    {
        IObedienceLevel O() => (IObedienceLevel)ed.Pk;
        var n = ed.F.Num(() => O().ObedienceLevel, v => O().ObedienceLevel = (byte)v, 0, 100, 64);
        return ed.Row("L_ObedienceLevel", "Obedience level", Ui.Hz(6, n, Ui.Btn("Suggest", () => ed.Change(pk => O().ObedienceLevel = O().GetSuggestedObedienceLevel(pk, pk.MetLevel)), null, "small")));
    }

    private static Control ReceivedRow(EntityEditor ed)
    {
        PB7 P() => (PB7)ed.Pk;
        var f = ed.F;
        var date = f.Date(() => P().ReceivedDate?.ToDateTime(default), v =>
        {
            var d = v ?? DateTime.Now;
            (P().ReceivedYear, P().ReceivedMonth, P().ReceivedDay) = ((byte)(d.Year - 2000), (byte)d.Month, (byte)d.Day);
        });
        var h = f.Num(() => P().ReceivedHour, v => P().ReceivedHour = (byte)v, 0, 23, 48, 2);
        var m = f.Num(() => P().ReceivedMinute, v => P().ReceivedMinute = (byte)v, 0, 59, 48, 2);
        var s = f.Num(() => P().ReceivedSecond, v => P().ReceivedSecond = (byte)v, 0, 59, 48, 2);
        return EntityEditor.Group("Received", f.Row("Date", date), f.Row("Time", Ui.Hz(5, h.Named("Hour"), Ui.Txt(":"), m.Named("Minute"), Ui.Txt(":"), s.Named("Second"))));
    }

    /// <summary>Follows PKHeX's suggestion flow: only offered when the current data isn't already fine.</summary>
    private static async Task Suggest(EntityEditor ed)
    {
        var pk = ed.Pk;
        if (EncounterSuggestion.GetSuggestedMetInfo(pk) is not { } enc || (pk.Format >= 3 && enc.Location == 0))
        {
            Dialogs.Toast("No matching encounter was found. You can still edit the details.", "info");
            return;
        }
        var level = enc.LevelMin;
        var min = Math.Max(EncounterSuggestion.GetLowestLevel(pk, level), level);
        var location = enc.Location;
        if (pk.Format < 3 && enc.Encounter is { } x && !x.Version.Contains(GameVersion.C))
            location = 0;
        if (pk.CurrentLevel >= min && pk.MetLevel == level && MetLocation(pk) == location && (!enc.HasGroundTile(pk.Format) || ((IGroundTile)pk).GroundTile == enc.GetSuggestedGroundTile()))
        {
            Dialogs.Toast("The met data already matches a standard encounter.", "shield-check");
            return;
        }
        var lines = EntitySuggestionUtil.GetMetLocationSuggestionMessage(pk, level, location, min, enc.Encounter);
        if (!await Dialogs.Confirm("Use this encounter?", string.Join('\n', lines), "Use it"))
            return;
        ed.Change(p =>
        {
            if (p is ICaughtData2 c2)
            {
                c2.MetLocation = location;
                c2.MetLevel = enc.GetSuggestedMetLevel(p);
                c2.MetTimeOfDay = location == 0 ? 0 : enc.GetSuggestedMetTimeOfDay();
            }
            else
            {
                p.MetLocation = location;
                p.MetLevel = enc.GetSuggestedMetLevel(p);
                if (enc.HasGroundTile(p.Format))
                    ((IGroundTile)p).GroundTile = enc.GetSuggestedGroundTile();
                if (p is { Gen6: true, WasEgg: true } && p.Format >= 6)
                    p.SetHatchMemory6();
            }
            if (p.CurrentLevel < min)
                p.CurrentLevel = min;
        });
    }

    private static Button BallButton(EntityEditor ed)
    {
        var f = ed.F;
        var img = f.Pic(() => Sprite.Ball(ed.Pk.Ball), 24, 24);
        var name = f.Label(() => GameInfo.FilteredSources.Balls.FirstOrDefault(b => b.Value == ed.Pk.Ball)?.Text ?? $"Ball {ed.Pk.Ball}");
        var b = new Button { Content = Ui.Row("Auto,*,Auto", 8, img, name, Ui.Ico("layout-grid", 14).Res(Icon.ForegroundProperty, "Faint")), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, Padding = new Avalonia.Thickness(8, 0) }
            .Res(Button.BackgroundProperty, "Field").Res(Button.BorderBrushProperty, "LineStrong").Id("ball");
        b.Click += (_, _) => _ = PickBall(ed);
        return b;
    }

    private static async Task PickBall(EntityEditor ed)
    {
        Span<Ball> span = stackalloc Ball[BallApplicator.MaxBallSpanAlloc];
        var legal = span[..BallApplicator.GetLegalBalls(span, ed.PreparePKM())].ToArray().Select(b => (byte)b).ToHashSet();
        var names = GameInfo.Sources.BallDataSource.ToDictionary(b => b.Value, b => b.Text);
        var balls = Enumerable.Range(1, ed.Pk.MaxBallID).Select(i => (byte)i).ToList();
        if (S.Settings.EntityEditor.ShowLegalBallsFirst)
            balls = [.. balls.OrderByDescending(legal.Contains)];
        var pick = await Dialogs.Show<object>(close =>
        {
            Control Tile(byte b) => new Button
            {
                Content = Ui.V(4, Ui.Img(Sprite.Ball(b), 40, 40), Ui.Txt(names.GetValueOrDefault(b, $"{b}"), "caption").Center().Also(t => { t.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis; t.MaxWidth = 92; })), Width = 104, Height = 78, Padding = new Avalonia.Thickness(2), Opacity = legal.Contains(b) ? 1 : 0.5,
            }.Cls(b == ed.Pk.Ball ? "on" : "ghost").Tip(legal.Contains(b) ? names.GetValueOrDefault(b) : $"{names.GetValueOrDefault(b)} is unusual for this encounter").Named(names.GetValueOrDefault(b, $"{b}")).Also(x => x.Click += (_, _) => close(b));
            return Ui.V(12, Ui.Row("*,Auto", 8, Ui.Txt("Choose a ball", "h2"), Ui.IconBtn("x", "Close", () => close(null))),
                Ui.Txt($"{legal.Count} match known encounters. You can select any ball.", "muted"),
                Ui.Scroll(Ui.Wrap(4, balls.Select(Tile))).Also(s => s.MaxHeight = 440));
        }, 590);
        if (pick is byte ball)
            ed.Change(pk => pk.Ball = ball);
    }
}
