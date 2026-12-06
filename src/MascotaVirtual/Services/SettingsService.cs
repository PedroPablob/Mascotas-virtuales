using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;
using MascotaVirtual.Models;

namespace MascotaVirtual.Services;

public sealed class SettingsService
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryName = "MascotaVirtual";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string DataDirectory { get; }
    public string SettingsFilePath { get; }
    public AppSettings Current { get; private set; }

    public SettingsService(string? customDataDirectory = null)
    {
        DataDirectory = customDataDirectory
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MascotaVirtual");
        Directory.CreateDirectory(DataDirectory);
        SettingsFilePath = Path.Combine(DataDirectory, "settings.json");
        Current = Load();
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = File.ReadAllText(SettingsFilePath);
                // Detect v1 settings (written before SettingsVersion existed)
                bool hadVersionProp = json.Contains("\"SettingsVersion\"", StringComparison.OrdinalIgnoreCase);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    bool changed = false;
                    if (!hadVersionProp || loaded.SettingsVersion < 2 ||
                        loaded.TtsVoiceName.StartsWith("edge:", StringComparison.OrdinalIgnoreCase))
                    {
                        MigrateFromV1(loaded);
                        changed = true;
                    }

                    if (NormalizeInvalidAiPreset(loaded))
                    {
                        changed = true;
                    }

                    Current = loaded;
                    if (changed) Save();
                    return Current;
                }
            }
        }
        catch
        {
            // Fall back to default settings if file is corrupted.
        }

        Current = new AppSettings();
        return Current;
    }

    private static void MigrateFromV1(AppSettings loaded)
    {
        loaded.SettingsVersion = 2;
        loaded.AlwaysOnTop = true;

        if (!loaded.LlmEnabled && string.IsNullOrWhiteSpace(loaded.LlmApiKey))
        {
            loaded.AiPreset = AiProviderPreset.GratisSinClave;
            loaded.LlmEnabled = true;
            loaded.LlmEndpoint = "https://text.pollinations.ai/openai";
            loaded.LlmModel = "openai-fast";
        }

        if (string.IsNullOrWhiteSpace(loaded.TtsVoiceName) ||
            loaded.TtsVoiceName.StartsWith("edge:", StringComparison.OrdinalIgnoreCase) ||
            (!loaded.TtsVoiceName.Contains(':') && loaded.TtsVoiceName.Contains("Desktop", StringComparison.OrdinalIgnoreCase)))
        {
            loaded.TtsVoiceName = "onecore:Microsoft Pablo";
        }
    }

    public static bool NormalizeInvalidAiPreset(AppSettings settings)
    {
        if (settings.LlmEnabled &&
            settings.AiPreset is AiProviderPreset.GoogleGemini or AiProviderPreset.Groq or AiProviderPreset.OpenAI &&
            string.IsNullOrWhiteSpace(settings.LlmApiKey))
        {
            settings.AiPreset = AiProviderPreset.GratisSinClave;
            settings.LlmEndpoint = "https://text.pollinations.ai/openai";
            settings.LlmModel = "openai-fast";
            return true;
        }

        if (settings.AiPreset == AiProviderPreset.GratisSinClave &&
            (string.IsNullOrWhiteSpace(settings.LlmModel) ||
             settings.LlmModel.Equals("openai", StringComparison.OrdinalIgnoreCase)))
        {
            settings.LlmModel = "openai-fast";
            return true;
        }

        return false;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            var json = JsonSerializer.Serialize(Current, JsonOptions);
            File.WriteAllText(SettingsFilePath, json);
        }
        catch
        {
            // Ignore disk write failures gracefully.
        }
    }

    public void ApplyStartupRegistration(bool enabled)
    {
        Current.StartWithWindows = enabled;
        Save();

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key is null) return;

            if (enabled)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue(AppRegistryName, $"\"{exePath}\"");
                }
            }
            else
            {
                key.DeleteValue(AppRegistryName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Registry access may be restricted by policy.
        }
    }
}
