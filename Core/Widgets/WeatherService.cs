using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace AsciiWallpaper.Core.Widgets;

/// <summary>
/// Resolved geographic coordinates returned by Open-Meteo Geocoding API.
/// </summary>
public sealed record GeocodingResult(
    string Name,
    string? Country,
    double Latitude,
    double Longitude);

/// <summary>
/// Periodically fetches current weather from Open-Meteo (API-key-free) every 20 minutes.
/// Silently retains the last valid reading or an OFFLINE state if the network is unavailable.
/// </summary>
public sealed class WeatherService : IDisposable
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private readonly object _syncRoot = new();
    private readonly HttpClient _httpClient;
    private readonly CancellationTokenSource _cts = new();

    private string _cityName;
    private double _latitude;
    private double _longitude;
    private WeatherSnapshot _currentSnapshot;
    private bool _hasValidReading;
    private bool _started;
    private bool _disposed;

    public WeatherService(
        string cityName = "Istanbul",
        double latitude = 41.0082,
        double longitude = 28.9784)
    {
        _cityName = string.IsNullOrWhiteSpace(cityName) ? "Istanbul" : cityName.Trim();
        _latitude = latitude;
        _longitude = longitude;
        _currentSnapshot = WeatherSnapshot.Offline(_cityName);

        _httpClient = new HttpClient
        {
            Timeout = RequestTimeout
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("AsciiWallpaper/1.0");
    }

    public event Action<WeatherSnapshot>? WeatherUpdated;

    public WeatherSnapshot CurrentSnapshot
    {
        get
        {
            lock (_syncRoot)
            {
                return _currentSnapshot;
            }
        }
    }

    public void Start()
    {
        lock (_syncRoot)
        {
            if (_started || _disposed)
            {
                return;
            }

            _started = true;
        }

        _ = RunRefreshLoopAsync(_cts.Token);
    }

    public void UpdateLocation(string cityName, double latitude, double longitude)
    {
        bool shouldRefresh;
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            _cityName = string.IsNullOrWhiteSpace(cityName) ? "Istanbul" : cityName.Trim();
            _latitude = latitude;
            _longitude = longitude;
            _hasValidReading = false;
            shouldRefresh = _started;
        }

        if (shouldRefresh)
        {
            _ = FetchOnceAsync(_cts.Token);
        }
    }

    /// <summary>
    /// Resolves a city name to latitude and longitude using the API-key-free Open-Meteo Geocoding API.
    /// Returns <see langword="null"/> if the city is not found or the request fails.
    /// </summary>
    public async Task<GeocodingResult?> SearchCityAsync(string cityName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(cityName))
        {
            return null;
        }

        lock (_syncRoot)
        {
            if (_disposed)
            {
                return null;
            }
        }

        string trimmedCity = cityName.Trim();
        string url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(trimmedCity)}&count=1&language=tr";

        try
        {
            using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                _cts.Token,
                cancellationToken);

            using HttpResponseMessage response = await _httpClient
                .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, linkedCts.Token)
                .ConfigureAwait(false);

            response.EnsureSuccessStatusCode();

            await using Stream stream = await response.Content
                .ReadAsStreamAsync(linkedCts.Token)
                .ConfigureAwait(false);

            using JsonDocument doc = await JsonDocument
                .ParseAsync(stream, cancellationToken: linkedCts.Token)
                .ConfigureAwait(false);

            if (!doc.RootElement.TryGetProperty("results", out JsonElement results)
                || results.ValueKind != JsonValueKind.Array
                || results.GetArrayLength() == 0)
            {
                return null;
            }

            JsonElement first = results[0];
            double? lat = TryReadDouble(first, "latitude");
            double? lon = TryReadDouble(first, "longitude");
            if (!lat.HasValue || !lon.HasValue)
            {
                return null;
            }

            string resolvedName = trimmedCity;
            if (first.TryGetProperty("name", out JsonElement nameEl)
                && nameEl.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(nameEl.GetString()))
            {
                resolvedName = nameEl.GetString()!.Trim();
            }

            string? country = null;
            if (first.TryGetProperty("country", out JsonElement countryEl)
                && countryEl.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(countryEl.GetString()))
            {
                country = countryEl.GetString()!.Trim();
            }

            return new GeocodingResult(resolvedName, country, lat.Value, lon.Value);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Weather] Şehir araması başarısız ({trimmedCity}): {ex.Message}");
            return null;
        }
    }

    private async Task RunRefreshLoopAsync(CancellationToken cancellationToken)
    {
        await FetchOnceAsync(cancellationToken).ConfigureAwait(false);

        using PeriodicTimer timer = new(RefreshInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                await FetchOnceAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    private async Task FetchOnceAsync(CancellationToken cancellationToken)
    {
        string city;
        double lat;
        double lon;
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            city = _cityName;
            lat = _latitude;
            lon = _longitude;
        }

        string url = string.Create(
            CultureInfo.InvariantCulture,
            $"https://api.open-meteo.com/v1/forecast?latitude={lat:F4}&longitude={lon:F4}&current=temperature_2m,wind_speed_10m,weather_code&timezone=auto");

        try
        {
            using HttpResponseMessage response = await _httpClient
                .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            response.EnsureSuccessStatusCode();

            await using Stream stream = await response.Content
                .ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);

            using JsonDocument doc = await JsonDocument
                .ParseAsync(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            if (!doc.RootElement.TryGetProperty("current", out JsonElement current))
            {
                HandleFetchFailure(city);
                return;
            }

            double? temp = TryReadDouble(current, "temperature_2m");
            double? wind = TryReadDouble(current, "wind_speed_10m");
            int? wmoCode = TryReadInt(current, "weather_code");

            if (!temp.HasValue || !wmoCode.HasValue)
            {
                HandleFetchFailure(city);
                return;
            }

            (string conditionText, string iconKey) = MapWmoCode(wmoCode.Value);
            WeatherSnapshot next = new(
                City: city,
                TemperatureC: Math.Round(temp.Value, 1),
                WindSpeedKmh: wind.HasValue ? Math.Round(wind.Value, 1) : null,
                WeatherCode: wmoCode.Value,
                ConditionText: conditionText,
                IconKey: iconKey,
                IsOffline: false);

            PublishIfChanged(next, isValidReading: true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal cancellation on dispose.
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Weather] Open-Meteo verisi alınamadı: {ex.Message}");
            HandleFetchFailure(city);
        }
    }

    private void HandleFetchFailure(string city)
    {
        lock (_syncRoot)
        {
            if (_disposed || _hasValidReading)
            {
                // Preserve the last valid reading silently when offline.
                return;
            }
        }

        PublishIfChanged(WeatherSnapshot.Offline(city), isValidReading: false);
    }

    private void PublishIfChanged(WeatherSnapshot next, bool isValidReading)
    {
        bool changed;
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            if (isValidReading)
            {
                _hasValidReading = true;
            }

            changed = !Equals(_currentSnapshot, next);
            if (changed)
            {
                _currentSnapshot = next;
            }
        }

        if (changed)
        {
            WeatherUpdated?.Invoke(next);
        }
    }

    private static double? TryReadDouble(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out JsonElement value)
            && value.ValueKind == JsonValueKind.Number
            && value.TryGetDouble(out double parsed))
        {
            return parsed;
        }

        return null;
    }

    private static int? TryReadInt(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out JsonElement value)
            && value.ValueKind == JsonValueKind.Number)
        {
            if (value.TryGetInt32(out int intVal))
            {
                return intVal;
            }

            if (value.TryGetDouble(out double dblVal))
            {
                return (int)Math.Round(dblVal);
            }
        }

        return null;
    }

    private static (string ConditionText, string IconKey) MapWmoCode(int code)
    {
        return code switch
        {
            0 => ("Açık", "sun"),
            1 => ("Az Bulutlu", "partly-cloudy"),
            2 => ("Parçalı Bulutlu", "partly-cloudy"),
            3 => ("Kapalı", "cloud"),
            45 or 48 => ("Sisli", "fog"),
            51 or 53 or 55 => ("Çiseleme", "rain"),
            56 or 57 => ("Dondurucu Çis.", "rain"),
            61 or 63 or 65 => ("Yağmurlu", "rain"),
            66 or 67 => ("Buzlu Yağmur", "rain"),
            71 or 73 or 75 or 77 => ("Kar Yağışlı", "snow"),
            80 or 81 or 82 => ("Sağanak", "rain"),
            85 or 86 => ("Kar Sağanağı", "snow"),
            95 => ("Fırtınalı", "storm"),
            96 or 99 => ("Dolu Fırtınası", "storm"),
            _ => ("Bilinmiyor", "cloud")
        };
    }

    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        try
        {
            _cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Ignore.
        }

        _cts.Dispose();
        _httpClient.Dispose();
    }
}
