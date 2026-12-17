using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lumen.Core.Desktop;
using Lumen.Core.Diagnostics;
using Lumen.Core.Theming;

namespace Lumen.Dock;

/// <summary>
/// The dock. Sits at the bottom center of the main screen. The Windows taskbar is put on
/// auto-hide while the dock is on (option), and the dock itself can slide away (auto-hide).
///
/// Performance notes:
/// - Nothing runs while the mouse is away: magnification only reacts to mouse events.
/// - Icons are loaded once at the exact pixel size they need and then reused.
/// - Animations only touch size, RenderTransform and Opacity.
/// </summary>
public partial class DockWindow : Window
{
    // Layout numbers (px at 100% scaling)
    private const double Pad = 10;          // space between plate edge and icons
    private const double Gap = 10;          // space between icons
    private const double LabelSpace = 44;   // room above icons for the name label
    private const double BottomMargin = 8;  // gap between dock and screen bottom

    private readonly DockSettings _settings;
    private readonly bool _useBlur;
    private readonly DockBlurWindow? _blur;
    private readonly List<DockItemView> _views = new();
    private readonly Dictionary<string, (int Px, BitmapSource? Icon)> _iconCache = new(StringComparer.OrdinalIgnoreCase);

    private double _lastMouseX = double.NaN;
    private bool _hidden;

    // Auto-hide: the dock slides down out of the way, and a thin invisible strip at the bottom
    // edge of the screen brings it back when the mouse touches it. No timers while idle.
    private readonly TranslateTransform _slide = new();
    private readonly DispatcherTimer _hideDelay = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private DockEdgeWindow? _edge;
    private RunningApps? _running;
    private static readonly int TaskbarCreated = (int)RegisterWindowMessage("TaskbarCreated");

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);
    private string _openOnlySignature = "";
    private bool _slidAway;
    private bool _syncingBlurEachFrame;

    /// <summary>0 = no magnification, 1 = full. Animated when the mouse enters or leaves.</summary>
    public static readonly DependencyProperty HoverAmountProperty = DependencyProperty.Register(
        nameof(HoverAmount), typeof(double), typeof(DockWindow),
        new PropertyMetadata(0.0, (d, _) => ((DockWindow)d).Magnify()));

    public double HoverAmount
    {
        get => (double)GetValue(HoverAmountProperty);
        set => SetValue(HoverAmountProperty, value);
    }

    public DockWindow(DockSettings settings, bool useBlur)
    {
        InitializeComponent();
        _settings = settings;
        _useBlur = useBlur;
        if (useBlur) _blur = new DockBlurWindow();

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            NativeDock.MakeToolWindow(hwnd, clickThrough: false);
            // Explorer restarted: a new taskbar appeared, hide it again while the dock is on.
            HwndSource.FromHwnd(hwnd)?.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == TaskbarCreated && msg != 0) Lumen.Core.Desktop.Taskbar.HideAgainIfNeeded();
                return IntPtr.Zero;
            });
        };

        DockArea.RenderTransform = _slide;
        _hideDelay.Tick += (_, _) =>
        {
            _hideDelay.Stop();
            _hideDelay.Interval = TimeSpan.FromMilliseconds(700);
            if (_settings.AutoHide && !DockArea.IsMouseOver) SlideAway(true);
        };
        DockArea.MouseEnter += (_, _) => { _hideDelay.Stop(); AnimateHover(1.0, "Lumen.Duration.Fast"); };
        DockArea.MouseLeave += (_, _) =>
        {
            AnimateHover(0.0, "Lumen.Duration.Base");
            Label.Visibility = Visibility.Collapsed;
            if (_settings.AutoHide) _hideDelay.Start();
        };
        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        DockArea.MouseMove += OnMouseMove;
        Plate.SizeChanged += (_, _) => SyncBlur();

        ThemeEngine.ThemeChanged += OnThemeChanged;
        Lumen.Core.Desktop.GameMode.Start();
        Lumen.Core.Desktop.GameMode.Changed += OnFullscreenChanged;
    }

    // ================= show / hide / rebuild =================

    public void ShowDock()
    {
        if (_blur is not null)
        {
            _blur.Show();
            _blur.SetTint(light: ThemeEngine.Current?.Mode == "light");
            Owner = _blur; // owned windows always stay above their owner: icons above the blur
        }
        Show();
        ApplyRunningWatch();
        Rebuild();
        Lumen.Core.Desktop.MotionTargets.FindDockIcon = FindIconOnScreen;
    }

    // Which .exe each pinned shortcut opens. Read once, only when a window minimizes.
    private readonly Dictionary<string, string?> _targets = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Where an app's icon sits on screen (physical pixels), for the Motion module.</summary>
    private (int X, int Y, int Width, int Height)? FindIconOnScreen(string exePath)
    {
        if (!IsVisible || _slidAway) return null; // hidden dock: Motion uses the bottom of the screen
        foreach (var view in _views)
        {
            if (!_targets.TryGetValue(view.AppPath, out var target))
                _targets[view.AppPath] = target = ShortcutTarget.Resolve(view.AppPath);
            if (target is null || !string.Equals(target, exePath, StringComparison.OrdinalIgnoreCase)) continue;

            var topLeft = view.PointToScreen(new Point(0, 0));
            var bottomRight = view.PointToScreen(new Point(view.ActualWidth, view.ActualHeight));
            return ((int)topLeft.X, (int)topLeft.Y, (int)(bottomRight.X - topLeft.X), (int)(bottomRight.Y - topLeft.Y));
        }
        return null;
    }

    public void CloseDock()
    {
        ThemeEngine.ThemeChanged -= OnThemeChanged;
        SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
        _hideDelay.Stop();
        StopBlurFollow();
        _edge?.Close();
        _edge = null;
        _running?.Dispose();
        _running = null;
        if (Lumen.Core.Desktop.MotionTargets.FindDockIcon == FindIconOnScreen)
            Lumen.Core.Desktop.MotionTargets.FindDockIcon = null;
        Lumen.Core.Desktop.GameMode.Changed -= OnFullscreenChanged;
        Close();
        _blur?.Close();
        _iconCache.Clear();
    }

    /// <summary>Apply the current settings: icons, shape, size, window position.</summary>
    public void Rebuild()
    {
        double size = _settings.IconSize;
        double mag = _settings.Magnification;
        ApplyRunningWatch();
        var openOnly = OpenOnlyApps();
        _openOnlySignature = Signature(openOnly);
        int n = _settings.PinnedApps.Count + openOnly.Count + (_settings.ShowStart ? 1 : 0);

        // Window size: base dock + room for magnified icons, label and bounce.
        double baseWidth = BaseWidth(n, size);
        Width = baseWidth + size * (mag - 1) * 3 + size * 3;
        Height = size * mag + Pad + BottomMargin + LabelSpace + size * 0.5;
        PlaceWindow();

        // Plate look
        var radius = new CornerRadius(_settings.DockCorners);
        foreach (var b in new[] { PlateTint, PlateSheen, PlateGlow, PlateEdge }) b.CornerRadius = radius;
        Plate.Height = size + Pad * 2;
        ApplyTint();

        // Icons
        Items.Margin = new Thickness(Pad - Gap / 2, 0, Pad - Gap / 2, Pad);
        Items.Children.Clear();
        _views.Clear();
        int iconPx = (int)Math.Ceiling(size * mag * DpiScale());

        if (_settings.ShowStart)
            AddView(new DockItemView("lumen:start", "Start") { IsStart = true }, StartIcon(), size);
        foreach (var path in _settings.PinnedApps)
            AddView(new DockItemView(path), GetIcon(path, iconPx), size);
        foreach (var app in openOnly)
            AddView(new DockItemView(app.Key, app.Name) { IsOpenOnly = true }, GetIcon(app.Key, iconPx), size);
        MarkRunning();

        Dispatcher.BeginInvoke(SyncBlur, DispatcherPriority.Loaded);
        Dispatcher.BeginInvoke(ApplyAutoHide, DispatcherPriority.Loaded);
    }

    private void AddView(DockItemView view, ImageSource? icon, double size)
    {
        view.Margin = new Thickness(Gap / 2, 0, Gap / 2, 0);
        view.SetIcon(icon);
        view.SetShape(view.IsStart ? DockIconShape.Original : _settings.IconShape);
        view.ApplySize(size);
        view.MouseLeftButtonUp += (_, e) => { OnItemClick(view); e.Handled = true; };
        _views.Add(view);
        Items.Children.Add(view);
    }

    // ================= open apps =================

    private void ApplyRunningWatch()
    {
        if (_settings.ShowOpenApps && _running is null)
        {
            _running = new RunningApps();
            _running.Changed += OnRunningChanged;
        }
        else if (!_settings.ShowOpenApps && _running is not null)
        {
            _running.Dispose();
            _running = null;
        }
    }

    private void OnRunningChanged()
    {
        // A new app opened or one closed: rebuild the row. Otherwise only the dots change.
        if (Signature(OpenOnlyApps()) != _openOnlySignature) Rebuild();
        else MarkRunning();
    }

    /// <summary>Open apps that have no pinned icon.</summary>
    private List<RunningApp> OpenOnlyApps()
    {
        if (_running is null) return new();
        var pinnedKeys = _settings.PinnedApps.Select(KeyFor).Where(k => k is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return _running.Apps.Where(a => !pinnedKeys.Contains(a.Key)).Take(12).ToList();
    }

    private static string Signature(List<RunningApp> apps) => string.Join("|", apps.Select(a => a.Key));

    /// <summary>What open app a pinned item stands for: its .exe, or a Store app id.</summary>
    private string? KeyFor(string path)
    {
        if (path.StartsWith(RunningApps.AppsFolderPrefix, StringComparison.OrdinalIgnoreCase)) return path;
        if (!_targets.TryGetValue(path, out var target))
            _targets[path] = target = ShortcutTarget.Resolve(path);
        return target;
    }

    private void MarkRunning()
    {
        foreach (var view in _views)
        {
            if (view.IsStart) continue;
            var key = view.IsOpenOnly ? view.AppPath : KeyFor(view.AppPath);
            view.SetRunning(key is null || _running is null ? null
                : _running.Apps.FirstOrDefault(a => string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase)));
        }
    }

    private void OnItemClick(DockItemView view)
    {
        if (view.IsStart) { OpenStart(); return; }
        if (view.Running is { } app && _running is not null) { _running.Activate(app); return; }
        Launch(view);
    }

    /// <summary>Open the Windows Start menu (the same as pressing the Windows key).</summary>
    private static void OpenStart()
    {
        keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
        keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private const byte VK_LWIN = 0x5B;
    private const uint KEYEVENTF_KEYUP = 0x2;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    /// <summary>The Start button's own icon: four soft tiles in the theme's accent colors (drawn, no image file).</summary>
    private ImageSource StartIcon()
    {
        var brush = TryFindResource("Lumen.Brush.AccentGradient") as Brush ?? Brushes.DeepSkyBlue;
        var group = new GeometryGroup();
        foreach (var (x, y) in new[] { (8.0, 8.0), (25.0, 8.0), (8.0, 25.0), (25.0, 25.0) })
            group.Children.Add(new RectangleGeometry(new Rect(x, y, 15, 15), 3.5, 3.5));
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 48, 48))));
        drawing.Children.Add(new GeometryDrawing(brush, null, group));
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    /// <summary>Bottom center of the screen's free area (it grows when the taskbar hides).</summary>
    private void PlaceWindow()
    {
        var work = SystemParameters.WorkArea;
        Left = work.Left + (work.Width - Width) / 2;
        Top = work.Bottom - Height;
        if (IsVisible) Dispatcher.BeginInvoke(SyncBlur, DispatcherPriority.Loaded);
        _edge?.Place(BaseWidth(_settings.PinnedApps.Count, _settings.IconSize));
    }

    private void OnSystemParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.WorkArea)) Dispatcher.BeginInvoke(PlaceWindow);
    }

    // ================= auto-hide =================

    private void ApplyAutoHide()
    {
        if (_settings.AutoHide)
        {
            if (_edge is null)
            {
                _edge = new DockEdgeWindow();
                _edge.Touched += () =>
                {
                    if (_hidden) return;
                    SlideAway(false);
                    // Came up but the mouse never goes onto it: slide away again.
                    _hideDelay.Stop();
                    _hideDelay.Interval = TimeSpan.FromMilliseconds(1400);
                    _hideDelay.Start();
                };
                if (!_hidden) _edge.Show();
            }
            _edge.Place(BaseWidth(_settings.PinnedApps.Count, _settings.IconSize));
            if (!DockArea.IsMouseOver) _hideDelay.Start();
        }
        else
        {
            _hideDelay.Stop();
            _edge?.Close();
            _edge = null;
            if (_slidAway) SlideAway(false);
        }
    }

    /// <summary>Slide the dock down off the screen (true) or back up (false).</summary>
    private void SlideAway(bool away)
    {
        if (away == _slidAway) return;
        _slidAway = away;
        double to = away ? DockArea.ActualHeight + BottomMargin + 6 : 0;

        if (!away) _blur?.Show();
        var duration = TryFindResource("Lumen.Duration.Base") is Duration d ? d : new Duration(TimeSpan.FromMilliseconds(220));
        if (!Effects.AnimationsOn) duration = new Duration(TimeSpan.Zero);

        var anim = new DoubleAnimation(to, duration)
        {
            EasingFunction = new CubicEase { EasingMode = away ? EasingMode.EaseIn : EasingMode.EaseOut },
        };
        anim.Completed += (_, _) =>
        {
            StopBlurFollow();
            if (_slidAway) _blur?.Hide();
            else SyncBlur();
        };
        StartBlurFollow();
        _slide.BeginAnimation(TranslateTransform.YProperty, anim);
    }

    // The blur is its own window, so it follows the plate frame by frame, only while sliding.
    private void StartBlurFollow()
    {
        if (_blur is null || _syncingBlurEachFrame) return;
        _syncingBlurEachFrame = true;
        CompositionTarget.Rendering += FollowFrame;
    }

    private void StopBlurFollow()
    {
        if (!_syncingBlurEachFrame) return;
        _syncingBlurEachFrame = false;
        CompositionTarget.Rendering -= FollowFrame;
    }

    private void FollowFrame(object? sender, EventArgs e) => SyncBlur();

    // ================= magnification =================

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        _lastMouseX = e.GetPosition(DockArea).X;
        Magnify();
    }

    private void AnimateHover(double to, string durationKey)
    {
        var duration = TryFindResource(durationKey) is Duration d ? d : new Duration(TimeSpan.FromMilliseconds(200));
        if (!Effects.AnimationsOn) duration = new Duration(TimeSpan.Zero); // Lite mode or Windows "reduce motion"
        BeginAnimation(HoverAmountProperty, new DoubleAnimation(to, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>
    /// macOS-style wave: icons near the mouse grow, smoothly falling off with distance.
    /// Distances are measured in the un-magnified layout so icons do not "run away" from the cursor.
    /// </summary>
    private void Magnify()
    {
        if (_views.Count == 0 || double.IsNaN(_lastMouseX)) return;

        double size = _settings.IconSize;
        double extra = (_settings.Magnification - 1) * HoverAmount;
        double baseWidth = BaseWidth(_views.Count, size);
        double xInBase = _lastMouseX - DockArea.ActualWidth / 2 + baseWidth / 2;
        double reach = size * 2.6;

        DockItemView? closest = null;
        double closestDistance = double.MaxValue;
        for (int i = 0; i < _views.Count; i++)
        {
            double center = Pad + i * (size + Gap) + size / 2;
            double distance = Math.Abs(xInBase - center);
            double wave = distance < reach ? (Math.Cos(Math.PI * distance / reach) + 1) / 2 : 0;
            _views[i].ApplySize(size * (1 + extra * wave));
            if (distance < closestDistance) { closestDistance = distance; closest = _views[i]; }
        }

        if (HoverAmount > 0.5 && closest is not null && closestDistance < (size + Gap) / 2 + 2)
            ShowLabel(closest);
        else if (HoverAmount <= 0.5)
            Label.Visibility = Visibility.Collapsed;
    }

    private void ShowLabel(DockItemView view)
    {
        LabelText.Text = view.DisplayName;
        Label.Visibility = Visibility.Visible;
        DockArea.UpdateLayout();
        Label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        var top = view.TranslatePoint(new Point(view.ActualWidth / 2, 0), LabelLayer);
        System.Windows.Controls.Canvas.SetLeft(Label, top.X - Label.DesiredSize.Width / 2);
        System.Windows.Controls.Canvas.SetTop(Label, top.Y - Label.DesiredSize.Height - 8);
    }

    // ================= launching =================

    private void Launch(DockItemView view)
    {
        try
        {
            // Opens the app the same way double-clicking its shortcut would.
            Process.Start(new ProcessStartInfo(view.AppPath) { UseShellExecute = true });
            if (_settings.BounceOnLaunch && Effects.AnimationsOn)
            {
                var duration = TryFindResource("Lumen.Duration.Slow") is Duration d ? d : new Duration(TimeSpan.FromMilliseconds(380));
                view.Bounce(_settings.IconSize * 0.4, duration);
            }
        }
        catch (Exception)
        {
            LabelText.Text = $"Could not open {view.DisplayName}";
            Label.Visibility = Visibility.Visible;
        }
    }

    // ================= helpers =================

    private static double BaseWidth(int count, double size) => count * (size + Gap) + Pad * 2 - Gap;

    private double DpiScale() => VisualTreeHelper.GetDpi(this).DpiScaleX;

    private BitmapSource? GetIcon(string path, int px)
    {
        px = Math.Clamp(px, 16, 256);
        if (_iconCache.TryGetValue(path, out var cached) && cached.Px >= px) return cached.Icon;

        bool storeApp = path.StartsWith(RunningApps.AppsFolderPrefix, StringComparison.OrdinalIgnoreCase);
        var icon = storeApp || File.Exists(path) || Directory.Exists(path) ? AppIcons.Load(path, px) : null;
        _iconCache[path] = (px, icon);
        return icon;
    }

    /// <summary>Darken the plate a little over the blur (setting: Background %). Without blur, make it solid.</summary>
    private void ApplyTint()
    {
        var color = TryFindResource("Lumen.Color.Background") is Color c ? c : Colors.Black;
        double opacity = _useBlur ? _settings.BackgroundOpacity : Math.Max(0.92, _settings.BackgroundOpacity);
        var brush = new SolidColorBrush(color) { Opacity = opacity };
        brush.Freeze();
        PlateTint.Background = brush;
    }

    /// <summary>Keep the blur window exactly behind the plate.</summary>
    private void SyncBlur()
    {
        if (_blur is null || !IsVisible || Plate.ActualWidth <= 0) return;
        var topLeft = Plate.PointToScreen(new Point(0, 0)); // physical pixels
        double scale = DpiScale();
        _blur.SetBounds(
            (int)Math.Round(topLeft.X), (int)Math.Round(topLeft.Y),
            (int)Math.Round(Plate.ActualWidth * scale), (int)Math.Round(Plate.ActualHeight * scale),
            (int)Math.Round(_settings.DockCorners * scale));
    }

    private void OnThemeChanged(ThemeDefinition theme)
    {
        if (_settings.ShowStart) Dispatcher.BeginInvoke(Rebuild); // the Start icon uses the accent colors
        ApplyTint();
        _blur?.SetTint(light: theme.Mode == "light");
    }

    /// <summary>Game, video or slideshow in fullscreen: step aside. Back again when it ends.</summary>
    private void OnFullscreenChanged(bool fullscreen)
    {
        if (fullscreen && !_hidden)
        {
            _hidden = true;
            Hide();
            _blur?.Hide();
            _edge?.Hide();
        }
        else if (!fullscreen && _hidden)
        {
            _hidden = false;
            if (!_slidAway) _blur?.Show();
            _edge?.Show();
            Show();
            Dispatcher.BeginInvoke(SyncBlur, DispatcherPriority.Loaded);
        }
    }
}
