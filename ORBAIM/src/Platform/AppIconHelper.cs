using System.Reflection;
using System.Runtime.InteropServices;
using OpenTK.Windowing.Common.Input;

namespace ORBAIM.Platform;

/// <summary>
/// Loads multi-resolution ORBAIM icons from embedded assembly resources (with disk fallback)
/// and applies both OpenTK/GLFW WindowIcon and Win32 WM_SETICON / GCLP_HICON handles so the
/// Windows taskbar, Alt+Tab switcher, and window header always display the custom ORBAIM icon,
/// even in PublishSingleFile Borderless Windowed builds.
/// </summary>
public sealed class AppIconHelper : IDisposable
{
    private const uint WM_SETICON = 0x0080;
    private const int ICON_SMALL = 0;
    private const int ICON_BIG = 1;
    private const int GCLP_HICON = -14;
    private const int GCLP_HICONSM = -34;
    private const uint ICON_RESOURCE_FORMAT = 0x00030000;

    private IntPtr _hIconSmall;
    private IntPtr _hIconBig;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateIconFromResourceEx(
        byte[] pbIconBits,
        uint cbIconBits,
        bool fIcon,
        uint dwVersion,
        int cxDesired,
        int cyDesired,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "SetClassLongPtrW", SetLastError = true)]
    private static extern IntPtr SetClassLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    public WindowIcon? LoadWindowIcon()
    {
        try
        {
            byte[]? icoBytes = LoadResourceBytes("ORBAIM.Resources.orbaim.ico", Path.Combine("Resources", "orbaim.ico"));
            if (icoBytes is not null)
            {
                var images = ExtractRgbaImagesFromIco(icoBytes);
                if (images.Count > 0)
                    return new WindowIcon(images.ToArray());
            }

            byte[]? rawData = LoadResourceBytes("ORBAIM.Resources.orbaim_icon.rgba", Path.Combine("Resources", "orbaim_icon.rgba"));
            if (rawData is not null && rawData.Length >= 8)
            {
                int w = BitConverter.ToInt32(rawData, 0);
                int h = BitConverter.ToInt32(rawData, 4);
                if (w > 0 && h > 0 && rawData.Length >= 8 + w * h * 4)
                {
                    byte[] rgba = new byte[w * h * 4];
                    System.Buffer.BlockCopy(rawData, 8, rgba, 0, rgba.Length);
                    return new WindowIcon(new Image(w, h, rgba));
                }
            }
        }
        catch
        {
            // Keep default if icon resource is unavailable
        }
        return null;
    }

    public void ApplyToWin32Window(IntPtr hwnd)
    {
        if (!OperatingSystem.IsWindows() || hwnd == IntPtr.Zero)
            return;

        try
        {
            EnsureWin32IconsCreated();

            if (_hIconBig != IntPtr.Zero)
            {
                SendMessageW(hwnd, WM_SETICON, new IntPtr(ICON_BIG), _hIconBig);
                SetClassLongPtr64(hwnd, GCLP_HICON, _hIconBig);
            }

            if (_hIconSmall != IntPtr.Zero)
            {
                SendMessageW(hwnd, WM_SETICON, new IntPtr(ICON_SMALL), _hIconSmall);
                SetClassLongPtr64(hwnd, GCLP_HICONSM, _hIconSmall);
            }
        }
        catch
        {
            // Non-fatal if OS rejects handle update
        }
    }

    public IntPtr GetTrayIconHandle()
    {
        if (!OperatingSystem.IsWindows())
            return IntPtr.Zero;

        try
        {
            EnsureWin32IconsCreated();
            return _hIconSmall != IntPtr.Zero ? _hIconSmall : _hIconBig;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private void EnsureWin32IconsCreated()
    {
        if (_hIconBig != IntPtr.Zero && _hIconSmall != IntPtr.Zero)
            return;

        byte[]? icoBytes = LoadResourceBytes("ORBAIM.Resources.orbaim.ico", Path.Combine("Resources", "orbaim.ico"));
        if (icoBytes is null || icoBytes.Length < 22)
            return;

        ushort count = BitConverter.ToUInt16(icoBytes, 4);
        byte[]? smallBits = null;
        byte[]? bigBits = null;
        int bestBigSize = 0;

        for (int i = 0; i < count; i++)
        {
            int off = 6 + i * 16;
            if (off + 16 > icoBytes.Length) break;

            int w = icoBytes[off] == 0 ? 256 : icoBytes[off];
            int bytesInRes = BitConverter.ToInt32(icoBytes, off + 8);
            int imgOffset = BitConverter.ToInt32(icoBytes, off + 12);
            if (bytesInRes <= 0 || imgOffset < 0 || imgOffset + bytesInRes > icoBytes.Length)
                continue;

            if (w == 16 && smallBits is null)
            {
                smallBits = new byte[bytesInRes];
                System.Buffer.BlockCopy(icoBytes, imgOffset, smallBits, 0, bytesInRes);
            }

            if (w <= 64 && w >= bestBigSize)
            {
                bestBigSize = w;
                bigBits = new byte[bytesInRes];
                System.Buffer.BlockCopy(icoBytes, imgOffset, bigBits, 0, bytesInRes);
            }
        }

        if (_hIconSmall == IntPtr.Zero && smallBits is not null)
        {
            _hIconSmall = CreateIconFromResourceEx(smallBits, (uint)smallBits.Length, true, ICON_RESOURCE_FORMAT, 16, 16, 0);
        }

        if (_hIconBig == IntPtr.Zero && bigBits is not null)
        {
            int target = bestBigSize > 0 ? bestBigSize : 48;
            _hIconBig = CreateIconFromResourceEx(bigBits, (uint)bigBits.Length, true, ICON_RESOURCE_FORMAT, target, target, 0);
        }
    }

    private static List<Image> ExtractRgbaImagesFromIco(byte[] icoBytes)
    {
        var images = new List<Image>();
        if (icoBytes.Length < 6) return images;

        ushort count = BitConverter.ToUInt16(icoBytes, 4);
        for (int i = 0; i < count; i++)
        {
            int off = 6 + i * 16;
            if (off + 16 > icoBytes.Length) break;

            int w = icoBytes[off] == 0 ? 256 : icoBytes[off];
            int h = icoBytes[off + 1] == 0 ? 256 : icoBytes[off + 1];
            int bytesInRes = BitConverter.ToInt32(icoBytes, off + 8);
            int imgOffset = BitConverter.ToInt32(icoBytes, off + 12);
            if (w >= 256 || bytesInRes < 40 || imgOffset + bytesInRes > icoBytes.Length)
                continue;

            int headerSize = BitConverter.ToInt32(icoBytes, imgOffset);
            int bmpW = BitConverter.ToInt32(icoBytes, imgOffset + 4);
            ushort bpp = BitConverter.ToUInt16(icoBytes, imgOffset + 14);
            if (headerSize != 40 || bpp != 32 || bmpW != w)
                continue;

            int pixelOffset = imgOffset + 40;
            int pixelBytes = w * h * 4;
            if (pixelOffset + pixelBytes > imgOffset + bytesInRes)
                continue;

            byte[] rgba = new byte[pixelBytes];
            for (int yTop = 0; yTop < h; yTop++)
            {
                int yBottom = h - 1 - yTop;
                int srcRow = pixelOffset + yBottom * w * 4;
                int dstRow = yTop * w * 4;
                for (int x = 0; x < w; x++)
                {
                    int s = srcRow + x * 4;
                    int d = dstRow + x * 4;
                    rgba[d + 0] = icoBytes[s + 2]; // R
                    rgba[d + 1] = icoBytes[s + 1]; // G
                    rgba[d + 2] = icoBytes[s + 0]; // B
                    rgba[d + 3] = icoBytes[s + 3]; // A
                }
            }

            images.Add(new Image(w, h, rgba));
        }

        return images;
    }

    private static byte[]? LoadResourceBytes(string resourceName, string relativeDiskFallback)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(resourceName);
        if (stream is not null)
        {
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }

        string diskPath = Path.Combine(AppContext.BaseDirectory, relativeDiskFallback);
        if (File.Exists(diskPath))
            return File.ReadAllBytes(diskPath);

        return null;
    }

    public void Dispose()
    {
        if (_hIconSmall != IntPtr.Zero)
        {
            DestroyIcon(_hIconSmall);
            _hIconSmall = IntPtr.Zero;
        }
        if (_hIconBig != IntPtr.Zero)
        {
            DestroyIcon(_hIconBig);
            _hIconBig = IntPtr.Zero;
        }
    }
}
