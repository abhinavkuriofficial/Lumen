using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Lumen.Dock;

/// <summary>
/// Reads which .exe a shortcut (.lnk) opens, using Windows' own shortcut reader.
/// Used so a minimizing window can find its own icon in the dock.
/// Nothing is run or changed; the shortcut is only read.
/// </summary>
internal static class ShortcutTarget
{
    /// <summary>The .exe path a dock item stands for, or null when it cannot be read.</summary>
    public static string? Resolve(string path)
    {
        if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return path;
        try
        {
            var link = (IShellLinkW)new ShellLink();
            ((IPersistFile)link).Load(path, 0); // 0 = read only
            var target = new StringBuilder(520);
            link.GetPath(target, target.Capacity, IntPtr.Zero, 0);
            Marshal.FinalReleaseComObject(link);
            var result = target.ToString();
            return result.Length > 0 && File.Exists(result) ? result : null;
        }
        catch (Exception)
        {
            return null; // broken shortcut: that app just won't have a target
        }
    }

    // ---------------- COM ----------------

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int maxPath, IntPtr findData, uint flags);
        // The other IShellLinkW methods are not needed and are left out on purpose.
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid classId);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string fileName, uint mode);
    }
}
