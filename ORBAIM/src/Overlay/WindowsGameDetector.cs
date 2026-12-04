using System.Diagnostics;
using System.Runtime.InteropServices;
using ORBAIM.Core;

namespace ORBAIM.Overlay;

/// <summary>
/// Read-only Windows foreground window, process metadata, DPI, and multi-monitor detector.
/// Uses strictly unprivileged Win32 window/process metadata APIs with zero injection or memory access.
/// </summary>
public sealed class WindowsGameDetector
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int GWL_STYLE = -16;
    private const long WS_CAPTION = 0x00C00000L;

    private readonly int _selfPid = Environment.ProcessId;
    private GameOverlayProfile? _lastMatchedGame;
    private IntPtr _lastMatchedHwnd;
    private int _lastMatchedPid;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, char[] lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLengthW(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, int dwFlags, char[] lpExeName, ref int lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    public DetectedGameSnapshot Detect(
        IReadOnlyList<GameOverlayProfile> catalog,
        OverlayConfiguration config,
        IntPtr orbaimHwnd,
        IntPtr overlayHwnd)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new DetectedGameSnapshot
            {
                StatusMessage = "Windows desktop detection active only on Windows 10/11."
            };
        }

        // Clean up tracked handle if that game closed
        if (_lastMatchedHwnd != IntPtr.Zero && !IsWindow(_lastMatchedHwnd))
        {
            _lastMatchedHwnd = IntPtr.Zero;
            _lastMatchedGame = null;
            _lastMatchedPid = 0;
        }

        // 1. Check Manual Game Lock first if configured
        if (config.DisplayScope == OverlayDisplayScope.ManualGameLock && !string.IsNullOrWhiteSpace(config.ManualGameId))
        {
            var manualProfile = catalog.FirstOrDefault(g => g.Id == config.ManualGameId);
            if (manualProfile is not null)
            {
                var found = FindWindowForProfile(manualProfile, orbaimHwnd, overlayHwnd);
                if (found is not null)
                {
                    return BuildSnapshotFromWindow(
                        found.Value.Hwnd,
                        found.Value.Pid,
                        found.Value.ProcessName,
                        found.Value.Title,
                        found.Value.ExePath,
                        manualProfile,
                        isManual: true,
                        isOrbaimForeground: GetForegroundWindow() == orbaimHwnd);
                }

                // Fallback monitor info from ORBAIM window
                var mon = QueryMonitorAndDpi(orbaimHwnd);
                return new DetectedGameSnapshot
                {
                    HasForegroundWindow = false,
                    IsOrbaimForeground = GetForegroundWindow() == orbaimHwnd,
                    MatchedGame = manualProfile,
                    IsManualSelection = true,
                    MonitorDpi = mon.Dpi,
                    MonitorLeft = mon.Left,
                    MonitorTop = mon.Top,
                    MonitorWidth = mon.Width,
                    MonitorHeight = mon.Height,
                    StatusMessage = $"Manual profile selected ({manualProfile.DisplayName}), process not currently open."
                };
            }
        }

        // 2. Inspect foreground window
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == overlayHwnd)
        {
            var mon = QueryMonitorAndDpi(orbaimHwnd);
            return new DetectedGameSnapshot
            {
                HasForegroundWindow = false,
                MatchedGame = _lastMatchedGame,
                MonitorDpi = mon.Dpi,
                MonitorLeft = mon.Left,
                MonitorTop = mon.Top,
                MonitorWidth = mon.Width,
                MonitorHeight = mon.Height,
                StatusMessage = "No foreground window detected."
            };
        }

        _ = GetWindowThreadProcessId(fg, out uint fgPid);
        bool isOrbaimFg = fg == orbaimHwnd || fgPid == (uint)_selfPid;

        if (isOrbaimFg)
        {
            // Keep tracking last matched game if it is still alive in the background so switching back is seamless
            if (_lastMatchedGame is not null && _lastMatchedHwnd != IntPtr.Zero && IsWindow(_lastMatchedHwnd))
            {
                var bgMon = QueryMonitorAndDpi(_lastMatchedHwnd);
                var bgRect = QueryClientRect(_lastMatchedHwnd);
                bool bgMin = IsIconic(_lastMatchedHwnd);
                return new DetectedGameSnapshot
                {
                    HasForegroundWindow = true,
                    IsOrbaimForeground = true,
                    WindowHandle = _lastMatchedHwnd,
                    ProcessId = _lastMatchedPid,
                    ProcessName = _lastMatchedGame.ProcessNames.FirstOrDefault() ?? string.Empty,
                    WindowTitle = ReadWindowTitle(_lastMatchedHwnd),
                    MatchedGame = _lastMatchedGame,
                    IsTargetMinimized = bgMin,
                    ClientLeft = bgRect.Left,
                    ClientTop = bgRect.Top,
                    ClientWidth = bgRect.Width,
                    ClientHeight = bgRect.Height,
                    MonitorDpi = bgMon.Dpi,
                    MonitorLeft = bgMon.Left,
                    MonitorTop = bgMon.Top,
                    MonitorWidth = bgMon.Width,
                    MonitorHeight = bgMon.Height,
                    StatusMessage = $"ORBAIM active · Last game: {_lastMatchedGame.DisplayName}"
                };
            }

            var selfMon = QueryMonitorAndDpi(orbaimHwnd);
            return new DetectedGameSnapshot
            {
                HasForegroundWindow = true,
                IsOrbaimForeground = true,
                WindowHandle = fg,
                ProcessId = (int)fgPid,
                ProcessName = "ORBAIM",
                WindowTitle = ReadWindowTitle(fg),
                MonitorDpi = selfMon.Dpi,
                MonitorLeft = selfMon.Left,
                MonitorTop = selfMon.Top,
                MonitorWidth = selfMon.Width,
                MonitorHeight = selfMon.Height,
                StatusMessage = "ORBAIM focused · Switch to your game to project overlay."
            };
        }

        string fgTitle = ReadWindowTitle(fg);
        (string procName, string exePath) = ReadProcessMetadata((int)fgPid);
        var matched = OverlayProfileResolver.MatchGame(procName, fgTitle, catalog);

        if (matched is not null)
        {
            _lastMatchedGame = matched;
            _lastMatchedHwnd = fg;
            _lastMatchedPid = (int)fgPid;
        }
        else if (_lastMatchedHwnd != IntPtr.Zero && !IsWindow(_lastMatchedHwnd))
        {
            _lastMatchedGame = null;
            _lastMatchedHwnd = IntPtr.Zero;
            _lastMatchedPid = 0;
        }

        return BuildSnapshotFromWindow(
            fg,
            (int)fgPid,
            procName,
            fgTitle,
            exePath,
            matched,
            isManual: false,
            isOrbaimForeground: false);
    }

    public List<RunningProcessWindowInfo> EnumerateRunningWindows(IntPtr orbaimHwnd, IntPtr overlayHwnd)
    {
        var result = new List<RunningProcessWindowInfo>();
        if (!OperatingSystem.IsWindows()) return result;

        var seenPids = new HashSet<int>();
        EnumWindows((hwnd, _) =>
        {
            if (hwnd == IntPtr.Zero || hwnd == orbaimHwnd || hwnd == overlayHwnd) return true;
            if (!IsWindowVisible(hwnd)) return true;

            string title = ReadWindowTitle(hwnd);
            if (string.IsNullOrWhiteSpace(title)) return true;

            GetWindowThreadProcessId(hwnd, out uint pid);
            int ipid = (int)pid;
            if (ipid == 0 || ipid == _selfPid || !seenPids.Add(ipid)) return true;

            (string procName, string exePath) = ReadProcessMetadata(ipid);
            if (string.IsNullOrWhiteSpace(procName)) return true;

            result.Add(new RunningProcessWindowInfo(ipid, procName, title, exePath, hwnd));
            return true;
        }, IntPtr.Zero);

        result.Sort((a, b) => string.Compare(a.ProcessName, b.ProcessName, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    private (IntPtr Hwnd, int Pid, string ProcessName, string Title, string ExePath)? FindWindowForProfile(
        GameOverlayProfile profile,
        IntPtr orbaimHwnd,
        IntPtr overlayHwnd)
    {
        (IntPtr Hwnd, int Pid, string ProcessName, string Title, string ExePath)? found = null;

        EnumWindows((hwnd, _) =>
        {
            if (hwnd == IntPtr.Zero || hwnd == orbaimHwnd || hwnd == overlayHwnd) return true;
            if (!IsWindowVisible(hwnd)) return true;

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == (uint)_selfPid) return true;

            string title = ReadWindowTitle(hwnd);
            (string procName, string exePath) = ReadProcessMetadata((int)pid);
            var matched = OverlayProfileResolver.MatchGame(procName, title, [profile]);
            if (matched is not null)
            {
                found = (hwnd, (int)pid, procName, title, exePath);
                return false;
            }
            return true;
        }, IntPtr.Zero);

        return found;
    }

    private DetectedGameSnapshot BuildSnapshotFromWindow(
        IntPtr hwnd,
        int pid,
        string procName,
        string title,
        string exePath,
        GameOverlayProfile? matched,
        bool isManual,
        bool isOrbaimForeground)
    {
        bool minimized = IsIconic(hwnd);
        var client = QueryClientRect(hwnd);
        var mon = QueryMonitorAndDpi(hwnd);

        bool borderlessOrFullscreen = false;
        if (!minimized && client.Width >= mon.Width - 2 && client.Height >= mon.Height - 2)
        {
            long style = GetWindowLongPtr64(hwnd, GWL_STYLE).ToInt64();
            borderlessOrFullscreen = (style & WS_CAPTION) != WS_CAPTION;
        }

        string status = matched is null
            ? $"Foreground: {procName} (Unmapped)"
            : matched.Compatibility == OverlayCompatibility.Blocked
                ? $"Blocked: {matched.DisplayName} (Anti-Cheat Protected)"
                : minimized
                    ? $"{matched.DisplayName} Minimized"
                    : $"Matched: {matched.DisplayName}";

        return new DetectedGameSnapshot
        {
            HasForegroundWindow = true,
            IsOrbaimForeground = isOrbaimForeground,
            WindowHandle = hwnd,
            ProcessId = pid,
            ProcessName = procName,
            WindowTitle = title,
            ExecutablePath = exePath,
            MatchedGame = matched,
            IsManualSelection = isManual,
            IsTargetMinimized = minimized,
            IsBorderlessOrFullscreenRect = borderlessOrFullscreen,
            ClientLeft = client.Left,
            ClientTop = client.Top,
            ClientWidth = client.Width,
            ClientHeight = client.Height,
            MonitorDpi = mon.Dpi,
            MonitorLeft = mon.Left,
            MonitorTop = mon.Top,
            MonitorWidth = mon.Width,
            MonitorHeight = mon.Height,
            StatusMessage = status
        };
    }

    private static (int Left, int Top, int Width, int Height) QueryClientRect(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !GetClientRect(hwnd, out var rc))
            return (0, 0, 0, 0);

        var pt = new POINT { X = rc.Left, Y = rc.Top };
        if (!ClientToScreen(hwnd, ref pt))
        {
            if (GetWindowRect(hwnd, out var wr))
                return (wr.Left, wr.Top, Math.Max(0, wr.Right - wr.Left), Math.Max(0, wr.Bottom - wr.Top));
            return (0, 0, 0, 0);
        }

        int w = Math.Max(0, rc.Right - rc.Left);
        int h = Math.Max(0, rc.Bottom - rc.Top);
        return (pt.X, pt.Y, w, h);
    }

    private static (int Left, int Top, int Width, int Height, uint Dpi) QueryMonitorAndDpi(IntPtr hwnd)
    {
        uint dpi = 96;
        try
        {
            if (hwnd != IntPtr.Zero)
            {
                uint queried = GetDpiForWindow(hwnd);
                if (queried >= 72) dpi = queried;
            }
        }
        catch
        {
            dpi = 96;
        }

        IntPtr hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (hMon != IntPtr.Zero)
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfoW(hMon, ref mi))
            {
                int w = Math.Max(1, mi.rcMonitor.Right - mi.rcMonitor.Left);
                int h = Math.Max(1, mi.rcMonitor.Bottom - mi.rcMonitor.Top);
                return (mi.rcMonitor.Left, mi.rcMonitor.Top, w, h, dpi);
            }
        }

        return (0, 0, 1920, 1080, dpi);
    }

    private static string ReadWindowTitle(IntPtr hwnd)
    {
        int len = GetWindowTextLengthW(hwnd);
        if (len <= 0) return string.Empty;
        char[] buf = new char[Math.Min(512, len + 1)];
        int read = GetWindowTextW(hwnd, buf, buf.Length);
        return read > 0 ? new string(buf, 0, read) : string.Empty;
    }

    private static (string ProcessName, string ExePath) ReadProcessMetadata(int pid)
    {
        if (pid <= 4) return (string.Empty, string.Empty);

        // Prefer unprivileged PROCESS_QUERY_LIMITED_INFORMATION first so protected anti-cheat processes fail gracefully
        IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (hProc != IntPtr.Zero)
        {
            try
            {
                char[] pathBuf = new char[1024];
                int size = pathBuf.Length;
                if (QueryFullProcessImageNameW(hProc, 0, pathBuf, ref size) && size > 0)
                {
                    string exePath = new(pathBuf, 0, size);
                    string procName = Path.GetFileNameWithoutExtension(exePath);
                    return (procName, exePath);
                }
            }
            catch
            {
                // Ignore protected process metadata denial
            }
            finally
            {
                CloseHandle(hProc);
            }
        }

        try
        {
            using var proc = Process.GetProcessById(pid);
            return (proc.ProcessName, string.Empty);
        }
        catch
        {
            return (string.Empty, string.Empty);
        }
    }
}
