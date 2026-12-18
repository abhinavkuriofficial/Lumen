using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Lumen.Core.Theming;
using Microsoft.Win32;
using Path = System.Windows.Shapes.Path;

namespace Lumen.Bar;

/// <summary>
/// The bar itself: Lumen button and the app in front on the left, search in the middle,
/// network, battery and the clock on the right. Everything updates from Windows events;
/// the only timer is the clock, which wakes once a minute.
/// </summary>
internal sealed class BarWindow : Window
{
    private readonly BarSettings _s;
    private readonly Border _shell = new();
    private readonly TextBlock _appName = new();
    private readonly Border _search = new();
    private readonly TextBlock _searchKey = new();
    private readonly StackPanel _right = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly Path _netIcon = new();
    private readonly StackPanel _battery = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _batteryText = new();
    private readonly Path _batteryIcon = new();
    private readonly TextBlock _clock = new();
    private Border? _netButton, _batteryButton;
    private readonly DispatcherTimer _minute = new();
    private readonly Dictionary<uint, string> _names = new();
    private AppBar? _appBar;
    private IntPtr _hook;
    private WinEventProc? _hookProc; // kept alive so Windows can call it
    private IntPtr _hwnd;

    public Func<string>? SearchKeyText { get; set; }

    public BarWindow(BarSettings settings)
    {
        _s = settings;
        Title = "Lumen Bar";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "Lumen.Font.Ui");
        SetResourceReference(ForegroundProperty, "Lumen.Brush.TextPrimary");

        _shell.BorderThickness = new Thickness(0, 0, 0, 1);
        _shell.SetResourceReference(Border.BorderBrushProperty, "Lumen.Brush.Border");

        var grid = new Grid { Margin = new Thickness(12, 0, 12, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        // Left: Lumen button and the app in front.
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var orb = new Ellipse { Width = 14, Height = 14, VerticalAlignment = VerticalAlignment.Center };
        orb.SetResourceReference(Shape.FillProperty, "Lumen.Brush.AccentGradient");
        var orbButton = new Border { Child = orb, Padding = new Thickness(6, 3, 6, 3), CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Lumen settings" };
        System.Windows.Automation.AutomationProperties.SetName(orbButton, "Lumen settings");
        Hover(orbButton);
        orbButton.MouseLeftButtonUp += (_, _) => BarModule.OpenSettings?.Invoke();
        left.Children.Add(orbButton);
        _appName.FontWeight = FontWeights.SemiBold;
        _appName.VerticalAlignment = VerticalAlignment.Center;
        _appName.Margin = new Thickness(8, 0, 0, 0);
        _appName.TextTrimming = TextTrimming.CharacterEllipsis;
        _appName.MaxWidth = 320;
        left.Children.Add(_appName);
        grid.Children.Add(left);

        // Middle: search (opens Spot).
        var searchRow = new StackPanel { Orientation = Orientation.Horizontal };
        var glass = MakeIcon("M7,2 A5,5 0 1 0 7,12 A5,5 0 1 0 7,2 Z M10.5,10.5 L14,14", 12, "Lumen.Brush.TextSecondary");
        searchRow.Children.Add(glass);
        var searchText = new TextBlock { Text = "Search", Margin = new Thickness(8, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        searchText.SetResourceReference(TextBlock.ForegroundProperty, "Lumen.Brush.TextSecondary");
        searchRow.Children.Add(searchText);
        _searchKey.VerticalAlignment = VerticalAlignment.Center;
        _searchKey.FontSize = 11;
        _searchKey.SetResourceReference(TextBlock.ForegroundProperty, "Lumen.Brush.TextDisabled");
        searchRow.Children.Add(_searchKey);
        _search.Child = searchRow;
        _search.Padding = new Thickness(12, 2, 12, 2);
        _search.CornerRadius = new CornerRadius(10);
        _search.VerticalAlignment = VerticalAlignment.Center;
        _search.Cursor = Cursors.Hand;
        _search.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.SurfaceGlass");
        System.Windows.Automation.AutomationProperties.SetName(_search, "Search");
        _search.MouseLeftButtonUp += (_, _) => BarModule.OpenSearch?.Invoke();
        Grid.SetColumn(_search, 1);
        grid.Children.Add(_search);

        // Right: network, battery, clock.
        _netIcon.Width = 15; _netIcon.Height = 12; _netIcon.Stretch = Stretch.Uniform; _netIcon.StrokeThickness = 1.5;
        _netIcon.StrokeStartLineCap = PenLineCap.Round; _netIcon.StrokeEndLineCap = PenLineCap.Round;
        _netIcon.VerticalAlignment = VerticalAlignment.Center;
        _netIcon.SetResourceReference(Shape.StrokeProperty, "Lumen.Brush.TextPrimary");
        _right.Children.Add(_netButton = Clickable(_netIcon, "Wi-Fi and quick settings", QuickSettings, "ms-settings:network-wifi"));

        _batteryIcon.Width = 20; _batteryIcon.Height = 11; _batteryIcon.Stretch = Stretch.Uniform; _batteryIcon.StrokeThickness = 1.3;
        _batteryIcon.VerticalAlignment = VerticalAlignment.Center;
        _batteryIcon.SetResourceReference(Shape.StrokeProperty, "Lumen.Brush.TextPrimary");
        _battery.Children.Add(_batteryIcon);
        _batteryText.Margin = new Thickness(6, 0, 0, 0);
        _batteryText.VerticalAlignment = VerticalAlignment.Center;
        _battery.Children.Add(_batteryText);
        _right.Children.Add(_batteryButton = Clickable(_battery, "Battery and quick settings", QuickSettings, "ms-settings:batterysaver"));

        _clock.VerticalAlignment = VerticalAlignment.Center;
        _clock.FontWeight = FontWeights.Medium;
        _right.Children.Add(Clickable(_clock, "Calendar and notifications", Notifications, "ms-settings:dateandtime"));
        Grid.SetColumn(_right, 2);
        grid.Children.Add(_right);

        _shell.Child = grid;
        Content = _shell;

        _minute.Tick += (_, _) => Safe(UpdateClock);
        SourceInitialized += (_, _) => Safe(OnSourceInitialized);
        Closed += (_, _) => Safe(OnClosed);
        ThemeEngine.ThemeChanged += OnTheme;
        SystemEvents.TimeChanged += OnTimeChanged;
        SystemEvents.PowerModeChanged += OnPower;
        SystemEvents.DisplaySettingsChanged += OnDisplay;
        NetworkChange.NetworkAvailabilityChanged += OnNetwork;
        ApplyLook();
    }

    // ---------- look and layout ----------

    public void ApplyLook()
    {
        double h = _s.PixelHeight;
        Height = h;
        FontSize = h >= 34 ? 13.5 : 12.5;
        var c = TryFindResource("Lumen.Color.Background") is Color bg ? bg : Color.FromRgb(11, 15, 26);
        c.A = _s.Style == BarStyle.Glass ? (byte)175 : (byte)248;
        var fill = new SolidColorBrush(c);
        fill.Freeze();
        _shell.Background = fill;

        _appName.Visibility = _s.ShowAppName ? Visibility.Visible : Visibility.Collapsed;
        _search.Visibility = _s.ShowSearch && BarModule.SearchAvailable?.Invoke() == true ? Visibility.Visible : Visibility.Collapsed;
        _searchKey.Text = SearchKeyText?.Invoke() ?? "";
        if (_netButton is not null) _netButton.Visibility = _s.ShowNetwork ? Visibility.Visible : Visibility.Collapsed;

        UpdateNetwork();
        UpdateBattery();
        UpdateClock();
        Place();
    }

    /// <summary>Put the bar at the top of the primary screen and (if on) reserve that space.</summary>
    private void Place()
    {
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        if (_hwnd == IntPtr.Zero) return;

        if (_s.ReserveSpace)
        {
            _appBar ??= new AppBar(_hwnd);
            var dpi = VisualTreeHelper.GetDpi(this);
            int widthPx = (int)Math.Round(SystemParameters.PrimaryScreenWidth * dpi.DpiScaleX);
            int heightPx = (int)Math.Round(_s.PixelHeight * dpi.DpiScaleY);
            var rc = _appBar.Reserve(widthPx, heightPx);
            Top = rc.Top / dpi.DpiScaleY;
        }
        else
        {
            _appBar?.Release();
        }
    }

    private void OnSourceInitialized()
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        int ex = GetWindowLong(_hwnd, GWL_EXSTYLE);
        SetWindowLong(_hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);

        _hookProc = OnForeground;
        _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _hookProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        ShowApp(GetForegroundWindow());
        Place();
    }

    private void OnClosed()
    {
        _minute.Stop();
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
        _hook = IntPtr.Zero;
        _appBar?.Release();
        ThemeEngine.ThemeChanged -= OnTheme;
        SystemEvents.TimeChanged -= OnTimeChanged;
        SystemEvents.PowerModeChanged -= OnPower;
        SystemEvents.DisplaySettingsChanged -= OnDisplay;
        NetworkChange.NetworkAvailabilityChanged -= OnNetwork;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Another app bar moved, or the screen changed: take our place again.
        if (_appBar is not null && msg == _appBar.CallbackMessage)
        {
            // (Windows' own "fullscreen app" note is not used: with the taskbar hidden it also fires
            // for ordinary maximized windows. Lumen's FullscreenWatcher tells them apart.)
            if (wParam.ToInt32() == 1 /* ABN_POSCHANGED */) Dispatcher.BeginInvoke(() => Safe(Place));
        }
        return IntPtr.Zero;
    }

    private bool _fullscreen;

    /// <summary>A game or video went fullscreen (true) or closed (false): step aside, come back after.</summary>
    public void SetFullscreen(bool on)
    {
        if (on == _fullscreen) return;
        _fullscreen = on;
        Opacity = on ? 0 : 1;
        IsHitTestVisible = !on;
        if (_hwnd != IntPtr.Zero)
            SetWindowPos(_hwnd, on ? HWND_BOTTOM : HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    // ---------- events from Windows ----------

    private void OnTheme(ThemeDefinition _) => Dispatcher.BeginInvoke(() => Safe(ApplyLook));
    private void OnTimeChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => Safe(UpdateClock));
    private void OnPower(object? sender, PowerModeChangedEventArgs e) => Dispatcher.BeginInvoke(() => Safe(UpdateBattery));
    private void OnDisplay(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => Safe(Place));
    private void OnNetwork(object? sender, NetworkAvailabilityEventArgs e) => Dispatcher.BeginInvoke(() => Safe(UpdateNetwork));

    private void OnForeground(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time) => Safe(() => ShowApp(hwnd));

    // ---------- what the bar shows ----------

    private void ShowApp(IntPtr hwnd)
    {
        if (!_s.ShowAppName) return;
        if (hwnd == IntPtr.Zero) return;
        var cls = new StringBuilder(64);
        GetClassName(hwnd, cls, cls.Capacity);
        var c = cls.ToString();
        if (c is "Progman" or "WorkerW") { _appName.Text = "Desktop"; return; }
        if (c is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow") return; // Start, taskbar, flyouts: keep the last app

        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0) return;
        if (c == "ApplicationFrameWindow")
        {
            // Store apps (Settings, Calculator...) all run in one host: their title is their name.
            var title = new StringBuilder(80);
            GetWindowText(hwnd, title, title.Capacity);
            if (title.Length > 0) { _appName.Text = Tidy(title.ToString()); return; }
        }
        if (pid == (uint)Environment.ProcessId) { _appName.Text = "Lumen"; return; }
        if (!_names.TryGetValue(pid, out var name))
        {
            name = FriendlyName(pid);
            if (_names.Count > 64) _names.Clear();
            _names[pid] = name;
        }
        _appName.Text = name;
    }

    /// <summary>The name people know an app by (its "File description"), not its .exe name.</summary>
    private static string FriendlyName(uint pid)
    {
        try
        {
            var path = ImagePath(pid);
            if (path is not null)
            {
                if (path.EndsWith(@"\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) return "Windows app";
                var info = FileVersionInfo.GetVersionInfo(path);
                if (!string.IsNullOrWhiteSpace(info.FileDescription)) return Tidy(info.FileDescription);
                if (!string.IsNullOrWhiteSpace(info.ProductName)) return Tidy(info.ProductName);
                return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(System.IO.Path.GetFileNameWithoutExtension(path));
            }
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch
        {
            return "";
        }
    }

    private static string Tidy(string s)
    {
        s = s.Trim();
        // Common long descriptions shortened to what people say.
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        return s.Length > 40 ? s[..40] : s;
    }

    private static string? ImagePath(uint pid)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally { CloseHandle(h); }
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        var time = _s.Use24Hour ? now.ToString("HH:mm", CultureInfo.CurrentCulture) : now.ToString("h:mm tt", CultureInfo.CurrentCulture);
        _clock.Text = _s.ShowDate ? $"{now:ddd d MMM}   {time}" : time;

        // Wake again right when the next minute starts. No other ticking.
        _minute.Stop();
        _minute.Interval = TimeSpan.FromSeconds(60 - now.Second) - TimeSpan.FromMilliseconds(now.Millisecond) + TimeSpan.FromMilliseconds(30);
        _minute.Start();
    }

    private void UpdateBattery()
    {
        bool has = GetSystemPowerStatus(out var p) && p.BatteryFlag != 128 && p.BatteryFlag != 255 && p.BatteryLifePercent <= 100;
        if (_batteryButton is not null) _batteryButton.Visibility = _s.ShowBattery && has ? Visibility.Visible : Visibility.Collapsed;
        if (!has) return;
        int pct = p.BatteryLifePercent;
        bool charging = p.ACLineStatus == 1;
        _batteryText.Text = $"{pct}%";
        double fill = 2 + 13 * pct / 100.0;
        var bolt = charging ? " M9,3.5 L7,6 L9.5,6 L7.5,8.5" : "";
        _batteryIcon.Data = Geometry.Parse(FormattableString.Invariant($"M1,1 L17,1 L17,11 L1,11 Z M18.5,4 L18.5,8 M3,3 L{fill:0.#},3 L{fill:0.#},9 L3,9 Z{bolt}"));
        _batteryIcon.SetResourceReference(Shape.StrokeProperty, pct <= 15 && !charging ? "Lumen.Brush.Danger" : charging ? "Lumen.Brush.Success" : "Lumen.Brush.TextPrimary");
    }

    private void UpdateNetwork()
    {
        bool online = NetworkInterface.GetIsNetworkAvailable();
        _netIcon.Data = Geometry.Parse(online
            ? "M1,4 A10,10 0 0 1 15,4 M3.5,6.5 A6.5,6.5 0 0 1 12.5,6.5 M6,9 A3,3 0 0 1 10,9 M8,11.5 L8,11.6"
            : "M1,4 A10,10 0 0 1 15,4 M3.5,6.5 A6.5,6.5 0 0 1 12.5,6.5 M2,1 L14,12");
        _netIcon.Opacity = online ? 1 : 0.5;
        _netIcon.ToolTip = online ? "Connected" : "No network";
    }

    // ---------- helpers ----------

    private static Path MakeIcon(string data, double size, string brush)
    {
        var p = new Path { Data = Geometry.Parse(data), Width = size, Height = size, Stretch = Stretch.Uniform, StrokeThickness = 1.6, VerticalAlignment = VerticalAlignment.Center, StrokeEndLineCap = PenLineCap.Round };
        p.SetResourceReference(Shape.StrokeProperty, brush);
        return p;
    }

    /// <summary>
    /// Wrap a status item in a button: left click opens Windows' own panel (quick settings or the
    /// calendar), right click opens the matching Settings page.
    /// </summary>
    private static Border Clickable(FrameworkElement content, string name, Action click, string settingsPage)
    {
        var b = new Border
        {
            Child = content, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(2, 0, 2, 0),
            CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center, ToolTip = name,
        };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        Hover(b);
        b.MouseLeftButtonUp += (_, _) => Safe(click);
        b.MouseRightButtonUp += (_, e) => { e.Handled = true; Safe(() => OpenUri(settingsPage)); };
        return b;
    }

    /// <summary>Windows' quick settings (Wi-Fi, sound, battery): the same as pressing Win + A.</summary>
    private static void QuickSettings() => PressWin(0x41 /* A */);

    /// <summary>Windows' calendar and notifications: the same as pressing Win + N.</summary>
    private static void Notifications() => PressWin(0x4E /* N */);

    private static void PressWin(byte key)
    {
        keybd_event(0x5B, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 2, UIntPtr.Zero);
        keybd_event(0x5B, 0, 2, UIntPtr.Zero);
    }

    // Only Lumen's own fixed ms-settings: pages, never anything from outside.
    private static void OpenUri(string uri)
    {
        if (!uri.StartsWith("ms-settings:", StringComparison.Ordinal)) return;
        Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
    }

    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    private static void Hover(Border b)
    {
        b.MouseEnter += (_, _) => b.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.SurfaceRaised");
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
    }

    private static void Safe(Action a)
    {
        try { a(); }
        catch (Exception ex) { BarModule.OnError?.Invoke(ex); }
    }

    // ---------- Win32 ----------

    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    private const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
    private const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    private static readonly IntPtr HWND_BOTTOM = new(1), HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
}
