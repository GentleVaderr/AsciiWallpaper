using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AsciiWallpaper.Core.Win32;

/// <summary>
/// Manages embedding multiple monitor windows behind Windows desktop icons across both:
/// - Classic Windows 10 / Windows 11 (<= 23H2) WorkerW sibling architecture, and
/// - Windows 11 24H2+ (Build 26100+) Raised Desktop Progman architecture with DirectComposition (WebView2).
/// </summary>
public sealed class WorkerWHelper : IDisposable
{
    private const uint WmSpawnWorker = 0x052C;
    private const uint SmtoNormal = 0x0000;
    private const uint SendMessageTimeoutMs = 1000;

    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private const long WsPopup = 0x80000000L;
    private const long WsChild = 0x40000000L;
    private const long WsVisible = 0x10000000L;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExNoRedirectionBitmap = 0x00200000L;
    private const long WsExNoActivate = 0x08000000L;

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;
    private const uint SwpShowWindow = 0x0040;
    private const int SwHide = 0;
    private const int SwShow = 5;

    private const uint RdwInvalidate = 0x0001;
    private const uint RdwErase = 0x0004;
    private const uint RdwAllChildren = 0x0080;
    private const uint RdwUpdateNow = 0x0100;

    private static readonly IntPtr HwndTop = IntPtr.Zero;

    private const uint SpiGetDeskWallpaper = 0x0073;
    private const uint SpiSetDeskWallpaper = 0x0014;
    private const uint SpifSendChange = 0x0002;
    private const int MaxWallpaperPathLength = 260;

    private readonly List<IntPtr> _attachedWindows = [];
    private DesktopHostInfo _cachedHost;
    private bool _hostResolved;
    private IntPtr _hiddenWorkerWHandle;
    private bool _disposed;

    public bool IsAttached => _attachedWindows.Count > 0;

    public bool IsSafeMode { get; private set; }

    public string LastStatusMessage { get; private set; } = string.Empty;

    /// <summary>
    /// Attaches a monitor window behind desktop icons (SHELLDLL_DefView) and positions it
    /// at the specified monitor's bounds using ScreenToClient relative to Progman/WorkerW.
    /// </summary>
    public bool Attach(IntPtr windowHandle, Rectangle screenBounds)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (windowHandle == IntPtr.Zero)
        {
            EnterSafeMode("Geçersiz pencere handle'ı nedeniyle masaüstü bağlantısı yapılamadı.");
            return false;
        }

        try
        {
            DesktopHostInfo host = EnsureDesktopHostResolved();
            if (host.HostHandle == IntPtr.Zero)
            {
                EnterSafeMode("Progman/WorkerW katmanı bulunamadı; uygulama güvenli modda çalışıyor.");
                return false;
            }

            long currentExStyle = GetWindowLongPtrCompat(windowHandle, GwlExStyle).ToInt64();
            long updatedExStyle = (currentExStyle & 0xFFFFFFFFL) | WsExToolWindow | WsExNoActivate;
            SetWindowLongPtrCompat(windowHandle, GwlExStyle, unchecked((IntPtr)updatedExStyle));

            IntPtr previousParent = SetParent(windowHandle, host.HostHandle);
            int lastError = Marshal.GetLastWin32Error();
            if (previousParent == IntPtr.Zero && lastError != 0)
            {
                EnterSafeMode($"SetParent çağrısı başarısız oldu (Win32 Hata Kodu: {lastError}); güvenli moda geçildi.");
                return false;
            }

            // Convert top-level WS_POPUP form into a visible WS_CHILD window after SetParent.
            long currentStyle = GetWindowLongPtrCompat(windowHandle, GwlStyle).ToInt64();
            long updatedStyle = ((currentStyle & 0xFFFFFFFFL) & ~WsPopup) | WsChild | WsVisible;
            SetWindowLongPtrCompat(windowHandle, GwlStyle, unchecked((IntPtr)updatedStyle));

            // Convert monitor screen (X, Y) into Progman/WorkerW client coordinates.
            PointNative clientOrigin = new()
            {
                X = screenBounds.X,
                Y = screenBounds.Y
            };
            bool converted = ScreenToClient(host.HostHandle, ref clientOrigin);
            int targetX = converted ? clientOrigin.X : 0;
            int targetY = converted ? clientOrigin.Y : 0;

            if (host.UseRaisedDesktopMode && host.ShellDefViewHandle != IntPtr.Zero)
            {
                // Keep SHELLDLL_DefView on top, sandwich this monitor window right behind it,
                // and hide Progman's child WorkerW once (restored in DetachAll).
                SetWindowPos(
                    host.ShellDefViewHandle,
                    HwndTop,
                    0,
                    0,
                    0,
                    0,
                    SwpNoMove | SwpNoSize | SwpNoActivate);

                SetWindowPos(
                    windowHandle,
                    host.ShellDefViewHandle,
                    targetX,
                    targetY,
                    screenBounds.Width,
                    screenBounds.Height,
                    SwpFrameChanged | SwpShowWindow | SwpNoActivate);

                if (_hiddenWorkerWHandle == IntPtr.Zero &&
                    host.ChildWorkerWHandle != IntPtr.Zero &&
                    IsWindow(host.ChildWorkerWHandle))
                {
                    ShowWindow(host.ChildWorkerWHandle, SwHide);
                    _hiddenWorkerWHandle = host.ChildWorkerWHandle;
                }
            }
            else
            {
                SetWindowPos(
                    windowHandle,
                    IntPtr.Zero,
                    targetX,
                    targetY,
                    screenBounds.Width,
                    screenBounds.Height,
                    SwpNoZOrder | SwpFrameChanged | SwpShowWindow | SwpNoActivate);
            }

            RedrawWindow(
                windowHandle,
                IntPtr.Zero,
                IntPtr.Zero,
                RdwInvalidate | RdwUpdateNow | RdwAllChildren | RdwErase);

            if (!_attachedWindows.Contains(windowHandle))
            {
                _attachedWindows.Add(windowHandle);
            }

            IsSafeMode = false;
            LastStatusMessage = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            EnterSafeMode($"WorkerW entegrasyonunda beklenmeyen hata: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Detaches all monitor windows from Progman/WorkerW, restores any hidden child WorkerW layer,
    /// clears stored handles, and refreshes the native Windows desktop wallpaper.
    /// </summary>
    public void DetachAll()
    {
        bool hadAttachment = _attachedWindows.Count > 0 || _hiddenWorkerWHandle != IntPtr.Zero;

        try
        {
            for (int i = 0; i < _attachedWindows.Count; i++)
            {
                IntPtr hwnd = _attachedWindows[i];
                if (hwnd != IntPtr.Zero && IsWindow(hwnd))
                {
                    ShowWindow(hwnd, SwHide);
                    SetParent(hwnd, IntPtr.Zero);
                }
            }
        }
        catch (Exception ex)
        {
            LogWarning($"Pencereler masaüstünden ayrılırken hata oluştu: {ex.Message}");
        }
        finally
        {
            _attachedWindows.Clear();
            _cachedHost = default;
            _hostResolved = false;
        }

        try
        {
            if (_hiddenWorkerWHandle != IntPtr.Zero && IsWindow(_hiddenWorkerWHandle))
            {
                ShowWindow(_hiddenWorkerWHandle, SwShow);
            }
        }
        catch (Exception ex)
        {
            LogWarning($"ProgmanChildWorkerW geri açılırken hata oluştu: {ex.Message}");
        }
        finally
        {
            _hiddenWorkerWHandle = IntPtr.Zero;
        }

        if (hadAttachment)
        {
            RefreshDesktopWallpaper();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        DetachAll();
        _disposed = true;
    }

    private DesktopHostInfo EnsureDesktopHostResolved()
    {
        if (_hostResolved && _cachedHost.HostHandle != IntPtr.Zero && IsWindow(_cachedHost.HostHandle))
        {
            return _cachedHost;
        }

        _cachedHost = ResolveDesktopHost();
        _hostResolved = _cachedHost.HostHandle != IntPtr.Zero;
        return _cachedHost;
    }

    private static DesktopHostInfo ResolveDesktopHost()
    {
        IntPtr progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero)
        {
            LogWarning("Progman penceresi bulunamadı.");
            return default;
        }

        // Send 0x052C to Progman with timeout so Explorer initializes desktop layers.
        SendMessageTimeout(
            progman,
            WmSpawnWorker,
            new UIntPtr(0x0000000D),
            new IntPtr(0x00000001),
            SmtoNormal,
            SendMessageTimeoutMs,
            out _);

        long progmanExStyle = GetWindowLongPtrCompat(progman, GwlExStyle).ToInt64();
        bool progmanHasNoRedirection = (progmanExStyle & WsExNoRedirectionBitmap) != 0;

        IntPtr progmanDefView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        IntPtr progmanChildWorkerW = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
        IntPtr classicWorkerW = FindClassicSiblingWorkerW();

        if (!progmanHasNoRedirection && classicWorkerW == IntPtr.Zero && progmanChildWorkerW == IntPtr.Zero)
        {
            // Fallback 0x052C trigger with (0, 0) for older Windows builds.
            SendMessageTimeout(
                progman,
                WmSpawnWorker,
                UIntPtr.Zero,
                IntPtr.Zero,
                SmtoNormal,
                SendMessageTimeoutMs,
                out _);

            progmanDefView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            progmanChildWorkerW = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            classicWorkerW = FindClassicSiblingWorkerW();
        }

        // Windows 11 24H2+ Raised Desktop: host directly under Progman right behind SHELLDLL_DefView.
        if (progmanHasNoRedirection && progmanDefView != IntPtr.Zero)
        {
            return new DesktopHostInfo(
                HostHandle: progman,
                ShellDefViewHandle: progmanDefView,
                ChildWorkerWHandle: progmanChildWorkerW,
                UseRaisedDesktopMode: true);
        }

        // Classic Windows 10 / Windows 11 (<= 23H2) sibling WorkerW behind SHELLDLL_DefView.
        if (classicWorkerW != IntPtr.Zero)
        {
            return new DesktopHostInfo(
                HostHandle: classicWorkerW,
                ShellDefViewHandle: IntPtr.Zero,
                ChildWorkerWHandle: IntPtr.Zero,
                UseRaisedDesktopMode: false);
        }

        // Fallback: child WorkerW directly under Progman.
        if (progmanChildWorkerW != IntPtr.Zero)
        {
            return new DesktopHostInfo(
                HostHandle: progmanChildWorkerW,
                ShellDefViewHandle: progmanDefView,
                ChildWorkerWHandle: IntPtr.Zero,
                UseRaisedDesktopMode: false);
        }

        return default;
    }

    private static IntPtr FindClassicSiblingWorkerW()
    {
        IntPtr workerW = IntPtr.Zero;

        EnumWindows((topHandle, _) =>
        {
            IntPtr shellView = FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (shellView != IntPtr.Zero)
            {
                workerW = FindWindowEx(IntPtr.Zero, topHandle, "WorkerW", null);
                if (workerW != IntPtr.Zero)
                {
                    return false;
                }
            }

            return true;
        }, IntPtr.Zero);

        return workerW;
    }

    private static void RefreshDesktopWallpaper()
    {
        try
        {
            char[] buffer = new char[MaxWallpaperPathLength];
            bool gotPath = SystemParametersInfo(
                SpiGetDeskWallpaper,
                (uint)buffer.Length,
                buffer,
                0);

            if (gotPath)
            {
                int nullIndex = Array.IndexOf(buffer, '\0');
                string wallpaperPath = nullIndex >= 0
                    ? new string(buffer, 0, nullIndex)
                    : new string(buffer);

                SystemParametersInfo(
                    SpiSetDeskWallpaper,
                    0,
                    wallpaperPath,
                    SpifSendChange);
            }

            InvalidateRect(IntPtr.Zero, IntPtr.Zero, true);
        }
        catch (Exception ex)
        {
            LogWarning($"Masaüstü duvar kağıdı yenilenirken hata oluştu: {ex.Message}");
        }
    }

    private void EnterSafeMode(string reason)
    {
        IsSafeMode = true;
        LastStatusMessage = reason;
        LogWarning(reason);
    }

    private static void LogWarning(string message)
    {
        Trace.TraceWarning($"[AsciiWallpaper][WorkerW] {message}");
    }

    private static IntPtr GetWindowLongPtrCompat(IntPtr hWnd, int nIndex)
    {
        return IntPtr.Size == 8
            ? GetWindowLongPtr64(hWnd, nIndex)
            : GetWindowLong32(hWnd, nIndex);
    }

    private static IntPtr SetWindowLongPtrCompat(IntPtr hWnd, int nIndex, IntPtr newValue)
    {
        return IntPtr.Size == 8
            ? SetWindowLongPtr64(hWnd, nIndex, newValue)
            : SetWindowLong32(hWnd, nIndex, newValue);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointNative
    {
        public int X;
        public int Y;
    }

    private readonly record struct DesktopHostInfo(
        IntPtr HostHandle,
        IntPtr ShellDefViewHandle,
        IntPtr ChildWorkerWHandle,
        bool UseRaisedDesktopMode);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        uint msg,
        UIntPtr wParam,
        IntPtr lParam,
        uint fuFlags,
        uint uTimeout,
        out UIntPtr lpdwResult);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern IntPtr GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern IntPtr SetWindowLong32(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ScreenToClient(IntPtr hWnd, ref PointNative lpPoint);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, [Out] char[] pvParam, uint fWinIni);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, string pvParam, uint fWinIni);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, [MarshalAs(UnmanagedType.Bool)] bool bErase);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);
}
