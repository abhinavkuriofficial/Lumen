using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Lumen.Core.Desktop;
using Lumen.Core.Modules;
using Microsoft.Win32;

namespace Lumen.Pill;

/// <summary>
/// Lumen.Pill: one small shape at the top of the screen. It shows up only when something is happening:
/// music playing, a focus timer running, or the charger just plugged in. Otherwise it is hidden.
/// Event-driven: Windows tells us about songs and power changes. The only ticking clock is the
/// one-second timer while a focus timer runs (or the music card is open), and it stops right after.
/// </summary>
public sealed class PillModule : ILumenModule
{
    private enum Peek { None, Charging, TimerDone, Preview }

    private PillSettings? _settings;
    private PillWindow? _window;
    private MediaWatcher? _media;

    // Timer state
    private DateTime _timerEnd;
    private TimeSpan _timerLeftWhenPaused;
    private bool _timerRunning, _timerPaused;
    private TextBlock? _timerText;

    // What is on screen
    private bool _expanded;
    private Peek _peek;
    private bool _musicLinger; // music just paused: keep it a moment, then hide
    private Action<NowPlaying>? _updateMusicTime;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _peekEnd = new();
    private readonly DispatcherTimer _collapse = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private bool _wasOnPower;

    public string Id => "pill";
    public string DisplayName => "Pill";
    public string Description => "Music, timers and charging in one small shape at the top.";
    public bool IsLoaded { get; private set; }

    public static Action<Exception>? OnError { get; set; }

    public PillSettings Settings => _settings ??= PillSettings.Load();

    /// <summary>For the settings page: is a timer running, and how long is left.</summary>
    public bool TimerRunning => _timerRunning;
    public bool TimerPaused => _timerPaused;
    public TimeSpan TimerLeft => !_timerRunning ? TimeSpan.Zero : _timerPaused ? _timerLeftWhenPaused : Max0(_timerEnd - DateTime.Now);

    public event Action? TimerChanged;

    public PillModule()
    {
        _tick.Tick += (_, _) => Guard(OnTick);
        _peekEnd.Tick += (_, _) => Guard(EndPeek);
        _collapse.Tick += (_, _) => Guard(() =>
        {
            _collapse.Stop();
            if (_window is { IsMouseOnPill: false } && _expanded) { _expanded = false; Render(); }
        });
    }

    public void Load()
    {
        if (IsLoaded) return;
        IsLoaded = true;
        MediaWatcher.OnError = OnError;

        _window = new PillWindow(Settings);
        _window.PillEnter += () => Guard(() => { _collapse.Stop(); if (Settings.ExpandOn == PillExpand.Hover) Expand(true); });
        _window.PillLeave += () => Guard(() => _collapse.Start());
        _window.PillClick += () => Guard(() => Expand(!_expanded || Settings.ExpandOn == PillExpand.Hover));

        _media = new MediaWatcher(Dispatcher.CurrentDispatcher);
        _media.Changed += OnMusic;
        _ = _media.StartAsync();

        _wasOnPower = OnPower();
        SystemEvents.PowerModeChanged += OnPowerChanged;
        GameMode.Changed += OnGameMode;
        Render();
    }

    public void Unload()
    {
        SystemEvents.PowerModeChanged -= OnPowerChanged;
        GameMode.Changed -= OnGameMode;
        _tick.Stop();
        _peekEnd.Stop();
        _collapse.Stop();
        _media?.Dispose();
        _media = null;
        _window?.Close();
        _window = null;
        _timerRunning = false;
        IsLoaded = false;
    }

    /// <summary>Save and redraw with new options from the settings page.</summary>
    public void ApplySettings()
    {
        Settings.Save();
        if (_window is null) return;
        Guard(() =>
        {
            _window.ApplyLook();
            Render();
        });
    }

    /// <summary>Show a short sample so the user can see their changes.</summary>
    public void Preview() => Guard(() => ShowPeek(Peek.Preview));

    /// <summary>After a look change: redraw what is showing, or show a short sample if the Pill is hidden.</summary>
    public void PreviewIfHidden() => Guard(() =>
    {
        if (_visible && _peek != Peek.Preview) Render();
        else ShowPeek(Peek.Preview);
    });

    private bool _visible;

    // ---------- Timer ----------

    public void StartTimer(int minutes)
    {
        Settings.TimerMinutes = Math.Clamp(minutes, 1, 180);
        Settings.Save();
        _timerEnd = DateTime.Now.AddMinutes(Settings.TimerMinutes);
        _timerRunning = true;
        _timerPaused = false;
        _peek = Peek.None;
        Guard(Render);
        TimerChanged?.Invoke();
    }

    public void StopTimer()
    {
        _timerRunning = false;
        _timerPaused = false;
        _expanded = false;
        Guard(Render);
        TimerChanged?.Invoke();
    }

    public void PauseResumeTimer()
    {
        if (!_timerRunning) return;
        if (_timerPaused)
        {
            _timerEnd = DateTime.Now + _timerLeftWhenPaused;
            _timerPaused = false;
        }
        else
        {
            _timerLeftWhenPaused = Max0(_timerEnd - DateTime.Now);
            _timerPaused = true;
        }
        Guard(Render);
        TimerChanged?.Invoke();
    }

    private void AddFiveMinutes()
    {
        if (_timerPaused) _timerLeftWhenPaused += TimeSpan.FromMinutes(5);
        else _timerEnd = _timerEnd.AddMinutes(5);
        OnTick();
    }

    private void OnTick()
    {
        if (_timerRunning && !_timerPaused)
        {
            var left = _timerEnd - DateTime.Now;
            if (left <= TimeSpan.Zero)
            {
                _timerRunning = false;
                System.Media.SystemSounds.Asterisk.Play();
                TimerChanged?.Invoke();
                ShowPeek(Peek.TimerDone);
                return;
            }
            if (_timerText is not null) _timerText.Text = PillViews.Clock(left);
        }
        if (_expanded && _media?.Current is { } now) _updateMusicTime?.Invoke(now);
    }

    // ---------- Events from Windows ----------

    private void OnMusic(NowPlaying? now) => Guard(() =>
    {
        if (now is { IsPlaying: false })
        {
            // Paused: show it for a moment so the change is visible, then step away.
            _musicLinger = true;
            Render();
            StartPeekClock();
            return;
        }
        _musicLinger = false;
        Render();
    });

    private void OnPowerChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.StatusChange) return;
        _window?.Dispatcher.BeginInvoke(() => Guard(() =>
        {
            bool onPower = OnPower();
            if (onPower && !_wasOnPower && Settings.ShowCharging && HasBattery()) ShowPeek(Peek.Charging);
            _wasOnPower = onPower;
        }));
    }

    private void OnGameMode(bool _) => _window?.Dispatcher.BeginInvoke(() => Guard(Render));

    // ---------- What to show ----------

    private void ShowPeek(Peek peek)
    {
        _peek = peek;
        _expanded = false;
        Render();
        StartPeekClock(peek == Peek.TimerDone ? 2 : 1);
    }

    private void StartPeekClock(double factor = 1)
    {
        _peekEnd.Stop();
        _peekEnd.Interval = TimeSpan.FromSeconds(Settings.AutoCollapseSeconds * factor);
        _peekEnd.Start();
    }

    private void EndPeek()
    {
        _peekEnd.Stop();
        _peek = Peek.None;
        _musicLinger = false;
        Render();
    }

    private void Expand(bool on)
    {
        if (_expanded == on) return;
        _expanded = on;
        Render();
    }

    /// <summary>Decide what the Pill shows right now and draw it. Hides when there is nothing to show.</summary>
    private void Render()
    {
        if (_window is null) return;
        _timerText = null;
        _updateMusicTime = null;
        var s = Settings;
        var accent = PillViews.Accent(s, _window);
        var music = s.ShowMusic ? _media?.Current : null;
        bool musicVisible = music is not null && (music.IsPlaying || _musicLinger || _expanded);
        bool timerVisible = s.ShowTimer && _timerRunning;

        FrameworkElement? view = null;
        bool expanded = false;

        if (GameMode.IsActive && _peek != Peek.Preview)
        {
            view = null; // a full-screen game or video: stay out of the way
        }
        else if (_peek == Peek.Charging)
        {
            view = PillViews.Peek(s, PillViews.BatteryIcon, "Lumen.Brush.Success", "Charging", $"{BatteryPercent()}%", "Lumen.Brush.Success");
        }
        else if (_peek == Peek.TimerDone)
        {
            view = PillViews.Peek(s, PillViews.BellIcon, "Lumen.Brush.Warning", "Time's up", "", "");
        }
        else if (_peek == Peek.Preview)
        {
            view = music is not null
                ? PillViews.MusicCompact(s, music, accent)
                : PillViews.Peek(s, PillViews.SparkIcon, "Lumen.Brush.AccentPrimary", "Lumen Pill", "Preview", "Lumen.Brush.TextSecondary");
        }
        else if (timerVisible)
        {
            var left = TimerLeft;
            expanded = _expanded;
            view = expanded
                ? PillViews.TimerExpanded(s, left, _timerPaused, () => Guard(PauseResumeTimer), () => Guard(StopTimer), () => Guard(AddFiveMinutes), out _timerText)
                : PillViews.TimerCompact(s, left, _timerPaused, out _timerText);
        }
        else if (musicVisible)
        {
            expanded = _expanded;
            if (expanded)
            {
                view = PillViews.MusicExpanded(s, music!, accent,
                    () => _media?.Previous(), () => _media?.PlayPause(), () => _media?.Next(), out var update);
                _updateMusicTime = update;
                update(music!);
            }
            else
            {
                view = PillViews.MusicCompact(s, music!, accent);
            }
        }

        _visible = view is not null;
        if (view is null)
        {
            _expanded = false;
            _window.Vanish();
        }
        else
        {
            _window.Present(view, expanded);
        }

        // Tick only while something on screen counts seconds.
        bool needTick = (timerVisible && !_timerPaused) || (_timerRunning && !_timerPaused) || (_updateMusicTime is not null && music?.IsPlaying == true);
        if (needTick && !_tick.IsEnabled) _tick.Start();
        else if (!needTick) _tick.Stop();
    }

    // ---------- helpers ----------

    private static TimeSpan Max0(TimeSpan t) => t < TimeSpan.Zero ? TimeSpan.Zero : t;

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) { OnError?.Invoke(ex); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    private static bool OnPower() => GetSystemPowerStatus(out var s) && s.ACLineStatus == 1;
    private static bool HasBattery() => GetSystemPowerStatus(out var s) && (s.BatteryFlag & 128) == 0 && s.BatteryFlag != 255;
    private static int BatteryPercent() => GetSystemPowerStatus(out var s) && s.BatteryLifePercent <= 100 ? s.BatteryLifePercent : 0;
}
