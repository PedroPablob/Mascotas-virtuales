using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using MascotaVirtual.Models;
using MascotaVirtual.Services;
using MascotaVirtual.UI;

namespace MascotaVirtual;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private SettingsService _settings = null!;
    private CharacterRepository _characters = null!;
    private SpeechService _speech = null!;
    private SystemHelperService _systemHelper = null!;
    private HabitTrackerService _habits = null!;
    private MusicService _music = null!;
    private AssistantBrainService _brain = null!;
    private SpriteAnimationEngine _engine = null!;
    private TrayIconService _tray = null!;

    private MascotWindow _mascotWindow = null!;
    private SpeechBubbleWindow _bubbleWindow = null!;
    private SettingsWindow? _settingsWindow;

    private DispatcherTimer? _habitPollTimer;
    private DispatcherTimer? _nowPlayingTimer;
    private DispatcherTimer? _topmostWatchdogTimer;
    private DispatcherTimer? _activeTimerTick;
    private DateTime? _activeTimerEndUtc;
    private string _activeTimerLabel = "Temporizador";
    private CharacterPack _currentPack = null!;
    private bool _temporarilyDemotedForFullscreen;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "MascotaVirtualWindows_SingleInstanceMutex", out bool createdNew);
        if (!createdNew)
        {
            System.Windows.MessageBox.Show(
                "Mascota Virtual ya se está ejecutando en segundo plano (revisa la bandeja del sistema).",
                "Mascota Virtual",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _settings = new SettingsService();
        _characters = new CharacterRepository();
        _characters.LoadAll();

        if (_characters.Characters.Count == 0)
        {
            TryOfferAutoDownloadCharacters();
        }

        if (_characters.Characters.Count == 0)
        {
            System.Windows.MessageBox.Show(
                "No se encontraron personajes en assets/characters.\nEjecuta scripts/download-characters.ps1 para descargarlos.",
                "Mascota Virtual",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            Shutdown();
            return;
        }

        _speech = new SpeechService(_settings);
        _systemHelper = new SystemHelperService();
        _habits = new HabitTrackerService(_settings, _systemHelper);
        _music = new MusicService(_settings, _systemHelper, _habits);
        _brain = new AssistantBrainService(_settings, _characters, _systemHelper, _habits, _music);
        _engine = new SpriteAnimationEngine(_speech);

        _currentPack = _characters.FindByName(_settings.Current.SelectedCharacter) ?? _characters.Characters[0];

        _mascotWindow = new MascotWindow(_engine, _settings);
        _bubbleWindow = new SpeechBubbleWindow(_settings, _habits, _music, _systemHelper);
        _bubbleWindow.SetCharactersList(_characters.Characters);
        _tray = new TrayIconService(_characters.Characters, _settings.Current.AlwaysOnTop);

        WireEvents();

        SwitchCharacter(_currentPack.Name, announce: false);
        _mascotWindow.RestoreOrPlaceDefaultPosition();
        _mascotWindow.Show();
        ApplyAlwaysOnTop(_settings.Current.AlwaysOnTop, save: false);

        StartBackgroundLoops();
        ScheduleStartupGreetingAndSuggestions();
    }

    private void WireEvents()
    {
        _mascotWindow.MascotClicked += () =>
        {
            if (_bubbleWindow.IsVisible)
            {
                _bubbleWindow.Hide();
            }
            else
            {
                _engine.PlaySemantic(SemanticAnimation.Greet);
                ShowBubble(
                    $"¡Hola! Soy {_currentPack.DisplayName}. Pregúntame lo que quieras, pídeme música o revisa tus hábitos.",
                    BrainCardType.QuickActions,
                    speak: false);
            }
        };

        _mascotWindow.PositionChanged += () => _bubbleWindow.RepositionNear(_mascotWindow);
        _mascotWindow.StartupSuggestionsRequested += ShowStartupSuggestions;
        _mascotWindow.MusicPanelRequested += ShowMusicPanel;
        _mascotWindow.OpenMusicProviderRequested += p =>
        {
            var res = _music.OpenProviderHome(p);
            _engine.PlaySemantic(SemanticAnimation.Music);
            ShowBubble(res.Message, BrainCardType.MusicPanel);
        };
        _mascotWindow.SwitchCharacterRequested += name => SwitchCharacter(name, announce: true);
        _mascotWindow.ThemeSelected += theme => ApplyBubbleTheme(theme);
        _mascotWindow.PlayTrickRequested += () => _engine.PlayRandomTrick();
        _mascotWindow.AlwaysOnTopToggled += () => ApplyAlwaysOnTop(!_settings.Current.AlwaysOnTop);
        _mascotWindow.AssertTopmostRequested += EnforceTopmostIfAllowed;
        _mascotWindow.SettingsRequested += OpenSettings;
        _mascotWindow.HideRequested += ToggleMascotVisibility;
        _mascotWindow.ExitRequested += ExitApplication;

        _bubbleWindow.CommandSubmitted += HandleUserCommandAsync;
        _bubbleWindow.MuteToggled += () =>
        {
            _settings.Current.EnableTts = !_settings.Current.EnableTts;
            if (!_settings.Current.EnableTts) _speech.StopSpeaking();
            _settings.Save();
        };
        _bubbleWindow.AlwaysOnTopToggled += () => ApplyAlwaysOnTop(!_settings.Current.AlwaysOnTop);
        _bubbleWindow.ThemeCycleRequested += CycleBubbleTheme;
        _bubbleWindow.QuickMenuRequested += ShowQuickMenu;
        _bubbleWindow.SettingsRequested += OpenSettings;
        _bubbleWindow.StartupSuggestionsRequested += ShowStartupSuggestions;
        _bubbleWindow.MusicPanelRequested += ShowMusicPanel;
        _bubbleWindow.TimerPanelRequested += ShowTimerPanel;
        _bubbleWindow.CharacterPickerRequested += ShowCharacterPicker;
        _bubbleWindow.TimerStarted += (dur, lbl) =>
        {
            StartMascotTimer(dur, lbl);
            _engine.PlaySemantic(SemanticAnimation.Write);
            ShowBubble(
                $"¡Listo! Puse un temporizador de {AssistantBrainService.FormatDurationSpanish(dur)}. Te avisaré cuando termine.",
                BrainCardType.None);
        };
        _bubbleWindow.TimerCancelled += () =>
        {
            CancelMascotTimer();
            ShowBubble("Temporizador cancelado.", BrainCardType.QuickActions);
        };
        _bubbleWindow.SwitchCharacterRequested += name => SwitchCharacter(name, announce: true);

        _tray.ToggleMascotRequested += ToggleMascotVisibility;
        _tray.ToggleAlwaysOnTopRequested += () => ApplyAlwaysOnTop(!_settings.Current.AlwaysOnTop);
        _tray.OpenBubbleRequested += () =>
        {
            if (!_mascotWindow.IsVisible) _mascotWindow.Show();
            ShowBubble("¡Aquí estoy! ¿Qué hacemos hoy?", BrainCardType.QuickActions, speak: false);
        };
        _tray.ShowStartupSuggestionsRequested += ShowStartupSuggestions;
        _tray.ShowMusicPanelRequested += ShowMusicPanel;
        _tray.TogglePlayPauseRequested += async () => await _music.TogglePlayPauseAsync();
        _tray.NextTrackRequested += async () => await _music.NextTrackAsync();
        _tray.OpenMusicProviderRequested += p => _music.OpenProviderHome(p);
        _tray.SwitchCharacterRequested += name => SwitchCharacter(name, announce: true);
        _tray.OpenSettingsRequested += OpenSettings;
        _tray.ExitRequested += ExitApplication;
    }

    private void StartBackgroundLoops()
    {
        _habitPollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _habitPollTimer.Tick += async (_, _) =>
        {
            var np = await _music.GetNowPlayingAsync();
            bool musicPlaying = np?.IsPlaying == true;
            _habits.PollTick(musicPlaying);

            if (_habits.ShouldSuggestMusicNow(musicPlaying) &&
                (!_settings.Current.RespectFullscreenDnd || !_systemHelper.IsFullscreenOrBusy()))
            {
                var suggestion = _habits.BuildMusicSuggestion(markAsSuggested: true);
                if (!_mascotWindow.IsVisible) _mascotWindow.Show();
                _engine.PlaySemantic(SemanticAnimation.Music);
                ShowBubble(suggestion.Reason, BrainCardType.MusicPanel);
            }
        };
        _habitPollTimer.Start();

        _nowPlayingTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _nowPlayingTimer.Tick += async (_, _) =>
        {
            if (_bubbleWindow.IsVisible)
            {
                var np = await _music.GetNowPlayingAsync();
                _bubbleWindow.UpdateNowPlaying(np);
            }
        };
        _nowPlayingTimer.Start();

        _topmostWatchdogTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _topmostWatchdogTimer.Tick += (_, _) => EnforceTopmostIfAllowed();
        _topmostWatchdogTimer.Start();
    }

    private void EnforceTopmostIfAllowed()
    {
        if (!_mascotWindow.IsVisible) return;

        bool suppressForFullscreen = _settings.Current.RespectFullscreenDnd && _systemHelper.IsFullscreenOrBusy();
        if (suppressForFullscreen)
        {
            if (!_temporarilyDemotedForFullscreen)
            {
                _temporarilyDemotedForFullscreen = true;
                _systemHelper.ApplyWindowTopmost(_mascotWindow, false);
                if (_bubbleWindow.IsVisible) _systemHelper.ApplyWindowTopmost(_bubbleWindow, false);
            }
            return;
        }

        if (_temporarilyDemotedForFullscreen)
        {
            _temporarilyDemotedForFullscreen = false;
            _systemHelper.ApplyWindowTopmost(_mascotWindow, _settings.Current.AlwaysOnTop);
            if (_bubbleWindow.IsVisible) _systemHelper.ApplyWindowTopmost(_bubbleWindow, _settings.Current.AlwaysOnTop);
            return;
        }

        if (_settings.Current.AlwaysOnTop)
        {
            _systemHelper.ApplyWindowTopmost(_mascotWindow, true);
            if (_bubbleWindow.IsVisible) _systemHelper.ApplyWindowTopmost(_bubbleWindow, true);
        }
    }

    private void ApplyAlwaysOnTop(bool enabled, bool save = true)
    {
        _settings.Current.AlwaysOnTop = enabled;
        if (save) _settings.Save();

        _systemHelper.ApplyWindowTopmost(_mascotWindow, enabled);
        _systemHelper.ApplyWindowTopmost(_bubbleWindow, enabled);

        _bubbleWindow.UpdateTopmostIcon(enabled);
        _mascotWindow.RebuildContextMenu(_characters.Characters, _currentPack);
        _tray.UpdateAlwaysOnTopState(enabled);
    }

    private void ScheduleStartupGreetingAndSuggestions()
    {
        var delayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.0) };
        delayTimer.Tick += (_, _) =>
        {
            delayTimer.Stop();
            if (_settings.Current.RespectFullscreenDnd && _systemHelper.IsFullscreenOrBusy())
                return;

            _engine.PlaySemantic(SemanticAnimation.Greet);
            int startupCount = _settings.Current.EnableStartupSuggestions
                ? _habits.GetStartupSuggestions(5).Count
                : 0;

            string greeting = startupCount > 0
                ? $"¡Hola! Soy {_currentPack.DisplayName}. Elige una pregunta rápida o escríbeme lo que necesites. También tengo listas {startupCount} apps para tu inicio."
                : $"¡Hola! Soy {_currentPack.DisplayName}. Elige una pregunta rápida o escríbeme lo que quieras.";

            ShowBubble(greeting, BrainCardType.QuickActions);
        };
        delayTimer.Start();
    }

    private void ShowQuickMenu()
    {
        if (!_mascotWindow.IsVisible) _mascotWindow.Show();
        _engine.PlaySemantic(SemanticAnimation.Suggest);
        ShowBubble(
            $"¿Qué te gustaría hacer con {_currentPack.DisplayName}? Elige una pregunta rápida o escribe abajo:",
            BrainCardType.QuickActions,
            speak: false);
    }

    private void CycleBubbleTheme()
    {
        var values = Enum.GetValues<DialogTheme>();
        int idx = Array.IndexOf(values, _settings.Current.BubbleTheme);
        var next = values[(idx + 1) % values.Length];
        ApplyBubbleTheme(next);
    }

    private void ApplyBubbleTheme(DialogTheme theme, bool save = true)
    {
        _settings.Current.BubbleTheme = theme;
        if (save) _settings.Save();
        _bubbleWindow.ApplyTheme(theme);
        _mascotWindow.RebuildContextMenu(_characters.Characters, _currentPack);
    }

    private async Task HandleUserCommandAsync(string text)
    {
        _engine.PlaySemantic(SemanticAnimation.Think);
        _bubbleWindow.SetThinkingState(true);
        try
        {
            var response = await _brain.HandleUserInputAsync(text, _currentPack);

            if (!string.IsNullOrWhiteSpace(response.SwitchCharacterName))
            {
                SwitchCharacter(response.SwitchCharacterName, announce: false);
            }

            if (response.SetAlwaysOnTop.HasValue)
            {
                ApplyAlwaysOnTop(response.SetAlwaysOnTop.Value);
            }

            _engine.PlaySemantic(response.Animation);
            ShowBubble(response.ReplyText, response.CardToShow, speak: response.SpeakReply);

            if (response.CancelActiveTimer)
            {
                CancelMascotTimer();
            }
            else if (response.StartTimerDuration.HasValue)
            {
                StartMascotTimer(response.StartTimerDuration.Value, response.TimerLabel ?? "Temporizador");
            }
        }
        finally
        {
            _bubbleWindow.SetThinkingState(false);
        }
    }

    private void StartMascotTimer(TimeSpan duration, string label)
    {
        _activeTimerTick?.Stop();
        _activeTimerLabel = label;
        _activeTimerEndUtc = DateTime.UtcNow + duration;
        _bubbleWindow.UpdateActiveTimer(duration, _activeTimerLabel);

        _activeTimerTick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _activeTimerTick.Tick += (_, _) =>
        {
            if (!_activeTimerEndUtc.HasValue)
            {
                _activeTimerTick?.Stop();
                return;
            }

            var remaining = _activeTimerEndUtc.Value - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                string finishedLabel = _activeTimerLabel;
                CancelMascotTimer();
                try { System.Media.SystemSounds.Exclamation.Play(); } catch { }
                if (!_mascotWindow.IsVisible) _mascotWindow.Show();
                _engine.PlaySemantic(SemanticAnimation.Alert);
                ShowBubble($"⏰ ¡Se completó tu {finishedLabel}!", BrainCardType.QuickActions);
                return;
            }

            _bubbleWindow.UpdateActiveTimer(remaining, _activeTimerLabel);
        };
        _activeTimerTick.Start();
    }

    private void CancelMascotTimer()
    {
        _activeTimerTick?.Stop();
        _activeTimerTick = null;
        _activeTimerEndUtc = null;
        _bubbleWindow.UpdateActiveTimer(null, null);
    }

    private void ShowTimerPanel()
    {
        if (!_mascotWindow.IsVisible) _mascotWindow.Show();
        _engine.PlaySemantic(SemanticAnimation.Write);
        ShowBubble(
            "Elige un tiempo rápido o configura tu temporizador personalizado:",
            BrainCardType.TimerPanel,
            speak: false);
    }

    private void ShowCharacterPicker()
    {
        if (!_mascotWindow.IsVisible) _mascotWindow.Show();
        _bubbleWindow.SetCharactersList(_characters.Characters);
        _engine.PlaySemantic(SemanticAnimation.Wave);
        ShowBubble(
            "¿Con qué mascota quieres trabajar ahora?",
            BrainCardType.CharacterPicker,
            speak: false);
    }

    private void ShowStartupSuggestions()
    {
        if (!_mascotWindow.IsVisible) _mascotWindow.Show();
        var suggestions = _habits.GetStartupSuggestions(5);
        _engine.PlaySemantic(SemanticAnimation.Suggest);

        if (suggestions.Count > 0)
        {
            ShowBubble(
                "¡Bienvenido! Según tus hábitos al iniciar Windows, ¿quieres que abra estas aplicaciones?",
                BrainCardType.StartupSuggestions);
        }
        else
        {
            ShowBubble(
                "Todas tus apps habituales ya están abiertas. ¡Listo para empezar!",
                BrainCardType.QuickActions);
        }
    }

    private async void ShowMusicPanel()
    {
        if (!_mascotWindow.IsVisible) _mascotWindow.Show();
        var np = await _music.GetNowPlayingAsync();
        _bubbleWindow.UpdateNowPlaying(np);

        var suggestion = _habits.BuildMusicSuggestion();
        _engine.PlaySemantic(SemanticAnimation.Music);
        ShowBubble(suggestion.Reason, BrainCardType.MusicPanel);
    }

    private void SwitchCharacter(string name, bool announce)
    {
        var found = _characters.FindByName(name);
        if (found is null) return;

        _currentPack = found;
        _settings.Current.SelectedCharacter = found.Name;
        _settings.Save();
        _brain.ClearConversationHistory();

        _engine.LoadCharacter(found);
        _mascotWindow.ApplyCharacterScale(found);
        _mascotWindow.RebuildContextMenu(_characters.Characters, found);
        _bubbleWindow.UpdateCharacterHeader(found);

        if (announce)
        {
            _engine.PlaySemantic(SemanticAnimation.Greet);
            ShowBubble($"¡Hola! Ahora te acompaña {found.DisplayName}. {found.Tagline}.", BrainCardType.QuickActions);
        }
    }

    private void ShowBubble(string text, BrainCardType card = BrainCardType.None, bool speak = true)
    {
        _bubbleWindow.ShowAndAnchor(_mascotWindow);
        _bubbleWindow.ShowMessage(text, card);
        _systemHelper.ApplyWindowTopmost(_bubbleWindow, _settings.Current.AlwaysOnTop && !_temporarilyDemotedForFullscreen);
        if (speak)
        {
            _speech.Speak(text, _currentPack.Name);
        }
    }

    private void ToggleMascotVisibility()
    {
        if (_mascotWindow.IsVisible)
        {
            _bubbleWindow.Hide();
            _mascotWindow.Hide();
        }
        else
        {
            _mascotWindow.Show();
            ApplyAlwaysOnTop(_settings.Current.AlwaysOnTop, save: false);
            _engine.PlaySemantic(SemanticAnimation.Show);
        }
    }

    private void OpenSettings()
    {
        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings, _characters, _habits, _music, _speech, _brain, _systemHelper);
        _settingsWindow.CharacterChanged += name =>
        {
            _bubbleWindow.SetCharactersList(_characters.Characters);
            SwitchCharacter(name, announce: true);
            _tray.RebuildMenu(_characters.Characters, _settings.Current.AlwaysOnTop);
        };
        _settingsWindow.ScaleChanged += () =>
        {
            _mascotWindow.ApplyCharacterScale(_currentPack);
            _bubbleWindow.RepositionNear(_mascotWindow);
        };
        _settingsWindow.AlwaysOnTopChanged += enabled => ApplyAlwaysOnTop(enabled);
        _settingsWindow.ThemeChanged += theme => ApplyBubbleTheme(theme);
        _settingsWindow.TestStartupSuggestionsRequested += ShowStartupSuggestions;
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
    }

    private void ExitApplication()
    {
        _habitPollTimer?.Stop();
        _nowPlayingTimer?.Stop();
        _topmostWatchdogTimer?.Stop();
        _activeTimerTick?.Stop();
        _habits.Save();
        _settings.Save();
        _engine.Dispose();
        _speech.Dispose();
        _tray.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Shutdown();
    }

    private void TryOfferAutoDownloadCharacters()
    {
        var scriptPath = FindDownloadCharactersScript();
        if (string.IsNullOrWhiteSpace(scriptPath)) return;

        var answer = System.Windows.MessageBox.Show(
            "No se encontraron personajes descargados todavía.\n\n" +
            "¿Quieres descargar los 10 personajes clásicos automáticamente ahora? (Tarda unos 15 segundos)",
            "Mascota Virtual — Primera ejecución",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes) return;

        try
        {
            using var proc = Process.Start(new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = false
            });
            proc?.WaitForExit();
            _characters.LoadAll();
        }
        catch
        {
            // Fall through to standard warning message if download fails.
        }
    }

    private static string? FindDownloadCharactersScript()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 7 && current is not null; i++)
        {
            var candidate = Path.Combine(current.FullName, "scripts", "download-characters.ps1");
            if (File.Exists(candidate)) return candidate;
            current = current.Parent;
        }
        return null;
    }
}
