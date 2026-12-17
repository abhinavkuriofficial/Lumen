using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Lumen.Spot;

/// <summary>
/// The last 25 pieces of text you copied, kept in memory only (never saved to disk, gone when
/// Lumen closes). Windows tells us when the clipboard changes; we never poll it.
/// Text that password managers mark as private is skipped.
/// </summary>
internal sealed class ClipboardHistory : IDisposable
{
    private const int Max = 25;
    private const int MaxLength = 20_000;
    private const int WM_CLIPBOARDUPDATE = 0x031D;

    private readonly List<string> _items = new();
    private readonly HwndSource _listener;
    private static readonly uint PrivateFormat = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private static readonly uint CloudExcludeFormat = RegisterClipboardFormat("CanIncludeInClipboardHistory");

    public IReadOnlyList<string> Items => _items;

    /// <summary>Set while Spot itself puts text on the clipboard, so it does not echo back in.</summary>
    public bool Pause { get; set; }

    public ClipboardHistory(HwndSource listener)
    {
        _listener = listener;
        _listener.AddHook(Hook);
        AddClipboardFormatListener(_listener.Handle);
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_CLIPBOARDUPDATE && !Pause) Capture();
        return IntPtr.Zero;
    }

    private void Capture()
    {
        try
        {
            // Password managers set these formats to say "do not keep this".
            if (IsClipboardFormatAvailable(PrivateFormat)) return;
            if (IsClipboardFormatAvailable(CloudExcludeFormat) &&
                Clipboard.GetData("CanIncludeInClipboardHistory") is System.IO.MemoryStream flag &&
                flag.Length >= 4 && BitConverter.ToInt32(flag.ToArray(), 0) == 0) return;
            if (!Clipboard.ContainsText()) return;
            var text = Clipboard.GetText();
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength) return;

            _items.Remove(text);
            _items.Insert(0, text);
            if (_items.Count > Max) _items.RemoveAt(_items.Count - 1);
        }
        catch
        {
            // Another app is holding the clipboard: skip this one.
        }
    }

    public void Clear() => _items.Clear();

    public void Dispose()
    {
        RemoveClipboardFormatListener(_listener.Handle);
        _listener.RemoveHook(Hook);
        _items.Clear();
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
}
