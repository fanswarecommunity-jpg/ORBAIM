using System.Runtime.InteropServices;

namespace ORBAIM.Platform;

/// <summary>
/// Pure Win32 comdlg32.dll native Open / Save file dialogs without pulling WinForms or WPF.
/// </summary>
public static class NativeFileDialogs
{
    private const int OFN_FILEMUSTEXIST = 0x00001000;
    private const int OFN_PATHMUSTEXIST = 0x00000800;
    private const int OFN_NOCHANGEDIR = 0x00000008;
    private const int OFN_OVERWRITEPROMPT = 0x00000002;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OPENFILENAME
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public string? lpstrFilter;
        public string? lpstrCustomFilter;
        public int nMaxCustFilter;
        public int nFilterIndex;
        public IntPtr lpstrFile;
        public int nMaxFile;
        public string? lpstrFileTitle;
        public int nMaxFileTitle;
        public string? lpstrInitialDir;
        public string? lpstrTitle;
        public int Flags;
        public short nFileOffset;
        public short nFileExtension;
        public string? lpstrDefExt;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public string? lpTemplateName;
        public IntPtr pvReserved;
        public int dwReserved;
        public int FlagsEx;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetOpenFileName(ref OPENFILENAME ofn);

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetSaveFileName(ref OPENFILENAME ofn);

    public static string? ShowOpenDialog(IntPtr ownerHwnd, string title, string filter = "Config Files (*.txt;*.json;*.cfg;*.ini)\0*.txt;*.json;*.cfg;*.ini\0All Files (*.*)\0*.*\0\0")
    {
        if (!OperatingSystem.IsWindows()) return null;

        const int maxChars = 4096;
        IntPtr buffer = Marshal.AllocHGlobal(maxChars * sizeof(char));
        try
        {
            Marshal.WriteInt16(buffer, 0);
            var ofn = new OPENFILENAME
            {
                lStructSize = Marshal.SizeOf<OPENFILENAME>(),
                hwndOwner = ownerHwnd,
                lpstrFilter = filter,
                lpstrFile = buffer,
                nMaxFile = maxChars,
                lpstrTitle = title,
                Flags = OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_NOCHANGEDIR
            };
            return GetOpenFileName(ref ofn) ? Marshal.PtrToStringUni(buffer) : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public static string? ShowSaveDialog(IntPtr ownerHwnd, string title, string defaultFileName, string defaultExt, string filter = "All Files (*.*)\0*.*\0\0")
    {
        if (!OperatingSystem.IsWindows()) return null;

        const int maxChars = 4096;
        IntPtr buffer = Marshal.AllocHGlobal(maxChars * sizeof(char));
        try
        {
            byte[] chars = System.Text.Encoding.Unicode.GetBytes(defaultFileName + "\0");
            for (int i = 0; i < maxChars * 2; i++) Marshal.WriteByte(buffer, i, 0);
            Marshal.Copy(chars, 0, buffer, Math.Min(chars.Length, maxChars * 2 - 2));

            var ofn = new OPENFILENAME
            {
                lStructSize = Marshal.SizeOf<OPENFILENAME>(),
                hwndOwner = ownerHwnd,
                lpstrFilter = filter,
                lpstrFile = buffer,
                nMaxFile = maxChars,
                lpstrTitle = title,
                lpstrDefExt = defaultExt,
                Flags = OFN_OVERWRITEPROMPT | OFN_NOCHANGEDIR
            };
            return GetSaveFileName(ref ofn) ? Marshal.PtrToStringUni(buffer) : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
