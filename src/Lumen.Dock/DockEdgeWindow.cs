using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Lumen.Dock;

/// <summary>
/// A strip a few pixels tall along the bottom edge of the screen, under the dock, that is
/// invisible but feels the mouse. Touching it brings a hidden dock back. Nothing runs until then.
/// </summary>
internal sealed class DockEdgeWindow : Window
{
    private const double StripHeight = 3;

    public event Action? Touched;

    public DockEdgeWindow()
    {
        Title = "Lumen Dock Edge";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); // 1/255: invisible, but takes the mouse
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Height = StripHeight;
        SourceInitialized += (_, _) => NativeDock.MakeToolWindow(new WindowInteropHelper(this).Handle, clickThrough: false);
        MouseEnter += (_, _) => Touched?.Invoke();
        DragEnter += (_, _) => Touched?.Invoke();
    }

    /// <summary>Center it on the very bottom of the main screen, as wide as the dock.</summary>
    public void Place(double width)
    {
        Width = Math.Max(120, width);
        Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
        Top = SystemParameters.PrimaryScreenHeight - StripHeight;
    }
}
