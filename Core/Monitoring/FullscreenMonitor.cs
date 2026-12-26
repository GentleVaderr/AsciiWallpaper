using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AsciiWallpaper.Core.Monitoring;

/// <summary>
/// Snapshot describing whether an active foreground application currently covers a monitor in fullscreen.
/// </summary>
public readonly record struct FullscreenState(
    bool IsFullscreenActive,
    Rectangle MonitorBounds,
    Rectangle WindowBounds)
{
    private const int TolerancePx = 2;

    public static FullscreenState None => default;

    /// <summary>
    /// Returns true if this fullscreen state covers the given monitor rectangle
    /// (either as the primary target monitor or via a multi-monitor spanning window).
    /// </summary>
    public bool CoversMonitor(Rectangle targetMonitorBounds)
    {
        if (!IsFullscreenActive)
        {
            return false;
        }

        if (MonitorBounds == targetMonitorBounds)
        {
            return true;
        }

        return WindowBounds.Left <= targetMonitorBounds.Left + TolerancePx
            && WindowBounds.Top <= targetMonitorBounds.Top + TolerancePx
            && WindowBounds.Right >= targetMonitorBounds.Right - TolerancePx
            && WindowBounds.Bottom >= targetMonitorBounds.Bottom - TolerancePx;
    }
}

/// <summary>
/// Lightweight 1-second Win32 foreground window monitor that detects fullscreen apps/games
/// per monitor (excluding desktop Progman/WorkerW and taskbar windows) so affected
/// WebView2 canvases can pause their render loop at 0% CPU/GPU.
/// </summary>
public sealed class FullscreenMonitor : IDisposable
{
    private const int DefaultPollIntervalMs = 1000;
    private const int FullscreenTolerancePx = 2;
    private const uint MonitorDefaultToNearest = 0x00000002;
    private const uint DwmwaCloaked = 14;
    private const uint ProcessQueryLimitedInformation = 0x1000;

    private readonly System.Windows.Forms.Timer _pollTimer;
    private readonly uint _currentProcessId;
    private readonly char[] _classNameBuffer = new char[256];
    private readonly char[] _processPathBuffer = new char[1024];

    private string[] _exemptProcessNames = [];
    private IntPtr _cachedExemptWindow;
    private uint _cachedExemptProcessId;
    private bool _cachedIsExempt;

    private FullscreenState _currentState = FullscreenState.None;
    private bool _disposed;

    public FullscreenMonitor(int pollIntervalMs = DefaultPollIntervalMs)
    {
        _currentProcessId = (uint)Environment.ProcessId;
        _pollTimer = new System.Windows.Forms.Timer
        {
            Interval = Math.Max(250, pollIntervalMs)
        };
        _pollTimer.Tick += OnPollTimerTick;
    }

    /// <summary>
    /// Raised on the UI thread whenever the active fullscreen monitor state changes.
    /// </summary>
    public event Action<FullscreenState>? FullscreenStateChanged;

    public FullscreenState CurrentState => _currentState;

    /// <summary>
    /// Sets the process names (without .exe) whose fullscreen windows must not pause the wallpaper.
    /// </summary>
    public void SetExemptProcesses(IReadOnlyCollection<string> processNames)
    {
        _exemptProcessNames = [.. processNames];
        _cachedExemptWindow = IntPtr.Zero;
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        CheckNow();
        if (!_pollTimer.Enabled)
        {
            _pollTimer.Start();
        }
    }

    public void Stop()
    {
        if (_disposed)
        {
            return;
        }

        _pollTimer.Stop();
    }

    /// <summary>
    /// Immediately evaluates the foreground window and raises <see cref="FullscreenStateChanged"/>
    /// if the fullscreen state changed.
    /// </summary>
    public void CheckNow()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            FullscreenState nextState = EvaluateForegroundWindow();
            if (nextState != _currentState)
            {
                _currentState = nextState;
                FullscreenStateChanged?.Invoke(nextState);
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][FullscreenMonitor] Tam ekran kontrolünde hata: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _pollTimer.Stop();
        _pollTimer.Tick -= OnPollTimerTick;
        _pollTimer.Dispose();
    }

    private void OnPollTimerTick(object? sender, EventArgs e)
    {
        CheckNow();
    }

    private FullscreenState EvaluateForegroundWindow()
    {
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return FullscreenState.None;
        }

        if (foreground == GetDesktopWindow() || foreground == GetShellWindow())
        {
            return FullscreenState.None;
        }

        if (!IsWindowVisible(foreground) || IsIconic(foreground))
        {
            return FullscreenState.None;
        }

        _ = GetWindowThreadProcessId(foreground, out uint processId);
        if (processId == _currentProcessId)
        {
            return FullscreenState.None;
        }

        if (IsWindowCloaked(foreground))
        {
            return FullscreenState.None;
        }

        int classLen = GetClassName(foreground, _classNameBuffer, _classNameBuffer.Length);
        if (classLen > 0)
        {
            ReadOnlySpan<char> className = _classNameBuffer.AsSpan(0, classLen);
            if (IsIgnoredShellClass(className))
            {
                return FullscreenState.None;
            }
        }

        if (!GetWindowRect(foreground, out RectNative windowRect))
        {
            return FullscreenState.None;
        }

        if (windowRect.Right <= windowRect.Left || windowRect.Bottom <= windowRect.Top)
        {
            return FullscreenState.None;
        }

        IntPtr hMonitor = MonitorFromWindow(foreground, MonitorDefaultToNearest);
        if (hMonitor == IntPtr.Zero)
        {
            return FullscreenState.None;
        }

        MonitorInfoNative monitorInfo = new()
        {
            Size = (uint)Marshal.SizeOf<MonitorInfoNative>()
        };

        if (!GetMonitorInfo(hMonitor, ref monitorInfo))
        {
            return FullscreenState.None;
        }

        RectNative monitorRect = monitorInfo.MonitorRect;
        bool coversMonitor =
            windowRect.Left <= monitorRect.Left + FullscreenTolerancePx &&
            windowRect.Top <= monitorRect.Top + FullscreenTolerancePx &&
            windowRect.Right >= monitorRect.Right - FullscreenTolerancePx &&
            windowRect.Bottom >= monitorRect.Bottom - FullscreenTolerancePx;

        if (!coversMonitor)
        {
            return FullscreenState.None;
        }

        if (IsExemptProcess(foreground, processId))
        {
            return FullscreenState.None;
        }

        Rectangle monitorBounds = new(
            monitorRect.Left,
            monitorRect.Top,
            monitorRect.Right - monitorRect.Left,
            monitorRect.Bottom - monitorRect.Top);

        Rectangle windowBounds = new(
            windowRect.Left,
            windowRect.Top,
            windowRect.Right - windowRect.Left,
            windowRect.Bottom - windowRect.Top);

        return new FullscreenState(true, monitorBounds, windowBounds);
    }

    /// <summary>
    /// Checks the window's process against the exemption list, caching the answer per window.
    /// If the process name cannot be read, the window is treated as non-exempt.
    /// </summary>
    private bool IsExemptProcess(IntPtr hWnd, uint processId)
    {
        if (_exemptProcessNames.Length == 0)
        {
            return false;
        }

        if (hWnd == _cachedExemptWindow && processId == _cachedExemptProcessId)
        {
            return _cachedIsExempt;
        }

        IntPtr process = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (process == IntPtr.Zero)
        {
            return false;
        }

        int pathLength = _processPathBuffer.Length;
        bool success;
        try
        {
            success = QueryFullProcessImageName(process, 0, _processPathBuffer, ref pathLength);
        }
        finally
        {
            CloseHandle(process);
        }

        if (!success)
        {
            return false;
        }

        ReadOnlySpan<char> processName =
            Path.GetFileNameWithoutExtension(_processPathBuffer.AsSpan(0, pathLength));

        bool isExempt = false;
        for (int i = 0; i < _exemptProcessNames.Length; i++)
        {
            if (processName.Equals(_exemptProcessNames[i], StringComparison.OrdinalIgnoreCase))
            {
                isExempt = true;
                break;
            }
        }

        _cachedExemptWindow = hWnd;
        _cachedExemptProcessId = processId;
        _cachedIsExempt = isExempt;
        return isExempt;
    }

    private static bool IsWindowCloaked(IntPtr hWnd)
    {
        int hr = DwmGetWindowAttribute(hWnd, DwmwaCloaked, out int cloaked, sizeof(int));
        return hr == 0 && cloaked != 0;
    }

    private static bool IsIgnoredShellClass(ReadOnlySpan<char> className)
    {
        return className.Equals("Progman", StringComparison.OrdinalIgnoreCase)
            || className.Equals("WorkerW", StringComparison.OrdinalIgnoreCase)
            || className.Equals("Shell_TrayWnd", StringComparison.OrdinalIgnoreCase)
            || className.Equals("Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase)
            || className.Equals("DV2ControlHost", StringComparison.OrdinalIgnoreCase);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RectNative
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfoNative
    {
        public uint Size;
        public RectNative MonitorRect;
        public RectNative WorkRect;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RectNative lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoNative lpmi);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetClassName(IntPtr hWnd, [Out] char[] lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(
        uint dwDesiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle,
        uint dwProcessId);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(
        IntPtr hProcess,
        uint dwFlags,
        [Out] char[] lpExeName,
        ref int lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(
        IntPtr hwnd,
        uint dwAttribute,
        out int pvAttribute,
        int cbAttribute);
}
