using System.IO;
using MascotaVirtual.Models;
using MascotaVirtual.Services;
using Xunit;

namespace MascotaVirtual.Tests;

public sealed class CharacterRepositoryTests
{
    private static readonly string[] ExpectedCharacters =
    {
        "Clippy", "Bonzi", "Merlin", "Peedy", "Rover",
        "Genie", "Links", "Rocky", "F1", "Genius"
    };

    [Fact]
    public void AllTenClassicCharacters_LoadCleanly_AndResolveAllSemanticAnimations()
    {
        var assetsRoot = CharacterRepository.ResolveBuiltInAssetsRoot();
        Assert.False(string.IsNullOrWhiteSpace(assetsRoot), "Built-in assets/characters folder should be discoverable.");

        var tempCustomDir = Path.Combine(Path.GetTempPath(), $"mv_test_chars_{Guid.NewGuid():N}");
        try
        {
            var repo = new CharacterRepository(tempCustomDir);
            var loaded = repo.LoadAll(assetsRoot);

            foreach (var expected in ExpectedCharacters)
            {
                var pack = repo.FindByName(expected);
                Assert.NotNull(pack);
                Assert.True(File.Exists(pack!.MapPath), $"map.png missing for {expected}");
                Assert.True(pack.Definition.FrameWidth > 0);
                Assert.True(pack.Definition.FrameHeight > 0);
                Assert.True(pack.Definition.OverlayCount >= 1);
                Assert.NotEmpty(pack.Definition.Animations);
            }

            Assert.True(loaded.Count >= 10);

            var bonzi = repo.FindByName("Bonzi");
            Assert.NotNull(bonzi);
            Assert.Equal("Bonzi", bonzi!.DisplayName);
            Assert.DoesNotContain("Limpio", bonzi.DisplayName, StringComparison.OrdinalIgnoreCase);

            var speech = new SpeechService(new SettingsService(tempCustomDir));
            var engine = new SpriteAnimationEngine(speech);

            foreach (var pack in loaded)
            {
                foreach (SemanticAnimation semantic in Enum.GetValues<SemanticAnimation>())
                {
                    var resolved = engine.ResolveAnimationName(pack, semantic);
                    Assert.False(string.IsNullOrWhiteSpace(resolved),
                        $"Character {pack.Name} failed to resolve semantic animation {semantic}");
                    Assert.True(pack.Definition.Animations.ContainsKey(resolved!));
                }
            }

            engine.Dispose();
            speech.Dispose();
        }
        finally
        {
            if (Directory.Exists(tempCustomDir))
                Directory.Delete(tempCustomDir, recursive: true);
        }
    }
}
