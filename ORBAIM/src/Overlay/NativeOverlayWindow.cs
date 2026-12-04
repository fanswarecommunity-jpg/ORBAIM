using System.Runtime.InteropServices;
using ORBAIM.Core;

namespace ORBAIM.Overlay;

/// <summary>
/// Dedicated Win32 WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
/// overlay window running on its own message-loop thread.
/// Uses UpdateLayeredWindow with a reusable 32-bit premultiplied BGRA DIB section for 0% GPU idle cost,
/// zero focus stealing, multi-monitor / per-monitor DPI positioning, and global WM_HOTKEY support.
/// </summary>
public sealed class NativeOverlayWindow : IDisposable
{
    private const uint WS_POPUP = 0x80000000;
    private const uint WS_EX_TOPMOST = 0x00000008;
    private const uint WS_EX_TRANSPARENT = 0x00000020;
    private const uint WS_EX_TOOLWINDOW = 0x00000080;
    private const uint WS_EX_LAYERED = 0x00080000;
    private const uint WS_EX_NOACTIVATE = 0x08000000;

    private const uint WM_DESTROY = 0x0002;
    private const uint WM_CLOSE = 0x0010;
    private const uint WM_MOUSEACTIVATE = 0x0021;
    private const uint WM_NCHITTEST = 0x0084;
    private const uint WM_TIMER = 0x0113;
    private const uint WM_HOTKEY = 0x0312;
    private const uint WM_APP_SYNC = 0x8001;
    private const uint WM_APP_REFRESH_HOTKEY = 0x8002;

    private const int MA_NOACTIVATE = 3;
    private const int HTTRANSPARENT = -1;
    private const int SW_HIDE = 0;
    private const int SW_SHOWNOACTIVATE = 4;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_HIDEWINDOW = 0x0080;
    private const uint SWP_NOOWNERZORDER = 0x0200;

    private const uint ULW_ALPHA = 0x00000002;
    private const byte AC_SRC_OVER = 0x00;
    private const byte AC_SRC_ALPHA = 0x01;

    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_NOREPEAT = 0x4000;
    private const int HOTKEY_ID = 0x4F52; // "OR"

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;

    private const int TIMER_DETECT_ID = 1;
    private const int TIMER_DYNAMIC_ID = 2;
    private const int VK_LBUTTON = 0x01;

    private readonly object _sync = new();
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly int _canvasSize = CrosshairRasterizer.DefaultCanvasSize;
    private readonly uint[] _pixelScratch = new uint[CrosshairRasterizer.DefaultCanvasSize * CrosshairRasterizer.DefaultCanvasSize];

    private Thread? _thread;
    private IntPtr _hwnd;
    private IntPtr _memDc;
    private IntPtr _dibBitmap;
    private IntPtr _prevBitmap;
    private IntPtr _dibBits;
    private IntPtr _fgHook;
    private bool _disposed;

    private WndProcDelegate? _wndProcDelegate;
    private WinEventProc? _winEventDelegate;

    // Desired state synced from coordinator
    private bool _desiredVisible;
    private int _desiredCenterX = 960;
    private int _desiredCenterY = 540;
    private float _desiredDpiScale = 1f;
    private CrosshairSettings _desiredCrosshair = new();
    private OverlayHotkeyConfig _desiredHotkey = new();

    // Cached applied state to avoid redundant DWM/GDI calls
    private bool _appliedVisible;
    private int _appliedWindowX = int.MinValue;
    private int _appliedWindowY = int.MinValue;
    private float _appliedDpiScale = -1f;
    private float _appliedSpread = -1f;
    private CrosshairSettings? _appliedCrosshair;
    private OverlayHotkeyConfig? _appliedHotkey;

    private float _dynamicSpread;
    private bool _wasLeftDown;
    private bool _dynamicTimerRunning;

    public bool HotkeyRegistered { get; private set; }
    public string HotkeyStatusMessage { get; private set; } = "Initializing hotkey...";
    public IntPtr WindowHandle => _hwnd;

    public event Action? HotkeyTriggered;
    public event Action? PollRequested;

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    private delegate void WinEventProc(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
        int x, int y, int nWidth, int nHeight,
        IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern sbyte GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessageW(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int nExitCode);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(
        IntPtr hWnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern UIntPtr SetTimer(IntPtr hWnd, UIntPtr nIDEvent, uint uElapse, IntPtr lpTimerFunc);

    [DllImport("user32.dll")]
    private static extern bool KillTimer(IntPtr hWnd, UIntPtr uIDEvent);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventProc lpfnWinEventProc,
        uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

    public void Start()
    {
        if (!OperatingSystem.IsWindows())
        {
            HotkeyStatusMessage = "Global hotkey & layered overlay available on Windows 10/11 x64.";
            return;
        }

        if (_thread is not null) return;

        _thread = new Thread(RunMessageLoop)
        {
            Name = "ORBAIM.CrosshairOverlayThread",
            IsBackground = true
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait(1500);
    }

    public void ApplyState(
        bool visible,
        int centerX,
        int centerY,
        float dpiScale,
        CrosshairSettings crosshair,
        OverlayHotkeyConfig hotkey)
    {
        lock (_sync)
        {
            _desiredVisible = visible;
            _desiredCenterX = centerX;
            _desiredCenterY = centerY;
            _desiredDpiScale = dpiScale;
            _desiredCrosshair = crosshair;
            _desiredHotkey = hotkey;
        }

        if (_hwnd != IntPtr.Zero)
            PostMessageW(_hwnd, WM_APP_SYNC, IntPtr.Zero, IntPtr.Zero);
    }

    public void UpdateHotkey(OverlayHotkeyConfig hotkey)
    {
        lock (_sync)
        {
            _desiredHotkey = hotkey;
        }

        if (_hwnd != IntPtr.Zero)
            PostMessageW(_hwnd, WM_APP_REFRESH_HOTKEY, IntPtr.Zero, IntPtr.Zero);
    }

    private void RunMessageLoop()
    {
        try
        {
            _wndProcDelegate = WndProc;
            string className = $"ORBAIM_Overlay_{Environment.ProcessId}";
            IntPtr hInst = GetModuleHandleW(null);

            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
                hInstance = hInst,
                lpszClassName = className
            };
            RegisterClassExW(ref wc);

            uint exStyle = WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            _hwnd = CreateWindowExW(
                exStyle,
                className,
                "ORBAIM Crosshair Overlay",
                WS_POPUP,
                0, 0, _canvasSize, _canvasSize,
                IntPtr.Zero, IntPtr.Zero, hInst, IntPtr.Zero);

            if (_hwnd != IntPtr.Zero)
            {
                CreateDibSurface();
                RegisterConfiguredHotKey();

                _winEventDelegate = OnForegroundChanged;
                _fgHook = SetWinEventHook(
                    EVENT_SYSTEM_FOREGROUND,
                    EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    _winEventDelegate,
                    0, 0,
                    WINEVENT_OUTOFCONTEXT);

                // Lightweight 200ms monitor for game move/resize/close without busy spinning
                SetTimer(_hwnd, new UIntPtr(TIMER_DETECT_ID), 200, IntPtr.Zero);
            }
        }
        finally
        {
            _ready.Set();
        }

        while (_hwnd != IntPtr.Zero && GetMessageW(out MSG msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessageW(ref msg);
        }

        CleanupSurfaceAndHooks();
    }

    private void OnForegroundChanged(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        PollRequested?.Invoke();
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case WM_MOUSEACTIVATE:
                return new IntPtr(MA_NOACTIVATE);

            case WM_NCHITTEST:
                return new IntPtr(HTTRANSPARENT);

            case WM_HOTKEY:
                if (wParam.ToInt32() == HOTKEY_ID)
                    HotkeyTriggered?.Invoke();
                return IntPtr.Zero;

            case WM_TIMER:
                int timerId = wParam.ToInt32();
                if (timerId == TIMER_DETECT_ID)
                {
                    PollRequested?.Invoke();
                }
                else if (timerId == TIMER_DYNAMIC_ID)
                {
                    StepDynamicAnimation();
                }
                return IntPtr.Zero;

            case WM_APP_SYNC:
                SyncWindowState();
                return IntPtr.Zero;

            case WM_APP_REFRESH_HOTKEY:
                RegisterConfiguredHotKey();
                return IntPtr.Zero;

            case WM_CLOSE:
                DestroyWindow(hWnd);
                return IntPtr.Zero;

            case WM_DESTROY:
                try { UnregisterHotKey(hWnd, HOTKEY_ID); } catch { }
                PostQuitMessage(0);
                _hwnd = IntPtr.Zero;
                return IntPtr.Zero;
        }

        return DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void RegisterConfiguredHotKey()
    {
        if (_hwnd == IntPtr.Zero) return;

        OverlayHotkeyConfig hk;
        lock (_sync) hk = _desiredHotkey;

        if (_appliedHotkey == hk) return;

        try { UnregisterHotKey(_hwnd, HOTKEY_ID); } catch { }

        if (hk.VirtualKey == 0)
        {
            HotkeyRegistered = false;
            HotkeyStatusMessage = "No hotkey assigned";
            _appliedHotkey = hk;
            return;
        }

        uint mods = MOD_NOREPEAT;
        if (hk.Alt) mods |= MOD_ALT;
        if (hk.Ctrl) mods |= MOD_CONTROL;
        if (hk.Shift) mods |= MOD_SHIFT;

        HotkeyRegistered = RegisterHotKey(_hwnd, HOTKEY_ID, mods, hk.VirtualKey);
        HotkeyStatusMessage = HotkeyRegistered
            ? $"Active global hotkey: {hk.FormatDisplay()}"
            : $"Hotkey {hk.FormatDisplay()} unavailable (used by another app)";
        _appliedHotkey = hk;
    }

    private void SyncWindowState()
    {
        if (_hwnd == IntPtr.Zero) return;

        bool visible;
        int cx, cy;
        float dpiScale;
        CrosshairSettings crosshair;
        OverlayHotkeyConfig hotkey;

        lock (_sync)
        {
            visible = _desiredVisible;
            cx = _desiredCenterX;
            cy = _desiredCenterY;
            dpiScale = _desiredDpiScale;
            crosshair = _desiredCrosshair;
            hotkey = _desiredHotkey;
        }

        if (_appliedHotkey != hotkey)
            RegisterConfiguredHotKey();

        // Enable dynamic click-pulse timer only when overlay is visible AND DynamicMode is active
        bool wantDynamicTimer = visible && crosshair.DynamicMode;
        if (wantDynamicTimer && !_dynamicTimerRunning)
        {
            SetTimer(_hwnd, new UIntPtr(TIMER_DYNAMIC_ID), 25, IntPtr.Zero);
            _dynamicTimerRunning = true;
        }
        else if (!wantDynamicTimer && _dynamicTimerRunning)
        {
            KillTimer(_hwnd, new UIntPtr(TIMER_DYNAMIC_ID));
            _dynamicTimerRunning = false;
            _dynamicSpread = 0f;
            _wasLeftDown = false;
        }

        int winX = cx - _canvasSize / 2;
        int winY = cy - _canvasSize / 2;

        if (!visible)
        {
            if (_appliedVisible)
            {
                ShowWindow(_hwnd, SW_HIDE);
                _appliedVisible = false;
            }
            return;
        }

        bool needsBitmapUpdate =
            _appliedCrosshair != crosshair ||
            MathF.Abs(_appliedDpiScale - dpiScale) > 0.005f ||
            MathF.Abs(_appliedSpread - _dynamicSpread) > 0.05f;

        bool needsPositionUpdate = !_appliedVisible || _appliedWindowX != winX || _appliedWindowY != winY;

        if (needsBitmapUpdate || !_appliedVisible)
        {
            CrosshairRasterizer.Rasterize(_pixelScratch, _canvasSize, _canvasSize, crosshair, dpiScale, _dynamicSpread);
            CopyPixelsToDib();

            var ptDst = new POINT { X = winX, Y = winY };
            var size = new SIZE { cx = _canvasSize, cy = _canvasSize };
            var ptSrc = new POINT { X = 0, Y = 0 };
            var blend = new BLENDFUNCTION
            {
                BlendOp = AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = AC_SRC_ALPHA
            };
            UpdateLayeredWindow(_hwnd, IntPtr.Zero, ref ptDst, ref size, _memDc, ref ptSrc, 0, ref blend, ULW_ALPHA);

            _appliedCrosshair = crosshair;
            _appliedDpiScale = dpiScale;
            _appliedSpread = _dynamicSpread;
            _appliedWindowX = winX;
            _appliedWindowY = winY;
        }

        if (needsPositionUpdate)
        {
            SetWindowPos(
                _hwnd,
                HWND_TOPMOST,
                winX, winY, _canvasSize, _canvasSize,
                SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
            _appliedVisible = true;
            _appliedWindowX = winX;
            _appliedWindowY = winY;
        }
        else
        {
            // Gently keep TOPMOST without moving/re-rendering
            SetWindowPos(
                _hwnd,
                HWND_TOPMOST,
                0, 0, 0, 0,
                SWP_NOSIZE | 0x0002 /* SWP_NOMOVE */ | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }
    }

    private void StepDynamicAnimation()
    {
        bool leftDown = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
        float targetSpread = 0f;
        lock (_sync)
        {
            targetSpread = _desiredCrosshair.DynamicSpread;
        }

        bool changed = false;
        if (leftDown)
        {
            float next = _wasLeftDown ? MathF.Max(_dynamicSpread, targetSpread * 0.85f) : targetSpread;
            if (MathF.Abs(next - _dynamicSpread) > 0.05f)
            {
                _dynamicSpread = next;
                changed = true;
            }
        }
        else if (_dynamicSpread > 0.05f)
        {
            _dynamicSpread *= 0.72f;
            if (_dynamicSpread < 0.08f) _dynamicSpread = 0f;
            changed = true;
        }

        _wasLeftDown = leftDown;
        if (changed)
            SyncWindowState();
    }

    private void CreateDibSurface()
    {
        _memDc = CreateCompatibleDC(IntPtr.Zero);
        var bmi = new BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = _canvasSize,
            biHeight = -_canvasSize, // Top-down DIB
            biPlanes = 1,
            biBitCount = 32,
            biCompression = 0 // BI_RGB
        };

        _dibBitmap = CreateDIBSection(_memDc, ref bmi, 0, out _dibBits, IntPtr.Zero, 0);
        if (_dibBitmap != IntPtr.Zero)
            _prevBitmap = SelectObject(_memDc, _dibBitmap);
    }

    private unsafe void CopyPixelsToDib()
    {
        if (_dibBits == IntPtr.Zero) return;
        fixed (uint* src = _pixelScratch)
        {
            Buffer.MemoryCopy(src, (void*)_dibBits, _pixelScratch.Length * 4L, _pixelScratch.Length * 4L);
        }
    }

    private void CleanupSurfaceAndHooks()
    {
        if (_fgHook != IntPtr.Zero)
        {
            try { UnhookWinEvent(_fgHook); } catch { }
            _fgHook = IntPtr.Zero;
        }

        if (_memDc != IntPtr.Zero)
        {
            if (_prevBitmap != IntPtr.Zero)
                SelectObject(_memDc, _prevBitmap);
            if (_dibBitmap != IntPtr.Zero)
                DeleteObject(_dibBitmap);
            DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
            _dibBitmap = IntPtr.Zero;
            _prevBitmap = IntPtr.Zero;
            _dibBits = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_hwnd != IntPtr.Zero)
        {
            PostMessageW(_hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }

        _thread?.Join(1000);
        _ready.Dispose();
    }
}
