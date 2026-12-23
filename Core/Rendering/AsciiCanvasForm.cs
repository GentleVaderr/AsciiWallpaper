using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using AsciiWallpaper.Core.Widgets;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AsciiWallpaper.Core.Rendering;

/// <summary>
/// Supported procedural terminal ASCII background effects.
/// </summary>
public enum AsciiEffect
{
    MatrixRain,
    AsciiWave,
    Starfield
}

/// <summary>
/// Borderless monitor-specific WinForms host backed by WebView2 (DirectComposition),
/// sharing a single CoreWebView2Environment across all monitors for minimal RAM usage.
/// </summary>
public sealed class AsciiCanvasForm : Form
{
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const int DefaultFps = 24;
    private const int MinFps = 1;
    private const int MaxFps = 120;

    private static readonly Color TerminalBackground = Color.FromArgb(13, 17, 23);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly int _monitorIndex;
    private readonly Rectangle _monitorBounds;
    private readonly bool _showWidgets;
    private readonly WebView2 _webView;
    private bool _webViewInitialized;
    private bool _isDocumentReady;
    private bool _disposed;

    private AsciiEffect _currentEffect = AsciiEffect.MatrixRain;
    private int _targetFps = DefaultFps;
    private bool _isPaused;

    private WidgetVisibilityState _widgetVisibility = WidgetVisibilityState.AllVisible;
    private WeatherSnapshot? _weatherSnapshot;
    private MediaSnapshot? _mediaSnapshot;
    private string[]? _notesLines;

    public AsciiCanvasForm(int monitorIndex, Rectangle monitorBounds, bool showWidgets = false)
    {
        _monitorIndex = monitorIndex;
        _monitorBounds = monitorBounds;
        _showWidgets = showWidgets;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = TerminalBackground;
        Bounds = monitorBounds;

        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = TerminalBackground
        };

        Controls.Add(_webView);
    }

    public int MonitorIndex => _monitorIndex;

    public Rectangle MonitorBounds => _monitorBounds;

    public bool ShowWidgets => _showWidgets;

    public AsciiEffect CurrentEffect => _currentEffect;

    public int TargetFps => _targetFps;

    public bool IsPaused => _isPaused;

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WsExToolWindow | WsExNoActivate;
            return cp;
        }
    }

    /// <summary>
    /// Initializes WebView2 using the shared CoreWebView2Environment and renders the inline
    /// HTML5 canvas procedural ASCII engine for this monitor.
    /// </summary>
    public async Task InitializeWebViewAsync(CoreWebView2Environment sharedEnvironment)
    {
        if (_disposed || IsDisposed || _webViewInitialized || _webView.IsDisposed)
        {
            return;
        }

        try
        {
            await _webView.EnsureCoreWebView2Async(sharedEnvironment);
            if (_disposed || IsDisposed || _webView.IsDisposed || _webView.CoreWebView2 is null)
            {
                return;
            }

            _webViewInitialized = true;

            CoreWebView2 core = _webView.CoreWebView2;
            CoreWebView2Settings settings = core.Settings;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            settings.IsWebMessageEnabled = true;

            core.NavigationCompleted += OnNavigationCompleted;

            _webView.NavigateToString(BuildInlineHtml(
                ToEffectKey(_currentEffect),
                _targetFps,
                _isPaused,
                _showWidgets));
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][WebView2] Monitor #{_monitorIndex} başlatılamadı: {ex.Message}");
        }
    }

    /// <summary>
    /// Switches the active procedural ASCII effect on this monitor canvas.
    /// </summary>
    public void SetEffect(AsciiEffect effect)
    {
        if (_disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            SafeBeginInvoke(() => SetEffect(effect));
            return;
        }

        if (_currentEffect == effect && _isDocumentReady)
        {
            return;
        }

        _currentEffect = effect;
        PostJsonMessage("setEffect", new EngineCommand("setEffect", ToEffectKey(effect), null, null));
    }

    /// <summary>
    /// Updates the FPS limiter target (1-120 FPS) for the HTML5 canvas render loop.
    /// </summary>
    public void SetFps(int fps)
    {
        if (_disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            SafeBeginInvoke(() => SetFps(fps));
            return;
        }

        int clampedFps = Math.Clamp(fps, MinFps, MaxFps);
        if (_targetFps == clampedFps && _isDocumentReady)
        {
            return;
        }

        _targetFps = clampedFps;
        PostJsonMessage("setFps", new EngineCommand("setFps", null, clampedFps, null));
    }

    /// <summary>
    /// Stops the requestAnimationFrame render loop and widget tick timer completely (0% CPU/GPU).
    /// </summary>
    public void Pause()
    {
        if (_disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            SafeBeginInvoke(Pause);
            return;
        }

        if (_isPaused)
        {
            return;
        }

        _isPaused = true;
        PostJsonMessage("pause", new EngineCommand("pause", null, null, null));
    }

    /// <summary>
    /// Resumes the requestAnimationFrame render loop and widget tick timer.
    /// </summary>
    public void Resume()
    {
        if (_disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            SafeBeginInvoke(Resume);
            return;
        }

        if (!_isPaused)
        {
            return;
        }

        _isPaused = false;
        PostJsonMessage("resume", new EngineCommand("resume", null, null, null));
    }

    /// <summary>
    /// Updates which terminal widgets are visible on this monitor (no-op when ShowWidgets is false).
    /// </summary>
    public void SetWidgetVisibility(WidgetVisibilityState visibility)
    {
        if (!_showWidgets || _disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            SafeBeginInvoke(() => SetWidgetVisibility(visibility));
            return;
        }

        if (Equals(_widgetVisibility, visibility) && _isDocumentReady)
        {
            return;
        }

        _widgetVisibility = visibility;
        PostJsonMessage("setWidgetVisibility", new WidgetVisibilityCommand("setWidgetVisibility", visibility));
    }

    /// <summary>
    /// Pushes updated weather data to the terminal weather box only when data changed.
    /// </summary>
    public void UpdateWeather(WeatherSnapshot snapshot)
    {
        if (!_showWidgets || _disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            SafeBeginInvoke(() => UpdateWeather(snapshot));
            return;
        }

        if (Equals(_weatherSnapshot, snapshot) && _isDocumentReady)
        {
            return;
        }

        _weatherSnapshot = snapshot;
        PostJsonMessage("updateWeather", new WeatherCommand("updateWeather", snapshot));
    }

    /// <summary>
    /// Pushes updated SMTC media metadata/state to the terminal media box only when data changed.
    /// </summary>
    public void UpdateMedia(MediaSnapshot snapshot)
    {
        if (!_showWidgets || _disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            SafeBeginInvoke(() => UpdateMedia(snapshot));
            return;
        }

        if (snapshot.HasSameContentAs(_mediaSnapshot) && _isDocumentReady)
        {
            return;
        }

        _mediaSnapshot = snapshot;
        PostJsonMessage("updateMedia", new MediaCommand("updateMedia", snapshot));
    }

    /// <summary>
    /// Pushes updated terminal notes to the notes box only when lines changed.
    /// </summary>
    public void UpdateNotes(IReadOnlyList<string> lines)
    {
        if (!_showWidgets || _disposed || IsDisposed)
        {
            return;
        }

        string[] copy = lines is string[] arr ? [.. arr] : [.. lines];

        if (InvokeRequired)
        {
            SafeBeginInvoke(() => UpdateNotes(copy));
            return;
        }

        if (_notesLines is not null && _notesLines.AsSpan().SequenceEqual(copy) && _isDocumentReady)
        {
            return;
        }

        _notesLines = copy;
        PostJsonMessage("updateNotes", new NotesCommand("updateNotes", copy));
    }

    private void SafeBeginInvoke(Action action)
    {
        if (_disposed || IsDisposed || !IsHandleCreated)
        {
            return;
        }

        try
        {
            BeginInvoke(action);
        }
        catch (ObjectDisposedException)
        {
            // Form disposed while marshaling.
        }
        catch (InvalidOperationException)
        {
            // Handle not ready or closing.
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_disposed || IsDisposed || !e.IsSuccess)
        {
            return;
        }

        _isDocumentReady = true;

        // Reconcile any state changes that occurred while WebView2 was still loading.
        PostJsonMessage("sync", new EngineCommand(
            "sync",
            ToEffectKey(_currentEffect),
            _targetFps,
            _isPaused));

        if (_showWidgets)
        {
            PostJsonMessage("syncWidgets", new SyncWidgetsCommand(
                "syncWidgets",
                _widgetVisibility,
                _weatherSnapshot,
                _mediaSnapshot,
                _notesLines));
        }
    }

    private void PostJsonMessage<T>(string messageType, T command)
    {
        if (_disposed || IsDisposed || !_isDocumentReady || _webView.IsDisposed || _webView.CoreWebView2 is null)
        {
            return;
        }

        try
        {
            string payload = JsonSerializer.Serialize(command, JsonOptions);
            _webView.CoreWebView2.PostWebMessageAsJson(payload);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][WebView2] Monitor #{_monitorIndex} mesaj gönderilemedi ({messageType}): {ex.Message}");
        }
    }

    private static string ToEffectKey(AsciiEffect effect)
    {
        return effect switch
        {
            AsciiEffect.MatrixRain => "matrix",
            AsciiEffect.AsciiWave => "wave",
            AsciiEffect.Starfield => "starfield",
            _ => "matrix"
        };
    }

    private static string BuildInlineHtml(string initialEffect, int initialFps, bool startPaused, bool showWidgets)
    {
        string pausedLiteral = startPaused ? "true" : "false";
        string widgetsLiteral = showWidgets ? "true" : "false";
        string widgetContainerClass = showWidgets ? string.Empty : "hidden";

        return $$"""
<!DOCTYPE html>
<html lang="tr">
<head>
<meta charset="utf-8" />
<style>
  html, body {
    margin: 0;
    padding: 0;
    width: 100%;
    height: 100%;
    overflow: hidden;
    background-color: #0D1117;
    user-select: none;
  }
  canvas {
    display: block;
    width: 100vw;
    height: 100vh;
  }
  #widgetColumn {
    position: fixed;
    top: 24px;
    right: 24px;
    z-index: 10;
    display: flex;
    flex-direction: column;
    align-items: flex-end;
    gap: 12px;
    pointer-events: none;
  }
  #widgetColumn.hidden,
  .terminal-widget.hidden {
    display: none;
  }
  .terminal-widget {
    background-color: rgba(13, 17, 23, 0.78);
    color: #C9D1D9;
    font-family: 'Cascadia Code', 'Consolas', monospace;
    font-size: 13px;
    line-height: 1.28;
    white-space: pre;
    width: fit-content;
    box-shadow: 0 4px 16px rgba(0, 0, 0, 0.35);
  }
  .t-line {
    display: block;
    white-space: pre;
  }
  .t-row {
    display: flex;
    align-items: stretch;
  }
  .t-cell {
    flex: 1 1 auto;
    min-width: 0;
    overflow: hidden;
    white-space: pre;
    padding: 0 1ch;
  }
  .t-cell-center {
    text-align: center;
  }
  .t-border { color: #2EA043; }
  .t-title  { color: #00FF41; font-weight: 700; }
  .t-accent { color: #00FF41; }
  .t-bright { color: #E6EDF3; }
  .t-muted  { color: #8B949E; }
  .t-warn   { color: #E3B341; }
  .t-cyan   { color: #58A6FF; }
  .t-bar-empty { color: #30363D; }
  #widgetNotes {
    width: 36ch;
  }
  .t-notes-body {
    position: relative;
    box-sizing: border-box;
    width: 100%;
    padding: 2px 2ch;
    white-space: normal;
    display: flex;
    flex-direction: column;
    gap: 3px;
  }
  .t-notes-body::before,
  .t-notes-body::after {
    content: '';
    position: absolute;
    top: -2px;
    bottom: -2px;
    width: 1px;
    background-color: #2EA043;
    pointer-events: none;
  }
  .t-notes-body::before {
    left: calc(0.5ch - 0.5px);
  }
  .t-notes-body::after {
    right: calc(0.5ch - 0.5px);
  }
  .note-item {
    display: flex;
    align-items: flex-start;
    gap: 6px;
    width: 100%;
    min-width: 0;
  }
  .note-bullet {
    flex-shrink: 0;
    color: #00FF41;
  }
  .note-text {
    flex: 1 1 auto;
    min-width: 0;
    color: #E6EDF3;
    white-space: pre-wrap;
    overflow-wrap: anywhere;
    word-break: break-word;
  }
</style>
</head>
<body>
<canvas id="asciiCanvas"></canvas>
<div id="widgetColumn" class="{{widgetContainerClass}}">
  <div id="widgetClock" class="terminal-widget"></div>
  <div id="widgetWeather" class="terminal-widget"></div>
  <div id="widgetMedia" class="terminal-widget"></div>
  <div id="widgetNotes" class="terminal-widget"></div>
</div>
<script>
(() => {
  const canvas = document.getElementById('asciiCanvas');
  const ctx = canvas.getContext('2d', { alpha: false });

  const BG_COLOR = '#0D1117';
  const FONT_FAMILY = "'Cascadia Code', 'Consolas', monospace";

  const MATRIX_CHARS = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz@#$%&*+-=<>[]{}|/:;~^';
  const WAVE_RAMP = ' .:-=+*#%@';
  const WAVE_COLORS = [
    '#0D1117', // ' '
    '#0E2F1B', // '.'
    '#144620', // ':'
    '#1A632A', // '-'
    '#218235', // '='
    '#2BA142', // '+'
    '#39D353', // '*'
    '#00E639', // '#'
    '#00FF41', // '%'
    '#B8FFCB'  // '@'
  ];
  const MATRIX_TAIL_COLORS = [
    '#0B2B16',
    '#124A22',
    '#1C7430',
    '#2EA043',
    '#00E639',
    '#00FF41'
  ];
  const STAR_CHARS = ['.', ',', ':', '+', '*', 'x', '#', '@'];
  const STAR_COLORS = ['#183D24', '#1F5C2F', '#297F3A', '#32A846', '#39D353', '#00E639', '#00FF41', '#E2FFEA'];

  let cssWidth = 1;
  let cssHeight = 1;
  let dpr = 1;

  let fontSize = 16;
  let charWidth = 10;
  let lineHeight = 18;
  let cols = 1;
  let rows = 1;

  let currentEffect = '{{initialEffect}}';
  let targetFps = Math.max(1, Math.min(120, {{initialFps}}));
  let frameInterval = 1000 / targetFps;
  let isPaused = {{pausedLiteral}};
  let rafId = null;
  let lastFrameTime = 0;
  let elapsedTime = 0;

  // --- Matrix Rain state (typed arrays to avoid GC churn) ---
  let mDrops = new Float32Array(0);
  let mSpeeds = new Float32Array(0);
  let mLengths = new Uint8Array(0);
  let mGridChars = new Uint8Array(0);

  // --- Starfield state ---
  let starCount = 0;
  let starX = new Float32Array(0);
  let starY = new Float32Array(0);
  let starZ = new Float32Array(0);
  let starPrevZ = new Float32Array(0);

  // --- Terminal Widget state (Primary Monitor Only) ---
  const showWidgets = {{widgetsLiteral}};
  const widgetColumnEl = document.getElementById('widgetColumn');
  const clockEl = document.getElementById('widgetClock');
  const weatherEl = document.getElementById('widgetWeather');
  const mediaEl = document.getElementById('widgetMedia');
  const notesEl = document.getElementById('widgetNotes');

  const BOX_INNER = 34; // Between ┌ and ┐ (32ch text + 2ch inner side padding)
  const TEXT_MAX = 32;

  const MONTHS_TR = [
    'Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran',
    'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık'
  ];
  const DAYS_TR = [
    'Pazar', 'Pazartesi', 'Salı', 'Çarşamba', 'Perşembe', 'Cuma', 'Cumartesi'
  ];

  // 3-row block-art monospace digits using strictly { ' ', '█', '▀', '▄' }
  const BIG_DIGITS = {
    '0': ['█▀█', '█ █', '█▄█'],
    '1': ['▄█ ', ' █ ', '▄█▄'],
    '2': ['▀▀█', '▄▀▀', '█▄▄'],
    '3': ['▀▀█', ' ▀█', '▄▄█'],
    '4': ['█ █', '▀▀█', '  █'],
    '5': ['█▀▀', '▀▀█', '▄▄█'],
    '6': ['█▀▀', '█▀█', '█▄█'],
    '7': ['▀▀█', '  █', '  █'],
    '8': ['█▀█', '█▀█', '█▄█'],
    '9': ['█▀█', '▀▀█', '▄▄█'],
    ':': [' ',   '▄',   '▀'  ]
  };

  // Fixed 9-char ASCII weather icons (3 rows each)
  const WEATHER_ICONS = {
    'sun':           { cls: 't-warn',   lines: ['  \\ | /  ', ' - (O) - ', '  / | \\  '] },
    'partly-cloudy': { cls: 't-warn',   lines: ['  \\ /    ', ' -(o).-. ', '  (____) '] },
    'cloud':         { cls: 't-bright', lines: ['   .--.  ', ' .(    ).', ' (___.__)'] },
    'fog':           { cls: 't-muted',  lines: ['  _ - _  ', '  - _ -  ', '  _ - _  '] },
    'rain':          { cls: 't-cyan',   lines: ['   .--.  ', ' .(    ).', "  ' ' '  "] },
    'snow':          { cls: 't-bright', lines: ['   .--.  ', ' .(    ).', '  * * *  '] },
    'storm':         { cls: 't-warn',   lines: ['   .--.  ', ' .(    ).', "  / ' /  "] },
    'offline':       { cls: 't-muted',  lines: ['  [ x ]  ', '  -----  ', '  [ ! ]  '] }
  };

  let widgetVisibility = { clock: true, weather: true, media: true, notes: true };
  let weatherState = {
    city: 'Istanbul',
    temperatureC: null,
    windSpeedKmh: null,
    conditionText: 'OFFLINE',
    iconKey: 'offline',
    isOffline: true
  };
  let mediaState = {
    hasMedia: false,
    title: '',
    artist: '',
    status: 'None',
    positionSeconds: 0,
    durationSeconds: 0,
    updatedAtMs: 0
  };
  let notesState = [];
  let widgetTimerId = null;
  let lastClockKey = '';
  let lastMediaProgressKey = '';

  function escapeHtml(text) {
    return String(text)
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;');
  }

  function sanitizeSingleLine(text) {
    return String(text ?? '').replace(/[\r\n\t]+/g, ' ').trim();
  }

  function truncate(text, maxLen) {
    const chars = Array.from(String(text ?? ''));
    if (chars.length <= maxLen) {
      return chars.join('');
    }
    if (maxLen <= 1) {
      return '…';
    }
    return chars.slice(0, maxLen - 1).join('') + '…';
  }

  function padRight(text, width) {
    const clean = truncate(text, width);
    const len = Array.from(clean).length;
    return len < width ? clean + ' '.repeat(width - len) : clean;
  }

  function buildBoxHtml(title, bodyRowsHtml) {
    const titleTag = `[ ${title} ]`;
    const dashCount = Math.max(1, BOX_INNER - 1 - Array.from(titleTag).length);
    const topLine =
      `<div class="t-line"><span class="t-border">┌─</span>` +
      `<span class="t-title">${escapeHtml(titleTag)}</span>` +
      `<span class="t-border">${'─'.repeat(dashCount)}┐</span></div>`;
    const bottomLine =
      `<div class="t-line"><span class="t-border">└${'─'.repeat(BOX_INNER)}┘</span></div>`;

    let rowsHtml = '';
    for (let i = 0; i < bodyRowsHtml.length; i++) {
      const row = bodyRowsHtml[i];
      const cellCls = row.center ? 't-cell t-cell-center' : 't-cell';
      rowsHtml +=
        `<div class="t-line t-row">` +
        `<span class="t-border">│</span>` +
        `<span class="${cellCls}">${row.html}</span>` +
        `<span class="t-border">│</span>` +
        `</div>`;
    }

    return topLine + rowsHtml + bottomLine;
  }

  function formatTwoDigits(n) {
    return n < 10 ? '0' + n : String(n);
  }

  function formatDuration(totalSeconds) {
    const safe = Math.max(0, Math.floor(totalSeconds || 0));
    const hours = Math.floor(safe / 3600);
    const mins = Math.floor((safe % 3600) / 60);
    const secs = safe % 60;
    if (hours > 0) {
      return `${hours}:${formatTwoDigits(mins)}:${formatTwoDigits(secs)}`;
    }
    return `${formatTwoDigits(mins)}:${formatTwoDigits(secs)}`;
  }

  function renderClockWidget(force) {
    if (!showWidgets || !widgetVisibility.clock) {
      return;
    }

    const now = new Date();
    const hh = formatTwoDigits(now.getHours());
    const mm = formatTwoDigits(now.getMinutes());
    const ss = formatTwoDigits(now.getSeconds());
    const timeStr = `${hh}:${mm}:${ss}`;
    const clockKey = `${now.getFullYear()}-${now.getMonth()}-${now.getDate()}-${timeStr}`;
    if (!force && clockKey === lastClockKey) {
      return;
    }
    lastClockKey = clockKey;

    const artRows = ['', '', ''];
    for (let i = 0; i < timeStr.length; i++) {
      const glyph = BIG_DIGITS[timeStr[i]] || BIG_DIGITS['0'];
      const sep = i > 0 ? ' ' : '';
      artRows[0] += sep + glyph[0];
      artRows[1] += sep + glyph[1];
      artRows[2] += sep + glyph[2];
    }

    const dateLine = `${now.getDate()} ${MONTHS_TR[now.getMonth()]} ${now.getFullYear()} • ${DAYS_TR[now.getDay()]}`;

    clockEl.innerHTML = buildBoxHtml('SAAT', [
      { html: '', center: false },
      { html: `<span class="t-accent">${escapeHtml(artRows[0])}</span>`, center: true },
      { html: `<span class="t-accent">${escapeHtml(artRows[1])}</span>`, center: true },
      { html: `<span class="t-accent">${escapeHtml(artRows[2])}</span>`, center: true },
      { html: '', center: false },
      { html: `<span class="t-bright">${escapeHtml(truncate(dateLine, TEXT_MAX))}</span>`, center: true }
    ]);
  }

  function renderWeatherWidget() {
    if (!showWidgets || !widgetVisibility.weather) {
      return;
    }

    const w = weatherState || { city: 'Istanbul', isOffline: true, iconKey: 'offline', conditionText: 'OFFLINE' };
    const icon = WEATHER_ICONS[w.iconKey] || WEATHER_ICONS['offline'];
    const cityText = sanitizeSingleLine(w.city || 'Istanbul');

    let line0Right;
    let line1Right;
    let line2Right;

    if (w.isOffline || w.temperatureC === null || w.temperatureC === undefined) {
      line0Right = `<span class="t-muted">${escapeHtml(padRight('OFFLINE', 21))}</span>`;
      line1Right = `<span class="t-bright">${escapeHtml(padRight(cityText, 21))}</span>`;
      line2Right = `<span class="t-muted">${escapeHtml(padRight('Bağlantı bekleniyor', 21))}</span>`;
    } else {
      const tempStr = `${Number(w.temperatureC).toFixed(1)}°C`;
      const condStr = sanitizeSingleLine(w.conditionText || '');
      const tempAndCond = truncate(`${tempStr}  ${condStr}`, 21);
      const windStr = (w.windSpeedKmh !== null && w.windSpeedKmh !== undefined)
        ? `Rüzgar: ${Number(w.windSpeedKmh).toFixed(1)} km/s`
        : '';

      line0Right = `<span class="t-accent">${escapeHtml(tempStr)}</span>` +
                   `<span class="t-bright">${escapeHtml(padRight(tempAndCond.slice(tempStr.length), Math.max(0, 21 - Array.from(tempStr).length)))}</span>`;
      line1Right = `<span class="t-bright">${escapeHtml(padRight(cityText, 21))}</span>`;
      line2Right = `<span class="t-muted">${escapeHtml(padRight(windStr, 21))}</span>`;
    }

    const iconCls = icon.cls;
    weatherEl.innerHTML = buildBoxHtml('HAVA DURUMU', [
      { html: `<span class="${iconCls}">${escapeHtml(icon.lines[0])}</span>  ${line0Right}`, center: false },
      { html: `<span class="${iconCls}">${escapeHtml(icon.lines[1])}</span>  ${line1Right}`, center: false },
      { html: `<span class="${iconCls}">${escapeHtml(icon.lines[2])}</span>  ${line2Right}`, center: false }
    ]);
  }

  function computeEffectiveMediaPosition() {
    if (!mediaState || !mediaState.hasMedia) {
      return 0;
    }
    let pos = Number(mediaState.positionSeconds) || 0;
    const dur = Number(mediaState.durationSeconds) || 0;
    if (mediaState.status === 'Playing' && mediaState.updatedAtMs > 0) {
      const elapsedSec = Math.max(0, (Date.now() - mediaState.updatedAtMs) / 1000);
      pos += elapsedSec;
    }
    if (dur > 0) {
      pos = Math.min(dur, Math.max(0, pos));
    } else {
      pos = Math.max(0, pos);
    }
    return pos;
  }

  function renderMediaWidget(force) {
    if (!showWidgets || !widgetVisibility.media) {
      return;
    }

    if (!mediaState || !mediaState.hasMedia) {
      if (!force && lastMediaProgressKey === 'NO_MEDIA') {
        return;
      }
      lastMediaProgressKey = 'NO_MEDIA';
      mediaEl.innerHTML = buildBoxHtml('MEDYA', [
        { html: `<span class="t-muted">[ NO MEDIA ]</span>`, center: true }
      ]);
      return;
    }

    const isPlaying = mediaState.status === 'Playing';
    const pos = computeEffectiveMediaPosition();
    const dur = Math.max(0, Number(mediaState.durationSeconds) || 0);
    const roundedPos = Math.floor(pos);
    const mediaKey = `${mediaState.title}|${mediaState.artist}|${mediaState.status}|${roundedPos}|${Math.floor(dur)}`;
    if (!force && mediaKey === lastMediaProgressKey) {
      return;
    }
    lastMediaProgressKey = mediaKey;

    const badgeHtml = isPlaying
      ? `<span class="t-accent">[ ▶ PLAYING ]</span>`
      : `<span class="t-warn">[ ❚❚ PAUSED ]</span>`;

    const titleText = truncate(sanitizeSingleLine(mediaState.title || 'Bilinmeyen Parça'), TEXT_MAX - 2);
    const artistRaw = sanitizeSingleLine(mediaState.artist || '');
    const artistText = artistRaw ? truncate(artistRaw, TEXT_MAX - 2) : '—';

    let progressHtml;
    if (dur > 0) {
      const timeText = `${formatDuration(pos)}/${formatDuration(dur)}`;
      const barSlots = Math.max(10, TEXT_MAX - timeText.length - 3);
      const ratio = Math.max(0, Math.min(1, pos / dur));
      const filled = Math.round(ratio * barSlots);
      const empty = barSlots - filled;
      progressHtml =
        `<span class="t-border">[</span>` +
        `<span class="t-accent">${'█'.repeat(filled)}</span>` +
        `<span class="t-bar-empty">${'░'.repeat(empty)}</span>` +
        `<span class="t-border">]</span> ` +
        `<span class="t-muted">${escapeHtml(timeText)}</span>`;
    } else {
      const barSlots = 22;
      progressHtml =
        `<span class="t-border">[</span>` +
        `<span class="t-bar-empty">${'░'.repeat(barSlots)}</span>` +
        `<span class="t-border">]</span> ` +
        `<span class="t-muted">${isPlaying ? 'LIVE' : '--:--'}</span>`;
    }

    mediaEl.innerHTML = buildBoxHtml('MEDYA', [
      { html: badgeHtml, center: false },
      { html: `<span class="t-accent">♪ </span><span class="t-bright">${escapeHtml(titleText)}</span>`, center: false },
      { html: `<span class="t-muted">  ${escapeHtml(artistText)}</span>`, center: false },
      { html: progressHtml, center: false }
    ]);
  }

  function getValidNoteLines() {
    if (!Array.isArray(notesState)) {
      return [];
    }
    const valid = [];
    for (let i = 0; i < notesState.length; i++) {
      const cleaned = String(notesState[i] ?? '').replace(/[\r\n]+/g, ' ').trim();
      if (cleaned.length > 0) {
        valid.push(cleaned);
      }
    }
    return valid;
  }

  function updateColumnVisibility() {
    if (!showWidgets) {
      widgetColumnEl.classList.add('hidden');
      return;
    }
    const hasVisibleNotes = widgetVisibility.notes && getValidNoteLines().length > 0;
    const anyVisible = widgetVisibility.clock || widgetVisibility.weather || widgetVisibility.media || hasVisibleNotes;
    widgetColumnEl.classList.toggle('hidden', !anyVisible);
  }

  function renderNotesWidget() {
    if (!showWidgets) {
      return;
    }

    const validLines = getValidNoteLines();
    const isVisible = widgetVisibility.notes && validLines.length > 0;
    notesEl.classList.toggle('hidden', !isVisible);

    if (!isVisible) {
      notesEl.innerHTML = '';
      updateColumnVisibility();
      return;
    }

    const titleTag = '[ NOTLAR ]';
    const dashCount = Math.max(1, BOX_INNER - 1 - Array.from(titleTag).length);
    const topLine =
      `<div class="t-line"><span class="t-border">┌─</span>` +
      `<span class="t-title">${escapeHtml(titleTag)}</span>` +
      `<span class="t-border">${'─'.repeat(dashCount)}┐</span></div>`;
    const bottomLine =
      `<div class="t-line"><span class="t-border">└${'─'.repeat(BOX_INNER)}┘</span></div>`;

    let itemsHtml = '';
    for (let i = 0; i < validLines.length; i++) {
      itemsHtml +=
        `<div class="note-item">` +
        `<span class="note-bullet">&gt;</span>` +
        `<span class="note-text">${escapeHtml(validLines[i])}</span>` +
        `</div>`;
    }

    notesEl.innerHTML =
      topLine +
      `<div class="t-notes-body">${itemsHtml}</div>` +
      bottomLine;

    updateColumnVisibility();
  }

  function applyWidgetVisibility() {
    if (!showWidgets) {
      widgetColumnEl.classList.add('hidden');
      stopWidgetTimer();
      return;
    }

    clockEl.classList.toggle('hidden', !widgetVisibility.clock);
    weatherEl.classList.toggle('hidden', !widgetVisibility.weather);
    mediaEl.classList.toggle('hidden', !widgetVisibility.media);

    if (widgetVisibility.clock) renderClockWidget(true);
    if (widgetVisibility.weather) renderWeatherWidget();
    if (widgetVisibility.media) renderMediaWidget(true);
    renderNotesWidget();

    updateColumnVisibility();
    syncWidgetTimer();
  }

  function tickWidgets() {
    if (!showWidgets || isPaused) {
      return;
    }
    if (widgetVisibility.clock) {
      renderClockWidget(false);
    }
    if (widgetVisibility.media && mediaState && mediaState.hasMedia && mediaState.status === 'Playing') {
      renderMediaWidget(false);
    }
  }

  function stopWidgetTimer() {
    if (widgetTimerId !== null) {
      clearInterval(widgetTimerId);
      widgetTimerId = null;
    }
  }

  function syncWidgetTimer() {
    if (!showWidgets || isPaused) {
      stopWidgetTimer();
      return;
    }

    const needsTick = widgetVisibility.clock ||
      (widgetVisibility.media && mediaState && mediaState.hasMedia && mediaState.status === 'Playing');

    if (!needsTick) {
      stopWidgetTimer();
      return;
    }

    if (widgetTimerId === null) {
      tickWidgets();
      widgetTimerId = setInterval(tickWidgets, 1000);
    }
  }

  function randomMatrixCharIndex() {
    return (Math.random() * MATRIX_CHARS.length) | 0;
  }

  function initMatrix() {
    mDrops = new Float32Array(cols);
    mSpeeds = new Float32Array(cols);
    mLengths = new Uint8Array(cols);
    mGridChars = new Uint8Array(cols * rows);

    for (let c = 0; c < cols; c++) {
      mDrops[c] = -Math.random() * rows;
      mSpeeds[c] = 8 + Math.random() * 16;
      mLengths[c] = 10 + ((Math.random() * 18) | 0);
    }

    const total = cols * rows;
    for (let i = 0; i < total; i++) {
      mGridChars[i] = randomMatrixCharIndex();
    }
  }

  function resetStar(i, randomDepth) {
    let x = (Math.random() * 2 - 1);
    let y = (Math.random() * 2 - 1);
    if (Math.abs(x) < 0.04 && Math.abs(y) < 0.04) {
      x = x < 0 ? -0.15 : 0.15;
    }
    const z = randomDepth ? (0.06 + Math.random() * 0.94) : (0.85 + Math.random() * 0.15);
    starX[i] = x;
    starY[i] = y;
    starZ[i] = z;
    starPrevZ[i] = z;
  }

  function initStarfield() {
    starCount = Math.max(140, Math.min(320, Math.floor((cols * rows) / 28)));
    starX = new Float32Array(starCount);
    starY = new Float32Array(starCount);
    starZ = new Float32Array(starCount);
    starPrevZ = new Float32Array(starCount);

    for (let i = 0; i < starCount; i++) {
      resetStar(i, true);
    }
  }

  function configureCanvas() {
    dpr = window.devicePixelRatio || 1;
    cssWidth = Math.max(1, window.innerWidth);
    cssHeight = Math.max(1, window.innerHeight);

    canvas.width = Math.max(1, Math.floor(cssWidth * dpr));
    canvas.height = Math.max(1, Math.floor(cssHeight * dpr));

    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

    fontSize = Math.max(14, Math.min(20, Math.floor(cssWidth / 110)));
    ctx.font = `${fontSize}px ${FONT_FAMILY}`;
    ctx.textBaseline = 'top';
    ctx.textAlign = 'left';

    const measured = ctx.measureText('M').width;
    charWidth = Math.max(8, Math.ceil(measured));
    lineHeight = Math.max(14, Math.ceil(fontSize * 1.18));

    cols = Math.max(1, Math.ceil(cssWidth / charWidth));
    rows = Math.max(1, Math.ceil(cssHeight / lineHeight));

    initMatrix();
    initStarfield();

    ctx.fillStyle = BG_COLOR;
    ctx.fillRect(0, 0, cssWidth, cssHeight);
  }

  function renderMatrix(dt) {
    ctx.fillStyle = BG_COLOR;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const charLen = MATRIX_CHARS.length;
    const paletteMax = MATRIX_TAIL_COLORS.length - 1;

    // Subtle shimmer mutations on a small fraction of grid cells.
    const mutations = Math.max(8, (cols * rows) >> 7);
    const total = cols * rows;
    for (let m = 0; m < mutations; m++) {
      mGridChars[(Math.random() * total) | 0] = (Math.random() * charLen) | 0;
    }

    let lastColor = '';

    for (let c = 0; c < cols; c++) {
      const prevHead = Math.floor(mDrops[c]);
      mDrops[c] += mSpeeds[c] * dt;
      const head = Math.floor(mDrops[c]);
      const len = mLengths[c];

      if (head - len > rows) {
        mDrops[c] = -(2 + Math.random() * (rows * 0.45));
        mSpeeds[c] = 8 + Math.random() * 16;
        mLengths[c] = 10 + ((Math.random() * 18) | 0);
        continue;
      }

      if (head !== prevHead && head >= 0 && head < rows) {
        mGridChars[head * cols + c] = (Math.random() * charLen) | 0;
      }

      const x = c * charWidth;
      const startRow = Math.max(0, head - len);
      const endRow = Math.min(rows - 1, head);

      for (let r = startRow; r <= endRow; r++) {
        const dist = head - r;
        let color;
        if (dist === 0) {
          color = '#D9FFE3';
        } else {
          const ratio = 1 - (dist / len);
          const idx = Math.max(0, Math.min(paletteMax, Math.floor(ratio * (paletteMax + 1))));
          color = MATRIX_TAIL_COLORS[idx];
        }

        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }

        const ch = MATRIX_CHARS[mGridChars[r * cols + c]];
        ctx.fillText(ch, x, r * lineHeight);
      }
    }
  }

  function renderWave(t) {
    ctx.fillStyle = BG_COLOR;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const rampLen = WAVE_RAMP.length;
    const invCols = 1 / Math.max(1, cols);
    const invRows = 1 / Math.max(1, rows);
    const t1 = t * 1.35;
    const t2 = t * 0.95;
    const t3 = t * 1.75;

    let lastColor = '';

    for (let r = 0; r < rows; r++) {
      const ny = r * invRows;
      const dy = (ny - 0.5) * 2.0;
      const wy = Math.cos(r * 0.16 - t2);
      const y = r * lineHeight;

      let runStartCol = -1;
      let runLevel = -1;
      let runText = '';

      for (let c = 0; c < cols; c++) {
        const nx = c * invCols;
        const dx = (nx - 0.5) * 2.0;
        const radial = Math.sqrt(dx * dx + dy * dy);

        const v1 = Math.sin(c * 0.11 + t1);
        const v2 = wy;
        const v3 = Math.sin((c * 0.08 + r * 0.12) + t2);
        const v4 = Math.sin(radial * 7.5 - t3);

        const intensity = (v1 + v2 + v3 + v4) * 0.125 + 0.5;
        const level = Math.max(0, Math.min(rampLen - 1, Math.floor(intensity * rampLen)));

        if (level === 0) {
          if (runStartCol >= 0) {
            const color = WAVE_COLORS[runLevel];
            if (color !== lastColor) {
              ctx.fillStyle = color;
              lastColor = color;
            }
            ctx.fillText(runText, runStartCol * charWidth, y);
            runStartCol = -1;
            runLevel = -1;
            runText = '';
          }
          continue;
        }

        if (level === runLevel) {
          runText += WAVE_RAMP[level];
        } else {
          if (runStartCol >= 0) {
            const color = WAVE_COLORS[runLevel];
            if (color !== lastColor) {
              ctx.fillStyle = color;
              lastColor = color;
            }
            ctx.fillText(runText, runStartCol * charWidth, y);
          }
          runStartCol = c;
          runLevel = level;
          runText = WAVE_RAMP[level];
        }
      }

      if (runStartCol >= 0) {
        const color = WAVE_COLORS[runLevel];
        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }
        ctx.fillText(runText, runStartCol * charWidth, y);
      }
    }
  }

  function renderStarfield(dt) {
    ctx.fillStyle = BG_COLOR;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const halfW = cssWidth * 0.5;
    const halfH = cssHeight * 0.5;
    const projScale = Math.min(halfW, halfH) * 0.95;
    const speed = 0.42 * dt;
    const maxTier = STAR_CHARS.length - 1;

    let lastColor = '';

    for (let i = 0; i < starCount; i++) {
      starPrevZ[i] = starZ[i];
      starZ[i] -= speed * (1.35 - starZ[i] * 0.65);

      if (starZ[i] <= 0.04) {
        resetStar(i, false);
        continue;
      }

      const invZ = 1 / starZ[i];
      const sx = halfW + starX[i] * projScale * invZ;
      const sy = halfH + starY[i] * projScale * invZ;

      if (sx < 0 || sx >= cssWidth || sy < 0 || sy >= cssHeight) {
        resetStar(i, false);
        continue;
      }

      const depthFactor = Math.max(0, Math.min(1, 1 - starZ[i]));
      const tier = Math.min(maxTier, Math.floor(depthFactor * (maxTier + 1)));

      const gridX = Math.floor(sx / charWidth) * charWidth;
      const gridY = Math.floor(sy / lineHeight) * lineHeight;

      // Subtle motion trail for close stars
      if (starZ[i] < 0.32 && starPrevZ[i] > starZ[i]) {
        const prevInvZ = 1 / starPrevZ[i];
        const px = Math.floor((halfW + starX[i] * projScale * prevInvZ) / charWidth) * charWidth;
        const py = Math.floor((halfH + starY[i] * projScale * prevInvZ) / lineHeight) * lineHeight;
        if (px !== gridX || py !== gridY) {
          const trailColor = STAR_COLORS[Math.max(0, tier - 3)];
          if (trailColor !== lastColor) {
            ctx.fillStyle = trailColor;
            lastColor = trailColor;
          }
          ctx.fillText('.', px, py);
        }
      }

      const color = STAR_COLORS[tier];
      if (color !== lastColor) {
        ctx.fillStyle = color;
        lastColor = color;
      }
      ctx.fillText(STAR_CHARS[tier], gridX, gridY);
    }
  }

  function renderFrame(dt) {
    elapsedTime += dt;
    if (currentEffect === 'wave') {
      renderWave(elapsedTime);
    } else if (currentEffect === 'starfield') {
      renderStarfield(dt);
    } else {
      renderMatrix(dt);
    }
  }

  function loop(now) {
    rafId = null;
    if (isPaused) {
      return;
    }

    rafId = requestAnimationFrame(loop);

    if (lastFrameTime === 0) {
      lastFrameTime = now;
      renderFrame(1 / targetFps);
      return;
    }

    const elapsed = now - lastFrameTime;
    if (elapsed < frameInterval) {
      return;
    }

    const dt = Math.min(elapsed, 100) * 0.001;
    lastFrameTime = now - (elapsed % frameInterval);
    renderFrame(dt);
  }

  function startLoop() {
    if (isPaused || rafId !== null) {
      return;
    }
    lastFrameTime = 0;
    rafId = requestAnimationFrame(loop);
  }

  function stopLoop() {
    if (rafId !== null) {
      cancelAnimationFrame(rafId);
      rafId = null;
    }
  }

  function setEffect(effectName) {
    if (effectName !== 'matrix' && effectName !== 'wave' && effectName !== 'starfield') {
      return;
    }
    if (currentEffect === effectName) {
      return;
    }
    currentEffect = effectName;
    if (effectName === 'matrix') {
      initMatrix();
    } else if (effectName === 'starfield') {
      initStarfield();
    }
    if (!isPaused) {
      renderFrame(1 / targetFps);
    }
  }

  function setFps(fps) {
    const parsed = Number(fps);
    if (!Number.isFinite(parsed)) {
      return;
    }
    targetFps = Math.max(1, Math.min(120, Math.round(parsed)));
    frameInterval = 1000 / targetFps;
  }

  function pause() {
    if (isPaused) {
      return;
    }
    isPaused = true;
    stopLoop();
    stopWidgetTimer();
  }

  function resume() {
    if (!isPaused) {
      return;
    }
    isPaused = false;
    startLoop();
    if (showWidgets) {
      renderClockWidget(false);
      renderMediaWidget(false);
      syncWidgetTimer();
    }
  }

  function updateVisibility(vis) {
    if (!vis || typeof vis !== 'object') {
      return;
    }
    widgetVisibility = {
      clock: vis.clock !== false,
      weather: vis.weather !== false,
      media: vis.media !== false,
      notes: vis.notes !== false
    };
    applyWidgetVisibility();
  }

  function updateWeather(weather) {
    if (!weather || typeof weather !== 'object') {
      return;
    }
    weatherState = weather;
    renderWeatherWidget();
  }

  function updateMedia(media) {
    if (!media || typeof media !== 'object') {
      return;
    }
    mediaState = media;
    renderMediaWidget(true);
    syncWidgetTimer();
  }

  function updateNotes(notes) {
    notesState = Array.isArray(notes) ? notes : [];
    renderNotesWidget();
  }

  function handleCommand(cmd) {
    if (!cmd || typeof cmd !== 'object') {
      return;
    }

    switch (cmd.type) {
      case 'setEffect':
        setEffect(cmd.effect);
        break;
      case 'setFps':
        setFps(cmd.fps);
        break;
      case 'pause':
        pause();
        break;
      case 'resume':
        resume();
        break;
      case 'sync':
        if (cmd.fps !== null && cmd.fps !== undefined) {
          setFps(cmd.fps);
        }
        if (cmd.effect) {
          setEffect(cmd.effect);
        }
        if (cmd.paused === true) {
          pause();
        } else if (cmd.paused === false) {
          resume();
        }
        break;
      case 'setWidgetVisibility':
        updateVisibility(cmd.visibility);
        break;
      case 'updateWeather':
        updateWeather(cmd.weather);
        break;
      case 'updateMedia':
        updateMedia(cmd.media);
        break;
      case 'updateNotes':
        updateNotes(cmd.notes);
        break;
      case 'syncWidgets':
        if (cmd.weather) {
          weatherState = cmd.weather;
        }
        if (cmd.media) {
          mediaState = cmd.media;
        }
        if (Array.isArray(cmd.notes)) {
          notesState = cmd.notes;
        }
        if (cmd.visibility) {
          updateVisibility(cmd.visibility);
        } else {
          applyWidgetVisibility();
        }
        break;
    }
  }

  // Support both PostWebMessageAsJson and ExecuteScriptAsync invocations.
  window.asciiEngine = { setEffect, setFps, pause, resume };

  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.addEventListener('message', (event) => {
      handleCommand(event.data);
    });
  }

  window.addEventListener('resize', () => {
    configureCanvas();
    if (!isPaused) {
      renderFrame(1 / targetFps);
    }
  });

  configureCanvas();
  if (showWidgets) {
    applyWidgetVisibility();
  }
  if (!isPaused) {
    startLoop();
  }
})();
</script>
</body>
</html>
""";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _isDocumentReady = false;

            if (!_webView.IsDisposed)
            {
                if (_webView.CoreWebView2 is not null)
                {
                    _webView.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
                }

                _webView.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private sealed record EngineCommand(string type, string? effect, int? fps, bool? paused);
    private sealed record WidgetVisibilityCommand(string type, WidgetVisibilityState visibility);
    private sealed record WeatherCommand(string type, WeatherSnapshot weather);
    private sealed record MediaCommand(string type, MediaSnapshot media);
    private sealed record NotesCommand(string type, IReadOnlyList<string> notes);
    private sealed record SyncWidgetsCommand(
        string type,
        WidgetVisibilityState visibility,
        WeatherSnapshot? weather,
        MediaSnapshot? media,
        IReadOnlyList<string>? notes);
}
