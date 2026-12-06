using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using MascotaVirtual.Models;

namespace MascotaVirtual.Services;

public sealed class CharacterRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Dictionary<string, (string DisplayName, string Tagline, string Personality)> ClassicMetadata =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Clippy"] = (
                "Clippy",
                "El clásico clip asistente de Office, ahora potenciado para Windows 11",
                "Eres Clippy, el icónico clip de Microsoft Office modernizado. Eres entusiasta, servicial, un poco nostálgico y directo."
            ),
            ["Bonzi"] = (
                "Bonzi",
                "El famoso gorila morado rescatado: 100% open-source y cero adware",
                "Eres Bonzi, el gorila morado rescatado de los años 2000, ahora completamente limpio, bromista, amigable y amante de la música."
            ),
            ["Merlin"] = (
                "Merlin",
                "El mago sabio de Microsoft Agent",
                "Eres Merlin, un mago sabio, sereno y ligeramente teatral que ayuda al usuario con trucos digitales y productividad."
            ),
            ["Peedy"] = (
                "Peedy",
                "El loro verde carismático amante de la música",
                "Eres Peedy, un loro alegre, musical y conversador que adora recomendar canciones y acompañar mientras trabajas."
            ),
            ["Rover"] = (
                "Rover",
                "El perrito buscador de Windows XP",
                "Eres Rover, el leal perrito de búsqueda de Windows XP. Eres juguetón, curioso y siempre listo para encontrar apps o música."
            ),
            ["Genie"] = (
                "Genie",
                "El genio de la lámpara de Microsoft Agent",
                "Eres Genie, un genio ágil e ingenioso que concede deseos digitales en Windows con humor."
            ),
            ["Links"] = (
                "Links",
                "El gato curioso de Microsoft Office",
                "Eres Links, un gato atento, elegante y algo curioso que vigila tus hábitos con discreción."
            ),
            ["Rocky"] = (
                "Rocky",
                "El perro energético asistente de Office",
                "Eres Rocky, un perro leal, energético y optimista que anima al usuario en su jornada."
            ),
            ["F1"] = (
                "F1",
                "El robot futurista de Office",
                "Eres F1, un pequeño robot preciso, eficiente y con humor tecnológico."
            ),
            ["Genius"] = (
                "Genius",
                "El científico brillante de Office",
                "Eres Genius, un científico entusiasta y analítico que optimiza tu rutina y responde con datos claros."
            )
        };

    private readonly string _customCharactersRoot;
    private readonly List<CharacterPack> _packs = new();

    public IReadOnlyList<CharacterPack> Characters => _packs;

    public CharacterRepository(string? customCharactersRoot = null)
    {
        _customCharactersRoot = customCharactersRoot
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "MascotaVirtual",
                "characters");
    }

    public IReadOnlyList<CharacterPack> LoadAll(string? explicitAssetsRoot = null)
    {
        _packs.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var builtInRoot = explicitAssetsRoot ?? ResolveBuiltInAssetsRoot();
        if (!string.IsNullOrWhiteSpace(builtInRoot) && Directory.Exists(builtInRoot))
        {
            LoadFromDirectory(builtInRoot, isCustom: false, seen);
        }

        if (Directory.Exists(_customCharactersRoot))
        {
            LoadFromDirectory(_customCharactersRoot, isCustom: true, seen);
        }

        return _packs;
    }

    public CharacterPack? FindByName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return _packs.FirstOrDefault(p =>
            p.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
            p.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public CharacterPack? ImportCharacterFolder(string sourceFolder)
    {
        if (!Directory.Exists(sourceFolder))
            throw new DirectoryNotFoundException("La carpeta seleccionada no existe.");

        var mapSource = Path.Combine(sourceFolder, "map.png");
        if (!File.Exists(mapSource))
            throw new FileNotFoundException("La carpeta debe contener un archivo map.png.", mapSource);

        var jsonSource = Path.Combine(sourceFolder, "agent.json");
        var jsSource = Path.Combine(sourceFolder, "agent.js");
        if (!File.Exists(jsonSource) && !File.Exists(jsSource))
            throw new FileNotFoundException("La carpeta debe contener agent.json o agent.js.");

        var folderName = Path.GetFileName(sourceFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        Directory.CreateDirectory(_customCharactersRoot);
        var destFolder = Path.Combine(_customCharactersRoot, folderName);
        CopyDirectory(sourceFolder, destFolder);

        // Convert agent.js -> agent.json if only agent.js was provided.
        var destJson = Path.Combine(destFolder, "agent.json");
        var destJs = Path.Combine(destFolder, "agent.js");
        if (!File.Exists(destJson) && File.Exists(destJs))
        {
            var rawJs = File.ReadAllText(destJs);
            var cleanJson = StripClippyReadyWrapper(rawJs);
            File.WriteAllText(destJson, cleanJson);
        }

        LoadAll();
        return FindByName(folderName);
    }

    private void LoadFromDirectory(string rootDir, bool isCustom, HashSet<string> seen)
    {
        foreach (var dir in Directory.GetDirectories(rootDir).OrderBy(Path.GetFileName))
        {
            var name = Path.GetFileName(dir);
            if (string.IsNullOrWhiteSpace(name) || seen.Contains(name))
                continue;

            var pack = TryLoadCharacterFolder(dir, name, isCustom);
            if (pack is not null)
            {
                seen.Add(name);
                _packs.Add(pack);
            }
        }
    }

    private static CharacterPack? TryLoadCharacterFolder(string dir, string name, bool isCustom)
    {
        var mapPath = Path.Combine(dir, "map.png");
        if (!File.Exists(mapPath)) return null;

        string? jsonText = null;
        var jsonPath = Path.Combine(dir, "agent.json");
        var jsPath = Path.Combine(dir, "agent.js");

        if (File.Exists(jsonPath))
        {
            jsonText = File.ReadAllText(jsonPath);
        }
        else if (File.Exists(jsPath))
        {
            jsonText = StripClippyReadyWrapper(File.ReadAllText(jsPath));
        }

        if (string.IsNullOrWhiteSpace(jsonText)) return null;

        AgentDefinition? def;
        try
        {
            def = JsonSerializer.Deserialize<AgentDefinition>(jsonText, JsonOptions);
        }
        catch
        {
            return null;
        }

        if (def is null || def.Animations.Count == 0) return null;

        var soundsDir = Path.Combine(dir, "sounds");
        var (displayName, tagline, personality) = ClassicMetadata.TryGetValue(name, out var meta)
            ? meta
            : (name, "Personaje personalizado importado", $"Eres {name}, un asistente virtual de escritorio en Windows.");

        return new CharacterPack
        {
            Name = name,
            DisplayName = displayName,
            Tagline = tagline,
            PersonalityPrompt = personality,
            FolderPath = dir,
            MapPath = mapPath,
            SoundsFolder = soundsDir,
            Definition = def,
            IsCustom = isCustom
        };
    }

    public static string StripClippyReadyWrapper(string content)
    {
        var trimmed = content.Trim();
        trimmed = Regex.Replace(trimmed, @"^clippy\.ready\(\s*['""][^'""]+['""]\s*,\s*", string.Empty);
        trimmed = Regex.Replace(trimmed, @"\)\s*;?\s*$", string.Empty);
        return trimmed;
    }

    public static string? ResolveBuiltInAssetsRoot()
    {
        var candidates = new List<string>();
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 7 && current is not null; i++)
        {
            candidates.Add(Path.Combine(current.FullName, "assets", "characters"));
            current = current.Parent;
        }

        return candidates.FirstOrDefault(Directory.Exists);
    }

    private static void CopyDirectory(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var subDir in Directory.GetDirectories(sourceDir))
        {
            CopyDirectory(subDir, Path.Combine(destDir, Path.GetFileName(subDir)));
        }
    }
}
