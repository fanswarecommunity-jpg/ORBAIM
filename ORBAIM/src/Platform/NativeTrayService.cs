using System.Runtime.InteropServices;

namespace ORBAIM.Platform;

/// <summary>
/// Pure Win32 Shell_NotifyIconW system tray host running on a dedicated STA message-loop thread.
/// Avoids WinForms/WPF dependencies while providing crisp orbaim.ico notification-area integration,
/// left-click window restore, right-click native Win32 popup menu, and Explorer-restart recovery.
/// </summary>
public sealed class NativeTrayService : IDisposable
{
    private const uint WM_NULL = 0x0000;
    private const uint WM_DESTROY = 0x0002;
    private const uint WM_CLOSE = 0x0010;
    private const uint WM_CONTEXTMENU = 0x007B;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_LBUTTONDBLCLK = 0x0203;
    private const uint WM_RBUTTONUP = 0x0205;
    private const uint WM_APP = 0x8000;
    private const uint WM_TRAY_CALLBACK = WM_APP + 10;
    private const uint WM_SYNC_STATE = WM_APP + 11;
    private const uint WM_SHOW_BALLOON = WM_APP + 12;

    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_MODIFY = 0x00000001;
    private const uint NIM_DELETE = 0x00000002;
    private const uint NIM_SETVERSION = 0x00000004;
    private const uint NOTIFYICON_VERSION_4 = 4;

    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;
    private const uint NIF_INFO = 0x00000010;

    private const uint NIIF_INFO = 0x00000001;

    private const uint MF_STRING = 0x00000000;
    private const uint MF_SEPARATOR = 0x00000800;
    private const uint MF_CHECKED = 0x00000008;
    private const uint MF_UNCHECKED = 0x00000000;

    private const uint TPM_LEFTALIGN = 0x0000;
    private const uint TPM_RIGHTBUTTON = 0x0002;
    private const uint TPM_NONOTIFY = 0x0080;
    private const uint TPM_RETURNCMD = 0x0100;

    private const uint TRAY_ICON_ID = 0x4F52; // "OR"
    private const uint MENU_CMD_OPEN = 1001;
    private const uint MENU_CMD_SHOW_HIDE = 1002;
    private const uint MENU_CMD_TOGGLE_OVERLAY = 1003;
    private const uint MENU_CMD_SETTINGS = 1004;
    private const uint MENU_CMD_EXIT = 1005;

    private const uint ASFW_ANY = 0xFFFFFFFF;

    private readonly object _sync = new();
    private readonly ManualResetEventSlim _ready = new(false);

    private Thread? _thread;
    private IntPtr _hwnd;
    private IntPtr _hIcon;
    private uint _wmTaskbarCreated;
    private bool _iconAdded;
    private bool _disposed;
    private WndProcDelegate? _wndProcDelegate;

    private bool _windowVisible = true;
    private bool _overlayEnabled = true;
    private string _tooltip = "ORBAIM — Aim Trainer & Crosshair Overlay";
    private string _pendingBalloonTitle = string.Empty;
    private string _pendingBalloonBody = string.Empty;

    public event Action? OpenRequested;
    public event Action? ShowHideRequested;
    public event Action? ToggleOverlayRequested;
    public event Action? SettingsRequested;
    public event Action? ExitRequested;

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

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
    private struct POINT
    {
        public int X;
        public int Y;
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

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        uint dwExStyle,
        string lpClassName,
        string lpWindowName,
        uint dwStyle,
        int X,
        int Y,
        int nWidth,
        int nHeight,
        IntPtr hWndParent,
        IntPtr hMenu,
        IntPtr hInstance,
        IntPtr lpParam);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DispatchMessageW(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int nExitCode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PostMessageW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string lpNewItem);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr hmenu, uint fuFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint dwProcessId);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    public void Start(IntPtr hIcon)
    {
        if (!OperatingSystem.IsWindows() || _thread is not null)
            return;

        _hIcon = hIcon;
        _thread = new Thread(RunMessageLoop)
        {
            IsBackground = true,
            Name = "ORBAIM.NativeTray"
        };
        if (OperatingSystem.IsWindows())
            _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(2));
    }

    public void UpdateState(bool windowVisible, bool overlayEnabled)
    {
        lock (_sync)
        {
            _windowVisible = windowVisible;
            _overlayEnabled = overlayEnabled;
            _tooltip = overlayEnabled
                ? "ORBAIM — Aim Trainer & Overlay (Active)"
                : "ORBAIM — Aim Trainer & Overlay (Paused)";
        }

        if (_hwnd != IntPtr.Zero && !_disposed)
            PostMessageW(_hwnd, WM_SYNC_STATE, IntPtr.Zero, IntPtr.Zero);
    }

    public void ShowBalloon(string title, string body)
    {
        if (!OperatingSystem.IsWindows() || _hwnd == IntPtr.Zero || _disposed)
            return;

        lock (_sync)
        {
            _pendingBalloonTitle = title;
            _pendingBalloonBody = body;
        }
        PostMessageW(_hwnd, WM_SHOW_BALLOON, IntPtr.Zero, IntPtr.Zero);
    }

    private void RunMessageLoop()
    {
        try
        {
            string className = $"ORBAIM_Tray_{Environment.ProcessId}";
            IntPtr hInstance = GetModuleHandleW(null);
            _wmTaskbarCreated = RegisterWindowMessageW("TaskbarCreated");

            _wndProcDelegate = WndProc;
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
                hInstance = hInstance,
                lpszClassName = className
            };
            RegisterClassExW(ref wc);

            _hwnd = CreateWindowExW(
                0,
                className,
                "ORBAIM Tray Host",
                0,
                0, 0, 0, 0,
                IntPtr.Zero,
                IntPtr.Zero,
                hInstance,
                IntPtr.Zero);

            if (_hwnd != IntPtr.Zero)
            {
                AddOrUpdateTrayIcon(addNew: true);
            }
        }
        finally
        {
            _ready.Set();
        }

        while (GetMessageW(out MSG msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessageW(ref msg);
        }

        RemoveTrayIcon();
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (_wmTaskbarCreated != 0 && msg == _wmTaskbarCreated)
        {
            AddOrUpdateTrayIcon(addNew: true);
            return IntPtr.Zero;
        }

        switch (msg)
        {
            case WM_TRAY_CALLBACK:
            {
                uint mouseEvent = unchecked((uint)(lParam.ToInt64() & 0xFFFF));
                if (mouseEvent is WM_LBUTTONUP or WM_LBUTTONDBLCLK)
                {
                    AllowSetForegroundWindow(ASFW_ANY);
                    OpenRequested?.Invoke();
                }
                else if (mouseEvent is WM_RBUTTONUP or WM_CONTEXTMENU)
                {
                    ShowContextMenu(hWnd);
                }
                return IntPtr.Zero;
            }

            case WM_SYNC_STATE:
                AddOrUpdateTrayIcon(addNew: !_iconAdded);
                return IntPtr.Zero;

            case WM_SHOW_BALLOON:
                EmitBalloonNotification();
                return IntPtr.Zero;

            case WM_CLOSE:
                RemoveTrayIcon();
                DestroyWindow(hWnd);
                return IntPtr.Zero;

            case WM_DESTROY:
                RemoveTrayIcon();
                PostQuitMessage(0);
                return IntPtr.Zero;
        }

        return DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void AddOrUpdateTrayIcon(bool addNew)
    {
        if (_hwnd == IntPtr.Zero || _disposed)
            return;

        string tip;
        lock (_sync)
            tip = _tooltip;

        if (tip.Length > 127)
            tip = tip[..127];

        var nid = CreateBaseIconData(tip);
        nid.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;

        if (addNew)
        {
            if (_iconAdded)
                Shell_NotifyIconW(NIM_DELETE, ref nid);
            _iconAdded = Shell_NotifyIconW(NIM_ADD, ref nid);
            if (_iconAdded)
            {
                nid.uTimeoutOrVersion = NOTIFYICON_VERSION_4;
                Shell_NotifyIconW(NIM_SETVERSION, ref nid);
            }
        }
        else
        {
            Shell_NotifyIconW(NIM_MODIFY, ref nid);
        }
    }

    private void EmitBalloonNotification()
    {
        if (_hwnd == IntPtr.Zero || _disposed || !_iconAdded)
            return;

        string tip;
        string title;
        string body;
        lock (_sync)
        {
            tip = _tooltip;
            title = _pendingBalloonTitle;
            body = _pendingBalloonBody;
        }

        var nid = CreateBaseIconData(tip);
        nid.uFlags = NIF_INFO;
        nid.szInfoTitle = title.Length > 63 ? title[..63] : title;
        nid.szInfo = body.Length > 255 ? body[..255] : body;
        nid.dwInfoFlags = NIIF_INFO;
        Shell_NotifyIconW(NIM_MODIFY, ref nid);
    }

    private void RemoveTrayIcon()
    {
        if (_hwnd == IntPtr.Zero || !_iconAdded)
            return;

        var nid = CreateBaseIconData(string.Empty);
        Shell_NotifyIconW(NIM_DELETE, ref nid);
        _iconAdded = false;
    }

    private NOTIFYICONDATAW CreateBaseIconData(string tip)
    {
        return new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = TRAY_ICON_ID,
            uCallbackMessage = WM_TRAY_CALLBACK,
            hIcon = _hIcon,
            szTip = tip.Length > 127 ? tip[..127] : tip,
            szInfo = string.Empty,
            szInfoTitle = string.Empty
        };
    }

    private void ShowContextMenu(IntPtr hWnd)
    {
        bool windowVisible;
        bool overlayEnabled;
        lock (_sync)
        {
            windowVisible = _windowVisible;
            overlayEnabled = _overlayEnabled;
        }

        IntPtr hMenu = CreatePopupMenu();
        if (hMenu == IntPtr.Zero)
            return;

        try
        {
            AppendMenuW(hMenu, MF_STRING, new UIntPtr(MENU_CMD_OPEN), "Open ORBAIM");
            AppendMenuW(hMenu, MF_STRING, new UIntPtr(MENU_CMD_SHOW_HIDE), windowVisible ? "Hide Window to Tray" : "Show Window");
            AppendMenuW(hMenu, MF_SEPARATOR, UIntPtr.Zero, string.Empty);

            uint ovFlags = MF_STRING | (overlayEnabled ? MF_CHECKED : MF_UNCHECKED);
            AppendMenuW(hMenu, ovFlags, new UIntPtr(MENU_CMD_TOGGLE_OVERLAY),
                overlayEnabled ? "Disable Crosshair Overlay" : "Enable Crosshair Overlay");
            AppendMenuW(hMenu, MF_STRING, new UIntPtr(MENU_CMD_SETTINGS), "Settings");
            AppendMenuW(hMenu, MF_SEPARATOR, UIntPtr.Zero, string.Empty);
            AppendMenuW(hMenu, MF_STRING, new UIntPtr(MENU_CMD_EXIT), "Exit");

            GetCursorPos(out POINT pt);
            SetForegroundWindow(hWnd);

            uint cmd = TrackPopupMenuEx(
                hMenu,
                TPM_LEFTALIGN | TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_NONOTIFY,
                pt.X,
                pt.Y,
                hWnd,
                IntPtr.Zero);

            PostMessageW(hWnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);

            if (cmd != 0)
            {
                AllowSetForegroundWindow(ASFW_ANY);
                switch (cmd)
                {
                    case MENU_CMD_OPEN:
                        OpenRequested?.Invoke();
                        break;
                    case MENU_CMD_SHOW_HIDE:
                        ShowHideRequested?.Invoke();
                        break;
                    case MENU_CMD_TOGGLE_OVERLAY:
                        ToggleOverlayRequested?.Invoke();
                        break;
                    case MENU_CMD_SETTINGS:
                        SettingsRequested?.Invoke();
                        break;
                    case MENU_CMD_EXIT:
                        ExitRequested?.Invoke();
                        break;
                }
            }
        }
        finally
        {
            DestroyMenu(hMenu);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (_hwnd != IntPtr.Zero)
        {
            PostMessageW(_hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }

        if (_thread is not null && _thread.IsAlive)
        {
            _thread.Join(TimeSpan.FromMilliseconds(800));
        }

        _ready.Dispose();
        _wndProcDelegate = null;
    }
}
