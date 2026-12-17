using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Lumen.Widgets;

/// <summary>
/// CPU, memory and battery. Numbers like these can only be read by asking Windows,
/// so this one widget checks every 3 seconds, and only while it is on screen.
/// Turn the widget off and the check is gone too.
/// </summary>
internal sealed class StatsWidget : WidgetBody
{
    private readonly WidgetSettings _s;
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
    private ulong _lastIdle, _lastTotal;

    private readonly Row _cpu, _ram, _battery;

    public StatsWidget(WidgetSettings settings)
    {
        _s = settings;
        double scale = _s.Size switch { WidgetSize.S => 0.85, WidgetSize.L => 1.2, _ => 1.0 };
        var panel = new StackPanel { Width = 200 * scale };
        _cpu = new Row("CPU", scale, "Lumen.Brush.AccentGradient");
        _ram = new Row("Memory", scale, "Lumen.Brush.AccentGradient");
        _battery = new Row("Battery", scale, "Lumen.Brush.Success");
        panel.Children.Add(_cpu.Element);
        panel.Children.Add(_ram.Element);
        panel.Children.Add(_battery.Element);
        Content = panel;

        _timer.Tick += (_, _) => Safe(Refresh);
        Unloaded += (_, _) => _timer.Stop();
        ReadCpu(); // first sample, so the next one has something to compare with
        Refresh();
        _timer.Start();
    }

    public override void Pause() => _timer.Stop();

    public override void Resume()
    {
        Refresh();
        _timer.Start();
    }

    public override void Refresh()
    {
        _cpu.Set(ReadCpu());

        var mem = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            double usedGb = (mem.TotalPhys - mem.AvailPhys) / 1073741824.0, totalGb = mem.TotalPhys / 1073741824.0;
            _ram.Set(mem.MemoryLoad, $"{usedGb:0.0} / {totalGb:0} GB");
        }

        if (GetSystemPowerStatus(out var power) && power.BatteryLifePercent <= 100 && (power.BatteryFlag & 128) == 0)
        {
            _battery.Element.Visibility = Visibility.Visible;
            _battery.Set(power.BatteryLifePercent, power.AcLineStatus == 1 ? $"{power.BatteryLifePercent}%  charging" : null);
        }
        else
        {
            _battery.Element.Visibility = Visibility.Collapsed; // desktop PC: no battery row
        }
    }

    /// <summary>CPU busy % since the last call.</summary>
    private double ReadCpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return 0;
        ulong idleNow = idle, total = kernel + user; // kernel time already includes idle
        ulong dIdle = idleNow - _lastIdle, dTotal = total - _lastTotal;
        _lastIdle = idleNow;
        _lastTotal = total;
        return dTotal == 0 ? 0 : Math.Clamp(100.0 * (dTotal - dIdle) / dTotal, 0, 100);
    }

    /// <summary>One line: name, value, and a thin bar.</summary>
    private sealed class Row
    {
        private readonly TextBlock _value;
        private readonly Border _fill;
        private readonly Grid _track;
        public StackPanel Element { get; } = new() { Margin = new Thickness(0, 4, 0, 6) };

        public Row(string name, double scale, string barBrush)
        {
            var head = new Grid();
            var label = Text("Lumen.Text.Caption", 12 * scale);
            label.Text = name;
            _value = Text("Lumen.Text.Body", 13 * scale);
            _value.HorizontalAlignment = HorizontalAlignment.Right;
            _value.FontWeight = FontWeights.Medium;
            head.Children.Add(label);
            head.Children.Add(_value);

            _track = new Grid { Height = 6 * scale, Margin = new Thickness(0, 6, 0, 0) };
            var back = new Border { CornerRadius = new CornerRadius(3 * scale) };
            back.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.SurfaceRaised");
            _fill = new Border { CornerRadius = new CornerRadius(3 * scale), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            _fill.SetResourceReference(Border.BackgroundProperty, barBrush);
            _track.Children.Add(back);
            _track.Children.Add(_fill);
            Element.Children.Add(head);
            Element.Children.Add(_track);
            _track.SizeChanged += (_, _) => Layout();
        }

        private double _percent;

        public void Set(double percent, string? text = null)
        {
            _percent = Math.Clamp(percent, 0, 100);
            _value.Text = text ?? $"{_percent:0}%";
            Layout();
        }

        private void Layout() => _fill.Width = _track.ActualWidth * _percent / 100;
    }

    // ---------- Windows APIs (read only) ----------

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte AcLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out PowerStatus status);
    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
}
