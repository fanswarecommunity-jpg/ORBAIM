using System.Runtime.InteropServices;

namespace ORBAIM.Input;

/// <summary>
/// Captures sub-millisecond relative mouse deltas directly from the Windows Raw Input API (WM_INPUT),
/// bypassing OS cursor acceleration and polling jitter during active aim-training runs.
/// </summary>
public sealed class RawInputManager : IDisposable
{
    private const uint WM_INPUT = 0x00FF;
    private const uint RID_INPUT = 0x10000003;
    private const ushort HID_USAGE_PAGE_GENERIC = 0x01;
    private const ushort HID_USAGE_GENERIC_MOUSE = 0x02;
    private const uint RIDEV_INPUTSINK = 0x00000100;
    private const int RIM_TYPEMOUSE = 0;
    private const ushort RI_MOUSE_LEFT_BUTTON_DOWN = 0x0001;
    private const ushort RI_MOUSE_LEFT_BUTTON_UP = 0x0002;
    private const ushort RI_MOUSE_RIGHT_BUTTON_DOWN = 0x0004;
    private const ushort RI_MOUSE_RIGHT_BUTTON_UP = 0x0008;
    private const ushort RI_MOUSE_BUTTON_4_DOWN = 0x0020;
    private const ushort RI_MOUSE_BUTTON_4_UP = 0x0040;
    private const ushort RI_MOUSE_BUTTON_5_DOWN = 0x0080;
    private const ushort RI_MOUSE_BUTTON_5_UP = 0x0100;
    private const int GWLP_WNDPROC = -4;

    private int _accumulatedDeltaX;
    private int _accumulatedDeltaY;
    private bool _leftButtonDown;
    private bool _leftJustPressed;
    private bool _rightButtonDown;
    private bool _rightJustPressed;
    private bool _xButton1Down;
    private bool _xButton1JustPressed;
    private bool _xButton2Down;
    private bool _xButton2JustPressed;
    private bool _isRegistered;
    private bool _captureEnabled;
    private long _hardwareMoveEvents;
    private long _injectedMoveEvents;
    private long _hardwareLeftClicks;
    private long _injectedLeftClicks;

    private IntPtr _hwnd;
    private IntPtr _prevWndProc;
    private WndProcDelegate? _wndProcDelegate;

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE
    {
        public ushort usUsagePage;
        public ushort usUsage;
        public uint dwFlags;
        public IntPtr hwndTarget;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTHEADER
    {
        public uint dwType;
        public uint dwSize;
        public IntPtr hDevice;
        public IntPtr wParam;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct RAWMOUSE
    {
        [FieldOffset(0)] public ushort usFlags;
        [FieldOffset(4)] public uint ulButtons;
        [FieldOffset(4)] public ushort usButtonFlags;
        [FieldOffset(6)] public ushort usButtonData;
        [FieldOffset(8)] public uint ulRawButtons;
        [FieldOffset(12)] public int lLastX;
        [FieldOffset(16)] public int lLastY;
        [FieldOffset(20)] public uint ulExtraInformation;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUT
    {
        public RAWINPUTHEADER header;
        public RAWMOUSE mouse;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CallWindowProc(IntPtr lpPrevWndFunc, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    public bool IsRegistered => _isRegistered;

    public void SetCaptureEnabled(bool enabled)
    {
        _captureEnabled = enabled;
        Interlocked.Exchange(ref _accumulatedDeltaX, 0);
        Interlocked.Exchange(ref _accumulatedDeltaY, 0);
        _leftButtonDown = false;
        _leftJustPressed = false;
        _rightButtonDown = false;
        _rightJustPressed = false;
        _xButton1Down = false;
        _xButton1JustPressed = false;
        _xButton2Down = false;
        _xButton2JustPressed = false;
    }

    public bool Register(IntPtr windowHandle)
    {
        if (!OperatingSystem.IsWindows() || windowHandle == IntPtr.Zero) return false;

        var devices = new RAWINPUTDEVICE[]
        {
            new()
            {
                usUsagePage = HID_USAGE_PAGE_GENERIC,
                usUsage = HID_USAGE_GENERIC_MOUSE,
                dwFlags = RIDEV_INPUTSINK,
                hwndTarget = windowHandle
            }
        };

        _isRegistered = RegisterRawInputDevices(devices, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        if (_isRegistered && _hwnd == IntPtr.Zero)
        {
            _hwnd = windowHandle;
            _wndProcDelegate = WindowProc;
            IntPtr fnPtr = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate);
            _prevWndProc = SetWindowLongPtr64(_hwnd, GWLP_WNDPROC, fnPtr);
        }
        return _isRegistered;
    }

    private IntPtr WindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_INPUT && _captureEnabled)
        {
            ProcessWindowMessage(msg, lParam);
        }
        return _prevWndProc != IntPtr.Zero
            ? CallWindowProc(_prevWndProc, hWnd, msg, wParam, lParam)
            : IntPtr.Zero;
    }

    public unsafe bool ProcessWindowMessage(uint msg, IntPtr lParam)
    {
        if (msg != WM_INPUT) return false;

        uint size = 0;
        uint headerSize = (uint)Marshal.SizeOf<RAWINPUTHEADER>();
        GetRawInputData(lParam, RID_INPUT, IntPtr.Zero, ref size, headerSize);
        if (size == 0 || size > 1024) return false;

        byte* buffer = stackalloc byte[(int)size];
        if (GetRawInputData(lParam, RID_INPUT, (IntPtr)buffer, ref size, headerSize) != size)
            return false;

        RAWINPUT* raw = (RAWINPUT*)buffer;
        if (raw->header.dwType == RIM_TYPEMOUSE)
        {
            bool isHardwareDevice = raw->header.hDevice != IntPtr.Zero;
            int dx = raw->mouse.lLastX;
            int dy = raw->mouse.lLastY;
            if (dx != 0 || dy != 0)
            {
                if (isHardwareDevice)
                    Interlocked.Increment(ref _hardwareMoveEvents);
                else
                    Interlocked.Increment(ref _injectedMoveEvents);
            }

            Interlocked.Add(ref _accumulatedDeltaX, dx);
            Interlocked.Add(ref _accumulatedDeltaY, dy);

            ushort flags = raw->mouse.usButtonFlags;
            if ((flags & RI_MOUSE_LEFT_BUTTON_DOWN) != 0)
            {
                _leftButtonDown = true;
                _leftJustPressed = true;
                if (isHardwareDevice)
                    Interlocked.Increment(ref _hardwareLeftClicks);
                else
                    Interlocked.Increment(ref _injectedLeftClicks);
            }
            if ((flags & RI_MOUSE_LEFT_BUTTON_UP) != 0)
            {
                _leftButtonDown = false;
            }
            if ((flags & RI_MOUSE_RIGHT_BUTTON_DOWN) != 0)
            {
                _rightButtonDown = true;
                _rightJustPressed = true;
            }
            if ((flags & RI_MOUSE_RIGHT_BUTTON_UP) != 0)
            {
                _rightButtonDown = false;
            }
            if ((flags & RI_MOUSE_BUTTON_4_DOWN) != 0)
            {
                _xButton1Down = true;
                _xButton1JustPressed = true;
            }
            if ((flags & RI_MOUSE_BUTTON_4_UP) != 0)
            {
                _xButton1Down = false;
            }
            if ((flags & RI_MOUSE_BUTTON_5_DOWN) != 0)
            {
                _xButton2Down = true;
                _xButton2JustPressed = true;
            }
            if ((flags & RI_MOUSE_BUTTON_5_UP) != 0)
            {
                _xButton2Down = false;
            }
        }
        return true;
    }

    public readonly record struct DetailedMouseState(
        int DeltaX,
        int DeltaY,
        bool LeftDown,
        bool LeftJustPressed,
        bool RightDown,
        bool RightJustPressed,
        bool XButton1Down,
        bool XButton1JustPressed,
        bool XButton2Down,
        bool XButton2JustPressed);

    public DetailedMouseState ConsumeDetailedFrameState()
    {
        int dx = Interlocked.Exchange(ref _accumulatedDeltaX, 0);
        int dy = Interlocked.Exchange(ref _accumulatedDeltaY, 0);

        bool leftJust = _leftJustPressed;
        bool rightJust = _rightJustPressed;
        bool xb1Just = _xButton1JustPressed;
        bool xb2Just = _xButton2JustPressed;

        _leftJustPressed = false;
        _rightJustPressed = false;
        _xButton1JustPressed = false;
        _xButton2JustPressed = false;

        return new DetailedMouseState(
            dx,
            dy,
            _leftButtonDown,
            leftJust,
            _rightButtonDown,
            rightJust,
            _xButton1Down,
            xb1Just,
            _xButton2Down,
            xb2Just);
    }

    public (int DeltaX, int DeltaY, bool LeftDown, bool LeftJustPressed, bool RightDown) ConsumeFrameState()
    {
        var s = ConsumeDetailedFrameState();
        return (s.DeltaX, s.DeltaY, s.LeftDown, s.LeftJustPressed, s.RightDown);
    }

    public readonly record struct InputAuthenticitySnapshot(
        long HardwareMoveEvents,
        long InjectedMoveEvents,
        long HardwareLeftClicks,
        long InjectedLeftClicks);

    public InputAuthenticitySnapshot GetInputAuthenticitySnapshot() => new(
        Interlocked.Read(ref _hardwareMoveEvents),
        Interlocked.Read(ref _injectedMoveEvents),
        Interlocked.Read(ref _hardwareLeftClicks),
        Interlocked.Read(ref _injectedLeftClicks));

    public void Reset()
    {
        Interlocked.Exchange(ref _accumulatedDeltaX, 0);
        Interlocked.Exchange(ref _accumulatedDeltaY, 0);
        Interlocked.Exchange(ref _hardwareMoveEvents, 0);
        Interlocked.Exchange(ref _injectedMoveEvents, 0);
        Interlocked.Exchange(ref _hardwareLeftClicks, 0);
        Interlocked.Exchange(ref _injectedLeftClicks, 0);
        _leftButtonDown = false;
        _leftJustPressed = false;
        _rightButtonDown = false;
        _rightJustPressed = false;
        _xButton1Down = false;
        _xButton1JustPressed = false;
        _xButton2Down = false;
        _xButton2JustPressed = false;
    }

    public void Dispose()
    {
        if (OperatingSystem.IsWindows() && _hwnd != IntPtr.Zero && _prevWndProc != IntPtr.Zero)
        {
            try { SetWindowLongPtr64(_hwnd, GWLP_WNDPROC, _prevWndProc); } catch { }
            _prevWndProc = IntPtr.Zero;
            _hwnd = IntPtr.Zero;
        }
        _wndProcDelegate = null;
        Reset();
    }
}

public static class MouseSensitivityConverter
{
    public const double StandardYawDegreesPerCount = 0.022;

    public static double ComputeCmPer360(double sensitivity, int dpi, double yawPerCount = StandardYawDegreesPerCount)
    {
        if (sensitivity <= 0 || dpi <= 0 || yawPerCount <= 0) return 0;
        double countsFor360 = 360.0 / (sensitivity * yawPerCount);
        double inches = countsFor360 / dpi;
        return Math.Round(inches * 2.54, 2);
    }

    public static double DeltaToRadians(int rawDelta, double sensitivity, double yawPerCount = StandardYawDegreesPerCount)
    {
        double degrees = rawDelta * sensitivity * yawPerCount;
        return degrees * (Math.PI / 180.0);
    }
}
