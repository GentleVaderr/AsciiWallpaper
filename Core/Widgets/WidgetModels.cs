using System.Text.Json.Serialization;

namespace AsciiWallpaper.Core.Widgets;

/// <summary>
/// Visibility toggle state for each desktop terminal widget.
/// </summary>
public sealed record WidgetVisibilityState(
    [property: JsonPropertyName("clock")] bool Clock,
    [property: JsonPropertyName("weather")] bool Weather,
    [property: JsonPropertyName("media")] bool Media,
    [property: JsonPropertyName("notes")] bool Notes)
{
    public static WidgetVisibilityState AllVisible { get; } = new(true, true, true, true);
}

/// <summary>
/// Desktop anchor position and display ordering for terminal widgets.
/// </summary>
public sealed record WidgetLayoutState(
    [property: JsonPropertyName("position")] string Position,
    [property: JsonPropertyName("order")] string[] Order)
{
    public static WidgetLayoutState Default { get; } = new(
        Position: "TopRight",
        Order: ["Clock", "Weather", "Media", "Notes"]);

    public bool HasSameLayoutAs(WidgetLayoutState? other)
    {
        if (other is null)
        {
            return false;
        }

        return string.Equals(Position, other.Position, StringComparison.Ordinal)
            && Order.AsSpan().SequenceEqual(other.Order);
    }
}

/// <summary>
/// Immutable snapshot of weather data returned by Open-Meteo.
/// </summary>
public sealed record WeatherSnapshot(
    [property: JsonPropertyName("city")] string City,
    [property: JsonPropertyName("temperatureC")] double? TemperatureC,
    [property: JsonPropertyName("windSpeedKmh")] double? WindSpeedKmh,
    [property: JsonPropertyName("weatherCode")] int? WeatherCode,
    [property: JsonPropertyName("conditionText")] string ConditionText,
    [property: JsonPropertyName("iconKey")] string IconKey,
    [property: JsonPropertyName("isOffline")] bool IsOffline)
{
    public static WeatherSnapshot Offline(string city) => new(
        City: city,
        TemperatureC: null,
        WindSpeedKmh: null,
        WeatherCode: null,
        ConditionText: "OFFLINE",
        IconKey: "offline",
        IsOffline: true);
}

/// <summary>
/// Immutable snapshot of active Windows SMTC media session metadata and playback state.
/// </summary>
public sealed record MediaSnapshot(
    [property: JsonPropertyName("hasMedia")] bool HasMedia,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("artist")] string Artist,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("positionSeconds")] double PositionSeconds,
    [property: JsonPropertyName("durationSeconds")] double DurationSeconds,
    [property: JsonPropertyName("updatedAtMs")] long UpdatedAtMs)
{
    public static MediaSnapshot Empty { get; } = new(
        HasMedia: false,
        Title: string.Empty,
        Artist: string.Empty,
        Status: "None",
        PositionSeconds: 0,
        DurationSeconds: 0,
        UpdatedAtMs: 0);

    /// <summary>
    /// Compares meaningful media state changes to avoid redundant WebView2 IPC traffic.
    /// </summary>
    public bool HasSameContentAs(MediaSnapshot? other)
    {
        if (other is null)
        {
            return false;
        }

        bool timelineAnchorSame = !HasMedia
            || !string.Equals(Status, "Playing", StringComparison.Ordinal)
            || Math.Abs(UpdatedAtMs - other.UpdatedAtMs) < 1000;

        return HasMedia == other.HasMedia
            && string.Equals(Title, other.Title, StringComparison.Ordinal)
            && string.Equals(Artist, other.Artist, StringComparison.Ordinal)
            && string.Equals(Status, other.Status, StringComparison.Ordinal)
            && Math.Abs(PositionSeconds - other.PositionSeconds) < 0.5
            && Math.Abs(DurationSeconds - other.DurationSeconds) < 0.5
            && timelineAnchorSame;
    }
}
