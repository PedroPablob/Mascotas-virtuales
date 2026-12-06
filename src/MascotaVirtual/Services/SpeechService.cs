using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Threading;
using MascotaVirtual.Models;
using WinRtSpeech = Windows.Media.SpeechSynthesis;

namespace MascotaVirtual.Services;

public sealed record VoiceOption(
    string Id,
    string DisplayName,
    string Engine,
    string Locale,
    string Gender);

public sealed record CharacterVoiceFlavor(int RateDelta, int PitchDelta);

public sealed record CharacterDefaultVoiceProfile(
    string PreferredVoiceId,
    string FallbackOneCoreHint,
    int RateDelta,
    int PitchDelta,
    string Reason);

public sealed record ResolvedCharacterVoice(
    VoiceOption Voice,
    int EffectiveRate,
    int EffectivePitch,
    bool IsUserOverride,
    string Reason);

public sealed class SpeechService : IDisposable
{
    private const int SvsFlagsAsync = 1;
    private const int SvsfPurgeBeforeSpeak = 2;

    private static readonly HttpClient SharedHttp = CreateHttpClient();

    private static readonly List<VoiceOption> CuratedCharacterPresets =
    [
        new("preset:bonzi", "🦍 Estilo Bonzi (Grave y bromista — Local)", "CharacterPreset", "es", "Male"),
        new("preset:merlin", "🧙 Estilo Merlin (Mago sabio y pausado — Local)", "CharacterPreset", "es", "Male"),
        new("preset:clippy", "📎 Estilo Clippy (Ágil y amigable — Local)", "CharacterPreset", "es", "Male"),
        new("preset:peedy", "🦜 Estilo Peedy (Loro agudo y rápido — Local)", "CharacterPreset", "es", "Female"),
        new("preset:rover", "🐶 Estilo Rover (Perrito alegre — Local)", "CharacterPreset", "es", "Male"),
        new("preset:f1", "🤖 Estilo F1 (Robot rápido — Local)", "CharacterPreset", "es", "Male")
    ];

    private static readonly List<VoiceOption> CuratedGoogleVoices =
    [
        new("google:es-MX", "🌐 Español Latino / México (Google Web)", "GoogleWeb", "es-MX", "Neutra"),
        new("google:es-ES", "🌐 Español España (Google Web)", "GoogleWeb", "es-ES", "Neutra"),
        new("google:es-AR", "🌐 Español Argentina (Google Web)", "GoogleWeb", "es-AR", "Neutra"),
        new("google:es-US", "🌐 Español EE.UU. (Google Web)", "GoogleWeb", "es-US", "Neutra"),
        new("google:en-US", "🌐 English US (Google Web)", "GoogleWeb", "en-US", "Neutra"),
        new("google:en-GB", "🌐 English UK (Google Web)", "GoogleWeb", "en-GB", "Neutra")
    ];

    private static readonly Dictionary<string, CharacterDefaultVoiceProfile> CharacterDefaultProfiles =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Clippy"] = new(
                "onecore:Microsoft Laura", "Laura", 2, 10,
                "Voz ágil, clara y amigable estilo asistente de oficina."),
            ["Bonzi"] = new(
                "onecore:Microsoft Pablo", "Pablo", -1, -22,
                "Voz grave, profunda y bromista ideal para un gorila carismático."),
            ["Merlin"] = new(
                "onecore:Microsoft Pablo", "Pablo", -4, -15,
                "Voz masculina pausada y solemne de mago sabio."),
            ["Peedy"] = new(
                "onecore:Microsoft Laura", "Laura", 3, 24,
                "Voz aguda, rápida y chispeante como un loro parlanchín."),
            ["Rover"] = new(
                "onecore:Microsoft Pablo", "Pablo", 3, 16,
                "Voz juvenil, brillante y energética de perrito explorador."),
            ["Genie"] = new(
                "google:es-MX", "Pablo", 1, -6,
                "Acento latino expresivo y teatral propio de un genio ingenioso."),
            ["Links"] = new(
                "onecore:Microsoft Helena", "Helena", -1, 8,
                "Voz femenina serena, elegante y curiosa como un gato atento."),
            ["Rocky"] = new(
                "onecore:Microsoft Pablo", "Pablo", 2, -8,
                "Voz masculina firme, enérgica y optimista de perro leal."),
            ["F1"] = new(
                "sapi:Microsoft Helena Desktop - Spanish (Spain)", "Helena", 2, 6,
                "Timbre sintético SAPI clásico, perfecto para un pequeño robot futurista."),
            ["Genius"] = new(
                "google:es-ES", "Pablo", -2, -10,
                "Voz articulada, clara y académica de científico brillante.")
        };

    private static readonly CharacterDefaultVoiceProfile GenericDefaultProfile = new(
        "onecore:Microsoft Pablo", "Pablo", 0, 0,
        "Voz equilibrada predeterminada para asistente virtual.");

    private static readonly Dictionary<string, (bool PreferFemale, int RateDelta, int PitchDelta)> PresetProfiles =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["preset:bonzi"] = (false, -1, -16),
            ["preset:merlin"] = (false, -3, -14),
            ["preset:clippy"] = (false, 1, 8),
            ["preset:peedy"] = (true, 2, 18),
            ["preset:rover"] = (false, 2, 12),
            ["preset:f1"] = (false, 2, 4)
        };

    private readonly SettingsService _settings;
    private readonly List<VoiceOption> _voiceOptions = [];
    private readonly MediaPlayer _sfxPlayer = new();
    private readonly MediaPlayer _ttsPlayer = new();
    private readonly Dispatcher _uiDispatcher;
    private readonly string _tempAudioDir;

    private dynamic? _spVoice;
    private CancellationTokenSource? _speakCts;
    private string? _lastTempAudioFile;

    public IReadOnlyList<VoiceOption> VoiceOptions => _voiceOptions;
    public IReadOnlyList<string> AvailableVoices => _voiceOptions.Select(v => v.DisplayName).ToList();

    public SpeechService(SettingsService settings)
    {
        _settings = settings;
        _uiDispatcher = System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        _tempAudioDir = Path.Combine(Path.GetTempPath(), "MascotaVirtual_TTS");
        Directory.CreateDirectory(_tempAudioDir);

        BuildVoiceCatalog();
        EnsureValidSelectedVoice();
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.TryAddWithoutValidation(
            "User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36");
        return client;
    }

    private void BuildVoiceCatalog()
    {
        _voiceOptions.Clear();
        LoadOneCoreVoices();
        _voiceOptions.AddRange(CuratedCharacterPresets);
        _voiceOptions.AddRange(CuratedGoogleVoices);
        LoadSapiVoices();
    }

    private void LoadOneCoreVoices()
    {
        try
        {
            var voices = WinRtSpeech.SpeechSynthesizer.AllVoices;
            foreach (var v in voices)
            {
                string label = $"🖥 {v.DisplayName} (Local Win11 — {v.Language})";
                _voiceOptions.Add(new VoiceOption(
                    Id: $"onecore:{v.DisplayName}",
                    DisplayName: label,
                    Engine: "WindowsOneCore",
                    Locale: v.Language,
                    Gender: v.Gender.ToString()));
            }
        }
        catch
        {
            // Ignore if WinRT speech voices are unavailable in host context.
        }
    }

    private void LoadSapiVoices()
    {
        try
        {
            var type = Type.GetTypeFromProgID("SAPI.SpVoice");
            if (type is null) return;

            _spVoice = Activator.CreateInstance(type);
            if (_spVoice is null) return;

            dynamic voices = _spVoice.GetVoices();
            int count = (int)voices.Count;
            for (int i = 0; i < count; i++)
            {
                dynamic token = voices.Item(i);
                string desc = (string)token.GetDescription();
                _voiceOptions.Add(new VoiceOption(
                    Id: $"sapi:{desc}",
                    DisplayName: $"🤖 {desc} (SAPI Clásico)",
                    Engine: "WindowsSapi",
                    Locale: string.Empty,
                    Gender: string.Empty));
            }
        }
        catch
        {
            _spVoice = null;
        }
    }

    private void EnsureValidSelectedVoice()
    {
        var selected = FindVoiceOption(_settings.Current.TtsVoiceName);
        if (selected is not null)
        {
            _settings.Current.TtsVoiceName = selected.Id;
            return;
        }

        var defaultVoice = _voiceOptions.FirstOrDefault(v =>
                               v.Engine == "WindowsOneCore" &&
                               v.Locale.StartsWith("es", StringComparison.OrdinalIgnoreCase))
                           ?? _voiceOptions.FirstOrDefault(v => v.Engine == "GoogleWeb")
                           ?? _voiceOptions.FirstOrDefault();

        _settings.Current.TtsVoiceName = defaultVoice?.Id ?? string.Empty;
    }

    public VoiceOption? FindVoiceOption(string? idOrDisplayName)
    {
        if (string.IsNullOrWhiteSpace(idOrDisplayName)) return null;

        return _voiceOptions.FirstOrDefault(v =>
                   v.Id.Equals(idOrDisplayName, StringComparison.OrdinalIgnoreCase) ||
                   v.DisplayName.Equals(idOrDisplayName, StringComparison.OrdinalIgnoreCase))
               ?? _voiceOptions.FirstOrDefault(v =>
                   v.Id.EndsWith($":{idOrDisplayName}", StringComparison.OrdinalIgnoreCase));
    }

    public static CharacterVoiceFlavor GetCharacterVoiceFlavor(string? characterName)
    {
        var prof = GetDefaultVoiceProfile(characterName);
        return new CharacterVoiceFlavor(prof.RateDelta, prof.PitchDelta);
    }

    public static CharacterDefaultVoiceProfile GetDefaultVoiceProfile(string? characterName)
    {
        if (!string.IsNullOrWhiteSpace(characterName) &&
            CharacterDefaultProfiles.TryGetValue(characterName, out var profile))
        {
            return profile;
        }
        return GenericDefaultProfile;
    }

    public VoiceOption? ResolveDefaultVoiceOption(string? characterName)
    {
        var profile = GetDefaultVoiceProfile(characterName);
        return FindVoiceOption(profile.PreferredVoiceId)
               ?? _voiceOptions.FirstOrDefault(v =>
                   v.Engine == "WindowsOneCore" &&
                   v.DisplayName.Contains(profile.FallbackOneCoreHint, StringComparison.OrdinalIgnoreCase))
               ?? _voiceOptions.FirstOrDefault(v =>
                   v.Engine == "WindowsOneCore" &&
                   v.Locale.StartsWith("es", StringComparison.OrdinalIgnoreCase))
               ?? _voiceOptions.FirstOrDefault(v => v.Engine == "GoogleWeb")
               ?? _voiceOptions.FirstOrDefault();
    }

    public ResolvedCharacterVoice? ResolveVoiceForCharacter(string? characterName)
    {
        if (_voiceOptions.Count == 0) return null;

        if (!_settings.Current.UseCharacterVoicePresets)
        {
            var globalVoice = FindVoiceOption(_settings.Current.TtsVoiceName) ?? _voiceOptions[0];
            return new ResolvedCharacterVoice(
                globalVoice,
                Math.Clamp(_settings.Current.TtsRate, -10, 10),
                Math.Clamp(_settings.Current.TtsPitch, -25, 25),
                IsUserOverride: true,
                Reason: "Modo global: misma voz configurada para todas las mascotas.");
        }

        var profile = GetDefaultVoiceProfile(characterName);

        if (!string.IsNullOrWhiteSpace(characterName) &&
            _settings.Current.CharacterVoiceOverrides.TryGetValue(characterName, out var overrideId))
        {
            var customVoice = FindVoiceOption(overrideId);
            if (customVoice is not null)
            {
                return new ResolvedCharacterVoice(
                    customVoice,
                    Math.Clamp(_settings.Current.TtsRate, -10, 10),
                    Math.Clamp(_settings.Current.TtsPitch, -25, 25),
                    IsUserOverride: true,
                    Reason: $"Personalizada por ti ({customVoice.DisplayName}).");
            }
        }

        var defaultVoice = ResolveDefaultVoiceOption(characterName) ?? _voiceOptions[0];
        int effectiveRate = Math.Clamp(_settings.Current.TtsRate + profile.RateDelta, -10, 10);
        int effectivePitch = Math.Clamp(_settings.Current.TtsPitch + profile.PitchDelta, -25, 25);

        return new ResolvedCharacterVoice(
            defaultVoice,
            effectiveRate,
            effectivePitch,
            IsUserOverride: false,
            Reason: profile.Reason);
    }

    public void Speak(string text, string? characterName = null)
    {
        if (!_settings.Current.EnableTts || string.IsNullOrWhiteSpace(text))
            return;

        string clean = CleanTextForSpeech(text);
        if (string.IsNullOrWhiteSpace(clean)) return;

        StopSpeaking();

        _speakCts = new CancellationTokenSource();
        var ct = _speakCts.Token;

        var resolved = ResolveVoiceForCharacter(characterName);
        if (resolved is null) return;

        _ = Task.Run(async () =>
        {
            try
            {
                await SpeakWithFallbackAsync(clean, resolved.Voice, resolved.EffectiveRate, resolved.EffectivePitch, ct);
            }
            catch (OperationCanceledException)
            {
                // Cancelled intentionally by a newer Speak() or StopSpeaking().
            }
            catch
            {
                // Never crash background speech task.
            }
        }, ct);
    }

    public void SpeakWithExplicitVoice(string text, VoiceOption voice, int rate, int pitch)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        string clean = CleanTextForSpeech(text);
        if (string.IsNullOrWhiteSpace(clean)) return;

        StopSpeaking();
        _speakCts = new CancellationTokenSource();
        var ct = _speakCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await SpeakWithFallbackAsync(clean, voice, Math.Clamp(rate, -10, 10), Math.Clamp(pitch, -25, 25), ct);
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
            }
        }, ct);
    }

    private async Task SpeakWithFallbackAsync(
        string text,
        VoiceOption preferred,
        int rate,
        int pitch,
        CancellationToken ct)
    {
        if (await TrySpeakWithEngineAsync(text, preferred, rate, pitch, ct))
            return;

        if (ct.IsCancellationRequested) return;

        if (preferred.Engine != "WindowsOneCore")
        {
            var oneCore = _voiceOptions.FirstOrDefault(v =>
                              v.Engine == "WindowsOneCore" &&
                              v.Locale.StartsWith("es", StringComparison.OrdinalIgnoreCase))
                          ?? _voiceOptions.FirstOrDefault(v => v.Engine == "WindowsOneCore");
            if (oneCore is not null && await TrySpeakWithEngineAsync(text, oneCore, rate, pitch, ct))
                return;
        }

        if (ct.IsCancellationRequested) return;

        if (preferred.Engine != "GoogleWeb")
        {
            var google = _voiceOptions.FirstOrDefault(v => v.Id == "google:es-MX")
                         ?? _voiceOptions.FirstOrDefault(v => v.Engine == "GoogleWeb");
            if (google is not null && await TrySpeakWithEngineAsync(text, google, rate, pitch, ct))
                return;
        }

        if (ct.IsCancellationRequested) return;

        if (preferred.Engine != "WindowsSapi")
        {
            var sapi = _voiceOptions.FirstOrDefault(v =>
                           v.Engine == "WindowsSapi" &&
                           (v.DisplayName.Contains("Spanish", StringComparison.OrdinalIgnoreCase) ||
                            v.DisplayName.Contains("Helena", StringComparison.OrdinalIgnoreCase)))
                       ?? _voiceOptions.FirstOrDefault(v => v.Engine == "WindowsSapi");
            if (sapi is not null)
            {
                await TrySpeakWithEngineAsync(text, sapi, rate, pitch, ct);
            }
        }
    }

    private async Task<bool> TrySpeakWithEngineAsync(
        string text,
        VoiceOption voice,
        int rate,
        int pitch,
        CancellationToken ct)
    {
        try
        {
            switch (voice.Engine)
            {
                case "WindowsOneCore":
                {
                    string displayName = voice.Id["onecore:".Length..];
                    var wavBytes = await SynthesizeOneCoreAsync(text, displayName, rate, pitch, ct);
                    if (wavBytes is { Length: > 128 })
                    {
                        await PlayAudioBytesAsync(wavBytes, ".wav", ct);
                        return true;
                    }
                    return false;
                }
                case "CharacterPreset":
                {
                    PresetProfiles.TryGetValue(voice.Id, out var profile);
                    var targetGender = profile.PreferFemale ? "Female" : "Male";
                    var oneCoreMatch = _voiceOptions.FirstOrDefault(v =>
                                           v.Engine == "WindowsOneCore" &&
                                           v.Locale.StartsWith("es", StringComparison.OrdinalIgnoreCase) &&
                                           v.Gender.Equals(targetGender, StringComparison.OrdinalIgnoreCase))
                                       ?? _voiceOptions.FirstOrDefault(v =>
                                           v.Engine == "WindowsOneCore" &&
                                           v.Locale.StartsWith("es", StringComparison.OrdinalIgnoreCase))
                                       ?? _voiceOptions.FirstOrDefault(v => v.Engine == "WindowsOneCore");

                    if (oneCoreMatch is null) return false;
                    string displayName = oneCoreMatch.Id["onecore:".Length..];
                    int effectiveRate = Math.Clamp(rate + profile.RateDelta, -10, 10);
                    int effectivePitch = Math.Clamp(pitch + profile.PitchDelta, -25, 25);
                    var wavBytes = await SynthesizeOneCoreAsync(text, displayName, effectiveRate, effectivePitch, ct);
                    if (wavBytes is { Length: > 128 })
                    {
                        await PlayAudioBytesAsync(wavBytes, ".wav", ct);
                        return true;
                    }
                    return false;
                }
                case "GoogleWeb":
                {
                    string lang = voice.Id["google:".Length..];
                    var mp3Bytes = await SynthesizeGoogleWebAsync(text, lang, ct);
                    if (mp3Bytes is { Length: > 128 })
                    {
                        await PlayAudioBytesAsync(mp3Bytes, ".mp3", ct);
                        return true;
                    }
                    return false;
                }
                case "WindowsSapi":
                {
                    string sapiDesc = voice.Id["sapi:".Length..];
                    return SpeakWithSapi(text, sapiDesc, rate);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return false;
        }

        return false;
    }

    public static async Task<byte[]?> SynthesizeGoogleWebAsync(string text, string lang, CancellationToken ct)
    {
        var chunks = SplitTextIntoChunks(text, 175);
        using var combined = new MemoryStream();

        foreach (var chunk in chunks)
        {
            ct.ThrowIfCancellationRequested();
            string url = $"https://translate.google.com/translate_tts?ie=UTF-8&q={Uri.EscapeDataString(chunk)}&tl={Uri.EscapeDataString(lang)}&client=tw-ob";
            using var resp = await SharedHttp.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return null;
            byte[] part = await resp.Content.ReadAsByteArrayAsync(ct);
            combined.Write(part, 0, part.Length);
        }

        return combined.Length > 0 ? combined.ToArray() : null;
    }

    public static async Task<byte[]?> SynthesizeOneCoreAsync(
        string text,
        string? displayName,
        int rateOffset,
        int pitchOffset,
        CancellationToken ct)
    {
        using var synth = new WinRtSpeech.SpeechSynthesizer();
        if (!string.IsNullOrWhiteSpace(displayName))
        {
            var match = WinRtSpeech.SpeechSynthesizer.AllVoices
                .FirstOrDefault(v => v.DisplayName.Equals(displayName, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                synth.Voice = match;
            }
        }

        synth.Options.SpeakingRate = Math.Clamp(1.0 + (rateOffset * 0.08), 0.55, 1.95);
        synth.Options.AudioPitch = Math.Clamp(1.0 + (pitchOffset * 0.02), 0.55, 1.65);

        using var speechStream = await synth.SynthesizeTextToStreamAsync(text).AsTask(ct);
        using var netStream = speechStream.AsStreamForRead();
        using var ms = new MemoryStream();
        await netStream.CopyToAsync(ms, ct);
        return ms.Length > 0 ? ms.ToArray() : null;
    }

    private bool SpeakWithSapi(string text, string sapiDesc, int rateOffset)
    {
        if (_spVoice is null) return false;
        try
        {
            _spVoice.Rate = Math.Clamp(rateOffset, -10, 10);
            _spVoice.Volume = Math.Clamp(_settings.Current.TtsVolume, 0, 100);

            if (!string.IsNullOrWhiteSpace(sapiDesc))
            {
                dynamic voices = _spVoice.GetVoices();
                int count = (int)voices.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic token = voices.Item(i);
                    string desc = (string)token.GetDescription();
                    if (desc.Equals(sapiDesc, StringComparison.OrdinalIgnoreCase))
                    {
                        _spVoice.Voice = token;
                        break;
                    }
                }
            }

            _spVoice.Speak(text, SvsFlagsAsync | SvsfPurgeBeforeSpeak);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task PlayAudioBytesAsync(byte[] bytes, string extension, CancellationToken ct)
    {
        string tempPath = Path.Combine(_tempAudioDir, $"tts_{Guid.NewGuid():N}{extension}");
        await File.WriteAllBytesAsync(tempPath, bytes, ct);

        await _uiDispatcher.InvokeAsync(() =>
        {
            if (ct.IsCancellationRequested)
            {
                TryDeleteFile(tempPath);
                return;
            }

            _ttsPlayer.Stop();
            _ttsPlayer.Close();
            TryDeleteFile(_lastTempAudioFile);
            _lastTempAudioFile = tempPath;

            _ttsPlayer.Open(new Uri(tempPath, UriKind.Absolute));
            _ttsPlayer.Volume = Math.Clamp(_settings.Current.TtsVolume / 100.0, 0.0, 1.0);
            _ttsPlayer.Play();
        });
    }

    public void StopSpeaking()
    {
        try
        {
            _speakCts?.Cancel();
            _speakCts?.Dispose();
            _speakCts = null;
        }
        catch
        {
            // Ignore.
        }

        if (_uiDispatcher.CheckAccess())
        {
            StopTtsPlayerOnUi();
        }
        else
        {
            _uiDispatcher.BeginInvoke(StopTtsPlayerOnUi);
        }

        if (_spVoice is not null)
        {
            try
            {
                _spVoice.Speak(string.Empty, SvsFlagsAsync | SvsfPurgeBeforeSpeak);
            }
            catch
            {
                // Ignore.
            }
        }
    }

    private void StopTtsPlayerOnUi()
    {
        try
        {
            _ttsPlayer.Stop();
            _ttsPlayer.Close();
            TryDeleteFile(_lastTempAudioFile);
            _lastTempAudioFile = null;
        }
        catch
        {
            // Ignore.
        }
    }

    public void PlayCharacterSound(CharacterPack? pack, string? soundId)
    {
        if (!_settings.Current.EnableSoundEffects || pack is null || string.IsNullOrWhiteSpace(soundId))
            return;

        var safeId = new string(soundId.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());
        var soundFile = Path.Combine(pack.SoundsFolder, $"{safeId}.mp3");
        if (!File.Exists(soundFile)) return;

        try
        {
            _sfxPlayer.Stop();
            _sfxPlayer.Open(new Uri(soundFile, UriKind.Absolute));
            _sfxPlayer.Volume = Math.Clamp(_settings.Current.TtsVolume / 120.0, 0.05, 0.8);
            _sfxPlayer.Play();
        }
        catch
        {
            // Ignore audio playback errors.
        }
    }

    public static string CleanTextForSpeech(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        string noMarkdown = raw.Replace("**", "").Replace("__", "").Replace("`", "");
        var sb = new StringBuilder(noMarkdown.Length);
        foreach (char c in noMarkdown)
        {
            if (char.IsSurrogate(c)) continue;
            if (c is '♪' or '⏰' or '⚙' or '✕' or '✨') continue;
            sb.Append(c);
        }
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }

    private static List<string> SplitTextIntoChunks(string text, int maxChars)
    {
        var result = new List<string>();
        var remaining = text.Trim();
        while (remaining.Length > maxChars)
        {
            int split = remaining.LastIndexOfAny(['.', '!', '?', ',', ' '], maxChars);
            if (split <= 20) split = maxChars;
            result.Add(remaining[..split].Trim());
            remaining = remaining[split..].Trim();
        }
        if (remaining.Length > 0) result.Add(remaining);
        return result;
    }

    private static void TryDeleteFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Ignore.
        }
    }

    public void Dispose()
    {
        StopSpeaking();
        try
        {
            _sfxPlayer.Close();
        }
        catch
        {
            // Ignore.
        }
    }
}
