using System.Globalization;
using System.Text.Json.Serialization;
using AsciiWallpaper.Core.Rendering;

namespace AsciiWallpaper.Core.Config;

/// <summary>
/// Supported terminal, code-editor, and user-customized color themes.
/// </summary>
public enum ColorTheme
{
    TerminalGreen,
    AmberCRT,
    CyberCyan,
    DraculaPurple,
    CatppuccinMocha,
    Monokai,
    TokyoNight,
    GruvboxDark,
    Nord,
    OneDark,
    SolarizedDark,
    RosePine,
    KanagawaWave,
    Custom
}

/// <summary>
/// Supported desktop anchor positions for the terminal widget container.
/// </summary>
public enum WidgetPosition
{
    TopLeft,
    MiddleLeft,
    BottomLeft,
    TopCenter,
    BottomCenter,
    TopRight,
    MiddleRight,
    BottomRight
}

/// <summary>
/// User-editable #RRGGBB color roles persisted under <see cref="AppSettings.CustomPalette"/>.
/// </summary>
public sealed class CustomPaletteSettings
{
    public const string DefaultBackground = "#0D1117";
    public const string DefaultWidgetBg = "#0D1117";
    public const string DefaultPrimaryAccent = "#00FF41";
    public const string DefaultSecondaryAccent = "#2EA043";
    public const string DefaultText = "#E6EDF3";
    public const string DefaultMuted = "#8B949E";

    public string Background { get; set; } = DefaultBackground;

    public string WidgetBg { get; set; } = DefaultWidgetBg;

    public string PrimaryAccent { get; set; } = DefaultPrimaryAccent;

    public string SecondaryAccent { get; set; } = DefaultSecondaryAccent;

    public string Text { get; set; } = DefaultText;

    public string Muted { get; set; } = DefaultMuted;

    public void Normalize()
    {
        Background = NormalizeHexOrDefault(Background, DefaultBackground);
        WidgetBg = NormalizeHexOrDefault(WidgetBg, DefaultWidgetBg);
        PrimaryAccent = NormalizeHexOrDefault(PrimaryAccent, DefaultPrimaryAccent);
        SecondaryAccent = NormalizeHexOrDefault(SecondaryAccent, DefaultSecondaryAccent);
        Text = NormalizeHexOrDefault(Text, DefaultText);
        Muted = NormalizeHexOrDefault(Muted, DefaultMuted);
    }

    public CustomPaletteSettings Clone() => new()
    {
        Background = Background,
        WidgetBg = WidgetBg,
        PrimaryAccent = PrimaryAccent,
        SecondaryAccent = SecondaryAccent,
        Text = Text,
        Muted = Muted
    };

    public static bool TryNormalizeHex(string? input, out string normalizedHex)
    {
        normalizedHex = string.Empty;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string trimmed = input.Trim();
        if (trimmed.StartsWith('#'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.Length != 6)
        {
            return false;
        }

        for (int i = 0; i < 6; i++)
        {
            if (!Uri.IsHexDigit(trimmed[i]))
            {
                return false;
            }
        }

        normalizedHex = "#" + trimmed.ToUpperInvariant();
        return true;
    }

    public static string NormalizeHexOrDefault(string? input, string fallback)
    {
        return TryNormalizeHex(input, out string normalized) ? normalized : fallback;
    }
}

/// <summary>
/// Complete multi-color palette payload sent to WebView2 for CSS variables and canvas effects.
/// </summary>
public sealed record ThemePalette(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("background")] string Background,
    [property: JsonPropertyName("widgetBg")] string WidgetBg,
    [property: JsonPropertyName("primaryAccent")] string PrimaryAccent,
    [property: JsonPropertyName("secondaryAccent")] string SecondaryAccent,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("muted")] string Muted);

/// <summary>
/// Dynamic parameter payload sent to WebView2 for SpinningDonut and Fire effects.
/// </summary>
public sealed record EffectParamsPayload(
    [property: JsonPropertyName("donutSpeed")] double DonutSpeed,
    [property: JsonPropertyName("donutScale")] double DonutScale,
    [property: JsonPropertyName("donutCharStyle")] string DonutCharStyle,
    [property: JsonPropertyName("donutColorMode")] string DonutColorMode,
    [property: JsonPropertyName("fireIntensity")] double FireIntensity,
    [property: JsonPropertyName("fireWind")] int FireWind,
    [property: JsonPropertyName("fireTurbulence")] int FireTurbulence,
    [property: JsonPropertyName("fireColorMode")] string FireColorMode,
    [property: JsonPropertyName("fireCharStyle")] string FireCharStyle)
{
    public static EffectParamsPayload Default { get; } = new(
        DonutSpeed: AppSettings.DefaultDonutSpeed,
        DonutScale: AppSettings.DefaultDonutScale,
        DonutCharStyle: AppSettings.DefaultDonutCharStyle,
        DonutColorMode: AppSettings.DefaultDonutColorMode,
        FireIntensity: AppSettings.DefaultFireIntensity,
        FireWind: AppSettings.DefaultFireWind,
        FireTurbulence: AppSettings.DefaultFireTurbulence,
        FireColorMode: AppSettings.DefaultFireColorMode,
        FireCharStyle: AppSettings.DefaultFireCharStyle);

    public static EffectParamsPayload FromSettings(AppSettings settings) => new(
        DonutSpeed: settings.DonutSpeed,
        DonutScale: settings.DonutScale,
        DonutCharStyle: settings.DonutCharStyle,
        DonutColorMode: settings.DonutColorMode,
        FireIntensity: settings.FireIntensity,
        FireWind: settings.FireWind,
        FireTurbulence: settings.FireTurbulence,
        FireColorMode: settings.FireColorMode,
        FireCharStyle: settings.FireCharStyle);
}

/// <summary>
/// Helper metadata and full color palettes for all built-in and custom themes.
/// </summary>
public static class ColorThemeInfo
{
    public static IReadOnlyList<ColorTheme> AllThemes { get; } = Enum.GetValues<ColorTheme>();

    public static CustomPaletteSettings GetBaseHexPalette(ColorTheme theme) => theme switch
    {
        ColorTheme.TerminalGreen => new CustomPaletteSettings
        {
            Background = "#0D1117",
            WidgetBg = "#0D1117",
            PrimaryAccent = "#00FF41",
            SecondaryAccent = "#2EA043",
            Text = "#E6EDF3",
            Muted = "#8B949E"
        },

        ColorTheme.AmberCRT => new CustomPaletteSettings
        {
            Background = "#0D1117",
            WidgetBg = "#0D1117",
            PrimaryAccent = "#FFB000",
            SecondaryAccent = "#FF6D00",
            Text = "#F5E6C8",
            Muted = "#9E8B6E"
        },

        ColorTheme.CyberCyan => new CustomPaletteSettings
        {
            Background = "#0D1117",
            WidgetBg = "#0D1117",
            PrimaryAccent = "#00E5FF",
            SecondaryAccent = "#38BDF8",
            Text = "#E6F4F9",
            Muted = "#7D98A6"
        },

        ColorTheme.DraculaPurple => new CustomPaletteSettings
        {
            Background = "#282A36",
            WidgetBg = "#282A36",
            PrimaryAccent = "#BD93F9",
            SecondaryAccent = "#FF79C6",
            Text = "#F8F8F2",
            Muted = "#6272A4"
        },

        ColorTheme.CatppuccinMocha => new CustomPaletteSettings
        {
            Background = "#1E1E2E",
            WidgetBg = "#1E1E2E",
            PrimaryAccent = "#CBA6F7",
            SecondaryAccent = "#89B4FA",
            Text = "#CDD6F4",
            Muted = "#6C7086"
        },

        ColorTheme.Monokai => new CustomPaletteSettings
        {
            Background = "#272822",
            WidgetBg = "#272822",
            PrimaryAccent = "#A6E22E",
            SecondaryAccent = "#F92672",
            Text = "#F8F8F2",
            Muted = "#75715E"
        },

        ColorTheme.TokyoNight => new CustomPaletteSettings
        {
            Background = "#1A1B26",
            WidgetBg = "#1A1B26",
            PrimaryAccent = "#7AA2F7",
            SecondaryAccent = "#BB9AF7",
            Text = "#C0CAF5",
            Muted = "#565F89"
        },

        ColorTheme.GruvboxDark => new CustomPaletteSettings
        {
            Background = "#282828",
            WidgetBg = "#282828",
            PrimaryAccent = "#FABD2F",
            SecondaryAccent = "#FE8019",
            Text = "#EBDBB2",
            Muted = "#928374"
        },

        ColorTheme.Nord => new CustomPaletteSettings
        {
            Background = "#2E3440",
            WidgetBg = "#2E3440",
            PrimaryAccent = "#88C0D0",
            SecondaryAccent = "#81A1C1",
            Text = "#ECEFF4",
            Muted = "#4C566A"
        },

        ColorTheme.OneDark => new CustomPaletteSettings
        {
            Background = "#282C34",
            WidgetBg = "#282C34",
            PrimaryAccent = "#61AFEF",
            SecondaryAccent = "#98C379",
            Text = "#ABB2BF",
            Muted = "#5C6370"
        },

        ColorTheme.SolarizedDark => new CustomPaletteSettings
        {
            Background = "#002B36",
            WidgetBg = "#002B36",
            PrimaryAccent = "#268BD2",
            SecondaryAccent = "#2AA198",
            Text = "#839496",
            Muted = "#586E75"
        },

        ColorTheme.RosePine => new CustomPaletteSettings
        {
            Background = "#191724",
            WidgetBg = "#191724",
            PrimaryAccent = "#C4A7E7",
            SecondaryAccent = "#EBBCBA",
            Text = "#E0DEF4",
            Muted = "#6E6A86"
        },

        ColorTheme.KanagawaWave => new CustomPaletteSettings
        {
            Background = "#1F1F28",
            WidgetBg = "#1F1F28",
            PrimaryAccent = "#7E9CD8",
            SecondaryAccent = "#957FB8",
            Text = "#DCD7BA",
            Muted = "#727169"
        },

        _ => new CustomPaletteSettings()
    };

    public static ThemePalette GetPalette(ColorTheme theme, int widgetBgOpacity = AppSettings.DefaultWidgetBgOpacity)
    {
        return ResolvePalette(theme, customPalette: null, widgetBgOpacity);
    }

    public static ThemePalette ResolvePalette(AppSettings settings)
    {
        return ResolvePalette(settings.Theme, settings.CustomPalette, settings.WidgetBgOpacity);
    }

    public static ThemePalette ResolvePalette(
        ColorTheme theme,
        CustomPaletteSettings? customPalette,
        int widgetBgOpacity = AppSettings.DefaultWidgetBgOpacity)
    {
        CustomPaletteSettings source;
        if (theme == ColorTheme.Custom && customPalette is not null)
        {
            source = customPalette.Clone();
            source.Normalize();
        }
        else
        {
            source = GetBaseHexPalette(theme);
        }

        int clampedOpacity = Math.Clamp(widgetBgOpacity, AppSettings.MinWidgetBgOpacity, AppSettings.MaxWidgetBgOpacity);
        string widgetBgRgba = BuildRgba(source.WidgetBg, clampedOpacity);

        return new ThemePalette(
            Key: GetThemeKey(theme),
            Background: source.Background,
            WidgetBg: widgetBgRgba,
            PrimaryAccent: source.PrimaryAccent,
            SecondaryAccent: source.SecondaryAccent,
            Text: source.Text,
            Muted: source.Muted);
    }

    public static string BuildRgba(string hexColor, int opacityPercent)
    {
        Color c = ParseHexColor(hexColor, Color.FromArgb(0x0D, 0x11, 0x17));
        double alpha = Math.Clamp(opacityPercent, 0, 100) / 100.0;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"rgba({c.R},{c.G},{c.B},{alpha:0.##})");
    }

    public static string GetHexColor(ColorTheme theme) => GetBaseHexPalette(theme).PrimaryAccent;

    public static string GetThemeKey(ColorTheme theme) => theme switch
    {
        ColorTheme.TerminalGreen => "terminalGreen",
        ColorTheme.AmberCRT => "amberCrt",
        ColorTheme.CyberCyan => "cyberCyan",
        ColorTheme.DraculaPurple => "draculaPurple",
        ColorTheme.CatppuccinMocha => "catppuccinMocha",
        ColorTheme.Monokai => "monokai",
        ColorTheme.TokyoNight => "tokyoNight",
        ColorTheme.GruvboxDark => "gruvboxDark",
        ColorTheme.Nord => "nord",
        ColorTheme.OneDark => "oneDark",
        ColorTheme.SolarizedDark => "solarizedDark",
        ColorTheme.RosePine => "rosePine",
        ColorTheme.KanagawaWave => "kanagawaWave",
        ColorTheme.Custom => "custom",
        _ => "terminalGreen"
    };

    public static string GetDisplayName(ColorTheme theme) => theme switch
    {
        ColorTheme.TerminalGreen => "Terminal Green",
        ColorTheme.AmberCRT => "Amber CRT",
        ColorTheme.CyberCyan => "Cyber Cyan",
        ColorTheme.DraculaPurple => "Dracula",
        ColorTheme.CatppuccinMocha => "Catppuccin Mocha",
        ColorTheme.Monokai => "Monokai",
        ColorTheme.TokyoNight => "Tokyo Night",
        ColorTheme.GruvboxDark => "Gruvbox Dark",
        ColorTheme.Nord => "Nord",
        ColorTheme.OneDark => "One Dark",
        ColorTheme.SolarizedDark => "Solarized Dark",
        ColorTheme.RosePine => "Rosé Pine",
        ColorTheme.KanagawaWave => "Kanagawa Wave",
        ColorTheme.Custom => "Özel (Custom)",
        _ => "Terminal Green"
    };

    public static Color GetPrimaryColor(ColorTheme theme, CustomPaletteSettings? custom = null)
    {
        string hex = theme == ColorTheme.Custom && custom is not null
            ? CustomPaletteSettings.NormalizeHexOrDefault(custom.PrimaryAccent, CustomPaletteSettings.DefaultPrimaryAccent)
            : GetBaseHexPalette(theme).PrimaryAccent;
        return ParseHexColor(hex, Color.FromArgb(0x00, 0xFF, 0x41));
    }

    public static Color GetSecondaryColor(ColorTheme theme, CustomPaletteSettings? custom = null)
    {
        string hex = theme == ColorTheme.Custom && custom is not null
            ? CustomPaletteSettings.NormalizeHexOrDefault(custom.SecondaryAccent, CustomPaletteSettings.DefaultSecondaryAccent)
            : GetBaseHexPalette(theme).SecondaryAccent;
        return ParseHexColor(hex, Color.FromArgb(0x2E, 0xA0, 0x43));
    }

    public static Color GetBackgroundColor(ColorTheme theme, CustomPaletteSettings? custom = null)
    {
        string hex = theme == ColorTheme.Custom && custom is not null
            ? CustomPaletteSettings.NormalizeHexOrDefault(custom.Background, CustomPaletteSettings.DefaultBackground)
            : GetBaseHexPalette(theme).Background;
        return ParseHexColor(hex, Color.FromArgb(0x0D, 0x11, 0x17));
    }

    public static Color ParseHexColor(string? hex, Color fallback)
    {
        if (!CustomPaletteSettings.TryNormalizeHex(hex, out string normalized))
        {
            return fallback;
        }

        try
        {
            return ColorTranslator.FromHtml(normalized);
        }
        catch
        {
            return fallback;
        }
    }

    public static string ToHexString(Color color)
    {
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }
}

/// <summary>
/// Display labels for desktop widget positions and widget identifiers.
/// </summary>
public static class WidgetLayoutInfo
{
    public static readonly string[] DefaultOrder = ["Clock", "Weather", "Media", "Notes"];

    public static IReadOnlyList<WidgetPosition> AllPositions { get; } = Enum.GetValues<WidgetPosition>();

    public static string GetPositionDisplayName(WidgetPosition position) => position switch
    {
        WidgetPosition.TopLeft => "Sol Üst",
        WidgetPosition.MiddleLeft => "Sol Orta",
        WidgetPosition.BottomLeft => "Sol Alt",
        WidgetPosition.TopCenter => "Üst Orta",
        WidgetPosition.BottomCenter => "Alt Orta",
        WidgetPosition.TopRight => "Sağ Üst",
        WidgetPosition.MiddleRight => "Sağ Orta",
        WidgetPosition.BottomRight => "Sağ Alt",
        _ => "Sağ Üst"
    };

    public static string GetWidgetDisplayName(string widgetId) => widgetId switch
    {
        "Clock" => "Saat",
        "Weather" => "Hava Durumu",
        "Media" => "Medya",
        "Notes" => "Notlar",
        _ => widgetId
    };

    public static List<string> NormalizeOrder(IEnumerable<string>? rawOrder)
    {
        List<string> result = new(DefaultOrder.Length);

        if (rawOrder is not null)
        {
            foreach (string? item in rawOrder)
            {
                if (string.IsNullOrWhiteSpace(item))
                {
                    continue;
                }

                string trimmed = item.Trim();
                for (int i = 0; i < DefaultOrder.Length; i++)
                {
                    string canonical = DefaultOrder[i];
                    if (string.Equals(trimmed, canonical, StringComparison.OrdinalIgnoreCase)
                        && !result.Contains(canonical, StringComparer.Ordinal))
                    {
                        result.Add(canonical);
                        break;
                    }
                }
            }
        }

        for (int i = 0; i < DefaultOrder.Length; i++)
        {
            string canonical = DefaultOrder[i];
            if (!result.Contains(canonical, StringComparer.Ordinal))
            {
                result.Add(canonical);
            }
        }

        return result;
    }
}

/// <summary>
/// Display labels for supported ASCII background effects.
/// </summary>
public static class AsciiEffectInfo
{
    public static IReadOnlyList<AsciiEffect> AllEffects { get; } =
    [
        AsciiEffect.MatrixRain,
        AsciiEffect.AsciiWave,
        AsciiEffect.Starfield,
        AsciiEffect.StarryNight,
        AsciiEffect.OceanWaves,
        AsciiEffect.RippleWaves,
        AsciiEffect.PlasmaFlow,
        AsciiEffect.RainStorm,
        AsciiEffect.GameOfLife,
        AsciiEffect.SpinningDonut,
        AsciiEffect.Fire,
        AsciiEffect.CustomGif
    ];

    public static string GetDisplayName(AsciiEffect effect) => effect switch
    {
        AsciiEffect.MatrixRain => "Matrix Rain",
        AsciiEffect.AsciiWave => "ASCII Wave",
        AsciiEffect.Starfield => "Starfield",
        AsciiEffect.StarryNight => "Yıldızlı Gece",
        AsciiEffect.OceanWaves => "Okyanus Dalgaları",
        AsciiEffect.RippleWaves => "Girişim Dalgaları",
        AsciiEffect.PlasmaFlow => "Plazma Akışı",
        AsciiEffect.RainStorm => "Yağmurlu Gece",
        AsciiEffect.GameOfLife => "Conway's Game of Life",
        AsciiEffect.SpinningDonut => "Dönen Donut",
        AsciiEffect.Fire => "ASCII Ateş",
        AsciiEffect.CustomGif => "Özel GIF (ASCII)",
        _ => "Matrix Rain"
    };
}

/// <summary>
/// Persistent application settings serialized to %AppData%\AsciiWallpaper\settings.json.
/// </summary>
public sealed class AppSettings
{
    public const int MinFps = 10;
    public const int MaxFps = 60;
    public const int DefaultFps = 24;
    public const string DefaultCity = "Istanbul";
    public const double DefaultLatitude = 41.0082;
    public const double DefaultLongitude = 28.9784;

    public const double MinDonutSpeed = 0.2;
    public const double MaxDonutSpeed = 3.0;
    public const double DefaultDonutSpeed = 1.0;

    public const double MinDonutScale = 0.5;
    public const double MaxDonutScale = 1.6;
    public const double DefaultDonutScale = 1.0;

    public const string DefaultDonutCharStyle = "Classic";
    public const string DefaultDonutColorMode = "ThemeGradient";

    public const double MinFireIntensity = 0.4;
    public const double MaxFireIntensity = 1.0;
    public const double DefaultFireIntensity = 0.85;

    public const int MinFireWind = -3;
    public const int MaxFireWind = 3;
    public const int DefaultFireWind = 0;

    public const int MinFireTurbulence = 1;
    public const int MaxFireTurbulence = 5;
    public const int DefaultFireTurbulence = 2;

    public const string DefaultFireColorMode = "Classic";
    public const string DefaultFireCharStyle = "Classic";

    public const int MinWidgetBgOpacity = 0;
    public const int MaxWidgetBgOpacity = 100;
    public const int DefaultWidgetBgOpacity = 82;

    private static readonly string[] DefaultFullscreenPauseExemptProcesses = ["wezterm-gui"];
    private static readonly string[] ValidDonutCharStyles = ["Classic", "Smooth", "Blocks"];
    private static readonly string[] ValidDonutColorModes = ["ThemeGradient", "SolidPrimary", "DepthFade"];
    private static readonly string[] ValidFireColorModes = ["Classic", "Theme", "BluePlasma", "Emerald"];
    private static readonly string[] ValidFireCharStyles = ["Classic", "Blocks", "Minimal"];

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public AsciiEffect Effect { get; set; } = AsciiEffect.MatrixRain;

    public string CustomGifPath { get; set; } = string.Empty;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ColorTheme Theme { get; set; } = ColorTheme.TerminalGreen;

    public CustomPaletteSettings CustomPalette { get; set; } = new();

    public int WidgetBgOpacity { get; set; } = DefaultWidgetBgOpacity;

    public int TargetFps { get; set; } = DefaultFps;

    // --- Spinning Donut parameters ---
    public double DonutSpeed { get; set; } = DefaultDonutSpeed;

    public double DonutScale { get; set; } = DefaultDonutScale;

    public string DonutCharStyle { get; set; } = DefaultDonutCharStyle;

    public string DonutColorMode { get; set; } = DefaultDonutColorMode;

    // --- Fire parameters ---
    public double FireIntensity { get; set; } = DefaultFireIntensity;

    public int FireWind { get; set; } = DefaultFireWind;

    public int FireTurbulence { get; set; } = DefaultFireTurbulence;

    public string FireColorMode { get; set; } = DefaultFireColorMode;

    public string FireCharStyle { get; set; } = DefaultFireCharStyle;

    // --- Weather & Widgets ---
    public string WeatherCity { get; set; } = DefaultCity;

    public double Latitude { get; set; } = DefaultLatitude;

    public double Longitude { get; set; } = DefaultLongitude;

    public bool ShowClock { get; set; } = true;

    public bool ShowWeather { get; set; } = true;

    public bool ShowMedia { get; set; } = true;

    public bool ShowNotes { get; set; } = true;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public WidgetPosition WidgetPosition { get; set; } = WidgetPosition.TopRight;

    public List<string> WidgetOrder { get; set; } = [.. WidgetLayoutInfo.DefaultOrder];

    /// <summary>
    /// Process names (without .exe) that never trigger the fullscreen auto-pause, e.g. translucent terminals.
    /// </summary>
    public List<string> FullscreenPauseExemptProcesses { get; set; } = [.. DefaultFullscreenPauseExemptProcesses];

    public bool StartWithWindows { get; set; }

    public void Normalize()
    {
        if (!Enum.IsDefined(Effect))
        {
            Effect = AsciiEffect.MatrixRain;
        }

        if (!Enum.IsDefined(Theme))
        {
            Theme = ColorTheme.TerminalGreen;
        }

        CustomPalette ??= new CustomPaletteSettings();
        CustomPalette.Normalize();

        WidgetBgOpacity = Math.Clamp(WidgetBgOpacity, MinWidgetBgOpacity, MaxWidgetBgOpacity);

        if (!Enum.IsDefined(WidgetPosition))
        {
            WidgetPosition = WidgetPosition.TopRight;
        }

        WidgetOrder = WidgetLayoutInfo.NormalizeOrder(WidgetOrder);
        FullscreenPauseExemptProcesses = NormalizeProcessNames(FullscreenPauseExemptProcesses);

        TargetFps = Math.Clamp(TargetFps, MinFps, MaxFps);
        CustomGifPath = CustomGifPath?.Trim() ?? string.Empty;

        DonutSpeed = double.IsFinite(DonutSpeed)
            ? Math.Round(Math.Clamp(DonutSpeed, MinDonutSpeed, MaxDonutSpeed), 2)
            : DefaultDonutSpeed;
        DonutScale = double.IsFinite(DonutScale)
            ? Math.Round(Math.Clamp(DonutScale, MinDonutScale, MaxDonutScale), 2)
            : DefaultDonutScale;
        DonutCharStyle = NormalizeChoice(DonutCharStyle, ValidDonutCharStyles, DefaultDonutCharStyle);
        DonutColorMode = NormalizeChoice(DonutColorMode, ValidDonutColorModes, DefaultDonutColorMode);

        FireIntensity = double.IsFinite(FireIntensity)
            ? Math.Round(Math.Clamp(FireIntensity, MinFireIntensity, MaxFireIntensity), 2)
            : DefaultFireIntensity;
        FireWind = Math.Clamp(FireWind, MinFireWind, MaxFireWind);
        FireTurbulence = Math.Clamp(FireTurbulence, MinFireTurbulence, MaxFireTurbulence);
        FireColorMode = NormalizeChoice(FireColorMode, ValidFireColorModes, DefaultFireColorMode);
        FireCharStyle = NormalizeChoice(FireCharStyle, ValidFireCharStyles, DefaultFireCharStyle);

        WeatherCity = string.IsNullOrWhiteSpace(WeatherCity) ? DefaultCity : WeatherCity.Trim();

        if (!double.IsFinite(Latitude) || Latitude < -90.0 || Latitude > 90.0)
        {
            Latitude = DefaultLatitude;
        }

        if (!double.IsFinite(Longitude) || Longitude < -180.0 || Longitude > 180.0)
        {
            Longitude = DefaultLongitude;
        }
    }

    public AppSettings Clone() => new()
    {
        Effect = Effect,
        CustomGifPath = CustomGifPath,
        Theme = Theme,
        CustomPalette = (CustomPalette ?? new CustomPaletteSettings()).Clone(),
        WidgetBgOpacity = WidgetBgOpacity,
        TargetFps = TargetFps,
        DonutSpeed = DonutSpeed,
        DonutScale = DonutScale,
        DonutCharStyle = DonutCharStyle,
        DonutColorMode = DonutColorMode,
        FireIntensity = FireIntensity,
        FireWind = FireWind,
        FireTurbulence = FireTurbulence,
        FireColorMode = FireColorMode,
        FireCharStyle = FireCharStyle,
        WeatherCity = WeatherCity,
        Latitude = Latitude,
        Longitude = Longitude,
        ShowClock = ShowClock,
        ShowWeather = ShowWeather,
        ShowMedia = ShowMedia,
        ShowNotes = ShowNotes,
        WidgetPosition = WidgetPosition,
        WidgetOrder = WidgetLayoutInfo.NormalizeOrder(WidgetOrder),
        FullscreenPauseExemptProcesses = NormalizeProcessNames(FullscreenPauseExemptProcesses),
        StartWithWindows = StartWithWindows
    };

    private static List<string> NormalizeProcessNames(List<string>? rawNames)
    {
        // Missing list falls back to defaults; an explicitly empty list disables the exemption.
        if (rawNames is null)
        {
            return [.. DefaultFullscreenPauseExemptProcesses];
        }

        List<string> result = new(rawNames.Count);
        foreach (string? rawName in rawNames)
        {
            string name = rawName?.Trim() ?? string.Empty;
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                name = name[..^4].TrimEnd();
            }

            if (name.Length > 0 && !result.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(name);
            }
        }

        return result;
    }

    private static string NormalizeChoice(string? value, string[] validChoices, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            string trimmed = value.Trim();
            for (int i = 0; i < validChoices.Length; i++)
            {
                if (string.Equals(trimmed, validChoices[i], StringComparison.OrdinalIgnoreCase))
                {
                    return validChoices[i];
                }
            }
        }

        return fallback;
    }
}
