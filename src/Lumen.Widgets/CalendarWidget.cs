using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Lumen.Widgets;

/// <summary>This month at a glance, today highlighted. Redraws once, at midnight.</summary>
internal sealed class CalendarWidget : WidgetBody
{
    private readonly WidgetSettings _s;
    private readonly DispatcherTimer _midnight = new(DispatcherPriority.Background);

    public CalendarWidget(WidgetSettings settings)
    {
        _s = settings;
        _midnight.Tick += (_, _) => Safe(Refresh);
        Microsoft.Win32.SystemEvents.TimeChanged += OnSystemTimeChanged;
        Unloaded += (_, _) =>
        {
            _midnight.Stop();
            Microsoft.Win32.SystemEvents.TimeChanged -= OnSystemTimeChanged;
        };
        Refresh();
    }

    private void OnSystemTimeChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => Safe(Refresh));

    public override void Pause() => _midnight.Stop();

    public override void Refresh()
    {
        var today = DateTime.Today;
        double scale = _s.Size switch { WidgetSize.S => 0.85, WidgetSize.L => 1.2, _ => 1.0 };
        double cell = 26 * scale;
        var culture = CultureInfo.CurrentCulture;
        var firstDay = culture.DateTimeFormat.FirstDayOfWeek;

        var panel = new StackPanel();
        var title = Text("Lumen.Text.Body", 15 * scale);
        title.Text = today.ToString("MMMM yyyy", culture);
        title.FontWeight = FontWeights.SemiBold;
        title.Margin = new Thickness(4, 0, 0, 8);
        panel.Children.Add(title);

        var grid = new UniformGrid { Columns = 7 };
        for (int i = 0; i < 7; i++)
        {
            var day = (DayOfWeek)(((int)firstDay + i) % 7);
            var head = Text("Lumen.Text.Caption", 11 * scale, 0.8);
            head.Text = culture.DateTimeFormat.GetShortestDayName(day);
            head.HorizontalAlignment = HorizontalAlignment.Center;
            head.TextAlignment = TextAlignment.Center;
            head.Width = cell;
            grid.Children.Add(head);
        }

        var first = new DateTime(today.Year, today.Month, 1);
        int offset = ((int)first.DayOfWeek - (int)firstDay + 7) % 7;
        for (int i = 0; i < offset; i++) grid.Children.Add(new Border());

        int days = DateTime.DaysInMonth(today.Year, today.Month);
        for (int d = 1; d <= days; d++)
        {
            var cellGrid = new Grid { Width = cell, Height = cell };
            if (d == today.Day)
            {
                var dot = new Ellipse { Width = cell - 2, Height = cell - 2 };
                dot.SetResourceReference(Shape.FillProperty, "Lumen.Brush.AccentGradient");
                cellGrid.Children.Add(dot);
            }
            var num = Text("Lumen.Text.Caption", 12 * scale);
            num.Text = d.ToString(culture);
            num.HorizontalAlignment = HorizontalAlignment.Center;
            num.VerticalAlignment = VerticalAlignment.Center;
            if (d == today.Day)
            {
                num.SetResourceReference(TextBlock.ForegroundProperty, "Lumen.Brush.TextOnAccent");
                num.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                num.SetResourceReference(TextBlock.ForegroundProperty, "Lumen.Brush.TextPrimary");
            }
            cellGrid.Children.Add(num);
            grid.Children.Add(cellGrid);
        }
        panel.Children.Add(grid);
        Content = panel;

        // Wake up once, just after midnight, to move "today".
        _midnight.Interval = today.AddDays(1) - DateTime.Now + TimeSpan.FromSeconds(1);
        _midnight.Start();
    }
}
