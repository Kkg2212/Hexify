using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hexify.Sprites;
using PKHeX.Core;

namespace Hexify.Services;

public enum AppTheme { System, Light, Dark }
public enum StripeMode { None, BottomStripe, FullBackground, TopStripe }
/// <summary>How much the glass panels blur the picture behind them.</summary>
public enum GlassBlur { Off, Light, Medium, Strong }
public enum AnimationSpeed { Quick, Normal, Relaxed }

/// <summary>A picture the user added as a theme. The file is kept in the themes folder next to the settings.</summary>
public sealed class CustomBackdrop
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Accent { get; set; } = "Cobalt";
}

/// <summary>Look and behaviour that only exists in Hexify.</summary>
public sealed class AppearanceSettings
{
    [Description("Follow the system, or always use light or dark.")] public AppTheme Theme { get; set; } = AppTheme.System;
    [Description("Colour for what is selected. Game uses the colour of the open game.")] public string Accent { get; set; } = App.GameAccent;
    [Description("Enlarge or shrink the whole interface, in percent.")] public int Scale { get => field; set => field = Math.Clamp(value, 80, 160); } = 100;
    [Description("Enlarge the interface to fill a big window, and let pages use its whole width.")] public bool FitWindow { get; set; } = true;
    /// <summary>Turns every animation off. The ones below choose which kinds play while this is off.</summary>
    public bool ReduceMotion { get; set; }
    [Browsable(false)] public AnimationSpeed AnimationSpeed { get; set; } = AnimationSpeed.Normal;
    [Browsable(false)] public bool AnimatePages { get; set; } = true;
    [Browsable(false)] public bool AnimatePopups { get; set; } = true;
    [Browsable(false)] public bool AnimateControls { get; set; } = true;
    [Browsable(false)] public bool AnimateSlots { get; set; } = true;
    [Browsable(false)] public bool SidebarCollapsed { get; set; }
    [Description("Save edits to the selected slot as soon as you make them, instead of waiting for Apply.")] public bool AutoApply { get; set; }
    [Browsable(false)] public double WindowWidth { get; set; } = 1440;
    [Browsable(false)] public double WindowHeight { get; set; } = 900;
    /// <summary>The picture theme: empty for none, a built-in theme's id, or the id of one in <see cref="CustomBackdrops"/>.</summary>
    [Browsable(false)] public string Backdrop { get; set; } = "";
    /// <summary>How much the picture is darkened, in percent. Bright pictures are darkened more when needed to keep text readable.</summary>
    [Browsable(false)] public int BackdropDim { get => field; set => field = Math.Clamp(value, 0, 85); } = 40;
    [Browsable(false)] public GlassBlur Glass { get; set; } = GlassBlur.Medium;
    [Browsable(false)] public bool ShowPartner { get; set; } = true;
    [Browsable(false)] public List<CustomBackdrop> CustomBackdrops { get; set; } = [];
    /// <summary>Which changes to the look older settings have been moved to. 1: the accent follows the game (1.7.0).</summary>
    [Browsable(false)] public int StyleRevision { get; set; }

    /// <summary>Moves settings from an older version to the current look, once.</summary>
    public void Upgrade()
    {
        if (StyleRevision < 1)
        {
            // "Cobalt" was the default before 1.7.0: whoever never chose a colour gets the game's colour.
            if (Accent == "Cobalt" && Backdrop.Length == 0)
                Accent = App.GameAccent;
            StyleRevision = 1;
        }
    }
}

public sealed class StartupSettings : IStartupSettings
{
    [Browsable(false)] public string Version { get; set; } = string.Empty;
    [Description("Look for a new version when the app starts and while it is open. Nothing is installed until you press Update now.")] public bool UpdateAutomatically { get; set; } = true;
    [Description("Force HaX mode on launch: hides legality and allows impossible values.")] public bool ForceHaXOnLaunch { get; set; }
    [Description("What to open when the app starts.")] public SaveFileLoadSetting AutoLoadSaveOnStartup { get; set; } = SaveFileLoadSetting.Disabled;
    [Browsable(false)] public bool ShowChangelogOnUpdate { get; set; }
    [Browsable(false)] public List<string> RecentlyLoaded { get; set; } = [];
    [Description("How many recently opened saves to remember.")] public uint RecentlyLoadedMaxCount { get => field; set => field = Math.Clamp(value, 1, 100); } = 10;

    [Browsable(false)]
    public string Language
    {
        get;
        set => field = GameLanguage.IsLanguageValid(value) ? value : field;
    } = GetSystemLanguage();

    [Description("Game used for the blank save when nothing is open.")]
    public GameVersion DefaultSaveVersion
    {
        get;
        set => field = value.IsValidSavedVersion() ? value : field;
    } = GameVersion.X;

    private static string GetSystemLanguage()
    {
        var code = System.Globalization.CultureInfo.CurrentCulture.TwoLetterISOLanguageName;
        return GameLanguage.IsLanguageValid(code) ? code : GameLanguage.DefaultLanguage;
    }

    public void Remember(string path)
    {
        RecentlyLoaded.RemoveAll(p => p == path);
        RecentlyLoaded.Insert(0, path);
        var limit = (int)RecentlyLoadedMaxCount;
        if (RecentlyLoaded.Count > limit)
            RecentlyLoaded.RemoveRange(limit, RecentlyLoaded.Count - limit);
    }
}

public sealed class DisplaySettings
{
    [Description("Show Unicode gender symbols, or letters when off.")] public bool Unicode { get; set; } = true;
    [Description("Include every encounter property in copied legality reports.")] public bool ExportLegalityVerboseProperties { get; set; }
    [DisplayName("Show encounter badges"), Description("Show an information badge for Pokémon with encounter notes in boxes and the party.")] public bool FlagIllegal { get; set; } = true;
}

public sealed class HoverSettings
{
    [Description("Show a preview card when hovering a Pokémon.")] public bool HoverSlotShowPreview { get; set; } = true;
    [Description("Show encounter details in the preview.")] public bool HoverSlotShowEncounter { get; set; } = true;
    [DisplayName("Preview encounter notes"), Description("Show the first encounter note in the preview.")] public bool HoverSlotShowLegalityHint { get; set; } = true;
    [Description("Play the Pokémon's cry on hover (needs sound files in the sounds folder).")] public bool HoverSlotPlayCry { get; set; }
}

public sealed class SpriteSettings
{
    [Description("Which sprite family to show.")] public SpritePreference SpritePreference { get; set; } = SpritePreference.UseSuggested;
    [Description("Use shiny sprites for shiny Pokémon.")] public bool ShinySprites { get; set; } = true;
    [Description("Show an egg in the corner instead of covering the Pokémon.")] public bool ShowEggSpriteAsHeldItem { get; set; } = true;
    [Description("Show the required ball on encounters.")] public bool ShowEncounterBall { get; set; } = true;
    [Description("Tint encounters and gifts by their type.")] public StripeMode ShowEncounterColor { get; set; } = StripeMode.BottomStripe;
    [Description("Tint box slots by the recognised encounter type.")] public StripeMode ShowEncounterColorPKM { get; set; }
    [Description("Show level-up progress under each Pokémon.")] public bool ShowExperiencePercent { get; set; }
    [Description("Show the Tera Type colour on Scarlet/Violet Pokémon.")] public StripeMode ShowTeraType { get; set; } = StripeMode.BottomStripe;
    [Description("Opacity of Pokémon that do not match a search (0-100).")] public int FilterMismatchOpacity { get => field; set => field = Math.Clamp(value, 0, 100); } = 22;
}

public sealed class SlotExportSettings
{
    [Browsable(false)] public BoxExportSettings BoxExport { get; set; } = new();
    [Browsable(false)] public string DefaultBoxExportNamer { get; set; } = "";
}

/// <summary>All settings. Engine-related groups reuse PKHeX's own classes so behaviour matches exactly.</summary>
public sealed class AppSettings : IProgramSettings
{
    public AppearanceSettings Appearance { get; set; } = new();
    public StartupSettings Startup { get; set; } = new();
    public BackupSettings Backup { get; set; } = new();
    public LocalResourceSettings LocalResources { get; set; } = new();
    public LegalitySettings Legality { get; set; } = new();
    public EntityConverterSettings Converter { get; set; } = new();
    public SetImportSettings Import { get; set; } = new();
    public SlotWriteSettings SlotWrite { get; set; } = new();
    public PrivacySettings Privacy { get; set; } = new();
    public SaveLanguageSettings SaveLanguage { get; set; } = new();
    public DisplaySettings Display { get; set; } = new();
    public SpriteSettings Sprite { get; set; } = new();
    public HoverSettings Hover { get; set; } = new();
    public BattleTemplateSettings BattleTemplate { get; set; } = new();
    public AdvancedSettings Advanced { get; set; } = new();
    public EntityEditorSettings EntityEditor { get; set; } = new();
    public EntityDatabaseSettings EntityDb { get; set; } = new();
    public EncounterDatabaseSettings EncounterDb { get; set; } = new();
    public MysteryGiftDatabaseSettings MysteryDb { get; set; } = new();
    public ReportGridSettings Report { get; set; } = new();
    public SlotExportSettings SlotExport { get; set; } = new();

    [Browsable(false), JsonIgnore] IStartupSettings IProgramSettings.Startup => Startup;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppSettings Load()
    {
        AppSettings cfg = new();
        try
        {
            if (File.Exists(AppPaths.Settings))
                cfg = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.Settings), Json) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Keep the unreadable file so nothing is lost, and start from defaults.
            try { File.Copy(AppPaths.Settings, AppPaths.Settings + ".unreadable", true); }
            catch (Exception copyError) when (copyError is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.WriteLine($"Could not back up settings: {copyError.Message}");
            }
        }
        cfg.Appearance.Upgrade();
        cfg.LocalResources.SetLocalPath(AppPaths.Root);
        return cfg;
    }

    public void Save()
    {
        try
        {
            AppPaths.Ensure(AppPaths.Root);
            var temp = AppPaths.Settings + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
            File.Move(temp, AppPaths.Settings, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"Could not save settings: {ex.Message}");
        }
    }

    /// <summary>Pushes the settings into the engine and the sprite loader.</summary>
    public void ApplyToEngine()
    {
        StartupUtil.ReloadSettings(this);
        SpriteNames.AllowShinySprite = Sprite.ShinySprites;
        SpriteNames.Preference = Sprite.SpritePreference;
        Sprites.Sprite.EggSpriteAsItem = Sprite.ShowEggSpriteAsHeldItem;
        if (Session.HaX)
            EntityConverter.AllowIncompatibleConversion = EntityCompatibilitySetting.AllowIncompatibleAll;
    }
}
