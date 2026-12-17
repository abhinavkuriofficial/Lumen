using System.Runtime.InteropServices;
using System.Windows.Interop;
using Lumen.Core.Modules;

namespace Lumen.Spot;

/// <summary>
/// Lumen.Spot: press Alt+Space (or the key you pick) to search apps, files, quick math and,
/// if turned on, what you copied. Event-driven: a Windows hotkey wakes it up; nothing runs in between.
/// The search window itself is only built the first time it is opened.
/// </summary>
public sealed class SpotModule : ILumenModule
{
    private const int WM_HOTKEY = 0x0312;
    private const int HotkeyId = 0x4C53; // "LS"

    private SpotSettings? _settings;
    private HwndSource? _messages;
    private SpotWindow? _window;
    private ClipboardHistory? _clips;

    public string Id => "spot";
    public string DisplayName => "Spot";
    public string Description => "Alt+Space launcher for apps, files and quick math.";
    public bool IsLoaded { get; private set; }

    public static Action<Exception>? OnError { get; set; }

    public SpotSettings Settings => _settings ??= SpotSettings.Load();

    /// <summary>False when another app already uses the chosen key (the settings page says so).</summary>
    public bool HotkeyWorks { get; private set; }

    public void Load()
    {
        if (IsLoaded) return;
        IsLoaded = true;
        // An invisible message-only window receives the hotkey and clipboard notices.
        _messages = new HwndSource(new HwndSourceParameters("Lumen Spot messages") { ParentWindow = new IntPtr(-3), Width = 0, Height = 0, WindowStyle = 0 });
        _messages.AddHook(Hook);
        RegisterKey();
        if (Settings.ClipboardHistory) _clips = new ClipboardHistory(_messages);
    }

    public void Unload()
    {
        if (_messages is not null)
        {
            UnregisterHotKey(_messages.Handle, HotkeyId);
            _messages.RemoveHook(Hook);
        }
        _clips?.Dispose();
        _clips = null;
        _window?.Close();
        _window = null;
        _messages?.Dispose();
        _messages = null;
        IsLoaded = false;
    }

    /// <summary>Save and use new settings (hotkey, clipboard history on or off).</summary>
    public void ApplySettings()
    {
        Settings.Save();
        if (!IsLoaded || _messages is null) return;
        RegisterKey();

        bool wantClips = Settings.ClipboardHistory;
        if (wantClips && _clips is null) _clips = new ClipboardHistory(_messages);
        else if (!wantClips && _clips is not null) { _clips.Dispose(); _clips = null; }

        // The window keeps a reference to the clipboard list, so build it fresh next time.
        _window?.Close();
        _window = null;
    }

    /// <summary>Open Spot (also used by the settings page "Try it" button).</summary>
    public void Open()
    {
        try
        {
            _window ??= new SpotWindow(Settings, _clips);
            if (_window.IsVisible) _window.HideSpot();
            else _window.ShowSpot();
        }
        catch (Exception ex)
        {
            OnError?.Invoke(ex);
        }
    }

    public void ClearClipboardHistory() => _clips?.Clear();

    private void RegisterKey()
    {
        if (_messages is null) return;
        UnregisterHotKey(_messages.Handle, HotkeyId);
        var (mods, key) = Settings.Hotkey switch
        {
            SpotHotkey.CtrlSpace => (MOD_CONTROL, VK_SPACE),
            SpotHotkey.AltShiftSpace => (MOD_ALT | MOD_SHIFT, VK_SPACE),
            _ => (MOD_ALT, VK_SPACE),
        };
        HotkeyWorks = RegisterHotKey(_messages.Handle, HotkeyId, mods | MOD_NOREPEAT, key);
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Open();
        }
        return IntPtr.Zero;
    }

    private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000, VK_SPACE = 0x20;
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
