using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Lumen.Widgets;

/// <summary>
/// Clock: Digital, Analog or Minimal. It wakes up once a minute, exactly when the minute
/// changes (no seconds hand, so no per-second work).
/// </summary>
internal sealed class ClockWidget : WidgetBody
{
    private readonly WidgetSettings _s;
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);

    public ClockWidget(WidgetSettings settings)
    {
        _s = settings;
        _timer.Tick += (_, _) => Safe(Refresh);
        Microsoft.Win32.SystemEvents.TimeChanged += OnSystemTimeChanged;
        Unloaded += (_, _) =>
        {
            _timer.Stop();
            Microsoft.Win32.SystemEvents.TimeChanged -= OnSystemTimeChanged;
        };
        Refresh();
    }

    private void OnSystemTimeChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => Safe(Refresh));

    public override void Pause() => _timer.Stop();

    public override void Refresh()
    {
        var now = DateTime.Now;
        Content = _s.ClockStyle switch
        {
            ClockStyle.Analog => Analog(now),
            ClockStyle.Minimal => Minimal(now),
            _ => Digital(now),
        };

        // Next wake-up: the start of the next minute (+50 ms so we land just after it).
        _timer.Interval = TimeSpan.FromSeconds(60 - now.Second) - TimeSpan.FromMilliseconds(now.Millisecond) + TimeSpan.FromMilliseconds(50);
        _timer.Start();
    }

    private double Scale => _s.Size switch { WidgetSize.S => 0.75, WidgetSize.L => 1.3, _ => 1.0 };

    private string TimeText(DateTime now) =>
        now.ToString(_s.Use24Hour ? "HH:mm" : "h:mm", CultureInfo.CurrentCulture);

    private string DateText(DateTime now) => now.ToString("dddd, d MMMM", CultureInfo.CurrentCulture);

    private UIElement Digital(DateTime now)
    {
        var panel = new StackPanel();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var time = Text("Lumen.Text.Display", 46 * Scale);
        time.Text = TimeText(now);
        time.FontWeight = FontWeights.Medium;
        row.Children.Add(time);
        if (!_s.Use24Hour)
        {
            var ampm = Text("Lumen.Text.Caption", 14 * Scale);
            ampm.Text = now.ToString("tt", CultureInfo.InvariantCulture);
            ampm.VerticalAlignment = VerticalAlignment.Bottom;
            ampm.Margin = new Thickness(6, 0, 0, 8 * Scale);
            row.Children.Add(ampm);
        }
        panel.Children.Add(row);
        if (_s.ShowDate)
        {
            var date = Text("Lumen.Text.Caption", 13 * Scale);
            date.Text = DateText(now);
            panel.Children.Add(date);
        }
        return panel;
    }

    private UIElement Minimal(DateTime now)
    {
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var time = Text("Lumen.Text.Display", 52 * Scale);
        time.Text = TimeText(now);
        time.FontWeight = FontWeights.Light;
        time.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Children.Add(time);
        if (_s.ShowDate)
        {
            var date = Text("Lumen.Text.Caption", 12 * Scale, 0.8);
            date.Text = now.ToString("ddd d MMM", CultureInfo.CurrentCulture).ToUpperInvariant();
            date.HorizontalAlignment = HorizontalAlignment.Center;
            panel.Children.Add(date);
        }
        return panel;
    }

    private UIElement Analog(DateTime now)
    {
        double size = 120 * Scale, c = size / 2;
        var face = new Canvas { Width = size, Height = size };

        var ring = new Ellipse { Width = size, Height = size, StrokeThickness = 1.5 };
        ring.SetResourceReference(Shape.StrokeProperty, "Lumen.Brush.Border");
        ring.SetResourceReference(Shape.FillProperty, "Lumen.Brush.SurfaceGlass");
        face.Children.Add(ring);

        // 12 hour marks; the 12, 3, 6 and 9 are longer.
        for (int i = 0; i < 12; i++)
        {
            double a = i * Math.PI / 6, inner = i % 3 == 0 ? c - 12 * Scale : c - 8 * Scale, outer = c - 4 * Scale;
            var tick = new Line
            {
                X1 = c + Math.Sin(a) * inner, Y1 = c - Math.Cos(a) * inner,
                X2 = c + Math.Sin(a) * outer, Y2 = c - Math.Cos(a) * outer,
                StrokeThickness = i % 3 == 0 ? 2 : 1.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            };
            tick.SetResourceReference(Shape.StrokeProperty, "Lumen.Brush.TextSecondary");
            face.Children.Add(tick);
        }

        double hourAngle = ((now.Hour % 12) + now.Minute / 60.0) * Math.PI / 6;
        double minuteAngle = now.Minute * Math.PI / 30;
        face.Children.Add(Hand(c, hourAngle, c * 0.5, 4 * Scale, "Lumen.Brush.TextPrimary"));
        face.Children.Add(Hand(c, minuteAngle, c * 0.78, 2.5 * Scale, "Lumen.Brush.AccentGradient"));
        var pin = new Ellipse { Width = 8 * Scale, Height = 8 * Scale };
        pin.SetResourceReference(Shape.FillProperty, "Lumen.Brush.TextPrimary");
        Canvas.SetLeft(pin, c - 4 * Scale);
        Canvas.SetTop(pin, c - 4 * Scale);
        face.Children.Add(pin);

        var panel = new StackPanel();
        panel.Children.Add(face);
        if (_s.ShowDate)
        {
            var date = Text("Lumen.Text.Caption", 12 * Scale);
            date.Text = now.ToString("ddd d MMM", CultureInfo.CurrentCulture);
            date.HorizontalAlignment = HorizontalAlignment.Center;
            date.Margin = new Thickness(0, 8, 0, 0);
            panel.Children.Add(date);
        }
        return panel;
    }

    private static Line Hand(double c, double angle, double length, double thickness, string brush)
    {
        var hand = new Line
        {
            X1 = c, Y1 = c,
            X2 = c + Math.Sin(angle) * length, Y2 = c - Math.Cos(angle) * length,
            StrokeThickness = thickness, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        };
        hand.SetResourceReference(Shape.StrokeProperty, brush);
        return hand;
    }
}
