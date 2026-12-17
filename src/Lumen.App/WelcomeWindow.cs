using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Shell;
using Lumen.App.Pages;
using Lumen.Core.Controls;
using Lumen.Core.Diagnostics;
using Lumen.Core.Theming;

namespace Lumen.App;

/// <summary>
/// The first-run setup: 1. welcome, 2. pick a theme, 3. pick modules (this is also where the user
/// allows Lumen to draw on the desktop), 4. all set. Shown once. Built in code, closed and freed after.
/// </summary>
internal sealed class WelcomeWindow : Window
{
    private sealed record Choice(string Id, string Name, string Note, int Mb, bool Desktop);

    // Rough memory each module adds on top of Lumen itself (measured on Release builds).
    private static readonly Choice[] Choices =
    {
        new("dock", "Dock", "Your apps on a glass shelf at the bottom", 6, true),
        new("motion", "Motion", "Smooth minimize and restore for every app", 2, true),
        new("widgets", "Widgets", "Clock, calendar and system stats on the desktop", 5, true),
        new("pill", "Pill", "Music, timers and charging at the top", 5, true),
    };
    private const int BaseMb = 20;

    private readonly Dictionary<string, bool> _picked = new();
    private readonly ContentControl _stage = new();
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _stepText = new();
    private readonly GlassButton _next = new() { Variant = GlassButtonVariant.Primary, Height = 40, Padding = new Thickness(22, 0, 22, 0) };
    private readonly GlassButton _back = new() { Variant = GlassButtonVariant.Ghost, Height = 40, Padding = new Thickness(16, 0, 16, 0), Content = "Back", Margin = new Thickness(0, 0, 8, 0) };
    private readonly GlassButton _skip = new() { Variant = GlassButtonVariant.Ghost, Height = 30, Padding = new Thickness(10, 0, 10, 0), Content = "Skip setup" };
    private LumenToggle? _startup;
    private TextBlock? _ramText;
    private int _step;

    /// <summary>Show the setup if it has not been done yet. Returns once it is closed.</summary>
    public static void ShowIfNeeded(Window? owner)
    {
        if (App.Settings.OnboardingDone) return;
        var w = new WelcomeWindow();
        if (owner is { IsVisible: true } && owner.WindowState != WindowState.Minimized) w.Owner = owner;
        else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        w.ShowDialog();
    }

    private WelcomeWindow()
    {
        Title = "Welcome to Lumen";
        Width = 760;
        Height = 520;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "Lumen.Font.Ui");
        SetResourceReference(ForegroundProperty, "Lumen.Brush.TextPrimary");
        SetResourceReference(BackgroundProperty, "Lumen.Brush.Background");
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 48, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0) });

        // Start from what is saved (a fresh install has the dock on).
        foreach (var c in Choices) _picked[c.Id] = App.Settings.EnabledModules.Contains(c.Id) || App.Modules.IsEnabled(c.Id);

        // Background glows, like the settings window.
        var root = new Grid { ClipToBounds = true };
        root.Children.Add(Glow("Lumen.Color.AccentPrimary", -160, -200));
        root.Children.Add(Glow("Lumen.Color.AccentSecondary", 420, 120));
        var frame = new Border { BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.BorderBrushProperty, "Lumen.Brush.Border");
        root.Children.Add(frame);

        var layout = new Grid { Margin = new Thickness(36, 22, 36, 26) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition());
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var top = new Grid();
        _stepText.SetResourceReference(StyleProperty, "Lumen.Text.Caption");
        _stepText.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(_stepText);
        _skip.HorizontalAlignment = HorizontalAlignment.Right;
        WindowChrome.SetIsHitTestVisibleInChrome(_skip, true);
        _skip.Click += (_, _) => Finish(apply: false);
        top.Children.Add(_skip);
        layout.Children.Add(top);

        Grid.SetRow(_stage, 1);
        layout.Children.Add(_stage);

        var bottom = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        bottom.Children.Add(_dots);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _back.Click += (_, _) => Go(_step - 1);
        _next.Click += (_, _) => Next();
        buttons.Children.Add(_back);
        buttons.Children.Add(_next);
        bottom.Children.Add(buttons);
        Grid.SetRow(bottom, 2);
        layout.Children.Add(bottom);

        root.Children.Add(layout);
        Content = root;

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Finish(apply: false); };
        Go(0);
    }

    // ---------- navigation ----------

    private void Next()
    {
        if (_step == 2) Apply();
        if (_step == 3) { Close(); return; }
        Go(_step + 1);
    }

    private void Go(int step)
    {
        if (step < 0 || step > 3) return;
        bool forward = step >= _step;
        _step = step;
        _stepText.Text = $"Step {step + 1} of 4";
        _back.Visibility = step is 1 or 2 ? Visibility.Visible : Visibility.Collapsed;
        _skip.Visibility = step == 3 ? Visibility.Collapsed : Visibility.Visible;
        _next.Content = step switch { 0 => "Get started", 2 => "Turn on", 3 => "Done", _ => "Next" };
        System.Windows.Automation.AutomationProperties.SetName(_next, (string)_next.Content);

        var view = step switch { 0 => WelcomeStep(), 1 => ThemeStep(), 2 => ModulesStep(), _ => DoneStep() };
        _stage.Content = view;
        DrawDots();

        if (!Effects.AnimationsOn) return;
        var move = new TranslateTransform(forward ? 40 : -40, 0);
        view.RenderTransform = move;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var d = new Duration(TimeSpan.FromMilliseconds(320));
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, d) { EasingFunction = ease });
        view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, d) { EasingFunction = ease });
    }

    private void DrawDots()
    {
        _dots.Children.Clear();
        for (int i = 0; i < 4; i++)
        {
            var dot = new Border { Height = 7, Width = i == _step ? 26 : 7, CornerRadius = new CornerRadius(3.5), Margin = new Thickness(0, 0, 6, 0) };
            dot.SetResourceReference(Border.BackgroundProperty, i == _step ? "Lumen.Brush.AccentGradient" : "Lumen.Brush.SurfaceRaised");
            _dots.Children.Add(dot);
        }
    }

    // ---------- 1. Welcome ----------

    private FrameworkElement WelcomeStep()
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        panel.Children.Add(Orb());

        var head = new TextBlock { FontSize = 34, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 22, 0, 0) };
        head.Inlines.Add(new System.Windows.Documents.Run("Windows, but "));
        var beautiful = new System.Windows.Documents.Run("beautiful.");
        beautiful.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Lumen.Brush.AccentGradient");
        head.Inlines.Add(beautiful);
        head.Inlines.Add(new System.Windows.Documents.LineBreak());
        head.Inlines.Add(new System.Windows.Documents.Run("Weighs almost nothing."));
        panel.Children.Add(head);

        var sub = Text("Lumen adds a dock, glass, smooth motion and widgets to your desktop, and only loads what you turn on.", "Lumen.Text.Body", dim: true);
        sub.TextAlignment = TextAlignment.Center;
        sub.MaxWidth = 470;
        sub.Margin = new Thickness(0, 12, 0, 0);
        panel.Children.Add(sub);

        var chips = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 0) };
        foreach (var c in new[] { "Around 35 MB of memory", "Undo everything in one click", "Nothing leaves your PC" })
            chips.Children.Add(Chip(c));
        panel.Children.Add(chips);
        return panel;
    }

    private static FrameworkElement Orb()
    {
        var orb = new Grid { Width = 120, Height = 120, HorizontalAlignment = HorizontalAlignment.Center };
        var ring = new Ellipse { StrokeThickness = 1, Opacity = 0.35 };
        ring.SetResourceReference(Shape.StrokeProperty, "Lumen.Brush.AccentPrimary");
        orb.Children.Add(ring);
        var ball = new Ellipse { Margin = new Thickness(16), Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 0, Opacity = 0.55, Color = Colors.DeepSkyBlue } };
        ball.SetResourceReference(Shape.FillProperty, "Lumen.Brush.AccentGradient");
        orb.Children.Add(ball);
        var shine = new Ellipse { Width = 26, Height = 18, Margin = new Thickness(36, 30, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Opacity = 0.8 };
        shine.Fill = new RadialGradientBrush(Color.FromArgb(230, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
        orb.Children.Add(shine);
        return orb;
    }

    // ---------- 2. Theme ----------

    private FrameworkElement ThemeStep()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        panel.Children.Add(Heading("Pick a look", "It changes right away. You can switch any time in Themes."));

        var mode = new Border { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 12) };
        mode.SetResourceReference(StyleProperty, "Lumen.SegmentTrack");
        var seg = new SegmentPanel();
        foreach (var (label, m) in new[] { ("Follow Windows", ThemeMode.System), ("Dark", ThemeMode.Dark), ("Light", ThemeMode.Light) })
        {
            var r = new RadioButton { Content = label, GroupName = "WelcomeMode", IsChecked = ThemeManager.Mode == m };
            r.SetResourceReference(StyleProperty, "Lumen.Segment");
            r.Checked += (_, _) =>
            {
                ThemeManager.SetMode(m);
                SaveTheme();
                _stage.Content = ThemeStep();
            };
            seg.Children.Add(r);
        }
        mode.Child = seg;
        panel.Children.Add(mode);

        var grid = new WrapPanel();
        foreach (var (file, theme, _) in ThemeManager.AvailableThemes().Take(8))
        {
            bool inUse = string.Equals(ThemeManager.ActiveFile, file, StringComparison.OrdinalIgnoreCase);
            var stack = new StackPanel();
            stack.Children.Add(new Viewbox { Child = ThemeCard.Preview(theme, 200, 112), Width = 150, Height = 84 });
            var name = Text(theme.Name, "Lumen.Text.Caption");
            name.Margin = new Thickness(2, 6, 0, 0);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.TextWrapping = TextWrapping.NoWrap;
            name.MaxWidth = 150;
            if (inUse) name.SetResourceReference(TextBlock.ForegroundProperty, "Lumen.Brush.AccentPrimary");
            stack.Children.Add(name);

            var card = new Border { Child = stack, Padding = new Thickness(6), Margin = new Thickness(0, 0, 10, 10), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1.5), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            card.SetResourceReference(Border.BorderBrushProperty, inUse ? "Lumen.Brush.AccentGradient" : "Lumen.Brush.Border");
            System.Windows.Automation.AutomationProperties.SetName(card, $"Use {theme.Name}");
            var pick = file;
            card.MouseLeftButtonUp += (_, _) => UseTheme(pick);
            grid.Children.Add(card);
        }
        panel.Children.Add(grid);
        return panel;
    }

    private void UseTheme(string file)
    {
        try
        {
            ThemeManager.UseTheme(file);
            SaveTheme();
            _stage.Content = ThemeStep();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
        }
    }

    private void SaveTheme()
    {
        App.Settings.ThemeMode = ThemeManager.Mode;
        App.Settings.DarkTheme = ThemeManager.DarkTheme;
        App.Settings.LightTheme = ThemeManager.LightTheme;
        App.Settings.Save();
        (Owner as ThemePreviewWindow ?? Application.Current.MainWindow as ThemePreviewWindow)?.RefreshLook();
    }

    // ---------- 3. Modules (and permission) ----------

    private FrameworkElement ModulesStep()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        panel.Children.Add(Heading("Pick what you want", "Only what you turn on is loaded. Everything else costs nothing."));

        var card = new GlassCard { Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(18, 8, 18, 8) };
        var list = new StackPanel();
        for (int i = 0; i < Choices.Length; i++)
        {
            var c = Choices[i];
            if (i > 0)
            {
                var line = new Border();
                line.SetResourceReference(StyleProperty, "Lumen.Divider");
                list.Children.Add(line);
            }
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Text(c.Name, "Lumen.Text.Body"));
            words.Children.Add(Text($"{c.Note} · about {c.Mb} MB", "Lumen.Text.Caption"));
            row.Children.Add(words);
            var toggle = new LumenToggle { IsChecked = _picked[c.Id], HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(toggle, c.Name);
            var id = c.Id;
            toggle.Checked += (_, _) => { _picked[id] = true; ShowRam(); };
            toggle.Unchecked += (_, _) => { _picked[id] = false; ShowRam(); };
            row.Children.Add(toggle);
            list.Children.Add(row);
        }
        card.Content = list;
        panel.Children.Add(card);

        var foot = new Grid { Margin = new Thickness(2, 12, 0, 0) };
        _ramText = Text("", "Lumen.Text.Body");
        _ramText.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(_ramText);
        var startup = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var startText = Text("Start with Windows", "Lumen.Text.Body");
        startText.VerticalAlignment = VerticalAlignment.Center;
        startText.Margin = new Thickness(0, 0, 10, 0);
        startup.Children.Add(startText);
        _startup = new LumenToggle { IsChecked = _startup?.IsChecked ?? true, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(_startup, "Start with Windows");
        startup.Children.Add(_startup);
        foot.Children.Add(startup);
        panel.Children.Add(foot);

        // The permission, as a small note (Abhinav asked for a short warning, not a wall of text).
        var warn = Text("Turning these on lets Lumen draw on your desktop, on top of other windows.", "Lumen.Text.Caption");
        warn.Margin = new Thickness(2, 10, 0, 0);
        panel.Children.Add(warn);

        ShowRam();
        return panel;
    }

    private void ShowRam()
    {
        if (_ramText is null) return;
        int total = BaseMb + Choices.Where(c => _picked[c.Id]).Sum(c => c.Mb);
        _ramText.Text = $"About {total} MB in total";
    }

    /// <summary>Turn on what was picked. Saying yes here is the permission to draw on the desktop.</summary>
    private void Apply()
    {
        bool anyDesktop = Choices.Any(c => c.Desktop && _picked[c.Id]);
        if (anyDesktop)
        {
            App.Settings.DesktopPermissionGiven = true;
            App.Settings.Save();
            StartupRegistration.Set(_startup?.IsChecked == true);
        }
        foreach (var c in Choices)
        {
            if (_picked[c.Id] && App.Modules.IsEnabled(c.Id)) continue;
            App.SetModule(c.Id, _picked[c.Id]); // also saves the choice, on or off
        }
        App.Settings.OnboardingDone = true;
        App.Settings.Save();
    }

    // ---------- 4. All set ----------

    private FrameworkElement DoneStep()
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 520 };
        var check = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(32), HorizontalAlignment = HorizontalAlignment.Center };
        check.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.AccentGradient");
        var tick = new Path { Data = Geometry.Parse("M4,12 L10,18 L20,6"), Stroke = Brushes.White, StrokeThickness = 3, Width = 26, Height = 26, Stretch = Stretch.Uniform, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        tick.SetResourceReference(Shape.StrokeProperty, "Lumen.Brush.TextOnAccent");
        check.Child = tick;
        panel.Children.Add(check);

        var head = Text("You're all set", "Lumen.Text.Subtitle");
        head.FontSize = 28;
        head.FontWeight = FontWeights.SemiBold;
        head.TextAlignment = TextAlignment.Center;
        head.Margin = new Thickness(0, 18, 0, 0);
        panel.Children.Add(head);

        var sub = Text("Change anything later in Settings. If something ever looks wrong, hold Shift while opening Lumen: it starts with everything off (Safe Mode).", "Lumen.Text.Body", dim: true);
        sub.TextAlignment = TextAlignment.Center;
        sub.Margin = new Thickness(0, 10, 0, 0);
        panel.Children.Add(sub);

        // Memory: measured only when asked (no background meter).
        var memory = new GlassCard { Margin = new Thickness(0, 20, 0, 0), Padding = new Thickness(18, 12, 18, 12) };
        var row = new Grid();
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Text("Lumen memory", "Lumen.Text.Caption"));
        var value = Text("Not measured yet", "Lumen.Text.Mono");
        value.SetResourceReference(TextBlock.ForegroundProperty, "Lumen.Brush.Success");
        words.Children.Add(value);
        row.Children.Add(words);
        var measure = new GlassButton { Variant = GlassButtonVariant.Secondary, Content = "Measure", Height = 32, Padding = new Thickness(14, 0, 14, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        measure.Click += (_, _) =>
        {
            value.Text = $"{MemoryMeter.GetPrivateWorkingSetMb():0.0} MB";
        };
        row.Children.Add(measure);
        memory.Content = row;
        panel.Children.Add(memory);

        var restore = new GlassButton { Variant = GlassButtonVariant.Ghost, Content = "Restore original Windows look", Height = 32, Padding = new Thickness(12, 0, 12, 0), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        restore.Click += (_, _) =>
        {
            foreach (var c in Choices) App.SetModule(c.Id, false);
            restore.Content = "Done. Lumen is not drawing anything now";
            restore.IsEnabled = false;
        };
        panel.Children.Add(restore);
        return panel;
    }

    // ---------- skip ----------

    private void Finish(bool apply)
    {
        if (!apply)
        {
            App.Settings.OnboardingDone = true;
            App.Settings.Save();
        }
        Close();
    }

    // ---------- small helpers ----------

    private static StackPanel Heading(string title, string sub)
    {
        var p = new StackPanel();
        var t = Text(title, "Lumen.Text.Subtitle");
        t.FontSize = 24;
        t.FontWeight = FontWeights.SemiBold;
        p.Children.Add(t);
        var s = Text(sub, "Lumen.Text.Caption");
        s.Margin = new Thickness(0, 4, 0, 0);
        p.Children.Add(s);
        return p;
    }

    private static TextBlock Text(string text, string style, bool dim = false)
    {
        var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(StyleProperty, style);
        if (dim) t.SetResourceReference(TextBlock.ForegroundProperty, "Lumen.Brush.TextSecondary");
        return t;
    }

    private static FrameworkElement Chip(string text)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var tick = new Path { Data = Geometry.Parse("M1,5 L4,8 L10,2"), StrokeThickness = 1.6, Width = 11, Height = 9, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        tick.SetResourceReference(Shape.StrokeProperty, "Lumen.Brush.Success");
        row.Children.Add(tick);
        row.Children.Add(Text(text, "Lumen.Text.Caption"));
        var chip = new Border { Child = row, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(4), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1) };
        chip.SetResourceReference(Border.BorderBrushProperty, "Lumen.Brush.Border");
        chip.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.SurfaceGlass");
        return chip;
    }

    private static FrameworkElement Glow(string colorKey, double x, double y)
    {
        var e = new Ellipse { Width = 520, Height = 520, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(x, y, 0, 0), Opacity = 0.22, IsHitTestVisible = false };
        var c = Application.Current.TryFindResource(colorKey) is Color col ? col : Colors.DeepSkyBlue;
        e.Fill = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B));
        return e;
    }
}
