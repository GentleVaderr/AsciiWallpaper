using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AsciiWallpaper.Core.Config;

/// <summary>
/// Loads and persists <see cref="AppSettings"/> in %AppData%\AsciiWallpaper\settings.json.
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly object _syncRoot = new();
    private readonly string _settingsFilePath;
    private AppSettings _current;

    public SettingsService()
    {
        string appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AsciiWallpaper");
        _settingsFilePath = Path.Combine(appDataDir, "settings.json");
        _current = LoadFromDisk();
    }

    public string SettingsFilePath => _settingsFilePath;

    public AppSettings Current
    {
        get
        {
            lock (_syncRoot)
            {
                return _current.Clone();
            }
        }
    }

    public AppSettings Reload()
    {
        lock (_syncRoot)
        {
            _current = LoadFromDisk();
            return _current.Clone();
        }
    }

    public bool Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        AppSettings normalized = settings.Clone();
        normalized.Normalize();

        try
        {
            string? directory = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(normalized, SerializerOptions);
            string tempPath = _settingsFilePath + ".tmp";
            File.WriteAllText(tempPath, json, Utf8NoBom);
            File.Move(tempPath, _settingsFilePath, overwrite: true);

            lock (_syncRoot)
            {
                _current = normalized;
            }

            return true;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Settings] Ayarlar kaydedilemedi: {ex.Message}");
            return false;
        }
    }

    private AppSettings LoadFromDisk()
    {
        try
        {
            if (!File.Exists(_settingsFilePath))
            {
                AppSettings defaults = new();
                defaults.Normalize();
                TryWriteInitialFile(defaults);
                return defaults;
            }

            string json = File.ReadAllText(_settingsFilePath, Encoding.UTF8);
            AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
            AppSettings result = loaded ?? new AppSettings();
            result.Normalize();
            return result;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Settings] settings.json okunamadı, varsayılanlar kullanılıyor: {ex.Message}");
            AppSettings fallback = new();
            fallback.Normalize();
            return fallback;
        }
    }

    private void TryWriteInitialFile(AppSettings defaults)
    {
        try
        {
            string? directory = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(defaults, SerializerOptions);
            File.WriteAllText(_settingsFilePath, json, Utf8NoBom);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Settings] Varsayılan settings.json oluşturulamadı: {ex.Message}");
        }
    }
}
