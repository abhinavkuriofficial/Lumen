using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;

namespace Lumen.Pill;

/// <summary>What is playing right now (any app that shows in Windows' own media flyout).</summary>
public sealed record NowPlaying(string Title, string Artist, bool IsPlaying, ImageSource? Art,
    TimeSpan Position, TimeSpan Length, DateTimeOffset UpdatedAt)
{
    /// <summary>Where the song is now (Windows only tells us when something changes, so we count on from there).</summary>
    public TimeSpan CurrentPosition
    {
        get
        {
            var pos = IsPlaying ? Position + (DateTimeOffset.Now - UpdatedAt) : Position;
            return pos > Length && Length > TimeSpan.Zero ? Length : pos < TimeSpan.Zero ? TimeSpan.Zero : pos;
        }
    }
}

/// <summary>
/// Reads "Now playing" from Windows (Spotify, browsers, Media Player...).
/// Event-driven: Windows tells us when the song, play state or position changes. No polling.
/// Only reads the title, artist and cover, and can press play/pause/next/previous.
/// </summary>
internal sealed class MediaWatcher : IDisposable
{
    private readonly Dispatcher _ui;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private bool _disposed;

    /// <summary>Raised on the UI thread. Null = nothing is playing.</summary>
    public event Action<NowPlaying?>? Changed;

    public static Action<Exception>? OnError { get; set; }

    public NowPlaying? Current { get; private set; }

    public MediaWatcher(Dispatcher ui) => _ui = ui;

    public async Task StartAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (_disposed) return;
            _manager.CurrentSessionChanged += OnSessionChanged;
            Attach(_manager.GetCurrentSession());
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            // Older Windows or the media service is off: the Pill just never shows music.
            OnError?.Invoke(ex);
        }
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
    {
        Attach(sender.GetCurrentSession());
        _ = RefreshAsync();
    }

    private void Attach(GlobalSystemMediaTransportControlsSession? session)
    {
        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnMediaChanged;
            _session.PlaybackInfoChanged -= OnPlaybackChanged;
            _session.TimelinePropertiesChanged -= OnTimelineChanged;
        }
        _session = session;
        if (_session is not null)
        {
            _session.MediaPropertiesChanged += OnMediaChanged;
            _session.PlaybackInfoChanged += OnPlaybackChanged;
            _session.TimelinePropertiesChanged += OnTimelineChanged;
        }
    }

    private void OnMediaChanged(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs a) => _ = RefreshAsync();
    private void OnPlaybackChanged(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs a) => _ = RefreshAsync(keepArt: true);
    private void OnTimelineChanged(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs a) => _ = RefreshAsync(keepArt: true);

    /// <summary>Read the current song. Cover art is only re-read when the song itself changed.</summary>
    private async Task RefreshAsync(bool keepArt = false)
    {
        try
        {
            var session = _session;
            if (session is null || _disposed)
            {
                Publish(null);
                return;
            }

            var props = await session.TryGetMediaPropertiesAsync();
            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();
            if (props is null || string.IsNullOrWhiteSpace(props.Title))
            {
                Publish(null);
                return;
            }

            bool sameSong = Current is { } old && old.Title == props.Title && old.Artist == (props.Artist ?? "");
            ImageSource? art = (keepArt || sameSong) && Current is not null ? Current.Art : await ReadArtAsync(props.Thumbnail);

            Publish(new NowPlaying(
                Trim(props.Title, 80), Trim(props.Artist ?? "", 80),
                playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                art, timeline.Position, timeline.EndTime - timeline.StartTime, timeline.LastUpdatedTime));
        }
        catch (Exception ex)
        {
            OnError?.Invoke(ex);
        }
    }

    private void Publish(NowPlaying? now) => _ui.BeginInvoke(() =>
    {
        if (_disposed) return;
        Current = now;
        Changed?.Invoke(now);
    });

    /// <summary>The cover picture, decoded small (just big enough for the Pill) to save memory.</summary>
    private static async Task<ImageSource?> ReadArtAsync(Windows.Storage.Streams.IRandomAccessStreamReference? thumb)
    {
        if (thumb is null) return null;
        try
        {
            using var winStream = await thumb.OpenReadAsync();
            if (winStream.Size > 8 * 1024 * 1024) return null; // a cover is never this big
            using var stream = winStream.AsStreamForRead();
            var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            memory.Position = 0;

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 120;
            image.StreamSource = memory;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null; // broken cover: show the gradient instead
        }
    }

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max];

    // ---------- buttons ----------

    public void PlayPause() => _ = _session?.TryTogglePlayPauseAsync();
    public void Next() => _ = _session?.TrySkipNextAsync();
    public void Previous() => _ = _session?.TrySkipPreviousAsync();

    public void Dispose()
    {
        _disposed = true;
        Attach(null);
        if (_manager is not null) _manager.CurrentSessionChanged -= OnSessionChanged;
        _manager = null;
    }
}
