using System.IO;
using MascotaVirtual.Models;
using MascotaVirtual.Services;
using Xunit;

namespace MascotaVirtual.Tests;

public sealed class HabitTrackerServiceTests
{
    [Fact]
    public void StartupLearning_RanksPinnedAndFrequentApps_AndExcludesIgnoredOrRunning()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"mv_habits_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var settings = new SettingsService(tempDir);
            var system = new SystemHelperService();
            var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "runningapp" };

            var fakeNow = new DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc);
            var fakeUptime = TimeSpan.FromMinutes(3); // Inside 20-min startup window

            var tracker = new HabitTrackerService(
                settings,
                system,
                Path.Combine(tempDir, "habits.json"),
                () => fakeNow,
                () => fakeUptime,
                proc => running.Contains(proc));

            tracker.RecordAppObservation(new ForegroundAppInfo("chrome", "Google Chrome", ""), 120, fakeNow);
            tracker.RecordAppObservation(new ForegroundAppInfo("code", "VS Code", ""), 60, fakeNow.AddSeconds(10));
            tracker.RecordAppObservation(new ForegroundAppInfo("ignoredapp", "Ignored App", ""), 300, fakeNow.AddSeconds(20));
            tracker.RecordAppObservation(new ForegroundAppInfo("runningapp", "Running App", ""), 300, fakeNow.AddSeconds(30));

            tracker.SetAppPinned("code", true);
            tracker.SetAppIgnored("ignoredapp", true);

            var suggestions = tracker.GetStartupSuggestions(5);

            Assert.Equal(2, suggestions.Count);
            Assert.Equal("code", suggestions[0].ProcessName); // Pinned comes first
            Assert.True(suggestions[0].IsPinned);
            Assert.Equal("chrome", suggestions[1].ProcessName);
            Assert.Contains("al iniciar", suggestions[1].ReasonBadge);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void MusicHabits_TriggerProactiveSuggestion_WhenHistoricalHourMatchesAndNotPlaying()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"mv_music_habits_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var settings = new SettingsService(tempDir);
            var system = new SystemHelperService();
            var nowUtc = new DateTime(2026, 12, 6, 15, 0, 0, DateTimeKind.Utc);

            var tracker = new HabitTrackerService(
                settings,
                system,
                Path.Combine(tempDir, "habits.json"),
                () => nowUtc,
                () => TimeSpan.FromHours(2),
                _ => false);

            int localHour = nowUtc.ToLocalTime().Hour;
            tracker.Store.Music.HourlyMusicMinutes[localHour] = 10;
            tracker.RecordMusicPlay("daft punk", MusicProvider.YouTubeMusic);

            Assert.False(tracker.ShouldSuggestMusicNow(isMusicCurrentlyPlaying: true));
            Assert.True(tracker.ShouldSuggestMusicNow(isMusicCurrentlyPlaying: false));

            var suggestion = tracker.BuildMusicSuggestion(markAsSuggested: true);
            Assert.Equal(MusicProvider.YouTubeMusic, suggestion.RecommendedProvider);
            Assert.Contains("daft punk", suggestion.RecentQueries);
            Assert.NotEmpty(suggestion.SuggestedMoods);

            // Cooldown prevents repeating immediately
            Assert.False(tracker.ShouldSuggestMusicNow(isMusicCurrentlyPlaying: false));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
