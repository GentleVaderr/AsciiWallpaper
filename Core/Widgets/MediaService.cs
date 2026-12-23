using System.Diagnostics;
using Windows.Media.Control;

namespace AsciiWallpaper.Core.Widgets;

/// <summary>
/// Event-driven Windows SMTC (GlobalSystemMediaTransportControlsSessionManager) observer and controller.
/// Uses zero polling and notifies subscribers only when active media metadata or playback state changes.
/// </summary>
public sealed class MediaService : IDisposable
{
    private readonly object _syncRoot = new();
    private readonly SemaphoreSlim _refreshGate = new(1, 1);

    private GlobalSystemMediaTransportControlsSessionManager? _sessionManager;
    private GlobalSystemMediaTransportControlsSession? _activeSession;
    private MediaSnapshot _currentSnapshot = MediaSnapshot.Empty;
    private bool _started;
    private bool _disposed;

    public event Action<MediaSnapshot>? MediaUpdated;

    public MediaSnapshot CurrentSnapshot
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

        _ = InitializeAsync();
    }

    public async Task<bool> PlayPauseAsync()
    {
        GlobalSystemMediaTransportControlsSession? session = GetSessionForControl();
        if (session is null)
        {
            return false;
        }

        try
        {
            return await session.TryTogglePlayPauseAsync();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Media] PlayPause başarısız: {ex.Message}");
            return false;
        }
    }

    public async Task<bool> NextAsync()
    {
        GlobalSystemMediaTransportControlsSession? session = GetSessionForControl();
        if (session is null)
        {
            return false;
        }

        try
        {
            return await session.TrySkipNextAsync();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Media] Sonraki parça başarısız: {ex.Message}");
            return false;
        }
    }

    public async Task<bool> PreviousAsync()
    {
        GlobalSystemMediaTransportControlsSession? session = GetSessionForControl();
        if (session is null)
        {
            return false;
        }

        try
        {
            return await session.TrySkipPreviousAsync();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Media] Önceki parça başarısız: {ex.Message}");
            return false;
        }
    }

    private GlobalSystemMediaTransportControlsSession? GetSessionForControl()
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return null;
            }

            if (_activeSession is not null)
            {
                return _activeSession;
            }

            return _sessionManager?.GetCurrentSession();
        }
    }

    private async Task InitializeAsync()
    {
        try
        {
            GlobalSystemMediaTransportControlsSessionManager manager =
                await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();

            lock (_syncRoot)
            {
                if (_disposed)
                {
                    return;
                }

                _sessionManager = manager;
                _sessionManager.CurrentSessionChanged += OnCurrentSessionChanged;
                _sessionManager.SessionsChanged += OnSessionsChanged;
            }

            AttachCurrentSession();
            await RefreshSnapshotAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Media] SMTC başlatılamadı: {ex.Message}");
        }
    }

    private void OnCurrentSessionChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        CurrentSessionChangedEventArgs args)
    {
        AttachCurrentSession();
        _ = RefreshSnapshotAsync();
    }

    private void OnSessionsChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        SessionsChangedEventArgs args)
    {
        AttachCurrentSession();
        _ = RefreshSnapshotAsync();
    }

    private void OnMediaPropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        MediaPropertiesChangedEventArgs args)
    {
        _ = RefreshSnapshotAsync();
    }

    private void OnPlaybackInfoChanged(
        GlobalSystemMediaTransportControlsSession sender,
        PlaybackInfoChangedEventArgs args)
    {
        _ = RefreshSnapshotAsync();
    }

    private void OnTimelinePropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        TimelinePropertiesChangedEventArgs args)
    {
        _ = RefreshSnapshotAsync();
    }

    private void AttachCurrentSession()
    {
        lock (_syncRoot)
        {
            if (_disposed || _sessionManager is null)
            {
                return;
            }

            GlobalSystemMediaTransportControlsSession? nextSession;
            try
            {
                nextSession = _sessionManager.GetCurrentSession();
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"[AsciiWallpaper][Media] Aktif SMTC oturumu alınamadı: {ex.Message}");
                nextSession = null;
            }

            if (ReferenceEquals(_activeSession, nextSession))
            {
                return;
            }

            DetachActiveSessionLocked();

            if (nextSession is not null)
            {
                _activeSession = nextSession;
                _activeSession.MediaPropertiesChanged += OnMediaPropertiesChanged;
                _activeSession.PlaybackInfoChanged += OnPlaybackInfoChanged;
                _activeSession.TimelinePropertiesChanged += OnTimelinePropertiesChanged;
            }
        }
    }

    private void DetachActiveSessionLocked()
    {
        if (_activeSession is null)
        {
            return;
        }

        try
        {
            _activeSession.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            _activeSession.PlaybackInfoChanged -= OnPlaybackInfoChanged;
            _activeSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Media] SMTC olayları ayrılırken hata: {ex.Message}");
        }

        _activeSession = null;
    }

    private async Task RefreshSnapshotAsync()
    {
        if (_disposed)
        {
            return;
        }

        bool gateAcquired = false;
        try
        {
            await _refreshGate.WaitAsync().ConfigureAwait(false);
            gateAcquired = true;

            GlobalSystemMediaTransportControlsSession? session;
            lock (_syncRoot)
            {
                if (_disposed)
                {
                    return;
                }

                session = _activeSession;
            }

            if (session is null)
            {
                PublishIfChanged(MediaSnapshot.Empty);
                return;
            }

            GlobalSystemMediaTransportControlsSessionPlaybackInfo? playbackInfo = null;
            GlobalSystemMediaTransportControlsSessionTimelineProperties? timeline = null;
            GlobalSystemMediaTransportControlsSessionMediaProperties? mediaProps = null;

            try
            {
                playbackInfo = session.GetPlaybackInfo();
                timeline = session.GetTimelineProperties();
                mediaProps = await session.TryGetMediaPropertiesAsync();
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"[AsciiWallpaper][Media] SMTC bilgisi okunamadı: {ex.Message}");
                return;
            }

            GlobalSystemMediaTransportControlsSessionPlaybackStatus rawStatus =
                playbackInfo?.PlaybackStatus ?? GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed;

            if (rawStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed
                || rawStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped)
            {
                PublishIfChanged(MediaSnapshot.Empty);
                return;
            }

            string title = mediaProps?.Title?.Trim() ?? string.Empty;
            string artist = mediaProps?.Artist?.Trim() ?? string.Empty;

            if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(artist))
            {
                PublishIfChanged(MediaSnapshot.Empty);
                return;
            }

            string status = rawStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                ? "Playing"
                : "Paused";

            double startSec = timeline is not null ? Math.Max(0, timeline.StartTime.TotalSeconds) : 0;
            double endSec = timeline is not null ? Math.Max(0, timeline.EndTime.TotalSeconds) : 0;
            double durationSec = Math.Max(0, endSec - startSec);
            double rawPosSec = timeline is not null ? timeline.Position.TotalSeconds - startSec : 0;
            double positionSec = durationSec > 0
                ? Math.Clamp(rawPosSec, 0, durationSec)
                : Math.Max(0, rawPosSec);

            long updatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (timeline is not null && timeline.LastUpdatedTime.Year >= 2000)
            {
                updatedAtMs = timeline.LastUpdatedTime.ToUnixTimeMilliseconds();
            }

            MediaSnapshot snapshot = new(
                HasMedia: true,
                Title: string.IsNullOrEmpty(title) ? "Bilinmeyen Parça" : title,
                Artist: artist,
                Status: status,
                PositionSeconds: Math.Round(positionSec, 1),
                DurationSeconds: Math.Round(durationSec, 1),
                UpdatedAtMs: updatedAtMs);

            PublishIfChanged(snapshot);
        }
        catch (ObjectDisposedException)
        {
            // Disposed while refreshing.
        }
        finally
        {
            if (gateAcquired)
            {
                try
                {
                    _refreshGate.Release();
                }
                catch (ObjectDisposedException)
                {
                    // Disposed during shutdown.
                }
            }
        }
    }

    private void PublishIfChanged(MediaSnapshot next)
    {
        bool changed;
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            changed = !next.HasSameContentAs(_currentSnapshot);
            if (changed)
            {
                _currentSnapshot = next;
            }
        }

        if (changed)
        {
            MediaUpdated?.Invoke(next);
        }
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
            DetachActiveSessionLocked();

            if (_sessionManager is not null)
            {
                try
                {
                    _sessionManager.CurrentSessionChanged -= OnCurrentSessionChanged;
                    _sessionManager.SessionsChanged -= OnSessionsChanged;
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning($"[AsciiWallpaper][Media] SMTC yöneticisi ayrılırken hata: {ex.Message}");
                }

                _sessionManager = null;
            }
        }

        _refreshGate.Dispose();
    }
}
