namespace MascotaVirtual.Models;

public enum MusicProvider
{
    Spotify,
    AppleMusic,
    YouTubeMusic
}

public sealed class NowPlayingInfo
{
    public string Title { get; init; } = string.Empty;
    public string Artist { get; init; } = string.Empty;
    public string SourceApp { get; init; } = string.Empty;
    public bool IsPlaying { get; init; }
    public MusicProvider? Provider { get; init; }

    public string DisplayText =>
        string.IsNullOrWhiteSpace(Artist)
            ? Title
            : $"{Title} — {Artist}";
}

public sealed class MusicMoodOption
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required string Query { get; init; }
}

public sealed class MusicSuggestion
{
    public required string Reason { get; init; }
    public required MusicProvider RecommendedProvider { get; init; }
    public required List<MusicMoodOption> SuggestedMoods { get; init; }
    public required List<string> RecentQueries { get; init; }
}

public sealed class MusicActionResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public MusicProvider Provider { get; init; }
}
