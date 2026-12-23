using System.Diagnostics;
using System.Text.Json;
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

    private readonly int _monitorIndex;
    private readonly Rectangle _monitorBounds;
    private readonly WebView2 _webView;
    private bool _webViewInitialized;
    private bool _isDocumentReady;
    private bool _disposed;

    private AsciiEffect _currentEffect = AsciiEffect.MatrixRain;
    private int _targetFps = DefaultFps;
    private bool _isPaused;

    public AsciiCanvasForm(int monitorIndex, Rectangle monitorBounds)
    {
        _monitorIndex = monitorIndex;
        _monitorBounds = monitorBounds;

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
                _isPaused));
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
            BeginInvoke(() => SetEffect(effect));
            return;
        }

        if (_currentEffect == effect && _isDocumentReady)
        {
            return;
        }

        _currentEffect = effect;
        PostEngineMessage(new EngineCommand("setEffect", ToEffectKey(effect), null, null));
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
            BeginInvoke(() => SetFps(fps));
            return;
        }

        int clampedFps = Math.Clamp(fps, MinFps, MaxFps);
        if (_targetFps == clampedFps && _isDocumentReady)
        {
            return;
        }

        _targetFps = clampedFps;
        PostEngineMessage(new EngineCommand("setFps", null, clampedFps, null));
    }

    /// <summary>
    /// Stops the requestAnimationFrame render loop completely (0% CPU/GPU).
    /// </summary>
    public void Pause()
    {
        if (_disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(Pause);
            return;
        }

        if (_isPaused)
        {
            return;
        }

        _isPaused = true;
        PostEngineMessage(new EngineCommand("pause", null, null, null));
    }

    /// <summary>
    /// Resumes the requestAnimationFrame render loop.
    /// </summary>
    public void Resume()
    {
        if (_disposed || IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(Resume);
            return;
        }

        if (!_isPaused)
        {
            return;
        }

        _isPaused = false;
        PostEngineMessage(new EngineCommand("resume", null, null, null));
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_disposed || IsDisposed || !e.IsSuccess)
        {
            return;
        }

        _isDocumentReady = true;

        // Reconcile any state changes that occurred while WebView2 was still loading.
        PostEngineMessage(new EngineCommand(
            "sync",
            ToEffectKey(_currentEffect),
            _targetFps,
            _isPaused));
    }

    private void PostEngineMessage(EngineCommand command)
    {
        if (_disposed || IsDisposed || !_isDocumentReady || _webView.IsDisposed || _webView.CoreWebView2 is null)
        {
            return;
        }

        try
        {
            string payload = JsonSerializer.Serialize(command);
            _webView.CoreWebView2.PostWebMessageAsJson(payload);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][WebView2] Monitor #{_monitorIndex} mesaj gönderilemedi ({command.type}): {ex.Message}");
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

    private static string BuildInlineHtml(string initialEffect, int initialFps, bool startPaused)
    {
        string pausedLiteral = startPaused ? "true" : "false";

        return $$"""
<!DOCTYPE html>
<html lang="en">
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
</style>
</head>
<body>
<canvas id="asciiCanvas"></canvas>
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
  }

  function resume() {
    if (!isPaused) {
      return;
    }
    isPaused = false;
    startLoop();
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
}
