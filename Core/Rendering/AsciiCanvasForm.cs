using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AsciiWallpaper.Core.Rendering;

/// <summary>
/// Borderless monitor-specific WinForms host backed by WebView2 (DirectComposition),
/// sharing a single CoreWebView2Environment across all monitors for minimal RAM usage.
/// </summary>
public sealed class AsciiCanvasForm : Form
{
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    private static readonly Color TerminalBackground = Color.FromArgb(13, 17, 23);

    private readonly int _monitorIndex;
    private readonly Rectangle _monitorBounds;
    private readonly WebView2 _webView;
    private bool _webViewInitialized;
    private bool _disposed;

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
    /// HTML5 canvas ASCII scene for this monitor.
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

            CoreWebView2Settings settings = _webView.CoreWebView2.Settings;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;

            _webView.NavigateToString(BuildInlineHtml(_monitorIndex, _monitorBounds.Width, _monitorBounds.Height));
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][WebView2] Monitor #{_monitorIndex} başlatılamadı: {ex.Message}");
        }
    }

    private static string BuildInlineHtml(int monitorIndex, int width, int height)
    {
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

  const monitorLabel = 'MONITOR #{{monitorIndex}} ({{width}}x{{height}})';
  const asciiLines = [
    '┌──────────────────────────────────────────────────────────────────────────┐',
    '│                                                                          │',
    '│   █████╗ ███████╗ ██████╗██╗██╗    ██╗    ██╗ █████╗ ██╗     ██╗         │',
    '│  ██╔══██╗██╔════╝██╔════╝██║██║    ██║    ██║██╔══██╗██║     ██║         │',
    '│  ███████║███████╗██║     ██║██║    ██║ █╗ ██║███████║██║     ██║         │',
    '│  ██╔══██║╚════██║██║     ██║██║    ██║███╗██║██╔══██║██║     ██║         │',
    '│  ██║  ██║███████║╚██████╗██║██║    ╚███╔███╔╝██║  ██║███████╗███████╗    │',
    '│  ╚═╝  ╚═╝╚══════╝ ╚═════╝╚═╝╚═╝     ╚══╝╚══╝ ╚═╝  ╚═╝╚══════╝╚══════╝    │',
    '│                                                                          │',
    '│                    [ ASCII WALLPAPER // ENGINE v0.1 ]                    │',
    '│          WebView2 DirectComposition Multi-Monitor Canvas // Ph1          │',
    '│                                                                          │',
    '└──────────────────────────────────────────────────────────────────────────┘'
  ];

  function render() {
    const dpr = window.devicePixelRatio || 1;
    const cssWidth = window.innerWidth;
    const cssHeight = window.innerHeight;

    canvas.width = Math.max(1, Math.floor(cssWidth * dpr));
    canvas.height = Math.max(1, Math.floor(cssHeight * dpr));

    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.fillStyle = '#0D1117';
    ctx.fillRect(0, 0, cssWidth, cssHeight);

    const fontSize = Math.max(12, Math.min(22, Math.floor(cssWidth / 64)));
    const lineHeight = Math.ceil(fontSize * 1.35);
    ctx.font = `${fontSize}px 'Cascadia Code', 'Consolas', monospace`;
    ctx.textBaseline = 'top';
    ctx.textAlign = 'left';

    let maxLineWidth = 0;
    for (let i = 0; i < asciiLines.length; i++) {
      const w = ctx.measureText(asciiLines[i]).width;
      if (w > maxLineWidth) maxLineWidth = w;
    }

    const totalHeight = asciiLines.length * lineHeight;
    const startX = Math.floor((cssWidth - maxLineWidth) * 0.5);
    const startY = Math.floor((cssHeight - totalHeight) * 0.5);

    for (let i = 0; i < asciiLines.length; i++) {
      if (i === 0 || i === asciiLines.length - 1) {
        ctx.fillStyle = '#00CC33';
      } else if (i >= 2 && i <= 7) {
        ctx.fillStyle = '#00FF41';
      } else if (i === 9) {
        ctx.fillStyle = '#00FF41';
      } else {
        ctx.fillStyle = '#39D353';
      }
      ctx.fillText(asciiLines[i], startX, startY + i * lineHeight);
    }

    const labelSize = Math.max(12, Math.floor(fontSize * 0.72));
    ctx.font = `${labelSize}px 'Cascadia Code', 'Consolas', monospace`;
    ctx.fillStyle = '#39D353';
    ctx.textAlign = 'right';
    ctx.textBaseline = 'bottom';
    ctx.fillText(monitorLabel, cssWidth - 28, cssHeight - 56);
  }

  window.addEventListener('resize', render);
  render();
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
            if (!_webView.IsDisposed)
            {
                _webView.Dispose();
            }
        }

        base.Dispose(disposing);
    }
}
