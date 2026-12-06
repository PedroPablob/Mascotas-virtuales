using System.IO;
using MascotaVirtual.Models;
using MascotaVirtual.Services;
using MascotaVirtual.UI;
using Xunit;

namespace MascotaVirtual.Tests;

public sealed class MusicAndBrainTests
{
    [Fact]
    public void MusicService_BuildsCorrectProviderUrls()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"mv_music_url_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var settings = new SettingsService(tempDir);
            var system = new SystemHelperService();
            var habits = new HabitTrackerService(settings, system, Path.Combine(tempDir, "habits.json"));
            var music = new MusicService(settings, system, habits);

            Assert.Equal(
                "https://open.spotify.com/search/daft%20punk",
                music.BuildLaunchUri("daft punk", MusicProvider.Spotify, preferDesktopProtocol: false));

            Assert.Equal(
                "https://music.apple.com/search?term=bad%20bunny",
                music.BuildLaunchUri("bad bunny", MusicProvider.AppleMusic, preferDesktopProtocol: false));

            Assert.Equal(
                "https://music.youtube.com/search?q=lofi%20beats",
                music.BuildLaunchUri("lofi beats", MusicProvider.YouTubeMusic, preferDesktopProtocol: false));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task Brain_ParsesSpanishCommands_MathTopmostAndPresets()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"mv_brain_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var settings = new SettingsService(tempDir);
            var characters = new CharacterRepository(tempDir);
            characters.LoadAll(CharacterRepository.ResolveBuiltInAssetsRoot());
            var system = new SystemHelperService();
            var habits = new HabitTrackerService(settings, system, Path.Combine(tempDir, "habits.json"));
            var music = new MusicService(settings, system, habits);
            var brain = new AssistantBrainService(settings, characters, system, habits, music);

            var clippy = characters.FindByName("Clippy")!;

            var switchResp = await brain.HandleUserInputAsync("cambia a bonzi", clippy);
            Assert.Equal("Bonzi", switchResp.SwitchCharacterName);

            var startupResp = await brain.HandleUserInputAsync("sugerencias de inicio", clippy);
            Assert.Equal(BrainCardType.StartupSuggestions, startupResp.CardToShow);

            var timerResp = await brain.HandleUserInputAsync("pon un temporizador de 3 minutos", clippy);
            Assert.Equal(TimeSpan.FromMinutes(3), timerResp.StartTimerDuration);

            var secTimerResp = await brain.HandleUserInputAsync("en 45 segundos avísame", clippy);
            Assert.Equal(TimeSpan.FromSeconds(45), secTimerResp.StartTimerDuration);

            var hourTimerResp = await brain.HandleUserInputAsync("temporizador de 1 hora y 30 minutos", clippy);
            Assert.Equal(TimeSpan.FromMinutes(90), hourTimerResp.StartTimerDuration);

            var pomodoroResp = await brain.HandleUserInputAsync("pomodoro", clippy);
            Assert.Equal(TimeSpan.FromMinutes(25), pomodoroResp.StartTimerDuration);

            var timerPanelResp = await brain.HandleUserInputAsync("temporizador", clippy);
            Assert.Equal(BrainCardType.TimerPanel, timerPanelResp.CardToShow);

            var cancelTimerResp = await brain.HandleUserInputAsync("cancela el temporizador", clippy);
            Assert.True(cancelTimerResp.CancelActiveTimer);

            var pickerResp = await brain.HandleUserInputAsync("cambiar mascota", clippy);
            Assert.Equal(BrainCardType.CharacterPicker, pickerResp.CardToShow);

            var musicSuggestResp = await brain.HandleUserInputAsync("sugiere música", clippy);
            Assert.Equal(BrainCardType.MusicPanel, musicSuggestResp.CardToShow);

            var offTopmost = await brain.HandleUserInputAsync("deja de estar encima", clippy);
            Assert.False(offTopmost.SetAlwaysOnTop);

            var onTopmost = await brain.HandleUserInputAsync("siempre encima", clippy);
            Assert.True(onTopmost.SetAlwaysOnTop);

            var mathResp = await brain.HandleUserInputAsync("cuánto es 128 * 45", clippy);
            Assert.Contains("5760", mathResp.ReplyText);

            foreach (AiProviderPreset preset in Enum.GetValues<AiProviderPreset>())
            {
                var info = AssistantBrainService.GetPresetDefaults(preset);
                Assert.False(string.IsNullOrWhiteSpace(info.Endpoint));
                Assert.False(string.IsNullOrWhiteSpace(info.DefaultModel));
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    [Trait("Category", "LiveNetwork")]
    public async Task Brain_AnswersGeneralQuestionWithAiOutOfTheBox()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"mv_brain_ai_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var settings = new SettingsService(tempDir);
            Assert.True(settings.Current.LlmEnabled);

            var characters = new CharacterRepository(tempDir);
            characters.LoadAll(CharacterRepository.ResolveBuiltInAssetsRoot());
            var system = new SystemHelperService();
            var habits = new HabitTrackerService(settings, system, Path.Combine(tempDir, "habits.json"));
            var music = new MusicService(settings, system, habits);
            var brain = new AssistantBrainService(settings, characters, system, habits, music);

            var clippy = characters.FindByName("Clippy")!;
            var resp = await brain.HandleUserInputAsync("¿Cuál es la capital de Japón? Responde en una frase.", clippy);

            Assert.False(string.IsNullOrWhiteSpace(resp.ReplyText));
            Assert.True(
                resp.ReplyText.Contains("Tokio", StringComparison.OrdinalIgnoreCase) ||
                resp.ReplyText.Contains("Tokyo", StringComparison.OrdinalIgnoreCase),
                $"Unexpected AI answer: {resp.ReplyText}");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task SettingsAndBrain_NormalizeMissingApiKey_ReportExactError_AndTellOfflineJokes()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"mv_brain_diag_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            // Simulate user saving GoogleGemini with an empty API key
            string settingsPath = Path.Combine(tempDir, "settings.json");
            File.WriteAllText(settingsPath, """
                {
                  "SettingsVersion": 2,
                  "AiPreset": "GoogleGemini",
                  "LlmEnabled": true,
                  "LlmEndpoint": "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions",
                  "LlmApiKey": "",
                  "LlmModel": "gemini-2.5-flash"
                }
                """);

            var settings = new SettingsService(tempDir);
            Assert.Equal(AiProviderPreset.GratisSinClave, settings.Current.AiPreset);
            Assert.Equal("https://text.pollinations.ai/openai", settings.Current.LlmEndpoint);

            var characters = new CharacterRepository(tempDir);
            characters.LoadAll(CharacterRepository.ResolveBuiltInAssetsRoot());
            var system = new SystemHelperService();
            var habits = new HabitTrackerService(settings, system, Path.Combine(tempDir, "habits.json"));
            var music = new MusicService(settings, system, habits);
            var brain = new AssistantBrainService(settings, characters, system, habits, music);
            var clippy = characters.FindByName("Clippy")!;

            // TestConnection reports exact missing API key message
            var (ok, msg) = await brain.TestLlmConnectionAsync(
                "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions",
                "gemini-2.5-flash",
                "",
                clippy);
            Assert.False(ok);
            Assert.Contains("API Key", msg);

            // Offline joke, fun fact, and day organization fallbacks work even when LLM is disabled
            settings.Current.LlmEnabled = false;
            var jokeResp = await brain.HandleUserInputAsync("cuentame un chiste", clippy);
            Assert.False(string.IsNullOrWhiteSpace(jokeResp.ReplyText));
            Assert.DoesNotContain("No pude conectar", jokeResp.ReplyText);

            var factResp = await brain.HandleUserInputAsync("Cuéntame un dato curioso e interesante en dos frases", clippy);
            Assert.False(string.IsNullOrWhiteSpace(factResp.ReplyText));
            Assert.DoesNotContain("No pude conectar", factResp.ReplyText);

            var dayResp = await brain.HandleUserInputAsync("Dame 3 consejos breves para organizar mi día de forma productiva", clippy);
            Assert.False(string.IsNullOrWhiteSpace(dayResp.ReplyText));
            Assert.DoesNotContain("No pude conectar", dayResp.ReplyText);

            // Legacy GratisSinClave with "openai" migrates automatically to "openai-fast"
            File.WriteAllText(settingsPath, """
                {
                  "SettingsVersion": 2,
                  "AiPreset": "GratisSinClave",
                  "LlmEnabled": true,
                  "LlmEndpoint": "https://text.pollinations.ai/openai",
                  "LlmApiKey": "",
                  "LlmModel": "openai"
                }
                """);
            var migrated = new SettingsService(tempDir);
            Assert.Equal("openai-fast", migrated.Current.LlmModel);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    [Trait("Category", "LocalMachine")]
    public void SystemHelper_ResolvesSteamAndWindowsApps()
    {
        var system = new SystemHelperService();

        var steam = system.ResolveAppLaunchTarget("Steam");
        Assert.NotNull(steam);
        Assert.DoesNotContain("http://", steam!.Target, StringComparison.OrdinalIgnoreCase);

        var vscode = system.ResolveAppLaunchTarget("Visual Studio Code");
        Assert.NotNull(vscode);

        var calc = system.ResolveAppLaunchTarget("Calculadora");
        Assert.NotNull(calc);

        var appleMusic = system.ResolveAppLaunchTarget("Apple Music");
        Assert.NotNull(appleMusic);
    }

    [Fact]
    public void DialogTheme_AllFiveVariantsHaveDisplayNamesAndRoundTripSettings()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"mv_themes_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var themes = Enum.GetValues<DialogTheme>();
            Assert.Equal(5, themes.Length);

            foreach (DialogTheme theme in themes)
            {
                Assert.False(string.IsNullOrWhiteSpace(SpeechBubbleWindow.GetThemeDisplayName(theme)));

                var svc = new SettingsService(tempDir);
                svc.Current.BubbleTheme = theme;
                svc.Save();

                var reloaded = new SettingsService(tempDir);
                Assert.Equal(theme, reloaded.Current.BubbleTheme);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
