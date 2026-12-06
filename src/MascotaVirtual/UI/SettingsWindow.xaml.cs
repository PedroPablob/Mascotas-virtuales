using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using MascotaVirtual.Models;
using MascotaVirtual.Services;
using Forms = System.Windows.Forms;

namespace MascotaVirtual.UI;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _settings;
    private readonly CharacterRepository _characters;
    private readonly HabitTrackerService _habits;
    private readonly MusicService _music;
    private readonly SpeechService _speech;
    private readonly AssistantBrainService _brain;
    private readonly SystemHelperService _systemHelper;

    private readonly ObservableCollection<AppUsageRecord> _habitRows = [];
    private CharacterPack? _selectedPack;
    private bool _initializingUi;

    public event Action<string>? CharacterChanged;
    public event Action? ScaleChanged;
    public event Action<bool>? AlwaysOnTopChanged;
    public event Action<DialogTheme>? ThemeChanged;
    public event Action? TestStartupSuggestionsRequested;

    public SettingsWindow(
        SettingsService settings,
        CharacterRepository characters,
        HabitTrackerService habits,
        MusicService music,
        SpeechService speech,
        AssistantBrainService brain,
        SystemHelperService systemHelper)
    {
        InitializeComponent();
        _settings = settings;
        _characters = characters;
        _habits = habits;
        _music = music;
        _speech = speech;
        _brain = brain;
        _systemHelper = systemHelper;

        LoadAllFields();
    }

    private void LoadAllFields()
    {
        _initializingUi = true;
        try
        {
            // Characters
            CharactersListBox.ItemsSource = _characters.Characters;
            CharactersListBox.DisplayMemberPath = "DisplayName";
            var current = _characters.FindByName(_settings.Current.SelectedCharacter) ?? _characters.Characters.FirstOrDefault();
            CharactersListBox.SelectedItem = current;

            ScaleSlider.Value = Math.Clamp(_settings.Current.Scale, 0.75, 2.0);
            ScaleValueText.Text = $"{ScaleSlider.Value:0.00}x";

            BubbleThemeComboBox.ItemsSource = Enum.GetValues<DialogTheme>()
                .Select(t => new KeyValuePair<DialogTheme, string>(t, SpeechBubbleWindow.GetThemeDisplayName(t)))
                .ToList();
            BubbleThemeComboBox.DisplayMemberPath = "Value";
            BubbleThemeComboBox.SelectedValuePath = "Key";
            BubbleThemeComboBox.SelectedValue = _settings.Current.BubbleTheme;

            AlwaysOnTopCheckBox.IsChecked = _settings.Current.AlwaysOnTop;
            SoundEffectsCheckBox.IsChecked = _settings.Current.EnableSoundEffects;

            // Startup & Habits
            StartWithWindowsCheckBox.IsChecked = _settings.Current.StartWithWindows;
            StartupSuggestionsCheckBox.IsChecked = _settings.Current.EnableStartupSuggestions;
            RefreshHabitsGrid();

            // Music
            MusicProviderCombo.ItemsSource = new[]
            {
                new KeyValuePair<MusicProvider, string>(MusicProvider.Spotify, "Spotify"),
                new KeyValuePair<MusicProvider, string>(MusicProvider.AppleMusic, "Apple Music"),
                new KeyValuePair<MusicProvider, string>(MusicProvider.YouTubeMusic, "YouTube Music")
            };
            MusicProviderCombo.DisplayMemberPath = "Value";
            MusicProviderCombo.SelectedValuePath = "Key";
            MusicProviderCombo.SelectedValue = _settings.Current.PreferredMusicProvider;

            ProactiveMusicCheckBox.IsChecked = _settings.Current.EnableProactiveMusicSuggestions;
            MoodLofiBox.Text = _settings.Current.MusicMoodQueries.GetValueOrDefault("lofi", "lofi hip hop beats");
            MoodEnergyBox.Text = _settings.Current.MusicMoodQueries.GetValueOrDefault("energia", "upbeat focus electronic mix");
            MoodChillBox.Text = _settings.Current.MusicMoodQueries.GetValueOrDefault("chill", "chill acoustic ambient");
            MoodHitsBox.Text = _settings.Current.MusicMoodQueries.GetValueOrDefault("hits", "top hits playlist");

            // Voice & AI
            EnableTtsCheckBox.IsChecked = _settings.Current.EnableTts;
            VoiceComboBox.ItemsSource = _speech.VoiceOptions;
            VoiceComboBox.DisplayMemberPath = "DisplayName";
            VoiceComboBox.SelectedValuePath = "Id";

            RateSlider.Value = Math.Clamp(_settings.Current.TtsRate, -6, 6);
            PitchSlider.Value = Math.Clamp(_settings.Current.TtsPitch, -20, 20);
            VolumeSlider.Value = Math.Clamp(_settings.Current.TtsVolume, 0, 100);
            CharacterVoicePresetsCheckBox.IsChecked = _settings.Current.UseCharacterVoicePresets;
            FullscreenDndCheckBox.IsChecked = _settings.Current.RespectFullscreenDnd;
            SyncVoiceControlsForSelectedCharacter();

            LlmEnabledCheckBox.IsChecked = _settings.Current.LlmEnabled;
            AiPresetComboBox.ItemsSource = Enum.GetValues<AiProviderPreset>()
                .Select(p => new KeyValuePair<AiProviderPreset, string>(p, AssistantBrainService.GetPresetDefaults(p).DisplayName))
                .ToList();
            AiPresetComboBox.DisplayMemberPath = "Value";
            AiPresetComboBox.SelectedValuePath = "Key";
            AiPresetComboBox.SelectedValue = _settings.Current.AiPreset;

            LlmEndpointBox.Text = _settings.Current.LlmEndpoint;
            LlmModelBox.Text = _settings.Current.LlmModel;
            LlmApiKeyBox.Text = _settings.Current.LlmApiKey;
            AiPresetHelpText.Text = AssistantBrainService.GetPresetDefaults(_settings.Current.AiPreset).HelpNote;
        }
        finally
        {
            _initializingUi = false;
        }
    }

    private void RefreshHabitsGrid()
    {
        _habitRows.Clear();
        foreach (var rec in _habits.Store.Apps.Values
                     .OrderByDescending(a => a.IsPinnedStartup)
                     .ThenByDescending(a => a.StartupLaunchCount)
                     .ThenByDescending(a => a.TotalSessions))
        {
            _habitRows.Add(rec);
        }
        HabitsGrid.ItemsSource = _habitRows;
    }

    private void CharactersListBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (CharactersListBox.SelectedItem is not CharacterPack pack) return;
        _selectedPack = pack;
        CharacterNameText.Text = pack.DisplayName;
        CharacterTaglineText.Text = pack.Tagline;
        CharacterStatsText.Text =
            $"Frame: {pack.Definition.FrameWidth}×{pack.Definition.FrameHeight} px • " +
            $"{pack.Definition.Animations.Count} animaciones • " +
            $"{pack.Definition.Sounds.Count} sonidos";

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(pack.MapPath, UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();

            int fw = Math.Min(pack.Definition.FrameWidth, bmp.PixelWidth);
            int fh = Math.Min(pack.Definition.FrameHeight, bmp.PixelHeight);
            CharacterPreviewImage.Source = new CroppedBitmap(bmp, new Int32Rect(0, 0, fw, fh));
        }
        catch
        {
            CharacterPreviewImage.Source = null;
        }

        SyncVoiceControlsForSelectedCharacter();
    }

    private void SyncVoiceControlsForSelectedCharacter()
    {
        if (VoiceComboBox.ItemsSource is null) return;

        var pack = _selectedPack;
        var resolved = _speech.ResolveVoiceForCharacter(pack?.Name);
        if (resolved is not null)
        {
            VoiceComboBox.SelectedValue = resolved.Voice.Id;
            if (CharacterVoiceInfoText is not null && pack is not null)
            {
                CharacterVoiceInfoText.Text = $"🗣 Voz: {resolved.Voice.DisplayName} — {resolved.Reason}";
            }
            if (VoiceCharacterContextText is not null && pack is not null)
            {
                VoiceCharacterContextText.Text = _settings.Current.UseCharacterVoicePresets
                    ? $"Voz de {pack.DisplayName}: {resolved.Reason}"
                    : "Modo global: misma voz configurada para todas las mascotas.";
            }
        }
    }

    private void ScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ScaleValueText is not null)
        {
            ScaleValueText.Text = $"{ScaleSlider.Value:0.00}x";
        }
    }

    private void ImportCharacterButton_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = "Selecciona la carpeta del personaje (debe contener map.png y agent.json o agent.js)"
        };

        if (dialog.ShowDialog() != Forms.DialogResult.OK) return;

        try
        {
            var imported = _characters.ImportCharacterFolder(dialog.SelectedPath);
            CharactersListBox.ItemsSource = null;
            CharactersListBox.ItemsSource = _characters.Characters;
            if (imported is not null)
            {
                CharactersListBox.SelectedItem = imported;
            }
            System.Windows.MessageBox.Show("Personaje importado correctamente.", "Mascota Virtual", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"No se pudo importar el personaje: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CreateDesktopShortcut_Click(object sender, RoutedEventArgs e)
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            System.Windows.MessageBox.Show("No se pudo detectar la ruta del ejecutable.", "Mascota Virtual", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string lnkPath = Path.Combine(desktop, "Mascota Virtual.lnk");
        string workDir = Path.GetDirectoryName(exePath) ?? Environment.CurrentDirectory;

        string? iconPath = FindAppIconPath();
        bool ok = _systemHelper.CreateShortcut(
            lnkPath,
            exePath,
            workDir,
            iconPath,
            "Mascota Virtual para Windows 11");

        if (ok)
        {
            System.Windows.MessageBox.Show($"Acceso directo creado en tu Escritorio:\n{lnkPath}", "Mascota Virtual", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            System.Windows.MessageBox.Show("No se pudo crear el acceso directo en el Escritorio.", "Mascota Virtual", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string? FindAppIconPath()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 7 && current is not null; i++)
        {
            var candidate = Path.Combine(current.FullName, "assets", "app.ico");
            if (File.Exists(candidate)) return candidate;
            current = current.Parent;
        }
        return null;
    }

    private void TestStartupSuggestion_Click(object sender, RoutedEventArgs e)
    {
        _habits.Save();
        TestStartupSuggestionsRequested?.Invoke();
    }

    private void ResetHabits_Click(object sender, RoutedEventArgs e)
    {
        var confirm = System.Windows.MessageBox.Show(
            "¿Seguro que quieres borrar el historial de apps y música aprendido?",
            "Confirmar",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm == MessageBoxResult.Yes)
        {
            _habits.ResetHistory();
            RefreshHabitsGrid();
        }
    }

    private void TestSpotify_Click(object sender, RoutedEventArgs e) => _music.OpenProviderHome(MusicProvider.Spotify);
    private void TestAppleMusic_Click(object sender, RoutedEventArgs e) => _music.OpenProviderHome(MusicProvider.AppleMusic);
    private void TestYouTubeMusic_Click(object sender, RoutedEventArgs e) => _music.OpenProviderHome(MusicProvider.YouTubeMusic);

    private void TestVoice_Click(object sender, RoutedEventArgs e)
    {
        _settings.Current.EnableTts = EnableTtsCheckBox.IsChecked == true;
        _settings.Current.TtsRate = (int)RateSlider.Value;
        _settings.Current.TtsPitch = (int)PitchSlider.Value;
        _settings.Current.TtsVolume = (int)VolumeSlider.Value;
        _settings.Current.UseCharacterVoicePresets = CharacterVoicePresetsCheckBox.IsChecked == true;

        var selectedVoiceId = VoiceComboBox.SelectedValue as string;
        var chosenVoice = _speech.FindVoiceOption(selectedVoiceId);
        if (chosenVoice is null) return;

        var charName = _selectedPack?.Name;
        var defaultVoice = _speech.ResolveDefaultVoiceOption(charName);
        if (_settings.Current.UseCharacterVoicePresets &&
            defaultVoice is not null &&
            chosenVoice.Id.Equals(defaultVoice.Id, StringComparison.OrdinalIgnoreCase))
        {
            var prof = SpeechService.GetDefaultVoiceProfile(charName);
            _speech.SpeakWithExplicitVoice(
                $"¡Hola! Soy {_selectedPack?.DisplayName ?? "tu asistente"} y así suena mi voz en Windows.",
                chosenVoice,
                _settings.Current.TtsRate + prof.RateDelta,
                _settings.Current.TtsPitch + prof.PitchDelta);
        }
        else
        {
            _speech.SpeakWithExplicitVoice(
                $"¡Hola! Soy {_selectedPack?.DisplayName ?? "tu asistente"} y así suena esta voz en Windows.",
                chosenVoice,
                _settings.Current.TtsRate,
                _settings.Current.TtsPitch);
        }
    }

    private void ResetCharacterVoice_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPack is null) return;
        _settings.Current.CharacterVoiceOverrides.Remove(_selectedPack.Name);
        _settings.Current.UseCharacterVoicePresets = true;
        CharacterVoicePresetsCheckBox.IsChecked = true;
        SyncVoiceControlsForSelectedCharacter();
    }

    private void InstallMoreVoices_Click(object sender, RoutedEventArgs e)
    {
        _systemHelper.LaunchTarget("ms-settings:speech");
    }

    private void AiPresetComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_initializingUi || AiPresetComboBox.SelectedValue is not AiProviderPreset preset) return;

        var info = AssistantBrainService.GetPresetDefaults(preset);
        AiPresetHelpText.Text = info.HelpNote;

        if (preset != AiProviderPreset.Personalizado)
        {
            LlmEndpointBox.Text = info.Endpoint;
            LlmModelBox.Text = info.DefaultModel;
        }
    }

    private async void DetectOllamaButton_Click(object sender, RoutedEventArgs e)
    {
        DetectOllamaButton.IsEnabled = false;
        try
        {
            var models = await _brain.DetectOllamaModelsAsync();
            if (models.Count == 0)
            {
                System.Windows.MessageBox.Show(
                    "No detecté Ollama ejecutándose en http://localhost:11434.\nSi quieres usarlo sin internet, instala Ollama y ejecuta por ejemplo: ollama run llama3.2",
                    "Ollama",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            AiPresetComboBox.SelectedValue = AiProviderPreset.OllamaLocal;
            LlmEndpointBox.Text = "http://localhost:11434/v1/chat/completions";
            LlmModelBox.Text = models[0];
            LlmEnabledCheckBox.IsChecked = true;
            System.Windows.MessageBox.Show(
                $"Ollama detectado con {models.Count} modelo(s):\n{string.Join(", ", models)}",
                "Ollama Detectado",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        finally
        {
            DetectOllamaButton.IsEnabled = true;
        }
    }

    private async void TestAiButton_Click(object sender, RoutedEventArgs e)
    {
        TestAiButton.IsEnabled = false;
        TestAiButton.Content = "Probando...";
        try
        {
            var pack = _selectedPack ?? _characters.Characters.First();
            var (ok, msg) = await _brain.TestLlmConnectionAsync(
                LlmEndpointBox.Text.Trim(),
                LlmModelBox.Text.Trim(),
                LlmApiKeyBox.Text.Trim(),
                pack);

            System.Windows.MessageBox.Show(
                ok ? $"Conexión exitosa:\n\n{msg}" : msg,
                ok ? "IA Conectada" : "Error de conexión",
                MessageBoxButton.OK,
                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally
        {
            TestAiButton.Content = "🤖 Probar conexión IA";
            TestAiButton.IsEnabled = true;
        }
    }

    private void GetAiKeyButton_Click(object sender, RoutedEventArgs e)
    {
        var preset = AiPresetComboBox.SelectedValue is AiProviderPreset p ? p : AiProviderPreset.GratisSinClave;
        switch (preset)
        {
            case AiProviderPreset.GoogleGemini:
                _systemHelper.LaunchTarget("https://aistudio.google.com/apikey");
                break;
            case AiProviderPreset.Groq:
                _systemHelper.LaunchTarget("https://console.groq.com/keys");
                break;
            case AiProviderPreset.OpenAI:
                _systemHelper.LaunchTarget("https://platform.openai.com/api-keys");
                break;
            case AiProviderPreset.OllamaLocal:
                _systemHelper.LaunchTarget("https://ollama.com/download");
                break;
            default:
                System.Windows.MessageBox.Show(
                    "El modo 'Gratis sin clave' no necesita ninguna API Key ni cuenta. Funciona automáticamente con conexión a internet.",
                    "Gratis sin clave",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                break;
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        bool characterModified = _selectedPack is not null &&
            !_selectedPack.Name.Equals(_settings.Current.SelectedCharacter, StringComparison.OrdinalIgnoreCase);

        if (_selectedPack is not null)
        {
            _settings.Current.SelectedCharacter = _selectedPack.Name;
        }

        _settings.Current.Scale = ScaleSlider.Value;
        var chosenTheme = BubbleThemeComboBox.SelectedValue is DialogTheme dt
            ? dt
            : _settings.Current.BubbleTheme;
        _settings.Current.BubbleTheme = chosenTheme;
        bool alwaysOnTop = AlwaysOnTopCheckBox.IsChecked == true;
        _settings.Current.AlwaysOnTop = alwaysOnTop;
        _settings.Current.EnableSoundEffects = SoundEffectsCheckBox.IsChecked == true;

        bool startupEnabled = StartWithWindowsCheckBox.IsChecked == true;
        _settings.Current.EnableStartupSuggestions = StartupSuggestionsCheckBox.IsChecked == true;
        _settings.ApplyStartupRegistration(startupEnabled);

        if (MusicProviderCombo.SelectedValue is MusicProvider prov)
        {
            _settings.Current.PreferredMusicProvider = prov;
        }
        _settings.Current.EnableProactiveMusicSuggestions = ProactiveMusicCheckBox.IsChecked == true;
        _settings.Current.MusicMoodQueries["lofi"] = MoodLofiBox.Text.Trim();
        _settings.Current.MusicMoodQueries["energia"] = MoodEnergyBox.Text.Trim();
        _settings.Current.MusicMoodQueries["chill"] = MoodChillBox.Text.Trim();
        _settings.Current.MusicMoodQueries["hits"] = MoodHitsBox.Text.Trim();

        _settings.Current.EnableTts = EnableTtsCheckBox.IsChecked == true;
        _settings.Current.TtsRate = (int)RateSlider.Value;
        _settings.Current.TtsPitch = (int)PitchSlider.Value;
        _settings.Current.TtsVolume = (int)VolumeSlider.Value;
        _settings.Current.UseCharacterVoicePresets = CharacterVoicePresetsCheckBox.IsChecked == true;
        _settings.Current.RespectFullscreenDnd = FullscreenDndCheckBox.IsChecked == true;

        if (VoiceComboBox.SelectedValue is string chosenVoiceId)
        {
            if (_settings.Current.UseCharacterVoicePresets && _selectedPack is not null)
            {
                var defaultVoice = _speech.ResolveDefaultVoiceOption(_selectedPack.Name);
                if (defaultVoice is not null &&
                    chosenVoiceId.Equals(defaultVoice.Id, StringComparison.OrdinalIgnoreCase))
                {
                    _settings.Current.CharacterVoiceOverrides.Remove(_selectedPack.Name);
                }
                else
                {
                    _settings.Current.CharacterVoiceOverrides[_selectedPack.Name] = chosenVoiceId;
                }
            }
            else
            {
                _settings.Current.TtsVoiceName = chosenVoiceId;
            }
        }

        _settings.Current.LlmEnabled = LlmEnabledCheckBox.IsChecked == true;
        var chosenPreset = AiPresetComboBox.SelectedValue is AiProviderPreset aiPreset
            ? aiPreset
            : _settings.Current.AiPreset;
        string endpointText = LlmEndpointBox.Text.Trim();
        string modelText = LlmModelBox.Text.Trim();
        string apiKeyText = LlmApiKeyBox.Text.Trim();

        if (_settings.Current.LlmEnabled &&
            chosenPreset is AiProviderPreset.GoogleGemini or AiProviderPreset.Groq or AiProviderPreset.OpenAI &&
            string.IsNullOrWhiteSpace(apiKeyText))
        {
            var answer = System.Windows.MessageBox.Show(
                $"Elegiste {AssistantBrainService.GetPresetDefaults(chosenPreset).DisplayName}, pero no ingresaste una API Key.\n\n" +
                "¿Quieres cambiar automáticamente a 'Gratis sin clave' para que funcione de inmediato?",
                "Falta API Key",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (answer == MessageBoxResult.Yes)
            {
                var freeInfo = AssistantBrainService.GetPresetDefaults(AiProviderPreset.GratisSinClave);
                chosenPreset = AiProviderPreset.GratisSinClave;
                endpointText = freeInfo.Endpoint;
                modelText = freeInfo.DefaultModel;
            }
        }

        _settings.Current.AiPreset = chosenPreset;
        _settings.Current.LlmEndpoint = endpointText;
        _settings.Current.LlmModel = modelText;
        _settings.Current.LlmApiKey = apiKeyText;

        _settings.Save();
        _habits.Save();

        AlwaysOnTopChanged?.Invoke(alwaysOnTop);
        ThemeChanged?.Invoke(chosenTheme);

        if (characterModified && _selectedPack is not null)
        {
            CharacterChanged?.Invoke(_selectedPack.Name);
        }
        else
        {
            ScaleChanged?.Invoke();
        }

        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
}
