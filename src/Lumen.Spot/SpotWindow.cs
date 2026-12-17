using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Lumen.Core.Desktop;
using Lumen.Core.Diagnostics;
using Path = System.Windows.Shapes.Path;

namespace Lumen.Spot;

/// <summary>
/// The Spot search window: a glass box with a search field and results under it.
/// Built the first time Spot opens, then only hidden and shown again.
/// </summary>
internal sealed class SpotWindow : Window
{
    private enum Kind { App, File, Math, Clip, Hint }

    private sealed record Result(Kind Kind, string Title, string Subtitle, string Key, Action Run, Action? RunAlt = null);

    private readonly SpotSettings _s;
    private readonly ClipboardHistory? _clips;
    private readonly Border _shell = new();
    private readonly TextBox _box = new();
    private readonly TextBlock _placeholder = new();
    private readonly StackPanel _list = new();
    private readonly TextBlock _footer = new();
    private readonly List<Result> _results = new();
    private readonly Dictionary<string, ImageSource?> _icons = new();
    private readonly DispatcherTimer _fileDelay = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private CancellationTokenSource? _fileSearch;
    private int _selected;

    public SpotWindow(SpotSettings settings, ClipboardHistory? clips)
    {
        _s = settings;
        _clips = clips;
        Title = "Lumen Spot";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Width = 680;
        SizeToContent = SizeToContent.Height;
        UseLayoutRounding = true;
        SetResourceReference(FontFamilyProperty, "Lumen.Font.Ui");
        SetResourceReference(ForegroundProperty, "Lumen.Brush.TextPrimary");

        _shell.Margin = new Thickness(20, 10, 20, 30);
        _shell.CornerRadius = new CornerRadius(20);
        _shell.BorderThickness = new Thickness(1);
        _shell.Padding = new Thickness(10);
        _shell.SetResourceReference(Border.BorderBrushProperty, "Lumen.Brush.GlassEdge");
        _shell.Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 6, Opacity = 0.4, Color = Colors.Black };

        var root = new StackPanel();

        // Search row: magnifier, field, hint.
        var searchRow = new Grid { Margin = new Thickness(8, 4, 8, 4) };
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition());
        var glass = new Path
        {
            Data = Geometry.Parse("M7,2 A5,5 0 1 0 7,12 A5,5 0 1 0 7,2 Z M10.5,10.5 L14,14"), Width = 20, Height = 20,
            Stretch = Stretch.Uniform, StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 0),
        };
        glass.SetResourceReference(Shape.StrokeProperty, "Lumen.Brush.TextSecondary");
        searchRow.Children.Add(glass);

        var field = new Grid();
        _box.FontSize = 22;
        _box.Background = Brushes.Transparent;
        _box.BorderThickness = new Thickness(0);
        _box.Padding = new Thickness(0, 6, 0, 6);
        _box.VerticalContentAlignment = VerticalAlignment.Center;
        _box.MaxLength = 200;
        _box.SetResourceReference(Control.ForegroundProperty, "Lumen.Brush.TextPrimary");
        _box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Lumen.Brush.AccentPrimary");
        _box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.SelectionBrushProperty, "Lumen.Brush.AccentPrimary");
        System.Windows.Automation.AutomationProperties.SetName(_box, "Spot search");
        _box.TextChanged += (_, _) => Guard(Search);
        _placeholder.Text = "Search apps, files, or type math";
        _placeholder.FontSize = 22;
        _placeholder.IsHitTestVisible = false;
        _placeholder.VerticalAlignment = VerticalAlignment.Center;
        _placeholder.Margin = new Thickness(2, 0, 0, 0);
        _placeholder.SetResourceReference(TextBlock.ForegroundProperty, "Lumen.Brush.TextDisabled");
        field.Children.Add(_placeholder);
        field.Children.Add(_box);
        Grid.SetColumn(field, 1);
        searchRow.Children.Add(field);
        root.Children.Add(searchRow);

        _list.Margin = new Thickness(0, 6, 0, 0);
        root.Children.Add(_list);

        _footer.Margin = new Thickness(10, 8, 10, 2);
        _footer.FontSize = 11.5;
        _footer.SetResourceReference(TextBlock.ForegroundProperty, "Lumen.Brush.TextDisabled");
        root.Children.Add(_footer);

        _shell.Child = root;
        Content = _shell;

        PreviewKeyDown += (_, e) => Guard(() => OnKey(e));
        Deactivated += (_, _) => HideSpot();
        _fileDelay.Tick += (_, _) => Guard(StartFileSearch);
        Lumen.Core.Theming.ThemeEngine.ThemeChanged += OnTheme;
        Closed += (_, _) => Lumen.Core.Theming.ThemeEngine.ThemeChanged -= OnTheme;
        SourceInitialized += (_, _) => HideFromAltTab();
        ApplyLook();
    }

    private void OnTheme(Lumen.Core.Theming.ThemeDefinition _) => ApplyLook();

    private void ApplyLook()
    {
        var c = TryFindResource("Lumen.Color.Background") is Color bg ? bg : Color.FromRgb(11, 15, 26);
        c.A = 244;
        var fill = new SolidColorBrush(c);
        fill.Freeze();
        _shell.Background = fill;
    }

    // ---------- show / hide ----------

    public void ShowSpot()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + area.Height * 0.2;
        _box.Text = "";
        Search();
        Show();
        Activate();
        _box.Focus();
        Keyboard.Focus(_box);

        if (Effects.AnimationsOn)
        {
            var d = new Duration(TimeSpan.FromMilliseconds(180));
            var move = new TranslateTransform(0, -8);
            _shell.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, d) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            _shell.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, d));
        }

        AppIndex.RefreshIfOld(() => Dispatcher.BeginInvoke(() => Guard(() => { if (IsVisible) Search(); })));
    }

    public void HideSpot()
    {
        if (!IsVisible) return;
        _fileDelay.Stop();
        _fileSearch?.Cancel();
        Hide();
        _list.Children.Clear();
        _results.Clear();
        _icons.Clear();
        // Spot is used in short bursts: hand the memory it used back to Windows once it is closed.
        Dispatcher.BeginInvoke(MemoryMeter.TrimWorkingSet, DispatcherPriority.ApplicationIdle);
    }

    // ---------- keys ----------

    private void OnKey(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                HideSpot();
                e.Handled = true;
                break;
            case Key.Down:
                Select(_selected + 1);
                e.Handled = true;
                break;
            case Key.Up:
                Select(_selected - 1);
                e.Handled = true;
                break;
            case Key.Enter:
                bool alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
                Run(_selected, alt);
                e.Handled = true;
                break;
        }
    }

    private void Select(int index)
    {
        if (_results.Count == 0) return;
        _selected = (index % _results.Count + _results.Count) % _results.Count;
        for (int i = 0; i < _list.Children.Count; i++)
        {
            if (_list.Children[i] is Border row)
            {
                if (i == _selected) row.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.SurfaceRaised");
                else row.Background = Brushes.Transparent;
            }
        }
    }

    private void Run(int index, bool alt)
    {
        if (index < 0 || index >= _results.Count) return;
        var r = _results[index];
        if (r.Kind == Kind.Hint) return;
        HideSpot();
        try
        {
            if (alt && r.RunAlt is not null) r.RunAlt();
            else r.Run();
        }
        catch (Exception ex)
        {
            SpotModule.OnError?.Invoke(ex);
        }
    }

    // ---------- search ----------

    private void Search()
    {
        var q = _box.Text.Trim();
        _placeholder.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _fileDelay.Stop();
        _fileSearch?.Cancel();
        _results.Clear();

        if (q.Length == 0)
        {
            ShowStart();
            return;
        }

        // Clipboard: "clip" or "clip something".
        if (_clips is not null && (q.Equals("clip", StringComparison.OrdinalIgnoreCase) || q.StartsWith("clip ", StringComparison.OrdinalIgnoreCase)))
        {
            var filter = q.Length > 5 ? q[5..].Trim() : "";
            foreach (var text in _clips.Items.Where(t => filter.Length == 0 || t.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).Take(_s.MaxResults))
                _results.Add(ClipResult(text));
            if (_results.Count == 0) _results.Add(new Result(Kind.Hint, "Nothing copied yet", "Copy some text and it shows up here", "", () => { }));
            Draw("Enter copies it again   ·   Esc closes");
            return;
        }

        if (_s.Calculator && Calc.TryEvaluate(q, out var value))
        {
            var text = Calc.Format(value);
            _results.Add(new Result(Kind.Math, text, $"{q} =   ·   Enter copies the answer", "math", () => CopyText(text)));
        }

        if (_s.SearchApps)
        {
            var apps = AppIndex.Apps
                .Select(a => (App: a, Score: Score(a.Name, q)))
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score + Bonus(x.App.ParsingName))
                .ThenBy(x => x.App.Name.Length)
                .Take(_s.MaxResults);
            foreach (var (app, _) in apps) _results.Add(AppResult(app));
        }

        Draw(_results.Count > 0 && _results[0].Kind == Kind.Math ? "Enter copies the answer   ·   Esc closes" : Footer());
        if (_s.SearchFiles && q.Length >= 2 && !q.StartsWith("=")) _fileDelay.Start();
    }

    private void ShowStart()
    {
        // Most used apps first, then a short tip.
        if (_s.SearchApps)
        {
            var top = AppIndex.Apps
                .Where(a => _s.Launches.ContainsKey(a.ParsingName))
                .OrderByDescending(a => _s.Launches[a.ParsingName])
                .Take(Math.Min(5, _s.MaxResults));
            foreach (var a in top) _results.Add(AppResult(a));
        }
        if (_clips is { Items.Count: > 0 })
            _results.Add(new Result(Kind.Hint, "Type clip to see what you copied", $"{_clips.Items.Count} items, kept only until Lumen closes", "", () => { }));
        Draw(_results.Count == 0 ? "Type to search   ·   Esc closes" : Footer());
    }

    private string Footer() =>
        "Enter opens   ·   Ctrl+Enter shows the file location   ·   Esc closes";

    private void StartFileSearch()
    {
        _fileDelay.Stop();
        var q = _box.Text.Trim();
        if (q.Length < 2) return;
        _fileSearch?.Cancel();
        var cts = new CancellationTokenSource();
        _fileSearch = cts;
        int max = Math.Max(3, _s.MaxResults / 2);
        Task.Run(() => FileSearch.Find(q, max, cts.Token)).ContinueWith(t =>
        {
            if (cts.IsCancellationRequested || t.Result.Count == 0) return;
            Dispatcher.BeginInvoke(() => Guard(() =>
            {
                if (cts.IsCancellationRequested || _box.Text.Trim() != q) return;
                int room = _s.MaxResults + max - _results.Count;
                foreach (var hit in t.Result.Take(Math.Max(0, room))) _results.Add(FileResult(hit));
                Draw(Footer());
            }));
        }, TaskScheduler.Default);
    }

    /// <summary>How well an app name matches what was typed. 0 = not at all.</summary>
    private static int Score(string name, string q)
    {
        if (name.Equals(q, StringComparison.CurrentCultureIgnoreCase)) return 1000;
        if (name.StartsWith(q, StringComparison.CurrentCultureIgnoreCase)) return 800;
        // Start of any word: "code" matches "Visual Studio Code".
        var words = name.Split(' ', '-', '_', '.');
        if (words.Any(w => w.StartsWith(q, StringComparison.CurrentCultureIgnoreCase))) return 600;
        // Initials: "vsc" matches "Visual Studio Code".
        var initials = new string(words.Where(w => w.Length > 0).Select(w => char.ToLowerInvariant(w[0])).ToArray());
        if (q.Length >= 2 && initials.StartsWith(q.ToLowerInvariant())) return 500;
        if (name.Contains(q, StringComparison.CurrentCultureIgnoreCase)) return 400;
        // Letters in order, starting at a word and close together: "chrm" matches "Chrome",
        // but "code" does not match "Microsoft Edge".
        if (q.Length >= 3)
        {
            var lower = name.ToLowerInvariant();
            var lq = q.ToLowerInvariant();
            for (int start = 0; start < lower.Length; start++)
            {
                bool wordStart = start == 0 || !char.IsLetterOrDigit(lower[start - 1]);
                if (!wordStart || lower[start] != lq[0]) continue;
                int i = 1, end = start + 1;
                for (; end < lower.Length && i < lq.Length && end - start < lq.Length * 2 + 2; end++)
                    if (lower[end] == lq[i]) i++;
                if (i == lq.Length) return 200;
            }
        }
        return 0;
    }

    private int Bonus(string key) => _s.Launches.TryGetValue(key, out var n) ? Math.Min(n * 15, 150) : 0;

    // ---------- results ----------

    private Result AppResult(AppEntry a) => new(Kind.App, a.Name, "App", a.ParsingName, () =>
    {
        _s.Launches[a.ParsingName] = _s.Launches.GetValueOrDefault(a.ParsingName) + 1;
        _s.Save();
        LaunchApp(a.ParsingName);
    });

    private Result FileResult(FileHit hit) => new(hit.IsFolder ? Kind.File : Kind.File, hit.Name, ShortPath(hit.Path), hit.Path,
        () => { if (FileSearch.Exists(hit)) Process.Start(new ProcessStartInfo(hit.Path) { UseShellExecute = true }); },
        () => { if (FileSearch.Exists(hit)) Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select,", hit.Path }, UseShellExecute = false }); });

    private Result ClipResult(string text)
    {
        var line = text.Replace("\r", " ").Replace("\n", " ").Trim();
        if (line.Length > 90) line = line[..90] + "…";
        return new Result(Kind.Clip, line, $"{text.Length} characters", "clip", () => CopyText(text));
    }

    /// <summary>Open an app from the Start menu list. Store apps open through Windows' Apps folder.</summary>
    private static void LaunchApp(string parsingName)
    {
        if (System.IO.Path.IsPathRooted(parsingName) && File.Exists(parsingName))
        {
            Process.Start(new ProcessStartInfo(parsingName) { UseShellExecute = true });
            return;
        }
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "shell:AppsFolder\\" + parsingName }, UseShellExecute = false });
    }

    private void CopyText(string text)
    {
        if (_clips is not null) _clips.Pause = true;
        try { Clipboard.SetText(text); }
        finally { if (_clips is not null) Dispatcher.BeginInvoke(() => _clips.Pause = false, DispatcherPriority.Background); }
    }

    private static string ShortPath(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dir = System.IO.Path.GetDirectoryName(path) ?? path;
        return dir.StartsWith(home, StringComparison.OrdinalIgnoreCase) ? "~" + dir[home.Length..] : dir;
    }

    private void Draw(string footer)
    {
        _list.Children.Clear();
        for (int i = 0; i < _results.Count; i++) _list.Children.Add(Row(_results[i], i));
        _list.Visibility = _results.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        _footer.Text = footer;
        _selected = 0;
        Select(0);
    }

    private FrameworkElement Row(Result r, int index)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(IconFor(r));

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        var title = new TextBlock { Text = r.Title, FontSize = r.Kind == Kind.Math ? 20 : 14.5, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis };
        if (r.Kind == Kind.Math) title.SetResourceReference(TextBlock.FontFamilyProperty, "Lumen.Font.Mono");
        words.Children.Add(title);
        var sub = new TextBlock { Text = r.Subtitle, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "Lumen.Brush.TextSecondary");
        words.Children.Add(sub);
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);

        var row = new Border { Child = grid, Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(12), Background = Brushes.Transparent, Cursor = r.Kind == Kind.Hint ? null : Cursors.Hand };
        System.Windows.Automation.AutomationProperties.SetName(row, r.Title);
        row.MouseEnter += (_, _) => Select(index);
        row.MouseLeftButtonUp += (_, _) => Run(index, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
        return row;
    }

    private FrameworkElement IconFor(Result r)
    {
        const double size = 32;
        if (r.Kind is Kind.App or Kind.File)
        {
            var key = r.Kind == Kind.App ? "shell:AppsFolder\\" + r.Key : r.Key;
            if (!_icons.TryGetValue(key, out var icon))
            {
                icon = AppIcons.Load(key, 32);
                if (_icons.Count > 200) _icons.Clear();
                _icons[key] = icon;
            }
            if (icon is not null) return new Image { Source = icon, Width = size, Height = size };
        }

        string data = r.Kind switch
        {
            Kind.Math => "M3,2 L13,2 L13,14 L3,14 Z M5,4 L11,4 L11,6 L5,6 Z M5,9 L6,9 M8,9 L9,9 M5,12 L6,12 M8,12 L9,12 M11,9 L11,12",
            Kind.Clip => "M5,3 L4,3 L4,15 L12,15 L12,3 L11,3 M6,2 L10,2 L10,4 L6,4 Z",
            Kind.Hint => "M8,2 A6,6 0 1 0 8.01,2 Z M8,7 L8,11 M8,5 L8,5.2",
            _ => "M3,2 L10,2 L13,5 L13,14 L3,14 Z",
        };
        var path = new Path
        {
            Data = Geometry.Parse(data), Width = 18, Height = 18, Stretch = Stretch.Uniform, StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        path.SetResourceReference(Shape.StrokeProperty, r.Kind == Kind.Math ? "Lumen.Brush.AccentPrimary" : "Lumen.Brush.TextSecondary");
        var tile = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(9), Child = path };
        tile.SetResourceReference(Border.BackgroundProperty, "Lumen.Brush.SurfaceRaised");
        return tile;
    }

    // ---------- helpers ----------

    private static void Guard(Action a)
    {
        try { a(); }
        catch (Exception ex) { SpotModule.OnError?.Invoke(ex); }
    }

    private void HideFromAltTab()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x80); // WS_EX_TOOLWINDOW
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}
