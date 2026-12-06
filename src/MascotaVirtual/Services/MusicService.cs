using Microsoft.Win32;
using MascotaVirtual.Models;
using Windows.Media.Control;

namespace MascotaVirtual.Services;

public sealed class MusicService
{
    private const byte VkMediaNextTrack = 0xB0;
    private const byte VkMediaPrevTrack = 0xB1;
    private const byte VkMediaPlayPause = 0xB3;
    private const byte VkVolumeMute = 0xAD;
    private const byte VkVolumeDown = 0xAE;
    private const byte VkVolumeUp = 0xAF;

    private readonly SettingsService _settings;
    private readonly SystemHelperService _systemHelper;
    private readonly HabitTrackerService _habits;

    public MusicService(
        SettingsService settings,
        SystemHelperService systemHelper,
        HabitTrackerService habits)
    {
        _settings = settings;
        _systemHelper = systemHelper;
        _habits = habits;
    }

    public string BuildLaunchUri(string query, MusicProvider provider, bool preferDesktopProtocol = true)
    {
        var trimmed = query.Trim();
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var directUri) &&
            (directUri.Scheme is "http" or "https" or "spotify"))
        {
            return trimmed;
        }

        var encoded = Uri.EscapeDataString(trimmed);
        return provider switch
        {
            MusicProvider.Spotify when preferDesktopProtocol && IsSpotifyProtocolRegistered()
                => $"spotify:search:{encoded}",
            MusicProvider.Spotify
                => $"https://open.spotify.com/search/{encoded}",
            MusicProvider.AppleMusic
                => $"https://music.apple.com/search?term={encoded}",
            MusicProvider.YouTubeMusic
                => $"https://music.youtube.com/search?q={encoded}",
            _ => $"https://open.spotify.com/search/{encoded}"
        };
    }

    public MusicActionResult PlayQuery(string query, MusicProvider? providerOverride = null)
    {
        var provider = providerOverride ?? _settings.Current.PreferredMusicProvider;
        if (string.IsNullOrWhiteSpace(query))
        {
            return OpenProviderHome(provider);
        }

        var targetUri = BuildLaunchUri(query, provider);
        bool ok = _systemHelper.LaunchTarget(targetUri);

        if (ok)
        {
            _habits.RecordMusicPlay(query, provider);
            return new MusicActionResult
            {
                Success = true,
                Provider = provider,
                Message = $"Abriendo \"{query}\" en {GetProviderDisplayName(provider)}."
            };
        }

        return new MusicActionResult
        {
            Success = false,
            Provider = provider,
            Message = $"No pude abrir {GetProviderDisplayName(provider)} para buscar \"{query}\"."
        };
    }

    public MusicActionResult OpenProviderHome(MusicProvider provider)
    {
        if (provider == MusicProvider.AppleMusic && _systemHelper.LaunchAppByName("Apple Music"))
        {
            return new MusicActionResult
            {
                Success = true,
                Provider = provider,
                Message = "Abriendo Apple Music."
            };
        }

        string target = provider switch
        {
            MusicProvider.Spotify when IsSpotifyProtocolRegistered() => "spotify:",
            MusicProvider.Spotify => "https://open.spotify.com",
            MusicProvider.AppleMusic => "https://music.apple.com",
            MusicProvider.YouTubeMusic => "https://music.youtube.com",
            _ => "https://open.spotify.com"
        };

        bool ok = _systemHelper.LaunchTarget(target);
        return new MusicActionResult
        {
            Success = ok,
            Provider = provider,
            Message = ok
                ? $"Abriendo {GetProviderDisplayName(provider)}."
                : $"No se pudo abrir {GetProviderDisplayName(provider)}."
        };
    }

    public async Task<NowPlayingInfo?> GetNowPlayingAsync()
    {
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var session = manager?.GetCurrentSession();
            if (session is null) return null;

            var media = await session.TryGetMediaPropertiesAsync();
            var playback = session.GetPlaybackInfo();
            string sourceId = session.SourceAppUserModelId ?? string.Empty;

            if (string.IsNullOrWhiteSpace(media?.Title))
                return null;

            return new NowPlayingInfo
            {
                Title = media.Title.Trim(),
                Artist = media.Artist?.Trim() ?? string.Empty,
                SourceApp = FormatSourceAppName(sourceId),
                IsPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                Provider = DetectProviderFromAppId(sourceId)
            };
        }
        catch
        {
            return null;
        }
    }

    public async Task<bool> TogglePlayPauseAsync()
    {
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var session = manager?.GetCurrentSession();
            if (session is not null && await session.TryTogglePlayPauseAsync())
            {
                return true;
            }
        }
        catch
        {
            // Fall back to media key.
        }

        _systemHelper.SendVirtualKey(VkMediaPlayPause);
        return true;
    }

    public async Task<bool> NextTrackAsync()
    {
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var session = manager?.GetCurrentSession();
            if (session is not null && await session.TrySkipNextAsync())
            {
                return true;
            }
        }
        catch
        {
            // Fall back to media key.
        }

        _systemHelper.SendVirtualKey(VkMediaNextTrack);
        return true;
    }

    public async Task<bool> PreviousTrackAsync()
    {
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var session = manager?.GetCurrentSession();
            if (session is not null && await session.TrySkipPreviousAsync())
            {
                return true;
            }
        }
        catch
        {
            // Fall back to media key.
        }

        _systemHelper.SendVirtualKey(VkMediaPrevTrack);
        return true;
    }

    public void AdjustVolume(int steps)
    {
        byte vk = steps >= 0 ? VkVolumeUp : VkVolumeDown;
        int count = Math.Clamp(Math.Abs(steps), 1, 10);
        for (int i = 0; i < count; i++)
        {
            _systemHelper.SendVirtualKey(vk);
        }
    }

    public void ToggleMute() => _systemHelper.SendVirtualKey(VkVolumeMute);

    public static string GetProviderDisplayName(MusicProvider provider) => provider switch
    {
        MusicProvider.Spotify => "Spotify",
        MusicProvider.AppleMusic => "Apple Music",
        MusicProvider.YouTubeMusic => "YouTube Music",
        _ => "Música"
    };

    private static bool IsSpotifyProtocolRegistered()
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey("spotify");
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    private static MusicProvider? DetectProviderFromAppId(string sourceId)
    {
        if (sourceId.Contains("Spotify", StringComparison.OrdinalIgnoreCase))
            return MusicProvider.Spotify;
        if (sourceId.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase) ||
            sourceId.Contains("iTunes", StringComparison.OrdinalIgnoreCase))
            return MusicProvider.AppleMusic;
        if (sourceId.Contains("YouTube", StringComparison.OrdinalIgnoreCase) ||
            sourceId.Contains("Chrome", StringComparison.OrdinalIgnoreCase) ||
            sourceId.Contains("msedge", StringComparison.OrdinalIgnoreCase))
            return MusicProvider.YouTubeMusic;
        return null;
    }

    private static string FormatSourceAppName(string sourceId)
    {
        if (string.IsNullOrWhiteSpace(sourceId)) return "Sistema";
        if (sourceId.Contains("Spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
        if (sourceId.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase)) return "Apple Music";
        if (sourceId.Contains("msedge", StringComparison.OrdinalIgnoreCase)) return "Edge";
        if (sourceId.Contains("chrome", StringComparison.OrdinalIgnoreCase)) return "Chrome";
        if (sourceId.Contains("firefox", StringComparison.OrdinalIgnoreCase)) return "Firefox";
        var exe = sourceId.Split('!').FirstOrDefault()?.Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
        return string.IsNullOrWhiteSpace(exe) ? "Reproductor" : exe;
    }
}
