using System.Text.Json.Serialization;

namespace MascotaVirtual.Models;

/// <summary>
/// Root metadata parsed from a character's agent.json file.
/// </summary>
public sealed class AgentDefinition
{
    [JsonPropertyName("overlayCount")]
    public int OverlayCount { get; set; } = 1;

    [JsonPropertyName("sounds")]
    public List<string> Sounds { get; set; } = new();

    [JsonPropertyName("framesize")]
    public List<int> Framesize { get; set; } = new() { 124, 93 };

    [JsonPropertyName("animations")]
    public Dictionary<string, AgentAnimation> Animations { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public int FrameWidth => Framesize.Count >= 1 && Framesize[0] > 0 ? Framesize[0] : 124;
    public int FrameHeight => Framesize.Count >= 2 && Framesize[1] > 0 ? Framesize[1] : 93;
}

public sealed class AgentAnimation
{
    [JsonPropertyName("frames")]
    public List<AgentFrame> Frames { get; set; } = new();

    [JsonPropertyName("useExitBranching")]
    public bool UseExitBranching { get; set; }
}

public sealed class AgentFrame
{
    [JsonPropertyName("duration")]
    public int Duration { get; set; } = 100;

    [JsonPropertyName("images")]
    public List<int[]>? Images { get; set; }

    [JsonPropertyName("sound")]
    public string? Sound { get; set; }

    [JsonPropertyName("exitBranch")]
    public int? ExitBranch { get; set; }

    [JsonPropertyName("branching")]
    public AgentBranching? Branching { get; set; }
}

public sealed class AgentBranching
{
    [JsonPropertyName("branches")]
    public List<AgentBranchOption> Branches { get; set; } = new();
}

public sealed class AgentBranchOption
{
    [JsonPropertyName("frameIndex")]
    public int FrameIndex { get; set; }

    [JsonPropertyName("weight")]
    public int Weight { get; set; }
}

/// <summary>
/// Represents a loaded character pack ready for rendering and personality responses.
/// </summary>
public sealed class CharacterPack
{
    public required string Name { get; init; }
    public required string DisplayName { get; init; }
    public required string Tagline { get; init; }
    public required string PersonalityPrompt { get; init; }
    public required string FolderPath { get; init; }
    public required string MapPath { get; init; }
    public required string SoundsFolder { get; init; }
    public required AgentDefinition Definition { get; init; }
    public bool IsCustom { get; init; }
}

public enum SemanticAnimation
{
    Show,
    Hide,
    Greet,
    Wave,
    Idle,
    Suggest,
    Explain,
    Think,
    Alert,
    Pleased,
    Search,
    Write,
    Music,
    Goodbye
}
