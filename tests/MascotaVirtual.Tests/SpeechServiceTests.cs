using System.IO;
using MascotaVirtual.Services;
using Xunit;

namespace MascotaVirtual.Tests;

public sealed class SpeechServiceTests
{
    [Fact]
    public void VoiceCatalog_ContainsOneCorePresetsGoogleAndSapiVoices()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"mv_speech_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var settings = new SettingsService(tempDir);
            using var speech = new SpeechService(settings);

            Assert.True(speech.VoiceOptions.Count >= 15, $"Expected >=15 voices, found {speech.VoiceOptions.Count}");
            Assert.DoesNotContain(speech.VoiceOptions, v => v.Engine == "EdgeNeural");
            Assert.Contains(speech.VoiceOptions, v => v.Engine == "WindowsOneCore");
            Assert.Contains(speech.VoiceOptions, v => v.Engine == "CharacterPreset");
            Assert.Contains(speech.VoiceOptions, v => v.Engine == "GoogleWeb");
            Assert.Contains(speech.VoiceOptions, v => v.Engine == "WindowsSapi");

            var flavorBonzi = SpeechService.GetCharacterVoiceFlavor("Bonzi");
            var flavorPeedy = SpeechService.GetCharacterVoiceFlavor("Peedy");
            Assert.True(flavorBonzi.PitchDelta < 0);
            Assert.True(flavorPeedy.PitchDelta > 0);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void CleanTextForSpeech_StripsMarkdownAndEmojis()
    {
        string cleaned = SpeechService.CleanTextForSpeech("🚀 **Hola** `Clippy` 📌 ⏰");
        Assert.Equal("Hola Clippy", cleaned);
    }

    [Fact]
    [Trait("Category", "LiveNetwork")]
    public async Task OneCoreAndGoogle_SynthesizeRealAudioBytes()
    {
        var oneCoreBytes = await SpeechService.SynthesizeOneCoreAsync(
            "Hola mundo desde Windows",
            displayName: null,
            rateOffset: 0,
            pitchOffset: 0,
            CancellationToken.None);

        Assert.NotNull(oneCoreBytes);
        Assert.True(oneCoreBytes!.Length > 500, $"Expected WAV bytes from OneCore, got {oneCoreBytes.Length}");

        var googleBytes = await SpeechService.SynthesizeGoogleWebAsync(
            "Hola mundo desde Windows",
            "es-MX",
            CancellationToken.None);

        Assert.NotNull(googleBytes);
        Assert.True(googleBytes!.Length > 500, $"Expected MP3 bytes from Google Web TTS, got {googleBytes.Length}");
    }

    [Fact]
    public void EachClassicMascot_HasMeaningfulDistinctDefaultVoice_AndSupportsUserOverride()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"mv_char_voices_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var settings = new SettingsService(tempDir);
            using var speech = new SpeechService(settings);

            string[] mascots =
            {
                "Clippy", "Bonzi", "Merlin", "Peedy", "Rover",
                "Genie", "Links", "Rocky", "F1", "Genius"
            };

            var signatures = new HashSet<(string VoiceId, int Rate, int Pitch)>();
            foreach (var name in mascots)
            {
                var resolved = speech.ResolveVoiceForCharacter(name);
                Assert.NotNull(resolved);
                Assert.False(resolved!.IsUserOverride);
                Assert.False(string.IsNullOrWhiteSpace(resolved.Reason));

                bool unique = signatures.Add((resolved.Voice.Id, resolved.EffectiveRate, resolved.EffectivePitch));
                Assert.True(unique, $"Mascot {name} shared identical voice signature with another mascot.");
            }
            Assert.Equal(10, signatures.Count);

            // User override applies only to the chosen character
            settings.Current.CharacterVoiceOverrides["Bonzi"] = "google:es-AR";
            var bonziOverride = speech.ResolveVoiceForCharacter("Bonzi")!;
            var clippyDefault = speech.ResolveVoiceForCharacter("Clippy")!;
            Assert.True(bonziOverride.IsUserOverride);
            Assert.Equal("google:es-AR", bonziOverride.Voice.Id);
            Assert.False(clippyDefault.IsUserOverride);
            Assert.NotEqual("google:es-AR", clippyDefault.Voice.Id);

            // Disabling per-character presets falls back to single global voice
            settings.Current.UseCharacterVoicePresets = false;
            settings.Current.TtsVoiceName = "google:es-US";
            Assert.Equal("google:es-US", speech.ResolveVoiceForCharacter("Clippy")!.Voice.Id);
            Assert.Equal("google:es-US", speech.ResolveVoiceForCharacter("Merlin")!.Voice.Id);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
