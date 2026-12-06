namespace MascotaVirtual.Models;

public sealed class AppUsageRecord
{
    public string ProcessName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string ExecutablePath { get; set; } = string.Empty;
    public double TotalFocusSeconds { get; set; }
    public int TotalSessions { get; set; }
    public int StartupLaunchCount { get; set; }
    public string LastBootSessionRecorded { get; set; } = string.Empty;
    public int[] HourlyUsage { get; set; } = new int[24];
    public DateTime LastUsedUtc { get; set; } = DateTime.UtcNow;
    public bool IsPinnedStartup { get; set; }
    public bool IsIgnored { get; set; }
}

public sealed class MusicHistoryEntry
{
    public string Query { get; set; } = string.Empty;
    public MusicProvider Provider { get; set; }
    public DateTime PlayedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class MusicHabitData
{
    public int[] HourlyMusicMinutes { get; set; } = new int[24];
    public Dictionary<MusicProvider, int> ProviderCounts { get; set; } = new();
    public List<MusicHistoryEntry> RecentQueries { get; set; } = new();
    public DateTime LastMusicSuggestionUtc { get; set; } = DateTime.MinValue;
}

public sealed class HabitStore
{
    public string LastBootSessionId { get; set; } = string.Empty;
    public int TotalBootSessionsObserved { get; set; }
    public Dictionary<string, AppUsageRecord> Apps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public MusicHabitData Music { get; set; } = new();
}

public sealed class StartupAppSuggestion
{
    public required string ProcessName { get; init; }
    public required string DisplayName { get; init; }
    public required string LaunchTarget { get; init; }
    public required string ReasonBadge { get; init; }
    public double Score { get; init; }
    public bool IsPinned { get; init; }
}
