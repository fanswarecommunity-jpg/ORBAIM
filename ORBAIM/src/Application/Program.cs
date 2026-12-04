using System.Runtime.InteropServices;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using ORBAIM.Storage;
using ORBAIM.UI;

namespace ORBAIM.Application;

public static class Program
{
    private static readonly IntPtr DpiAwarenessContextPerMonitorAwareV2 = new(-4);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [STAThread]
    public static void Main(string[] args)
    {
        if (OperatingSystem.IsWindows())
        {
            try { SetProcessDpiAwarenessContext(DpiAwarenessContextPerMonitorAwareV2); } catch { }
        }

        string appData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ORBAIM");
        string dbPath = Path.Combine(appData, "orbaim.db");

        using var db = new SqliteRepository(dbPath);
        var saved = db.LoadSettings();

        var gwSettings = GameWindowSettings.Default;
        var nwSettings = new NativeWindowSettings
        {
            ClientSize = new Vector2i(1440, 900),
            MinimumClientSize = new Vector2i(1200, 720),
            Title = "ORBAIM — Aim Trainer & Configuration Intelligence",
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core,
            Flags = ContextFlags.ForwardCompatible
        };

        using var window = new OrbaimWindow(gwSettings, nwSettings, db);
        window.VSync = saved.VSync ? VSyncMode.On : VSyncMode.Off;
        window.Run();
    }
}
