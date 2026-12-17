using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Lumen.Pill;

/// <summary>What the Pill draws for each state. Plain shapes and text, built when the state changes.</summary>
internal static class PillViews
{
    private static double Scale(PillSettings s) => s.Size == PillSize.Comfortable ? 1.25 : 1.0;

    public static Brush Accent(PillSettings s, FrameworkElement anyElement)
    {
        if (s.Accent.Length > 0)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s.Accent));
            b.Freeze();
            return b;
        }
        return anyElement.TryFindResource("Lumen.Brush.AccentGradient") as Brush ?? Brushes.DeepSkyBlue;
    }

    // ---------- Music ----------

    public static FrameworkElement MusicCompact(PillSettings s, NowPlaying now, Brush accent)
    {
        double k = Scale(s);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Art(now.Art, 24 * k, round: true));
        row.Children.Add(Label(now.Title, 14 * k, bold: true, max: 170 * k, left: 10 * k));
        if (now.Artist.Length > 0) row.Children.Add(Label(now.Artist, 13 * k, dim: true, max: 120 * k, left: 8 * k));
        var bars = Bars(accent, 14 * k, now.IsPlaying);
        bars.Margin = new Thickness(12 * k, 0, 0, 0);
        row.Children.Add(bars);
        return row;
    }

    public static FrameworkElement MusicExpanded(PillSettings s, NowPlaying now, Brush accent,
        Action previous, Action playPause, Action next, out Action<NowPlaying> updateTime)
    {
        double k = Scale(s);
        var panel = new StackPanel { Width = 330 * k };

        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(Art(now.Art, 54 * k, round: false));
        var words = new StackPanel { Margin = new Thickness(14 * k, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Label(now.Title, 15 * k, bold: true, max: 210 * k));
        if (now.Artist.Length > 0) words.Children.Add(Label(now.Artist, 13 * k, dim: true, max: 210 * k));
        Grid.SetColumn(words, 1);
        top.Children.Add(words);
        var bars = Bars(accent, 20 * k, now.IsPlaying);
        bars.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(bars, 2);
        top.Children.Add(bars);
        panel.Children.Add(top);

        // Progress: elapsed, bar, length.
        var progress = new Grid { Margin = new Thickness(0, 14 * k, 0, 0) };
        progress.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38 * k) });
        progress.ColumnDefinitions.Add(new ColumnDefinition());
        progress.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38 * k) });
        var elapsed = Label("", 11 * k, dim: true);
        var length = Label("", 11 * k, dim: true);
        length.TextAlignment = TextAlignment.Right;
        var track = new Grid { Height = 4 * k, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6 * k, 0, 6 * k, 0) };
        var back = new Border { CornerRadius = new CornerRadius(2 * k) };
        back.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.SurfaceRaised");
        var fill = new Border { CornerRadius = new CornerRadius(2 * k), Background = accent, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        track.Children.Add(back);
        track.Children.Add(fill);
        Grid.SetColumn(track, 1);
        Grid.SetColumn(length, 2);
        progress.Children.Add(elapsed);
        progress.Children.Add(track);
        progress.Children.Add(length);
        bool hasTimeline = now.Length > TimeSpan.Zero;
        progress.Visibility = hasTimeline ? Visibility.Visible : Visibility.Collapsed;
        panel.Children.Add(progress);

        updateTime = n =>
        {
            if (n.Length <= TimeSpan.Zero) return;
            var pos = n.CurrentPosition;
            elapsed.Text = Clock(pos);
            length.Text = Clock(n.Length);
            fill.Width = Math.Max(0, track.ActualWidth * pos.TotalSeconds / n.Length.TotalSeconds);
        };
        var first = now;
        var update = updateTime;
        track.SizeChanged += (_, _) => update(first);

        // Buttons.
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10 * k, 0, 0) };
        buttons.Children.Add(IconButton("M11,1 L4,6 L11,11 Z M2,1 L2,11", 16 * k, previous, "Previous"));
        buttons.Children.Add(IconButton(now.IsPlaying ? "M3,1 L3,11 M9,1 L9,11" : "M3,1 L11,6 L3,11 Z", 20 * k, playPause, now.IsPlaying ? "Pause" : "Play"));
        buttons.Children.Add(IconButton("M1,1 L8,6 L1,11 Z M10,1 L10,11", 16 * k, next, "Next"));
        panel.Children.Add(buttons);
        return panel;
    }

    // ---------- Timer ----------

    public static FrameworkElement TimerCompact(PillSettings s, TimeSpan left, bool paused, out TextBlock time)
    {
        double k = Scale(s);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4 * k, 0, 0, 0) };
        row.Children.Add(Icon("M6,2 A5,5 0 1 0 6.01,2 Z M6,4 L6,7 L8,8 M4.5,0.5 L7.5,0.5", 18 * k, "Lumen.Brush.Warning"));
        time = Label(Clock(left), 16 * k, bold: true, left: 10 * k);
        time.SetResourceReference(TextBlock.ForegroundProperty, "Lumen.Brush.Warning");
        time.SetResourceReference(TextBlock.FontFamilyProperty, "Lumen.Font.Mono");
        row.Children.Add(time);
        row.Children.Add(Label(paused ? "Paused" : "Focus", 13 * k, dim: true, left: 10 * k));
        return row;
    }

    public static FrameworkElement TimerExpanded(PillSettings s, TimeSpan left, bool paused, Action pauseResume, Action stop, Action addFive, out TextBlock time)
    {
        double k = Scale(s);
        var panel = new StackPanel { Width = 250 * k };
        var head = TimerCompact(s, left, paused, out time);
        head.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Children.Add(head);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12 * k, 0, 0) };
        buttons.Children.Add(TextButton(paused ? "Resume" : "Pause", k, pauseResume));
        buttons.Children.Add(TextButton("+5 min", k, addFive));
        buttons.Children.Add(TextButton("Stop", k, stop));
        panel.Children.Add(buttons);
        return panel;
    }

    // ---------- Short peeks (charging, timer done, preview) ----------

    public static FrameworkElement Peek(PillSettings s, string iconData, string iconBrush, string text, string value, string valueBrush)
    {
        double k = Scale(s);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4 * k, 0, 0, 0) };
        row.Children.Add(Icon(iconData, 18 * k, iconBrush));
        row.Children.Add(Label(text, 14 * k, bold: true, left: 10 * k));
        if (value.Length > 0)
        {
            var v = Label(value, 14 * k, bold: true, left: 10 * k);
            v.SetResourceReference(TextBlock.ForegroundProperty, valueBrush);
            row.Children.Add(v);
        }
        return row;
    }

    public const string BatteryIcon = "M1,3 L13,3 L13,11 L1,11 Z M14,5.5 L15,5.5 L15,8.5 L14,8.5 M8,4.5 L5.5,7.5 L8.5,7.5 L6,10";
    public const string BellIcon = "M6,1 A4,4 0 0 1 10,5 L10,9 L11.5,10.5 L0.5,10.5 L2,9 L2,5 A4,4 0 0 1 6,1 Z M4.5,12 L7.5,12";
    public const string SparkIcon = "M7,1 L8.5,5.5 L13,7 L8.5,8.5 L7,13 L5.5,8.5 L1,7 L5.5,5.5 Z";

    // ---------- building blocks ----------

    public static string Clock(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    private static FrameworkElement Art(ImageSource? art, double size, bool round)
    {
        var shape = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(round ? size / 2 : size * 0.22), ClipToBounds = true };
        if (art is not null)
        {
            shape.Background = new ImageBrush(art) { Stretch = Stretch.UniformToFill };
        }
        else
        {
            shape.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.AccentGradient");
        }
        return shape;
    }

    private static TextBlock Label(string text, double size, bool bold = false, bool dim = false, double max = double.PositiveInfinity, double left = 0)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center, MaxWidth = max,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(left, 0, 0, 0),
            FontWeight = bold ? FontWeights.Medium : FontWeights.Normal,
        };
        t.SetResourceReference(TextBlock.ForegroundProperty, dim ? "Lumen.Brush.TextSecondary" : "Lumen.Brush.TextPrimary");
        return t;
    }

    /// <summary>Four little level bars. Static (no animation, so no constant redraw).</summary>
    private static FrameworkElement Bars(Brush accent, double height, bool playing)
    {
        var bars = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Height = height, Opacity = playing ? 1 : 0.4 };
        foreach (var h in new[] { 0.45, 0.8, 0.6, 1.0 })
            bars.Children.Add(new Border { Width = height / 5, Height = height * h, Margin = new Thickness(height / 14, 0, height / 14, 0), CornerRadius = new CornerRadius(height / 10), Background = accent, VerticalAlignment = VerticalAlignment.Bottom });
        return bars;
    }

    private static FrameworkElement Icon(string data, double size, string brush)
    {
        var p = new Path
        {
            Data = Geometry.Parse(data), Width = size, Height = size, Stretch = Stretch.Uniform, StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Center,
        };
        p.SetResourceReference(Shape.StrokeProperty, brush);
        return p;
    }

    private static FrameworkElement IconButton(string data, double size, Action click, string name)
    {
        var p = new Path
        {
            Data = Geometry.Parse(data), Width = size, Height = size, Stretch = Stretch.Uniform, StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            IsHitTestVisible = false,
        };
        p.SetResourceReference(Shape.StrokeProperty, "Lumen.Brush.TextPrimary");
        p.SetResourceReference(Shape.FillProperty, "Lumen.Brush.TextPrimary");
        var b = new Border { Child = p, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(6, 0, 6, 0), CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Tag = "button" };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.MouseEnter += (_, _) => b.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.SurfaceRaised");
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        return b;
    }

    private static FrameworkElement TextButton(string text, double k, Action click)
    {
        var label = Label(text, 12.5 * k, bold: true);
        label.IsHitTestVisible = false;
        var b = new Border { Child = label, Padding = new Thickness(12 * k, 5 * k, 12 * k, 5 * k), Margin = new Thickness(4, 0, 4, 0), CornerRadius = new CornerRadius(10), Tag = "button" };
        b.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.SurfaceGlass");
        b.MouseEnter += (_, _) => b.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.SurfaceRaised");
        b.MouseLeave += (_, _) => b.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.SurfaceGlass");
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        return b;
    }
}
