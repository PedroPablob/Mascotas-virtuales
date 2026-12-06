namespace MascotaVirtual.Models;

public enum AiProviderPreset
{
    GratisSinClave,
    OllamaLocal,
    GoogleGemini,
    Groq,
    OpenAI,
    Personalizado
}

public enum DialogTheme
{
    Office97,
    Windows98,
    WindowsXP,
    Bonzi2000,
    TerminalRetro
}

public sealed class AppSettings
{
    public int SettingsVersion { get; set; } = 2;

    public string SelectedCharacter { get; set; } = "Clippy";
    public double Scale { get; set; } = 1.25;
    public bool AlwaysOnTop { get; set; } = true;
    public DialogTheme BubbleTheme { get; set; } = DialogTheme.Office97;

    public bool EnableTts { get; set; } = true;
    public string VoiceEngine { get; set; } = "Auto";
    public string TtsVoiceName { get; set; } = "onecore:Microsoft Pablo";
    public int TtsRate { get; set; } = 0;
    public int TtsPitch { get; set; } = 0;
    public int TtsVolume { get; set; } = 85;
    public bool UseCharacterVoicePresets { get; set; } = true;
    public Dictionary<string, string> CharacterVoiceOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool EnableSoundEffects { get; set; } = true;

    public bool StartWithWindows { get; set; } = false;
    public bool RespectFullscreenDnd { get; set; } = true;
    public bool EnableStartupSuggestions { get; set; } = true;
    public bool EnableProactiveMusicSuggestions { get; set; } = true;

    public MusicProvider PreferredMusicProvider { get; set; } = MusicProvider.Spotify;

    public Dictionary<string, string> MusicMoodQueries { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["lofi"] = "lofi hip hop beats to relax study",
        ["energia"] = "upbeat focus electronic pop mix",
        ["chill"] = "chill evening acoustic ambient",
        ["hits"] = "top hits playlist"
    };

    public AiProviderPreset AiPreset { get; set; } = AiProviderPreset.GratisSinClave;
    public bool LlmEnabled { get; set; } = true;
    public string LlmEndpoint { get; set; } = "https://text.pollinations.ai/openai";
    public string LlmApiKey { get; set; } = string.Empty;
    public string LlmModel { get; set; } = "openai-fast";

    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
}
