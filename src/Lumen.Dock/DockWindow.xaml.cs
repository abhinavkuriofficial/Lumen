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
/// The dock. Sits at the bottom center of the main screen, above the normal
/// Windows taskbar (which we leave untouched for now).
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

        SourceInitialized += (_, _) => NativeDock.MakeToolWindow(new WindowInteropHelper(this).Handle, clickThrough: false);

        DockArea.MouseEnter += (_, _) => AnimateHover(1.0, "Lumen.Duration.Fast");
        DockArea.MouseLeave += (_, _) => { AnimateHover(0.0, "Lumen.Duration.Base"); Label.Visibility = Visibility.Collapsed; };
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
        Rebuild();
        Lumen.Core.Desktop.MotionTargets.FindDockIcon = FindIconOnScreen;
    }

    // Which .exe each pinned shortcut opens. Read once, only when a window minimizes.
    private readonly Dictionary<string, string?> _targets = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Where an app's icon sits on screen (physical pixels), for the Motion module.</summary>
    private (int X, int Y, int Width, int Height)? FindIconOnScreen(string exePath)
    {
        if (!IsVisible) return null;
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
        int n = _settings.PinnedApps.Count;

        // Window size: base dock + room for magnified icons, label and bounce.
        double baseWidth = BaseWidth(n, size);
        Width = baseWidth + size * (mag - 1) * 3 + size * 3;
        Height = size * mag + Pad + BottomMargin + LabelSpace + size * 0.5;
        var work = SystemParameters.WorkArea;
        Left = work.Left + (work.Width - Width) / 2;
        Top = work.Bottom - Height;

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

        foreach (var path in _settings.PinnedApps)
        {
            var view = new DockItemView(path) { Margin = new Thickness(Gap / 2, 0, Gap / 2, 0) };
            view.SetIcon(GetIcon(path, iconPx));
            view.SetShape(_settings.IconShape);
            view.ApplySize(size);
            view.MouseLeftButtonUp += (_, e) => { Launch(view); e.Handled = true; };
            _views.Add(view);
            Items.Children.Add(view);
        }

        Dispatcher.BeginInvoke(SyncBlur, DispatcherPriority.Loaded);
    }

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

        var icon = File.Exists(path) || Directory.Exists(path) ? AppIcons.Load(path, px) : null;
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
        }
        else if (!fullscreen && _hidden)
        {
            _hidden = false;
            _blur?.Show();
            Show();
            Dispatcher.BeginInvoke(SyncBlur, DispatcherPriority.Loaded);
        }
    }
}
