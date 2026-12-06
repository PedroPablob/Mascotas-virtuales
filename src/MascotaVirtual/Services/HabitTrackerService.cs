using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MascotaVirtual.Models;

namespace MascotaVirtual.Services;

public sealed class HabitTrackerService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly string[] ColdStartPopularTargets =
    {
        "Google Chrome",
        "Microsoft Edge",
        "Visual Studio Code",
        "Spotify",
        "Discord"
    };

    private readonly string _habitsPath;
    private readonly SettingsService _settings;
    private readonly SystemHelperService _systemHelper;
    private readonly Func<DateTime> _utcNow;
    private readonly Func<TimeSpan> _systemUptime;
    private readonly Func<string, bool> _isProcessRunning;

    private string? _lastForegroundProcess;
    private DateTime _lastTickUtc;
    private DateTime _lastSaveUtc;
    private readonly DateTime _serviceStartedUtc;
    private double _continuousWorkSecondsWithoutMusic;

    public string CurrentBootSessionId { get; }
    public HabitStore Store { get; private set; }

    public HabitTrackerService(
        SettingsService settings,
        SystemHelperService systemHelper,
        string? customHabitsPath = null,
        Func<DateTime>? utcNowProvider = null,
        Func<TimeSpan>? systemUptimeProvider = null,
        Func<string, bool>? isProcessRunningProvider = null)
    {
        _settings = settings;
        _systemHelper = systemHelper;
        _utcNow = utcNowProvider ?? (() => DateTime.UtcNow);
        _systemUptime = systemUptimeProvider ?? (() => TimeSpan.FromMilliseconds(Environment.TickCount64));
        _isProcessRunning = isProcessRunningProvider ?? _systemHelper.IsProcessRunning;

        _habitsPath = customHabitsPath ?? Path.Combine(settings.DataDirectory, "habits.json");
        _serviceStartedUtc = _utcNow();
        _lastTickUtc = _serviceStartedUtc;
        _lastSaveUtc = _serviceStartedUtc;

        CurrentBootSessionId = ComputeBootSessionId(_utcNow(), _systemUptime());
        Store = Load();

        if (!string.Equals(Store.LastBootSessionId, CurrentBootSessionId, StringComparison.Ordinal))
        {
            Store.LastBootSessionId = CurrentBootSessionId;
            Store.TotalBootSessionsObserved++;
            Save();
        }
    }

    public static string ComputeBootSessionId(DateTime utcNow, TimeSpan uptime)
    {
        var bootTime = utcNow - uptime;
        // Bucket to 5-minute window so minor tick drift keeps the same boot ID.
        long bucketTicks = bootTime.Ticks / TimeSpan.FromMinutes(5).Ticks;
        return $"boot-{bucketTicks}";
    }

    public HabitStore Load()
    {
        try
        {
            if (File.Exists(_habitsPath))
            {
                var json = File.ReadAllText(_habitsPath);
                var loaded = JsonSerializer.Deserialize<HabitStore>(json, JsonOptions);
                if (loaded is not null)
                {
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to fresh store.
        }

        return new HabitStore();
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(_habitsPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }
            var json = JsonSerializer.Serialize(Store, JsonOptions);
            File.WriteAllText(_habitsPath, json);
            _lastSaveUtc = _utcNow();
        }
        catch
        {
            // Ignore write error gracefully.
        }
    }

    public void PollTick(bool isMusicCurrentlyPlaying = false)
    {
        var now = _utcNow();
        double elapsed = Math.Clamp((now - _lastTickUtc).TotalSeconds, 0, 30);
        _lastTickUtc = now;

        var fg = _systemHelper.GetForegroundAppInfo();
        if (fg is not null)
        {
            RecordAppObservation(fg, elapsed, now);
            _continuousWorkSecondsWithoutMusic = isMusicCurrentlyPlaying
                ? 0
                : _continuousWorkSecondsWithoutMusic + elapsed;
        }

        if (isMusicCurrentlyPlaying)
        {
            int localHour = now.ToLocalTime().Hour;
            Store.Music.HourlyMusicMinutes[localHour] += (int)Math.Round(elapsed / 60.0 + 0.45);
        }

        if ((now - _lastSaveUtc).TotalSeconds >= 60)
        {
            Save();
        }
    }

    public void RecordAppObservation(ForegroundAppInfo app, double elapsedSeconds, DateTime? observationUtc = null)
    {
        var now = observationUtc ?? _utcNow();
        var key = app.ProcessName.Trim();
        if (string.IsNullOrWhiteSpace(key)) return;

        if (!Store.Apps.TryGetValue(key, out var rec))
        {
            rec = new AppUsageRecord
            {
                ProcessName = key,
                DisplayName = string.IsNullOrWhiteSpace(app.DisplayName) ? key : app.DisplayName,
                ExecutablePath = app.ExecutablePath
            };
            Store.Apps[key] = rec;
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(app.DisplayName))
                rec.DisplayName = app.DisplayName;
            if (!string.IsNullOrWhiteSpace(app.ExecutablePath))
                rec.ExecutablePath = app.ExecutablePath;
        }

        rec.TotalFocusSeconds += Math.Max(0, elapsedSeconds);
        rec.LastUsedUtc = now;

        int localHour = now.ToLocalTime().Hour;
        if (rec.HourlyUsage.Length == 24)
        {
            rec.HourlyUsage[localHour]++;
        }

        if (!string.Equals(_lastForegroundProcess, key, StringComparison.OrdinalIgnoreCase))
        {
            rec.TotalSessions++;
            _lastForegroundProcess = key;
        }

        bool inStartupWindow = _systemUptime() <= TimeSpan.FromMinutes(20)
            || (now - _serviceStartedUtc) <= TimeSpan.FromMinutes(15);

        if (inStartupWindow &&
            !string.Equals(rec.LastBootSessionRecorded, CurrentBootSessionId, StringComparison.Ordinal))
        {
            rec.StartupLaunchCount++;
            rec.LastBootSessionRecorded = CurrentBootSessionId;
        }
    }

    public List<StartupAppSuggestion> GetStartupSuggestions(int maxCount = 5)
    {
        var candidates = Store.Apps.Values
            .Where(a => !a.IsIgnored && !_isProcessRunning(a.ProcessName))
            .Select(a =>
            {
                double score = (a.IsPinnedStartup ? 10_000 : 0)
                    + (a.StartupLaunchCount * 10.0)
                    + (a.TotalSessions * 2.0)
                    + (a.TotalFocusSeconds / 300.0);

                string badge = a.IsPinnedStartup
                    ? "Fijada por ti para inicio"
                    : a.StartupLaunchCount > 0
                        ? $"Usada {a.StartupLaunchCount} {(a.StartupLaunchCount == 1 ? "vez" : "veces")} al iniciar"
                        : $"{a.TotalSessions} sesiones frecuentes";

                string target = !string.IsNullOrWhiteSpace(a.ExecutablePath) && File.Exists(a.ExecutablePath)
                    ? a.ExecutablePath
                    : a.ProcessName;

                return new StartupAppSuggestion
                {
                    ProcessName = a.ProcessName,
                    DisplayName = string.IsNullOrWhiteSpace(a.DisplayName) ? a.ProcessName : a.DisplayName,
                    LaunchTarget = target,
                    ReasonBadge = badge,
                    Score = score,
                    IsPinned = a.IsPinnedStartup
                };
            })
            .Where(s => s.IsPinned || s.Score >= 2.0)
            .OrderByDescending(s => s.Score)
            .Take(maxCount)
            .ToList();

        if (candidates.Count > 0)
        {
            return candidates;
        }

        // Cold start fallback: suggest popular installed Start Menu apps not currently running.
        var installed = _systemHelper.DiscoverStartMenuApps();
        var fallback = new List<StartupAppSuggestion>();
        foreach (var targetName in ColdStartPopularTargets)
        {
            var match = installed.FirstOrDefault(i => i.Name.Contains(targetName, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(match.ShortcutPath))
            {
                fallback.Add(new StartupAppSuggestion
                {
                    ProcessName = targetName,
                    DisplayName = match.Name,
                    LaunchTarget = match.ShortcutPath,
                    ReasonBadge = "App recomendada (aún aprendiendo tus hábitos)",
                    Score = 1,
                    IsPinned = false
                });
            }
            if (fallback.Count >= maxCount) break;
        }

        return fallback;
    }

    public void SetAppPinned(string processName, bool pinned)
    {
        if (Store.Apps.TryGetValue(processName, out var rec))
        {
            rec.IsPinnedStartup = pinned;
            if (pinned) rec.IsIgnored = false;
            Save();
        }
    }

    public void SetAppIgnored(string processName, bool ignored)
    {
        if (Store.Apps.TryGetValue(processName, out var rec))
        {
            rec.IsIgnored = ignored;
            if (ignored) rec.IsPinnedStartup = false;
            Save();
        }
    }

    public void RecordMusicPlay(string query, MusicProvider provider)
    {
        if (string.IsNullOrWhiteSpace(query)) return;

        Store.Music.ProviderCounts[provider] = Store.Music.ProviderCounts.GetValueOrDefault(provider) + 1;

        var clean = query.Trim();
        Store.Music.RecentQueries.RemoveAll(q =>
            q.Query.Equals(clean, StringComparison.OrdinalIgnoreCase) && q.Provider == provider);
        Store.Music.RecentQueries.Insert(0, new MusicHistoryEntry
        {
            Query = clean,
            Provider = provider,
            PlayedAtUtc = _utcNow()
        });

        if (Store.Music.RecentQueries.Count > 12)
        {
            Store.Music.RecentQueries.RemoveRange(12, Store.Music.RecentQueries.Count - 12);
        }

        int localHour = _utcNow().ToLocalTime().Hour;
        Store.Music.HourlyMusicMinutes[localHour] = Math.Max(1, Store.Music.HourlyMusicMinutes[localHour]);
        Save();
    }

    public bool ShouldSuggestMusicNow(bool isMusicCurrentlyPlaying)
    {
        if (!_settings.Current.EnableProactiveMusicSuggestions || isMusicCurrentlyPlaying)
            return false;

        var now = _utcNow();
        if ((now - Store.Music.LastMusicSuggestionUtc) < TimeSpan.FromMinutes(45))
            return false;

        int localHour = now.ToLocalTime().Hour;
        bool historicalMusicHour = Store.Music.HourlyMusicMinutes[localHour] >= 2;
        bool longWorkStretch = _continuousWorkSecondsWithoutMusic >= 25 * 60;

        return historicalMusicHour || longWorkStretch;
    }

    public MusicSuggestion BuildMusicSuggestion(bool markAsSuggested = false)
    {
        var now = _utcNow();
        if (markAsSuggested)
        {
            Store.Music.LastMusicSuggestionUtc = now;
            _continuousWorkSecondsWithoutMusic = 0;
            Save();
        }

        var preferredProvider = Store.Music.ProviderCounts.Count > 0
            ? Store.Music.ProviderCounts.OrderByDescending(kv => kv.Value).First().Key
            : _settings.Current.PreferredMusicProvider;

        int localHour = now.ToLocalTime().Hour;
        string reason = localHour switch
        {
            >= 6 and < 12 => "Buenos días, suele venir bien algo de música para arrancar la mañana.",
            >= 12 and < 19 => "Llevas un rato trabajando. ¿Ponemos música para mantener el ritmo?",
            _ => "Para esta hora de la noche, ¿te apetece algo de música tranquila o tus favoritos?"
        };

        var moods = new List<MusicMoodOption>
        {
            new()
            {
                Key = "lofi",
                Label = "🎧 Lo-Fi / Enfoque",
                Query = _settings.Current.MusicMoodQueries.GetValueOrDefault("lofi", "lofi hip hop beats")
            },
            new()
            {
                Key = "energia",
                Label = "⚡ Energía",
                Query = _settings.Current.MusicMoodQueries.GetValueOrDefault("energia", "upbeat focus electronic mix")
            },
            new()
            {
                Key = "chill",
                Label = "🌙 Chill",
                Query = _settings.Current.MusicMoodQueries.GetValueOrDefault("chill", "chill acoustic ambient")
            },
            new()
            {
                Key = "hits",
                Label = "🔥 Hits",
                Query = _settings.Current.MusicMoodQueries.GetValueOrDefault("hits", "top hits playlist")
            }
        };

        var recent = Store.Music.RecentQueries
            .Select(r => r.Query)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(4)
            .ToList();

        return new MusicSuggestion
        {
            Reason = reason,
            RecommendedProvider = preferredProvider,
            SuggestedMoods = moods,
            RecentQueries = recent
        };
    }

    public void ResetHistory()
    {
        Store = new HabitStore
        {
            LastBootSessionId = CurrentBootSessionId,
            TotalBootSessionsObserved = 1
        };
        Save();
    }
}
