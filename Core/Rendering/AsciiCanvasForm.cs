using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using AsciiWallpaper.Core.Config;
using AsciiWallpaper.Core.Engine;
using AsciiWallpaper.Core.Widgets;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AsciiWallpaper.Core.Rendering;

/// <summary>
/// Supported procedural and custom terminal ASCII background effects.
/// </summary>
public enum AsciiEffect
{
    MatrixRain,
    AsciiWave,
    Starfield,
    StarryNight,
    OceanWaves,
    RippleWaves,
    PlasmaFlow,
    RainStorm,
    GameOfLife,
    SpinningDonut,
    Fire,
    CustomGif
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
    private ColorTheme _currentTheme = ColorTheme.TerminalGreen;
    private ThemePalette _currentPalette = ColorThemeInfo.GetPalette(ColorTheme.TerminalGreen);
    private EffectParamsPayload _effectParams = EffectParamsPayload.Default;
    private int _targetFps = DefaultFps;
    private bool _isPaused;
    private GifAsciiData? _gifData;

    private WidgetVisibilityState _widgetVisibility = WidgetVisibilityState.AllVisible;
    private WidgetLayoutState _widgetLayout = WidgetLayoutState.Default;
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

    public ColorTheme CurrentTheme => _currentTheme;

    public int TargetFps => _targetFps;

    public bool IsPaused => _isPaused;

    /// <summary>
    /// Returns the persistent per-user WebView2 UserDataFolder under %LocalAppData%\AsciiWallpaper\WebView2
    /// so portable/single-file executables never create side-by-side *.WebView2 folders.
    /// </summary>
    public static string GetWebViewUserDataFolder()
    {
        string folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AsciiWallpaper",
            "WebView2");
        Directory.CreateDirectory(folder);
        return folder;
    }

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
                _currentPalette,
                _effectParams,
                _targetFps,
                _isPaused,
                _showWidgets,
                _widgetLayout));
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
        PostJsonMessage("setEffect", new EngineCommand("setEffect", ToEffectKey(effect), null, null, null, null));
    }

    /// <summary>
    /// Updates the active color theme using a preset enum value.
    /// </summary>
    public void SetTheme(ColorTheme theme)
    {
        _currentTheme = theme;
        SetThemePalette(ColorThemeInfo.GetPalette(theme));
    }

    /// <summary>
    /// Updates the active multi-color palette (preset or Custom + opacity) immediately across canvas and widgets.
    /// </summary>
    public void SetThemePalette(ThemePalette palette)
    {
        if (_disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            SafeBeginInvoke(() => SetThemePalette(palette));
            return;
        }

        if (Equals(_currentPalette, palette) && _isDocumentReady)
        {
            return;
        }

        _currentPalette = palette;
        PostJsonMessage("setTheme", new EngineCommand("setTheme", null, palette, null, null, null));
    }

    /// <summary>
    /// Updates effect-specific parameters (SpinningDonut & Fire) immediately without restarting.
    /// </summary>
    public void SetEffectParams(EffectParamsPayload effectParams)
    {
        if (_disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            SafeBeginInvoke(() => SetEffectParams(effectParams));
            return;
        }

        if (Equals(_effectParams, effectParams) && _isDocumentReady)
        {
            return;
        }

        _effectParams = effectParams;
        PostJsonMessage("setEffectParams", new EngineCommand("setEffectParams", null, null, effectParams, null, null));
    }

    /// <summary>
    /// Pushes pre-converted GIF ASCII frames and per-frame delays to the WebView2 canvas.
    /// </summary>
    public void SetGifData(GifAsciiData? gifData)
    {
        if (_disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            SafeBeginInvoke(() => SetGifData(gifData));
            return;
        }

        _gifData = gifData;
        if (gifData is null)
        {
            PostJsonMessage("setGifData", new GifDataCommand("setGifData", [], [], 0, 0));
        }
        else
        {
            PostJsonMessage("setGifData", new GifDataCommand(
                "setGifData",
                gifData.Frames,
                gifData.DelaysMs,
                gifData.Columns,
                gifData.Rows));
        }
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
        PostJsonMessage("setFps", new EngineCommand("setFps", null, null, null, clampedFps, null));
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
        PostJsonMessage("pause", new EngineCommand("pause", null, null, null, null, null));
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
        PostJsonMessage("resume", new EngineCommand("resume", null, null, null, null, null));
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
    /// Updates widget container anchor position and display order on this monitor (no-op when ShowWidgets is false).
    /// </summary>
    public void SetWidgetLayout(WidgetLayoutState layout)
    {
        if (!_showWidgets || _disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            SafeBeginInvoke(() => SetWidgetLayout(layout));
            return;
        }

        if (layout.HasSameLayoutAs(_widgetLayout) && _isDocumentReady)
        {
            return;
        }

        _widgetLayout = layout;
        PostJsonMessage("setWidgetLayout", new WidgetLayoutCommand("setWidgetLayout", layout));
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
        if (_gifData is not null)
        {
            PostJsonMessage("setGifData", new GifDataCommand(
                "setGifData",
                _gifData.Frames,
                _gifData.DelaysMs,
                _gifData.Columns,
                _gifData.Rows));
        }

        PostJsonMessage("sync", new EngineCommand(
            "sync",
            ToEffectKey(_currentEffect),
            _currentPalette,
            _effectParams,
            _targetFps,
            _isPaused));

        if (_showWidgets)
        {
            PostJsonMessage("syncWidgets", new SyncWidgetsCommand(
                "syncWidgets",
                _widgetVisibility,
                _widgetLayout,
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
            AsciiEffect.StarryNight => "starryNight",
            AsciiEffect.OceanWaves => "oceanWaves",
            AsciiEffect.RippleWaves => "rippleWaves",
            AsciiEffect.PlasmaFlow => "plasmaFlow",
            AsciiEffect.RainStorm => "rainStorm",
            AsciiEffect.GameOfLife => "gameOfLife",
            AsciiEffect.SpinningDonut => "donut",
            AsciiEffect.Fire => "fire",
            AsciiEffect.CustomGif => "gif",
            _ => "matrix"
        };
    }

    private static string BuildInlineHtml(
        string initialEffect,
        ThemePalette initialPalette,
        EffectParamsPayload initialEffectParams,
        int initialFps,
        bool startPaused,
        bool showWidgets,
        WidgetLayoutState initialLayout)
    {
        string pausedLiteral = startPaused ? "true" : "false";
        string widgetsLiteral = showWidgets ? "true" : "false";
        string widgetContainerClass = showWidgets ? string.Empty : "hidden";
        string initialPaletteJson = JsonSerializer.Serialize(initialPalette, JsonOptions);
        string initialEffectParamsJson = JsonSerializer.Serialize(initialEffectParams, JsonOptions);
        string initialLayoutJson = JsonSerializer.Serialize(initialLayout, JsonOptions);

        return $$"""
<!DOCTYPE html>
<html lang="tr">
<head>
<meta charset="utf-8" />
<style>
  :root {
    --bg-color: {{initialPalette.Background}};
    --widget-bg: {{initialPalette.WidgetBg}};
    --primary-accent: {{initialPalette.PrimaryAccent}};
    --secondary-accent: {{initialPalette.SecondaryAccent}};
    --text-color: {{initialPalette.Text}};
    --muted-color: {{initialPalette.Muted}};
  }
  html, body {
    margin: 0;
    padding: 0;
    width: 100%;
    height: 100%;
    overflow: hidden;
    background-color: var(--bg-color);
    user-select: none;
  }
  canvas {
    display: block;
    width: 100vw;
    height: 100vh;
  }
  #widgets-container {
    position: fixed;
    z-index: 10;
    display: flex;
    gap: 12px;
    pointer-events: none;
    max-width: calc(100vw - 48px);
    box-sizing: border-box;
  }
  #widgets-container.pos-top-left {
    top: 24px;
    left: 24px;
    flex-direction: column;
    align-items: flex-start;
  }
  #widgets-container.pos-middle-left {
    top: 50%;
    left: 24px;
    transform: translateY(-50%);
    flex-direction: column;
    align-items: flex-start;
  }
  #widgets-container.pos-bottom-left {
    bottom: 60px;
    left: 24px;
    flex-direction: column;
    align-items: flex-start;
  }
  #widgets-container.pos-top-center {
    top: 24px;
    left: 50%;
    transform: translateX(-50%);
    flex-direction: row;
    flex-wrap: wrap;
    justify-content: center;
    align-items: flex-start;
  }
  #widgets-container.pos-bottom-center {
    bottom: 60px;
    left: 50%;
    transform: translateX(-50%);
    flex-direction: row;
    flex-wrap: wrap;
    justify-content: center;
    align-items: flex-end;
  }
  #widgets-container.pos-top-right {
    top: 24px;
    right: 24px;
    flex-direction: column;
    align-items: flex-end;
  }
  #widgets-container.pos-middle-right {
    top: 50%;
    right: 24px;
    transform: translateY(-50%);
    flex-direction: column;
    align-items: flex-end;
  }
  #widgets-container.pos-bottom-right {
    bottom: 60px;
    right: 24px;
    flex-direction: column;
    align-items: flex-end;
  }
  #widgets-container.hidden,
  .terminal-widget.hidden {
    display: none;
  }
  .terminal-widget {
    background-color: var(--widget-bg);
    color: var(--text-color);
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
  .t-border { color: var(--secondary-accent); }
  .t-title  { color: var(--primary-accent); font-weight: 700; }
  .t-accent { color: var(--primary-accent); }
  .t-bright { color: var(--text-color); }
  .t-muted  { color: var(--muted-color); }
  .t-warn   { color: var(--secondary-accent); }
  .t-cyan   { color: var(--secondary-accent); }
  .t-bar-empty { color: var(--muted-color); opacity: 0.45; }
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
    background-color: var(--secondary-accent);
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
    color: var(--primary-accent);
  }
  .note-text {
    flex: 1 1 auto;
    min-width: 0;
    color: var(--text-color);
    white-space: pre-wrap;
    overflow-wrap: anywhere;
    word-break: break-word;
  }
</style>
</head>
<body>
<canvas id="asciiCanvas"></canvas>
<div id="widgets-container" class="pos-top-right {{widgetContainerClass}}">
  <div id="widgetClock" class="terminal-widget"></div>
  <div id="widgetWeather" class="terminal-widget"></div>
  <div id="widgetMedia" class="terminal-widget"></div>
  <div id="widgetNotes" class="terminal-widget"></div>
</div>
<script>
(() => {
  const canvas = document.getElementById('asciiCanvas');
  const ctx = canvas.getContext('2d', { alpha: false });

  const FONT_FAMILY = "'Cascadia Code', 'Consolas', monospace";

  const MATRIX_CHARS = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz@#$%&*+-=<>[]{}|/:;~^';
  const WAVE_RAMP = ' .:-=+*#%@';
  const RAMP_LEVEL_MAP = Object.create(null);
  for (let i = 0; i < WAVE_RAMP.length; i++) {
    RAMP_LEVEL_MAP[WAVE_RAMP.charCodeAt(i)] = i;
  }
  const STAR_CHARS = ['.', ',', ':', '+', '*', 'x', '#', '@'];
  const NIGHT_STAR_CHARS = ['.', '.', ',', ':', '+', '*'];
  const MOON_LINES = [
    '   _.._   ',
    ' .\' .-\'`  ',
    '/  /      ',
    '|  |      ',
    '\\  \\      ',
    ' \'._\'-._  ',
    '    \'\'\'   '
  ];

  function sanitizeHex(hex, fallbackHex) {
    const clean = String(hex || '').trim().replace(/^#/, '');
    if (/^[0-9a-fA-F]{6}$/.test(clean)) {
      return '#' + clean.toUpperCase();
    }
    return fallbackHex;
  }

  function sanitizeWidgetBg(val, fallbackVal) {
    const s = String(val || '').trim();
    if (/^rgba?\(\s*\d{1,3}\s*,\s*\d{1,3}\s*,\s*\d{1,3}(\s*,\s*(0|1|0?\.\d+))?\s*\)$/i.test(s)) {
      return s;
    }
    if (/^#?[0-9a-fA-F]{6}$/.test(s)) {
      return sanitizeHex(s, '#0D1117');
    }
    return fallbackVal;
  }

  function parseHexRgb(hex, fallback) {
    const clean = String(hex || '').trim().replace('#', '');
    if (/^[0-9a-fA-F]{6}$/.test(clean)) {
      const n = parseInt(clean, 16);
      if (Number.isFinite(n)) {
        return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
      }
    }
    return fallback;
  }

  function rgbToHex(r, g, b) {
    const cr = Math.max(0, Math.min(255, Math.round(r)));
    const cg = Math.max(0, Math.min(255, Math.round(g)));
    const cb = Math.max(0, Math.min(255, Math.round(b)));
    return '#' +
      ((1 << 24) | (cr << 16) | (cg << 8) | cb).toString(16).slice(1).toUpperCase();
  }

  function mixRgb(a, b, t) {
    return rgbToHex(
      a[0] + (b[0] - a[0]) * t,
      a[1] + (b[1] - a[1]) * t,
      a[2] + (b[2] - a[2]) * t
    );
  }

  function buildMultiStopPalette(count, stops) {
    const out = new Array(count);
    const segCount = stops.length - 1;
    for (let i = 0; i < count; i++) {
      const u = count > 1 ? i / (count - 1) : 0;
      const scaled = u * segCount;
      const idx = Math.min(segCount - 1, Math.floor(scaled));
      const frac = scaled - idx;
      out[i] = mixRgb(stops[idx], stops[idx + 1], frac);
    }
    return out;
  }

  function buildThemeFromPalette(palette) {
    const raw = palette || {};
    const p = {
      key: String(raw.key || 'terminalGreen'),
      background: sanitizeHex(raw.background, '#0D1117'),
      widgetBg: sanitizeWidgetBg(raw.widgetBg, 'rgba(13,17,23,0.82)'),
      primaryAccent: sanitizeHex(raw.primaryAccent, '#00FF41'),
      secondaryAccent: sanitizeHex(raw.secondaryAccent, '#2EA043'),
      text: sanitizeHex(raw.text, '#E6EDF3'),
      muted: sanitizeHex(raw.muted, '#8B949E')
    };

    const bg = parseHexRgb(p.background, [13, 17, 23]);
    const pri = parseHexRgb(p.primaryAccent, [0, 255, 65]);
    const sec = parseHexRgb(p.secondaryAccent, [46, 160, 67]);
    const txt = parseHexRgb(p.text, [230, 237, 243]);
    const mut = parseHexRgb(p.muted, [139, 148, 158]);

    const matrixTail = [
      mixRgb(bg, sec, 0.22),
      mixRgb(bg, sec, 0.42),
      mixRgb(bg, sec, 0.68),
      mixRgb(sec, pri, 0.28),
      mixRgb(sec, pri, 0.68),
      p.primaryAccent
    ];

    const waveColors = [
      p.background,
      mixRgb(bg, sec, 0.22),
      mixRgb(bg, sec, 0.42),
      mixRgb(bg, sec, 0.64),
      mixRgb(bg, sec, 0.85),
      mixRgb(sec, pri, 0.25),
      mixRgb(sec, pri, 0.55),
      mixRgb(sec, pri, 0.82),
      p.primaryAccent,
      mixRgb(pri, txt, 0.55)
    ];

    const starColors = [
      mixRgb(bg, mut, 0.48),
      mixRgb(bg, mut, 0.78),
      mixRgb(mut, sec, 0.45),
      p.secondaryAccent,
      mixRgb(sec, pri, 0.45),
      mixRgb(sec, pri, 0.80),
      p.primaryAccent,
      mixRgb(pri, txt, 0.65)
    ];

    const plasmaColors = new Array(20);
    for (let i = 0; i < 20; i++) {
      const u = i / 19;
      if (u < 0.20) {
        plasmaColors[i] = mixRgb(bg, sec, u / 0.20 * 0.75);
      } else if (u < 0.55) {
        plasmaColors[i] = mixRgb(sec, pri, (u - 0.20) / 0.35);
      } else if (u < 0.82) {
        plasmaColors[i] = mixRgb(pri, sec, (u - 0.55) / 0.27 * 0.45);
      } else {
        plasmaColors[i] = mixRgb(pri, txt, (u - 0.82) / 0.18 * 0.68);
      }
    }

    const oceanColors = [
      mixRgb(bg, mut, 0.40),
      mixRgb(bg, sec, 0.58),
      p.secondaryAccent,
      mixRgb(sec, pri, 0.52),
      p.primaryAccent,
      mixRgb(pri, txt, 0.72)
    ];

    const rainColors = [
      mixRgb(bg, mut, 0.52),
      mixRgb(bg, sec, 0.72),
      mixRgb(sec, pri, 0.55),
      p.primaryAccent,
      mixRgb(pri, txt, 0.68)
    ];

    const nightColors = [
      mixRgb(bg, mut, 0.45),
      p.muted,
      p.secondaryAccent,
      p.primaryAccent,
      mixRgb(pri, txt, 0.75),
      p.text
    ];

    const lifeColors = [
      mixRgb(bg, mut, 0.42),
      p.muted,
      p.secondaryAccent,
      p.primaryAccent,
      mixRgb(pri, txt, 0.65)
    ];

    const donutGradient = buildMultiStopPalette(12, [sec, pri, [
      Math.round(pri[0] * 0.55 + txt[0] * 0.45),
      Math.round(pri[1] * 0.55 + txt[1] * 0.45),
      Math.round(pri[2] * 0.55 + txt[2] * 0.45)
    ]]);
    const donutDepthColors = buildMultiStopPalette(12, [
      [Math.round(bg[0] * 0.65 + mut[0] * 0.35), Math.round(bg[1] * 0.65 + mut[1] * 0.35), Math.round(bg[2] * 0.65 + mut[2] * 0.35)],
      sec,
      pri,
      txt
    ]);

    const firePalettes = {
      Classic: buildMultiStopPalette(37, [bg, [75, 7, 7], [168, 24, 7], [235, 86, 7], [255, 178, 24], [255, 242, 148], [255, 255, 255]]),
      Theme: buildMultiStopPalette(37, [bg, [Math.round(bg[0] * 0.45 + sec[0] * 0.55), Math.round(bg[1] * 0.45 + sec[1] * 0.55), Math.round(bg[2] * 0.45 + sec[2] * 0.55)], sec, pri, txt]),
      BluePlasma: buildMultiStopPalette(37, [bg, [10, 18, 68], [22, 64, 176], [34, 148, 255], [96, 238, 255], [240, 252, 255]]),
      Emerald: buildMultiStopPalette(37, [bg, [6, 44, 20], [14, 118, 50], [0, 214, 72], [118, 255, 152], [242, 255, 246]])
    };

    return {
      palette: p,
      bg: p.background,
      accent: p.primaryAccent,
      secondary: p.secondaryAccent,
      text: p.text,
      muted: p.muted,
      matrixHead: mixRgb(pri, txt, 0.72),
      matrixTail,
      waveColors,
      starColors,
      plasmaColors,
      oceanColors,
      rainColors,
      nightColors,
      lifeColors,
      donutGradient,
      donutDepthColors,
      firePalettes,
      cloudColor: mixRgb(bg, mut, 0.55)
    };
  }

  let activeTheme = buildThemeFromPalette({{initialPaletteJson}});

  const DONUT_CHAR_SETS = {
    Classic: '.,-~:;=!*#$@',
    Smooth: '.:-=+*#%@',
    Blocks: '░▒▓█'
  };
  const FIRE_CHAR_SETS = {
    Classic: ' .:-=+*#%@',
    Blocks: ' ░▒▓█',
    Minimal: ' .,:;xX&'
  };

  function normalizeEffectParams(raw) {
    const p = raw || {};
    const dSpeed = Number(p.donutSpeed);
    const dScale = Number(p.donutScale);
    const fInt = Number(p.fireIntensity);
    const fWind = Number(p.fireWind);
    const fTurb = Number(p.fireTurbulence);
    return {
      donutSpeed: Number.isFinite(dSpeed) ? Math.max(0.2, Math.min(3.0, dSpeed)) : 1.0,
      donutScale: Number.isFinite(dScale) ? Math.max(0.5, Math.min(1.6, dScale)) : 1.0,
      donutCharStyle: DONUT_CHAR_SETS[p.donutCharStyle] ? p.donutCharStyle : 'Classic',
      donutColorMode: (p.donutColorMode === 'SolidPrimary' || p.donutColorMode === 'DepthFade') ? p.donutColorMode : 'ThemeGradient',
      fireIntensity: Number.isFinite(fInt) ? Math.max(0.4, Math.min(1.0, fInt)) : 0.85,
      fireWind: Number.isFinite(fWind) ? Math.max(-3, Math.min(3, Math.round(fWind))) : 0,
      fireTurbulence: Number.isFinite(fTurb) ? Math.max(1, Math.min(5, Math.round(fTurb))) : 2,
      fireColorMode: (p.fireColorMode === 'Theme' || p.fireColorMode === 'BluePlasma' || p.fireColorMode === 'Emerald') ? p.fireColorMode : 'Classic',
      fireCharStyle: FIRE_CHAR_SETS[p.fireCharStyle] ? p.fireCharStyle : 'Classic'
    };
  }

  let effectParams = normalizeEffectParams({{initialEffectParamsJson}});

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

  // --- Custom GIF ASCII state ---
  let gifFrameLines = [];
  let gifDelays = [];
  let gifCols = 0;
  let gifRows = 0;
  let gifFrameIndex = 0;
  let gifAccumulatorMs = 0;
  let gifFontSize = 14;
  let gifCharWidth = 8;
  let gifLineHeight = 16;
  let gifOffsetX = 0;
  let gifOffsetY = 0;
  let activeCanvasFontSize = 0;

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

  // --- Starry Night state ---
  let nightStarCount = 0;
  let nsCol = new Uint16Array(0);
  let nsRow = new Uint16Array(0);
  let nsPhase = new Float32Array(0);
  let nsSpeed = new Float32Array(0);
  let nsTier = new Uint8Array(0);
  let shootActive = false;
  let shootX = 0;
  let shootY = 0;
  let shootVx = 0;
  let shootVy = 0;
  let shootLife = 0;
  let shootCooldown = 2.5;

  // --- Rain Storm state ---
  let rainCount = 0;
  let rainX = new Float32Array(0);
  let rainY = new Float32Array(0);
  let rainSpeed = new Float32Array(0);
  let rainLayer = new Uint8Array(0);
  const MAX_SPLASHES = 48;
  let splashX = new Float32Array(MAX_SPLASHES);
  let splashY = new Float32Array(MAX_SPLASHES);
  let splashAge = new Float32Array(MAX_SPLASHES);
  let splashActive = new Uint8Array(MAX_SPLASHES);
  let splashCursor = 0;

  // --- Game of Life state ---
  let lifeGrid = new Uint8Array(0);
  let lifeNext = new Uint8Array(0);
  let lifeAge = new Uint8Array(0);
  let lifeAccum = 0;
  let lifeStagnantSteps = 0;
  let lifeLastHash = 0;

  // --- Spinning Donut state (pre-allocated z-buffer & shade grids) ---
  let donutA = 0;
  let donutB = 0;
  let donutZ = new Float32Array(0);
  let donutCharIdx = new Int16Array(0);
  let donutLum = new Float32Array(0);
  let donutDepth = new Float32Array(0);

  // --- DOOM-style Fire state ---
  let fireGrid = new Uint8Array(0);
  let fireAccum = 0;

  // --- Terminal Widget state (Primary Monitor Only) ---
  const showWidgets = {{widgetsLiteral}};
  const widgetColumnEl = document.getElementById('widgets-container');
  const clockEl = document.getElementById('widgetClock');
  const weatherEl = document.getElementById('widgetWeather');
  const mediaEl = document.getElementById('widgetMedia');
  const notesEl = document.getElementById('widgetNotes');
  const widgetElementMap = {
    Clock: clockEl,
    Weather: weatherEl,
    Media: mediaEl,
    Notes: notesEl
  };
  const POSITION_CLASS_MAP = {
    TopLeft: 'pos-top-left',
    MiddleLeft: 'pos-middle-left',
    BottomLeft: 'pos-bottom-left',
    TopCenter: 'pos-top-center',
    BottomCenter: 'pos-bottom-center',
    TopRight: 'pos-top-right',
    MiddleRight: 'pos-middle-right',
    BottomRight: 'pos-bottom-right'
  };
  const ALL_POSITION_CLASSES = Object.values(POSITION_CLASS_MAP);
  let widgetLayout = {{initialLayoutJson}};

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

  function isMediaVisible() {
    return !!(widgetVisibility.media && mediaState && mediaState.hasMedia);
  }

  function renderMediaWidget(force) {
    if (!showWidgets || !widgetVisibility.media) {
      return;
    }

    if (!isMediaVisible()) {
      if (!force && lastMediaProgressKey === 'NO_MEDIA') {
        return;
      }
      lastMediaProgressKey = 'NO_MEDIA';
      mediaEl.innerHTML = '';
      mediaEl.classList.add('hidden');
      updateColumnVisibility();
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
    mediaEl.classList.remove('hidden');
    updateColumnVisibility();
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
    const anyVisible = widgetVisibility.clock || widgetVisibility.weather || isMediaVisible() || hasVisibleNotes;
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

  function applyWidgetLayout() {
    if (!showWidgets) {
      return;
    }

    for (let i = 0; i < ALL_POSITION_CLASSES.length; i++) {
      widgetColumnEl.classList.remove(ALL_POSITION_CLASSES[i]);
    }
    const posKey = (widgetLayout && widgetLayout.position) ? widgetLayout.position : 'TopRight';
    const posClass = POSITION_CLASS_MAP[posKey] || 'pos-top-right';
    widgetColumnEl.classList.add(posClass);

    const defaultOrder = ['Clock', 'Weather', 'Media', 'Notes'];
    const incomingOrder = (widgetLayout && Array.isArray(widgetLayout.order) && widgetLayout.order.length > 0)
      ? widgetLayout.order
      : defaultOrder;

    const assigned = Object.create(null);
    let rank = 0;
    for (let i = 0; i < incomingOrder.length; i++) {
      const id = incomingOrder[i];
      const el = widgetElementMap[id];
      if (el && !assigned[id]) {
        el.style.order = String(rank++);
        assigned[id] = true;
      }
    }
    for (let i = 0; i < defaultOrder.length; i++) {
      const id = defaultOrder[i];
      if (!assigned[id] && widgetElementMap[id]) {
        widgetElementMap[id].style.order = String(rank++);
      }
    }
  }

  function applyWidgetVisibility() {
    if (!showWidgets) {
      widgetColumnEl.classList.add('hidden');
      stopWidgetTimer();
      return;
    }

    applyWidgetLayout();

    clockEl.classList.toggle('hidden', !widgetVisibility.clock);
    weatherEl.classList.toggle('hidden', !widgetVisibility.weather);
    mediaEl.classList.toggle('hidden', !isMediaVisible());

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

  function initStarryNight() {
    nightStarCount = Math.max(100, Math.min(280, Math.floor((cols * rows) / 34)));
    nsCol = new Uint16Array(nightStarCount);
    nsRow = new Uint16Array(nightStarCount);
    nsPhase = new Float32Array(nightStarCount);
    nsSpeed = new Float32Array(nightStarCount);
    nsTier = new Uint8Array(nightStarCount);

    for (let i = 0; i < nightStarCount; i++) {
      nsCol[i] = (Math.random() * cols) | 0;
      nsRow[i] = (Math.random() * rows) | 0;
      nsPhase[i] = Math.random() * Math.PI * 2;
      nsSpeed[i] = 0.55 + Math.random() * 1.65;
      const roll = Math.random();
      nsTier[i] = roll < 0.58 ? 0 : (roll < 0.86 ? 1 : 2);
    }

    shootActive = false;
    shootCooldown = 2.0 + Math.random() * 3.5;
  }

  function resetRaindrop(i, randomY) {
    rainX[i] = Math.random() * (cols + rows * 0.35);
    rainY[i] = randomY ? (Math.random() * rows) : (-Math.random() * (rows * 0.35));
    const layer = Math.random() < 0.45 ? 0 : (Math.random() < 0.72 ? 1 : 2);
    rainLayer[i] = layer;
    rainSpeed[i] = layer === 0
      ? (18 + Math.random() * 10)
      : (layer === 1 ? (28 + Math.random() * 14) : (40 + Math.random() * 18));
  }

  function initRainStorm() {
    rainCount = Math.max(90, Math.min(260, Math.floor((cols * rows) / 32)));
    rainX = new Float32Array(rainCount);
    rainY = new Float32Array(rainCount);
    rainSpeed = new Float32Array(rainCount);
    rainLayer = new Uint8Array(rainCount);

    for (let i = 0; i < rainCount; i++) {
      resetRaindrop(i, true);
    }
    splashActive.fill(0);
    splashCursor = 0;
  }

  function seedLifeCluster(cx, cy) {
    const patterns = [
      // Glider
      [[1, 0], [2, 1], [0, 2], [1, 2], [2, 2]],
      // R-pentomino
      [[1, 0], [2, 0], [0, 1], [1, 1], [1, 2]],
      // Lightweight spaceship / cluster
      [[0, 0], [3, 0], [4, 1], [0, 2], [4, 2], [1, 3], [2, 3], [3, 3], [4, 3]],
      // Acorn
      [[1, 0], [3, 1], [0, 2], [1, 2], [4, 2], [5, 2], [6, 2]]
    ];
    const pat = patterns[(Math.random() * patterns.length) | 0];
    const flipX = Math.random() < 0.5 ? 1 : -1;
    const flipY = Math.random() < 0.5 ? 1 : -1;

    for (let i = 0; i < pat.length; i++) {
      const c = ((cx + pat[i][0] * flipX) % cols + cols) % cols;
      const r = ((cy + pat[i][1] * flipY) % rows + rows) % rows;
      const idx = r * cols + c;
      lifeGrid[idx] = 1;
      lifeAge[idx] = 4;
    }
  }

  function initGameOfLife() {
    const total = cols * rows;
    lifeGrid = new Uint8Array(total);
    lifeNext = new Uint8Array(total);
    lifeAge = new Uint8Array(total);
    lifeAccum = 0;
    lifeStagnantSteps = 0;
    lifeLastHash = 0;

    // Seed sparse organic pockets + classic patterns so the grid starts aesthetically balanced.
    const clusterCount = Math.max(8, Math.min(22, Math.floor(total / 260)));
    for (let k = 0; k < clusterCount; k++) {
      const cx = (Math.random() * cols) | 0;
      const cy = (Math.random() * rows) | 0;
      seedLifeCluster(cx, cy);
    }
    for (let i = 0; i < total; i++) {
      if (Math.random() < 0.08) {
        lifeGrid[i] = 1;
        lifeAge[i] = 4;
      }
    }
  }

  function applyCanvasFont(sizePx) {
    if (activeCanvasFontSize !== sizePx) {
      activeCanvasFontSize = sizePx;
      ctx.font = `${sizePx}px ${FONT_FAMILY}`;
      ctx.textBaseline = 'top';
      ctx.textAlign = 'left';
    }
  }

  function applyThemeCss() {
    const p = activeTheme.palette;
    const rootStyle = document.documentElement.style;
    rootStyle.setProperty('--bg-color', p.background);
    rootStyle.setProperty('--widget-bg', p.widgetBg);
    rootStyle.setProperty('--primary-accent', p.primaryAccent);
    rootStyle.setProperty('--secondary-accent', p.secondaryAccent);
    rootStyle.setProperty('--text-color', p.text);
    rootStyle.setProperty('--muted-color', p.muted);
  }

  function computeGifLayout() {
    if (gifCols <= 0 || gifRows <= 0) {
      return;
    }

    ctx.font = `10px ${FONT_FAMILY}`;
    const widthRatio = Math.max(0.45, ctx.measureText('M').width / 10);
    const heightRatio = 1.15;

    const maxFontByWidth = (cssWidth * 0.96) / (gifCols * widthRatio);
    const maxFontByHeight = (cssHeight * 0.96) / (gifRows * heightRatio);
    gifFontSize = Math.max(6, Math.min(28, Math.floor(Math.min(maxFontByWidth, maxFontByHeight) * 10) / 10));

    ctx.font = `${gifFontSize}px ${FONT_FAMILY}`;
    gifCharWidth = Math.max(3, ctx.measureText('M').width);
    gifLineHeight = Math.max(6, gifFontSize * heightRatio);
    activeCanvasFontSize = gifFontSize;

    const totalW = gifCols * gifCharWidth;
    const totalH = gifRows * gifLineHeight;
    gifOffsetX = Math.max(0, Math.floor((cssWidth - totalW) * 0.5));
    gifOffsetY = Math.max(0, Math.floor((cssHeight - totalH) * 0.5));
  }

  function configureCanvas() {
    dpr = window.devicePixelRatio || 1;
    cssWidth = Math.max(1, window.innerWidth);
    cssHeight = Math.max(1, window.innerHeight);

    canvas.width = Math.max(1, Math.floor(cssWidth * dpr));
    canvas.height = Math.max(1, Math.floor(cssHeight * dpr));

    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

    fontSize = Math.max(14, Math.min(20, Math.floor(cssWidth / 110)));
    activeCanvasFontSize = 0;
    applyCanvasFont(fontSize);

    const measured = ctx.measureText('M').width;
    charWidth = Math.max(8, Math.ceil(measured));
    lineHeight = Math.max(14, Math.ceil(fontSize * 1.18));

    cols = Math.max(1, Math.ceil(cssWidth / charWidth));
    rows = Math.max(1, Math.ceil(cssHeight / lineHeight));

    initMatrix();
    initStarfield();
    initStarryNight();
    initRainStorm();
    initGameOfLife();
    initDonut();
    initFire();
    computeGifLayout();

    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);
  }

  function renderMatrix(dt) {
    applyCanvasFont(fontSize);
    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const charLen = MATRIX_CHARS.length;
    const tailColors = activeTheme.matrixTail;
    const headColor = activeTheme.matrixHead;
    const paletteMax = tailColors.length - 1;

    // Subtle shimmer mutations on a small fraction of grid cells.
    if (dt > 0) {
      const mutations = Math.max(8, (cols * rows) >> 7);
      const total = cols * rows;
      for (let m = 0; m < mutations; m++) {
        mGridChars[(Math.random() * total) | 0] = (Math.random() * charLen) | 0;
      }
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
          color = headColor;
        } else {
          const ratio = 1 - (dist / len);
          const idx = Math.max(0, Math.min(paletteMax, Math.floor(ratio * (paletteMax + 1))));
          color = tailColors[idx];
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
    applyCanvasFont(fontSize);
    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const waveColors = activeTheme.waveColors;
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
            const color = waveColors[runLevel];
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
            const color = waveColors[runLevel];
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
        const color = waveColors[runLevel];
        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }
        ctx.fillText(runText, runStartCol * charWidth, y);
      }
    }
  }

  function renderStarfield(dt) {
    applyCanvasFont(fontSize);
    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const starColors = activeTheme.starColors;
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
          const trailColor = starColors[Math.max(0, tier - 3)];
          if (trailColor !== lastColor) {
            ctx.fillStyle = trailColor;
            lastColor = trailColor;
          }
          ctx.fillText('.', px, py);
        }
      }

      const color = starColors[tier];
      if (color !== lastColor) {
        ctx.fillStyle = color;
        lastColor = color;
      }
      ctx.fillText(STAR_CHARS[tier], gridX, gridY);
    }
  }

  function renderStarryNight(t, dt) {
    applyCanvasFont(fontSize);
    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const colors = activeTheme.nightColors;
    let lastColor = '';

    // 1. Subtle drifting high-altitude thin ASCII cloud wisps
    const cloudBandTop = Math.floor(rows * 0.56);
    const cloudBandBottom = Math.min(rows, Math.floor(rows * 0.86));
    const cloudDrift = t * 1.1;
    ctx.fillStyle = activeTheme.cloudColor;
    lastColor = activeTheme.cloudColor;

    for (let r = cloudBandTop; r < cloudBandBottom; r++) {
      const y = r * lineHeight;
      let runStart = -1;
      let runText = '';
      for (let c = 0; c < cols; c++) {
        const w = Math.sin((c + cloudDrift) * 0.08 + r * 0.45) +
                  Math.cos((c - cloudDrift * 0.45) * 0.05 - r * 0.35);
        if (w > 1.38) {
          const ch = w > 1.66 ? '~' : (w > 1.52 ? '-' : '.');
          if (runStart < 0) {
            runStart = c;
            runText = ch;
          } else {
            runText += ch;
          }
        } else if (runStart >= 0) {
          ctx.fillText(runText, runStart * charWidth, y);
          runStart = -1;
          runText = '';
        }
      }
      if (runStart >= 0) {
        ctx.fillText(runText, runStart * charWidth, y);
      }
    }

    // 2. Twinkling stars across brightness tiers
    for (let i = 0; i < nightStarCount; i++) {
      const tw = 0.5 + 0.5 * Math.sin(t * nsSpeed[i] + nsPhase[i]);
      const tier = nsTier[i];
      let ch;
      let colorIdx;
      if (tier === 0) {
        if (tw < 0.22) continue;
        ch = tw > 0.78 ? ',' : '.';
        colorIdx = tw > 0.72 ? 1 : 0;
      } else if (tier === 1) {
        ch = tw > 0.65 ? '+' : (tw > 0.30 ? ':' : '.');
        colorIdx = tw > 0.65 ? 3 : 2;
      } else {
        ch = tw > 0.58 ? '*' : (tw > 0.28 ? '+' : '.');
        colorIdx = tw > 0.75 ? 5 : (tw > 0.40 ? 4 : 3);
      }

      const color = colors[colorIdx];
      if (color !== lastColor) {
        ctx.fillStyle = color;
        lastColor = color;
      }
      ctx.fillText(ch, nsCol[i] * charWidth, nsRow[i] * lineHeight);
    }

    // 3. Minimalist crescent moon silhouette in upper-left sky
    const moonCol = Math.max(3, Math.floor(cols * 0.14));
    const moonRow = Math.max(2, Math.floor(rows * 0.12));
    if (moonCol + 12 < cols && moonRow + MOON_LINES.length < rows) {
      const moonColor = colors[4];
      if (moonColor !== lastColor) {
        ctx.fillStyle = moonColor;
        lastColor = moonColor;
      }
      for (let m = 0; m < MOON_LINES.length; m++) {
        ctx.fillText(MOON_LINES[m], moonCol * charWidth, (moonRow + m) * lineHeight);
      }
    }

    // 4. Occasional diagonal shooting star with fading trail
    if (dt > 0) {
      if (!shootActive) {
        shootCooldown -= dt;
        if (shootCooldown <= 0) {
          shootActive = true;
          const goRight = Math.random() < 0.65;
          shootX = goRight ? (cols * (0.12 + Math.random() * 0.45)) : (cols * (0.45 + Math.random() * 0.42));
          shootY = rows * (0.06 + Math.random() * 0.28);
          const speed = 34 + Math.random() * 20;
          shootVx = goRight ? speed : -speed;
          shootVy = speed * 0.38;
          shootLife = 0.65 + Math.random() * 0.45;
          shootCooldown = 3.5 + Math.random() * 5.5;
        }
      } else {
        shootX += shootVx * dt;
        shootY += shootVy * dt;
        shootLife -= dt;
        if (shootLife <= 0 || shootX < -8 || shootX > cols + 8 || shootY > rows + 4) {
          shootActive = false;
        }
      }
    }

    if (shootActive) {
      const trailLen = 7;
      const stepX = shootVx >= 0 ? -1 : 1;
      const stepY = -0.38;
      const slashCh = shootVx >= 0 ? '\\' : '/';
      for (let s = 0; s < trailLen; s++) {
        const tc = Math.floor(shootX + stepX * s);
        const tr = Math.floor(shootY + stepY * s);
        if (tc < 0 || tc >= cols || tr < 0 || tr >= rows) continue;
        const ch = s === 0 ? '*' : (s < 3 ? slashCh : (s < 5 ? '-' : '.'));
        const cIdx = s === 0 ? 5 : (s < 3 ? 4 : (s < 5 ? 3 : 1));
        const color = colors[cIdx];
        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }
        ctx.fillText(ch, tc * charWidth, tr * lineHeight);
      }
    }
  }

  function renderOceanWaves(t) {
    applyCanvasFont(fontSize);
    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const colors = activeTheme.oceanColors;
    const horizonRow = Math.floor(rows * 0.22);
    const layerCount = 7;
    let lastColor = '';

    // Subtle distant horizon line
    ctx.fillStyle = colors[0];
    lastColor = colors[0];
    let horizonText = '';
    for (let c = 0; c < cols; c++) {
      horizonText += ((c & 3) === 0) ? '.' : ' ';
    }
    ctx.fillText(horizonText, 0, Math.max(0, horizonRow - 2) * lineHeight);

    // Multi-layered horizontal sine waves from back (slow, muted) to front (faster, brighter foam)
    for (let r = horizonRow; r < rows; r++) {
      const depth = (r - horizonRow) / Math.max(1, rows - horizonRow);
      const y = r * lineHeight;

      // Determine closest wave band to compute foam crests and wave troughs
      const waveIdx = Math.min(layerCount - 1, Math.floor(depth * layerCount));
      const baseSpeed = 0.85 + waveIdx * 0.38;
      const dir = (waveIdx & 1) === 0 ? 1 : -1;
      const freq1 = 0.055 + waveIdx * 0.011;
      const freq2 = 0.115 - waveIdx * 0.007;
      const phase = t * baseSpeed * dir + waveIdx * 1.7;

      let runStart = -1;
      let runColorIdx = -1;
      let runText = '';

      for (let c = 0; c < cols; c++) {
        const s1 = Math.sin(c * freq1 + phase + r * 0.22);
        const s2 = Math.sin(c * freq2 - phase * 0.65 + r * 0.41);
        const crest = (s1 * 0.65 + s2 * 0.35); // [-1, 1]

        let ch = ' ';
        let colorIdx = 0;

        if (crest > 0.72) {
          ch = crest > 0.86 ? '^' : '≈';
          colorIdx = depth > 0.45 ? 5 : 4;
        } else if (crest > 0.32) {
          ch = '~';
          colorIdx = Math.min(4, Math.max(2, Math.floor(depth * 3) + 2));
        } else if (crest > -0.18) {
          ch = '-';
          colorIdx = Math.min(3, Math.max(1, Math.floor(depth * 2.5) + 1));
        } else if (crest > -0.58) {
          ch = '.';
          colorIdx = depth > 0.5 ? 1 : 0;
        } else {
          if (runStart >= 0) {
            const color = colors[runColorIdx];
            if (color !== lastColor) {
              ctx.fillStyle = color;
              lastColor = color;
            }
            ctx.fillText(runText, runStart * charWidth, y);
            runStart = -1;
            runColorIdx = -1;
            runText = '';
          }
          continue;
        }

        if (colorIdx === runColorIdx) {
          runText += ch;
        } else {
          if (runStart >= 0) {
            const color = colors[runColorIdx];
            if (color !== lastColor) {
              ctx.fillStyle = color;
              lastColor = color;
            }
            ctx.fillText(runText, runStart * charWidth, y);
          }
          runStart = c;
          runColorIdx = colorIdx;
          runText = ch;
        }
      }

      if (runStart >= 0) {
        const color = colors[runColorIdx];
        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }
        ctx.fillText(runText, runStart * charWidth, y);
      }
    }
  }

  function renderRippleWaves(t) {
    applyCanvasFont(fontSize);
    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const waveColors = activeTheme.waveColors;
    const rampLen = WAVE_RAMP.length;
    const aspect = charWidth / Math.max(1, lineHeight);

    // 3 smoothly orbiting wave interference emitters
    const cx1 = cols * (0.34 + 0.18 * Math.sin(t * 0.42));
    const cy1 = rows * (0.38 + 0.16 * Math.cos(t * 0.36));

    const cx2 = cols * (0.68 + 0.16 * Math.cos(t * 0.33 + 1.2));
    const cy2 = rows * (0.58 + 0.18 * Math.sin(t * 0.47 + 0.8));

    const cx3 = cols * (0.48 + 0.22 * Math.sin(t * 0.27 + 2.6));
    const cy3 = rows * (0.50 + 0.20 * Math.cos(t * 0.39 + 2.1));

    const phase = t * 4.2;
    let lastColor = '';

    for (let r = 0; r < rows; r++) {
      const y = r * lineHeight;
      const dy1 = (r - cy1) / aspect;
      const dy2 = (r - cy2) / aspect;
      const dy3 = (r - cy3) / aspect;
      const dy1Sq = dy1 * dy1;
      const dy2Sq = dy2 * dy2;
      const dy3Sq = dy3 * dy3;

      let runStartCol = -1;
      let runLevel = -1;
      let runText = '';

      for (let c = 0; c < cols; c++) {
        const dx1 = c - cx1;
        const dx2 = c - cx2;
        const dx3 = c - cx3;

        const d1 = Math.sqrt(dx1 * dx1 + dy1Sq);
        const d2 = Math.sqrt(dx2 * dx2 + dy2Sq);
        const d3 = Math.sqrt(dx3 * dx3 + dy3Sq);

        const w1 = Math.sin(d1 * 0.42 - phase) / (1 + d1 * 0.015);
        const w2 = Math.sin(d2 * 0.38 - phase * 1.15) / (1 + d2 * 0.015);
        const w3 = Math.sin(d3 * 0.46 - phase * 0.88) / (1 + d3 * 0.018);

        const sum = (w1 + w2 + w3) * 0.32 + 0.5;
        const level = Math.max(0, Math.min(rampLen - 1, Math.floor(sum * rampLen)));

        if (level === 0) {
          if (runStartCol >= 0) {
            const color = waveColors[runLevel];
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
            const color = waveColors[runLevel];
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
        const color = waveColors[runLevel];
        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }
        ctx.fillText(runText, runStartCol * charWidth, y);
      }
    }
  }

  function renderPlasmaFlow(t) {
    applyCanvasFont(fontSize);
    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const plasmaColors = activeTheme.plasmaColors;
    const pLen = plasmaColors.length;
    const rampLen = WAVE_RAMP.length;
    const invCols = 1 / Math.max(1, cols);
    const invRows = 1 / Math.max(1, rows);
    const t1 = t * 0.9;
    const t2 = t * 0.65;
    const t3 = t * 1.15;

    let lastColor = '';

    for (let r = 0; r < rows; r++) {
      const y = r * lineHeight;
      const ny = r * invRows * 6.0;
      const sinY = Math.sin(ny * 0.85 - t2);

      let runStart = -1;
      let runColorIdx = -1;
      let runText = '';

      for (let c = 0; c < cols; c++) {
        const nx = c * invCols * 8.0;
        const v1 = Math.sin(nx + t1);
        const v2 = Math.sin(ny + Math.sin(nx * 0.6 + t2));
        const v3 = Math.sin((nx + ny) * 0.7 + t3);
        const cx = nx - 4.0 + 1.5 * Math.sin(t2);
        const cy = ny - 3.0 + 1.2 * Math.cos(t1 * 0.8);
        const v4 = Math.sin(Math.sqrt(cx * cx + cy * cy) * 1.4 - t3);

        const norm = (v1 + v2 + v3 + v4 + sinY * 0.5) / 9.0 + 0.5; // ~[0, 1]
        const clamped = norm < 0 ? 0 : (norm > 1 ? 1 : norm);

        const charLevel = Math.min(rampLen - 1, Math.floor(clamped * rampLen));
        if (charLevel === 0) {
          if (runStart >= 0) {
            const color = plasmaColors[runColorIdx];
            if (color !== lastColor) {
              ctx.fillStyle = color;
              lastColor = color;
            }
            ctx.fillText(runText, runStart * charWidth, y);
            runStart = -1;
            runColorIdx = -1;
            runText = '';
          }
          continue;
        }

        const colorIdx = Math.min(pLen - 1, Math.floor(clamped * pLen));
        const ch = WAVE_RAMP[charLevel];

        if (colorIdx === runColorIdx) {
          runText += ch;
        } else {
          if (runStart >= 0) {
            const color = plasmaColors[runColorIdx];
            if (color !== lastColor) {
              ctx.fillStyle = color;
              lastColor = color;
            }
            ctx.fillText(runText, runStart * charWidth, y);
          }
          runStart = c;
          runColorIdx = colorIdx;
          runText = ch;
        }
      }

      if (runStart >= 0) {
        const color = plasmaColors[runColorIdx];
        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }
        ctx.fillText(runText, runStart * charWidth, y);
      }
    }
  }

  function renderRainStorm(dt) {
    applyCanvasFont(fontSize);
    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const colors = activeTheme.rainColors;
    const slantRatio = 0.24;
    let lastColor = '';

    // Advance and draw slanted raindrops
    for (let i = 0; i < rainCount; i++) {
      const layer = rainLayer[i];
      if (dt > 0) {
        const dy = rainSpeed[i] * dt;
        rainY[i] += dy;
        rainX[i] -= dy * slantRatio;

        if (rainY[i] >= rows - 1) {
          if (layer >= 1 && rainX[i] >= 1 && rainX[i] < cols - 1) {
            const sIdx = splashCursor;
            splashCursor = (splashCursor + 1) % MAX_SPLASHES;
            splashX[sIdx] = rainX[i];
            splashY[sIdx] = rows - 1 - (layer === 1 ? 1 : 0);
            splashAge[sIdx] = 0;
            splashActive[sIdx] = 1;
          }
          resetRaindrop(i, false);
          continue;
        }

        if (rainX[i] < -2) {
          rainX[i] += cols + 2;
        }
      }

      const gx = Math.floor(rainX[i]);
      const gy = Math.floor(rainY[i]);
      if (gx < 0 || gx >= cols || gy < 0 || gy >= rows) {
        continue;
      }

      const ch = layer === 0 ? '\'' : (layer === 1 ? '|' : '/');
      const color = colors[layer === 0 ? 0 : (layer === 1 ? 2 : 3)];
      if (color !== lastColor) {
        ctx.fillStyle = color;
        lastColor = color;
      }
      ctx.fillText(ch, gx * charWidth, gy * lineHeight);

      // Add a short upper streak tail for foreground drops
      if (layer === 2 && gy > 0 && gx + 1 < cols) {
        const tailColor = colors[1];
        if (tailColor !== lastColor) {
          ctx.fillStyle = tailColor;
          lastColor = tailColor;
        }
        ctx.fillText('/', (gx + 1) * charWidth, (gy - 1) * lineHeight);
      }
    }

    // Advance and draw bottom-edge water splash rings (., o, ~)
    const splashDuration = 0.42;
    for (let s = 0; s < MAX_SPLASHES; s++) {
      if (!splashActive[s]) continue;

      if (dt > 0) {
        splashAge[s] += dt;
        if (splashAge[s] >= splashDuration) {
          splashActive[s] = 0;
          continue;
        }
      }

      const progress = splashAge[s] / splashDuration;
      const sx = Math.floor(splashX[s]);
      const sy = Math.floor(splashY[s]);
      if (sy < 0 || sy >= rows) continue;

      const y = sy * lineHeight;
      if (progress < 0.30) {
        const color = colors[4];
        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }
        if (sx >= 0 && sx < cols) {
          ctx.fillText('o', sx * charWidth, y);
        }
      } else if (progress < 0.68) {
        const color = colors[3];
        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }
        if (sx - 1 >= 0 && sx + 1 < cols) {
          ctx.fillText('~.~', (sx - 1) * charWidth, y);
        }
      } else {
        const color = colors[1];
        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }
        if (sx - 2 >= 0 && sx + 2 < cols) {
          ctx.fillText('.   .', (sx - 2) * charWidth, y);
        }
      }
    }
  }

  function stepGameOfLife() {
    let aliveCount = 0;
    let changedCount = 0;
    let hash = 2166136261;

    for (let r = 0; r < rows; r++) {
      const rUp = (r === 0 ? rows - 1 : r - 1) * cols;
      const rMid = r * cols;
      const rDn = (r === rows - 1 ? 0 : r + 1) * cols;

      for (let c = 0; c < cols; c++) {
        const cL = c === 0 ? cols - 1 : c - 1;
        const cR = c === cols - 1 ? 0 : c + 1;

        const neighbors =
          lifeGrid[rUp + cL] + lifeGrid[rUp + c] + lifeGrid[rUp + cR] +
          lifeGrid[rMid + cL]                    + lifeGrid[rMid + cR] +
          lifeGrid[rDn + cL] + lifeGrid[rDn + c] + lifeGrid[rDn + cR];

        const idx = rMid + c;
        const wasAlive = lifeGrid[idx] === 1;
        const isAlive = wasAlive ? (neighbors === 2 || neighbors === 3) : (neighbors === 3);

        lifeNext[idx] = isAlive ? 1 : 0;
        if (isAlive) {
          aliveCount++;
          lifeAge[idx] = wasAlive ? Math.max(2, lifeAge[idx] - 1) : 4;
          hash = ((hash ^ (idx + 1)) * 16777619) >>> 0;
        } else {
          lifeAge[idx] = wasAlive ? 1 : 0;
        }

        if (isAlive !== wasAlive) {
          changedCount++;
        }
      }
    }

    // Swap grids without allocating
    const tmp = lifeGrid;
    lifeGrid = lifeNext;
    lifeNext = tmp;

    // Detect low population or stagnation (only static blocks / tiny oscillators left) and inject new seeds
    const minPopulation = Math.max(20, Math.floor((cols * rows) * 0.025));
    if (changedCount < Math.max(6, Math.floor(cols * rows * 0.004)) || hash === lifeLastHash) {
      lifeStagnantSteps++;
    } else {
      lifeStagnantSteps = 0;
    }
    lifeLastHash = hash;

    if (aliveCount < minPopulation || lifeStagnantSteps >= 12) {
      const seedsToDrop = 4 + ((Math.random() * 4) | 0);
      for (let s = 0; s < seedsToDrop; s++) {
        const cx = (Math.random() * cols) | 0;
        const cy = (Math.random() * rows) | 0;
        seedLifeCluster(cx, cy);
      }
      lifeStagnantSteps = 0;
    }
  }

  function renderGameOfLife(dt) {
    applyCanvasFont(fontSize);
    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const stepIntervalSec = 0.16; // Calm ~6 generations/sec
    if (dt > 0) {
      lifeAccum += dt;
      let steps = 0;
      while (lifeAccum >= stepIntervalSec && steps < 2) {
        lifeAccum -= stepIntervalSec;
        stepGameOfLife();
        steps++;
      }
      if (steps >= 2) {
        lifeAccum = 0;
      }
    }

    const colors = activeTheme.lifeColors;
    const totalCols = cols;
    let lastColor = '';

    for (let r = 0; r < rows; r++) {
      const y = r * lineHeight;
      const rowBase = r * totalCols;
      for (let c = 0; c < totalCols; c++) {
        const idx = rowBase + c;
        const age = lifeAge[idx];
        if (age === 0) continue;

        let ch;
        let color;
        if (lifeGrid[idx] === 1) {
          if (age >= 4) {
            ch = '@';
            color = colors[4];
          } else if (age === 3) {
            ch = '#';
            color = colors[3];
          } else {
            ch = '+';
            color = colors[2];
          }
        } else {
          ch = '.';
          color = colors[0];
        }

        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }
        ctx.fillText(ch, c * charWidth, y);
      }
    }
  }

  function initDonut() {
    const total = cols * rows;
    donutZ = new Float32Array(total);
    donutCharIdx = new Int16Array(total);
    donutLum = new Float32Array(total);
    donutDepth = new Float32Array(total);
  }

  function stepFireGrid() {
    if (rows <= 1 || cols <= 0) {
      return;
    }

    const intensity = effectParams.fireIntensity;
    const wind = effectParams.fireWind;
    const turb = effectParams.fireTurbulence;
    const baseHeat = Math.round(intensity * 36);

    // Feed bottom row embers using FireIntensity
    const bottomOffset = (rows - 1) * cols;
    for (let c = 0; c < cols; c++) {
      const flicker = (Math.random() * 6) | 0;
      let val = baseHeat - flicker;
      if (intensity > 0.72 && Math.random() < 0.22) {
        val = 36;
      }
      fireGrid[bottomOffset + c] = val < 0 ? 0 : (val > 36 ? 36 : val);
    }

    // Scale cooling inversely with intensity and proportionally with monitor row count
    const rowScale = 44 / Math.max(18, rows);
    const maxDecay = (1.15 + (1.0 - intensity) * 4.4) * rowScale;
    const turbSpan = turb * 2 + 1;

    for (let r = 0; r < rows - 1; r++) {
      const dstRow = r * cols;
      const srcRow = (r + 1) * cols;

      for (let c = 0; c < cols; c++) {
        const jitter = ((Math.random() * turbSpan) | 0) - turb;
        let srcCol = c - wind + jitter;
        if (srcCol < 0) {
          srcCol = 0;
        } else if (srcCol >= cols) {
          srcCol = cols - 1;
        }

        const below = fireGrid[srcRow + srcCol];
        if (below === 0) {
          fireGrid[dstRow + c] = 0;
          continue;
        }

        const rawDecay = Math.random() * maxDecay;
        const decay = Math.floor(rawDecay) + (Math.random() < (rawDecay - Math.floor(rawDecay)) ? 1 : 0);
        fireGrid[dstRow + c] = below > decay ? (below - decay) : 0;
      }
    }
  }

  function initFire() {
    fireGrid = new Uint8Array(cols * rows);
    fireAccum = 0;
    const warmSteps = Math.min(32, Math.max(12, Math.floor(rows * 0.6)));
    for (let i = 0; i < warmSteps; i++) {
      stepFireGrid();
    }
  }

  function renderDonut(dt) {
    applyCanvasFont(fontSize);
    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const total = cols * rows;
    if (donutZ.length !== total) {
      initDonut();
    }

    if (dt > 0) {
      const speed = effectParams.donutSpeed;
      donutA += 1.05 * speed * dt;
      donutB += 0.55 * speed * dt;
    }

    donutZ.fill(0);
    donutCharIdx.fill(-1);

    const chars = DONUT_CHAR_SETS[effectParams.donutCharStyle] || DONUT_CHAR_SETS.Classic;
    const charMax = chars.length - 1;

    const sinA = Math.sin(donutA);
    const cosA = Math.cos(donutA);
    const sinB = Math.sin(donutB);
    const cosB = Math.cos(donutB);

    const R1 = 1.0;
    const R2 = 2.0;
    const K2 = 5.0;

    // Fit torus cleanly to the monitor's shorter dimension regardless of resolution/aspect ratio
    const shortPx = Math.min(cssWidth, cssHeight);
    const targetRadiusPx = shortPx * 0.34 * effectParams.donutScale;
    const K1x = (targetRadiusPx / 0.75) / Math.max(1, charWidth);
    const K1y = (targetRadiusPx / 0.75) / Math.max(1, lineHeight);
    const halfCols = cols * 0.5;
    const halfRows = rows * 0.5;

    const twoPi = Math.PI * 2;
    const dTheta = 0.065;
    const dPhi = 0.022;

    for (let theta = 0; theta < twoPi; theta += dTheta) {
      const cosTheta = Math.cos(theta);
      const sinTheta = Math.sin(theta);
      const circleX = R2 + R1 * cosTheta;
      const circleY = R1 * sinTheta;

      for (let phi = 0; phi < twoPi; phi += dPhi) {
        const cosPhi = Math.cos(phi);
        const sinPhi = Math.sin(phi);

        const x = circleX * (cosB * cosPhi + sinA * sinB * sinPhi) - circleY * cosA * sinB;
        const y = circleX * (sinB * cosPhi - sinA * cosB * sinPhi) + circleY * cosA * cosB;
        const z = K2 + cosA * circleX * sinPhi + circleY * sinA;
        const ooz = 1.0 / z;

        const xp = Math.floor(halfCols + K1x * ooz * x);
        const yp = Math.floor(halfRows - K1y * ooz * y);

        if (xp < 0 || xp >= cols || yp < 0 || yp >= rows) {
          continue;
        }

        const L =
          cosPhi * cosTheta * sinB -
          cosA * cosTheta * sinPhi -
          sinA * sinTheta +
          cosB * (cosA * sinTheta - cosTheta * sinA * sinPhi);

        const idx = yp * cols + xp;
        if (ooz > donutZ[idx]) {
          donutZ[idx] = ooz;
          if (L > 0) {
            const normL = Math.min(1, L / 1.414);
            donutCharIdx[idx] = Math.min(charMax, Math.floor(normL * chars.length));
            donutLum[idx] = normL;
            donutDepth[idx] = Math.max(0, Math.min(1, (ooz - 0.12) / 0.22));
          } else {
            // Faint back-facing rim silhouette in DepthFade, blank otherwise
            if (effectParams.donutColorMode === 'DepthFade') {
              donutCharIdx[idx] = 0;
              donutLum[idx] = 0.05;
              donutDepth[idx] = Math.max(0, Math.min(1, (ooz - 0.12) / 0.22));
            } else {
              donutCharIdx[idx] = -1;
            }
          }
        }
      }
    }

    const colorMode = effectParams.donutColorMode;
    const gradPalette = activeTheme.donutGradient;
    const depthPalette = activeTheme.donutDepthColors;
    const gradMax = gradPalette.length - 1;
    const depthMax = depthPalette.length - 1;
    let lastColor = '';

    for (let r = 0; r < rows; r++) {
      const y = r * lineHeight;
      const rowBase = r * cols;
      let runStart = -1;
      let runColor = '';
      let runText = '';

      for (let c = 0; c < cols; c++) {
        const idx = rowBase + c;
        const ci = donutCharIdx[idx];
        if (ci < 0) {
          if (runStart >= 0) {
            if (runColor !== lastColor) {
              ctx.fillStyle = runColor;
              lastColor = runColor;
            }
            ctx.fillText(runText, runStart * charWidth, y);
            runStart = -1;
            runColor = '';
            runText = '';
          }
          continue;
        }

        let color;
        if (colorMode === 'SolidPrimary') {
          color = activeTheme.accent;
        } else if (colorMode === 'DepthFade') {
          const dIdx = Math.min(depthMax, Math.floor(donutDepth[idx] * depthPalette.length));
          color = depthPalette[dIdx];
        } else {
          const gIdx = Math.min(gradMax, Math.floor(donutLum[idx] * gradPalette.length));
          color = gradPalette[gIdx];
        }

        const ch = chars[ci];
        if (color === runColor && runStart >= 0) {
          runText += ch;
        } else {
          if (runStart >= 0) {
            if (runColor !== lastColor) {
              ctx.fillStyle = runColor;
              lastColor = runColor;
            }
            ctx.fillText(runText, runStart * charWidth, y);
          }
          runStart = c;
          runColor = color;
          runText = ch;
        }
      }

      if (runStart >= 0) {
        if (runColor !== lastColor) {
          ctx.fillStyle = runColor;
          lastColor = runColor;
        }
        ctx.fillText(runText, runStart * charWidth, y);
      }
    }
  }

  function renderFire(dt) {
    applyCanvasFont(fontSize);
    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    if (fireGrid.length !== cols * rows) {
      initFire();
    }

    const stepIntervalSec = 1 / 28;
    if (dt > 0) {
      fireAccum += dt;
      let steps = 0;
      while (fireAccum >= stepIntervalSec && steps < 3) {
        fireAccum -= stepIntervalSec;
        stepFireGrid();
        steps++;
      }
      if (steps >= 3) {
        fireAccum = 0;
      }
    }

    const palette = activeTheme.firePalettes[effectParams.fireColorMode] || activeTheme.firePalettes.Classic;
    const chars = FIRE_CHAR_SETS[effectParams.fireCharStyle] || FIRE_CHAR_SETS.Classic;
    const charMax = chars.length - 1;
    let lastColor = '';

    for (let r = 0; r < rows; r++) {
      const y = r * lineHeight;
      const rowBase = r * cols;
      let runStart = -1;
      let runHeat = -1;
      let runText = '';

      for (let c = 0; c < cols; c++) {
        const heat = fireGrid[rowBase + c];
        if (heat <= 1) {
          if (runStart >= 0) {
            const color = palette[runHeat];
            if (color !== lastColor) {
              ctx.fillStyle = color;
              lastColor = color;
            }
            ctx.fillText(runText, runStart * charWidth, y);
            runStart = -1;
            runHeat = -1;
            runText = '';
          }
          continue;
        }

        const charIdx = Math.min(charMax, Math.max(1, Math.floor((heat / 36) * charMax + 0.5)));
        const ch = chars[charIdx];

        if (heat === runHeat && runStart >= 0) {
          runText += ch;
        } else {
          if (runStart >= 0) {
            const color = palette[runHeat];
            if (color !== lastColor) {
              ctx.fillStyle = color;
              lastColor = color;
            }
            ctx.fillText(runText, runStart * charWidth, y);
          }
          runStart = c;
          runHeat = heat;
          runText = ch;
        }
      }

      if (runStart >= 0) {
        const color = palette[runHeat];
        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }
        ctx.fillText(runText, runStart * charWidth, y);
      }
    }
  }

  function renderGif(dt) {
    ctx.fillStyle = activeTheme.bg;
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    if (gifFrameLines.length === 0) {
      applyCanvasFont(fontSize);
      ctx.fillStyle = activeTheme.accent;
      const msg = "[ GIF YÜKLENMEDİ — Sistem tepsisi > Ayarlar'dan .gif seçin ]";
      const msgW = ctx.measureText(msg).width;
      ctx.fillText(msg, Math.max(12, Math.floor((cssWidth - msgW) * 0.5)), Math.floor(cssHeight * 0.5));
      return;
    }

    if (gifFrameLines.length > 1 && dt > 0) {
      gifAccumulatorMs += dt * 1000;
      let steps = 0;
      while (steps < 8) {
        const delay = gifDelays[gifFrameIndex] || 100;
        if (gifAccumulatorMs < delay) {
          break;
        }
        gifAccumulatorMs -= delay;
        gifFrameIndex = (gifFrameIndex + 1) % gifFrameLines.length;
        steps++;
      }
      if (steps >= 8) {
        gifAccumulatorMs = 0;
      }
    }

    applyCanvasFont(gifFontSize);
    const lines = gifFrameLines[gifFrameIndex];
    const palette = activeTheme.waveColors;
    let lastColor = '';

    for (let r = 0; r < lines.length; r++) {
      const line = lines[r];
      const y = gifOffsetY + r * gifLineHeight;
      let runStart = -1;
      let runLevel = -1;

      for (let c = 0; c < line.length; c++) {
        const level = RAMP_LEVEL_MAP[line.charCodeAt(c)] || 0;
        if (level === 0) {
          if (runStart >= 0) {
            const color = palette[runLevel];
            if (color !== lastColor) {
              ctx.fillStyle = color;
              lastColor = color;
            }
            ctx.fillText(line.slice(runStart, c), gifOffsetX + runStart * gifCharWidth, y);
            runStart = -1;
            runLevel = -1;
          }
          continue;
        }

        if (level !== runLevel) {
          if (runStart >= 0) {
            const color = palette[runLevel];
            if (color !== lastColor) {
              ctx.fillStyle = color;
              lastColor = color;
            }
            ctx.fillText(line.slice(runStart, c), gifOffsetX + runStart * gifCharWidth, y);
          }
          runStart = c;
          runLevel = level;
        }
      }

      if (runStart >= 0) {
        const color = palette[runLevel];
        if (color !== lastColor) {
          ctx.fillStyle = color;
          lastColor = color;
        }
        ctx.fillText(line.slice(runStart), gifOffsetX + runStart * gifCharWidth, y);
      }
    }
  }

  function renderFrame(dt) {
    elapsedTime += dt;
    switch (currentEffect) {
      case 'wave':
        renderWave(elapsedTime);
        break;
      case 'starfield':
        renderStarfield(dt);
        break;
      case 'starryNight':
        renderStarryNight(elapsedTime, dt);
        break;
      case 'oceanWaves':
        renderOceanWaves(elapsedTime);
        break;
      case 'rippleWaves':
        renderRippleWaves(elapsedTime);
        break;
      case 'plasmaFlow':
        renderPlasmaFlow(elapsedTime);
        break;
      case 'rainStorm':
        renderRainStorm(dt);
        break;
      case 'gameOfLife':
        renderGameOfLife(dt);
        break;
      case 'donut':
        renderDonut(dt);
        break;
      case 'fire':
        renderFire(dt);
        break;
      case 'gif':
        renderGif(dt);
        break;
      default:
        renderMatrix(dt);
        break;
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

  const VALID_EFFECTS = {
    matrix: true,
    wave: true,
    starfield: true,
    starryNight: true,
    oceanWaves: true,
    rippleWaves: true,
    plasmaFlow: true,
    rainStorm: true,
    gameOfLife: true,
    donut: true,
    fire: true,
    gif: true
  };

  function setEffect(effectName) {
    if (!VALID_EFFECTS[effectName]) {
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
    } else if (effectName === 'starryNight') {
      initStarryNight();
    } else if (effectName === 'rainStorm') {
      initRainStorm();
    } else if (effectName === 'gameOfLife') {
      initGameOfLife();
    } else if (effectName === 'donut') {
      initDonut();
    } else if (effectName === 'fire') {
      initFire();
    } else if (effectName === 'gif') {
      gifFrameIndex = 0;
      gifAccumulatorMs = 0;
      computeGifLayout();
    }
    renderFrame(isPaused ? 0 : 1 / targetFps);
  }

  function setEffectParams(paramsPayload) {
    if (!paramsPayload || typeof paramsPayload !== 'object') {
      return;
    }
    effectParams = normalizeEffectParams(paramsPayload);
    if (currentEffect === 'donut' || currentEffect === 'fire') {
      renderFrame(0);
    }
  }

  function setTheme(themePayload) {
    if (!themePayload || typeof themePayload !== 'object') {
      return;
    }
    activeTheme = buildThemeFromPalette(themePayload);
    applyThemeCss();
    renderFrame(0);
  }

  function setGifData(frames, delaysMs, colsCount, rowsCount) {
    if (!Array.isArray(frames) || frames.length === 0) {
      gifFrameLines = [];
      gifDelays = [];
      gifCols = 0;
      gifRows = 0;
      gifFrameIndex = 0;
      gifAccumulatorMs = 0;
      if (currentEffect === 'gif') {
        renderFrame(0);
      }
      return;
    }

    gifFrameLines = new Array(frames.length);
    for (let i = 0; i < frames.length; i++) {
      gifFrameLines[i] = String(frames[i] ?? '').split('\n');
    }

    gifDelays = new Array(frames.length);
    for (let i = 0; i < frames.length; i++) {
      const d = Array.isArray(delaysMs) && i < delaysMs.length ? Number(delaysMs[i]) : 100;
      gifDelays[i] = Number.isFinite(d) && d >= 20 ? d : 100;
    }

    const firstLines = gifFrameLines[0];
    gifRows = (Number.isFinite(rowsCount) && rowsCount > 0) ? rowsCount : firstLines.length;
    gifCols = (Number.isFinite(colsCount) && colsCount > 0) ? colsCount : (firstLines[0] ? firstLines[0].length : 1);
    gifFrameIndex = 0;
    gifAccumulatorMs = 0;
    computeGifLayout();

    if (currentEffect === 'gif') {
      renderFrame(0);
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

  function updateWidgetLayout(layout) {
    if (!layout || typeof layout !== 'object') {
      return;
    }
    widgetLayout = layout;
    applyWidgetLayout();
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
      case 'setTheme':
        setTheme(cmd.theme);
        break;
      case 'setEffectParams':
        setEffectParams(cmd.effectParams);
        break;
      case 'setGifData':
        setGifData(cmd.frames, cmd.delaysMs, cmd.cols, cmd.rows);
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
        if (cmd.theme) {
          setTheme(cmd.theme);
        }
        if (cmd.effectParams) {
          setEffectParams(cmd.effectParams);
        }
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
      case 'setWidgetLayout':
        updateWidgetLayout(cmd.layout);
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
        if (cmd.layout) {
          widgetLayout = cmd.layout;
        }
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
  window.asciiEngine = { setEffect, setTheme, setEffectParams, setGifData, setFps, pause, resume };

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

  applyThemeCss();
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

    private sealed record EngineCommand(
        string type,
        string? effect,
        ThemePalette? theme,
        EffectParamsPayload? effectParams,
        int? fps,
        bool? paused);
    private sealed record GifDataCommand(string type, string[] frames, int[] delaysMs, int cols, int rows);
    private sealed record WidgetVisibilityCommand(string type, WidgetVisibilityState visibility);
    private sealed record WidgetLayoutCommand(string type, WidgetLayoutState layout);
    private sealed record WeatherCommand(string type, WeatherSnapshot weather);
    private sealed record MediaCommand(string type, MediaSnapshot media);
    private sealed record NotesCommand(string type, IReadOnlyList<string> notes);
    private sealed record SyncWidgetsCommand(
        string type,
        WidgetVisibilityState visibility,
        WidgetLayoutState layout,
        WeatherSnapshot? weather,
        MediaSnapshot? media,
        IReadOnlyList<string>? notes);
}
