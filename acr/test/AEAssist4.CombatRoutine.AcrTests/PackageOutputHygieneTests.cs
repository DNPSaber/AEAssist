using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>校验 ACR 包产物目录的发布洁净度，防止宿主 DLL、离线库或 .deps.json 泄露进包目录。</summary>
public sealed class PackageOutputHygieneTests
{
    private static readonly string[] ForbiddenExactFiles =
    [
        "AEAssist4.CombatRoutine.Contracts.dll",
        "AEAssist4.Jobs.dll",
        "AEAssist4.ImGuiEx.dll",
    ];

    [Theory]
    [InlineData("BardAI")]
    [InlineData("MachinistAI")]
    [InlineData("WhiteMageAI")]
    [InlineData("WarriorAI")]
    [InlineData("PictomancerAI")]
    [InlineData("PaladinAI")]
    [InlineData("DarkKnightAI")]
    [InlineData("GunbreakerAI")]
    [InlineData("ScholarAI")]
    [InlineData("AstrologianAI")]
    [InlineData("SageAI")]
    [InlineData("DancerAI")]
    [InlineData("BlackMageAI")]
    [InlineData("SummonerAI")]
    [InlineData("RedMageAI")]
    [InlineData("BlueMageAI")]
    [InlineData("BeastmasterAI")]
    [InlineData("MonkAI")]
    [InlineData("DragoonAI")]
    [InlineData("NinjaAI")]
    [InlineData("SamuraiAI")]
    [InlineData("ReaperAI")]
    [InlineData("ViperAI")]
    [InlineData("BaseClassAI")]
    public void BuiltPackageDirectoryContainsOnlySelfContainedArtifactsAndNoForbiddenHostFiles(string folder)
    {
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        Assert.True(Directory.Exists(packageDir), $"Built package directory does not exist: {packageDir}");

        var files = Directory.EnumerateFiles(packageDir, "*", SearchOption.AllDirectories)
            .Select(Path.GetFileName)
            .Where(name => name is not null)
            .Select(name => name!)
            .ToArray();

        Assert.Contains($"{folder}.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("AEAssist4.ACR.Common.dll", files, StringComparer.OrdinalIgnoreCase);

        foreach (var forbidden in ForbiddenExactFiles)
            Assert.DoesNotContain(files, file => string.Equals(file, forbidden, StringComparison.OrdinalIgnoreCase));

        Assert.DoesNotContain(files, file =>
            file.StartsWith("Dalamud", StringComparison.OrdinalIgnoreCase)
            && file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(files, file => file.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase));

        if (string.Equals(folder, "BaseClassAI", StringComparison.OrdinalIgnoreCase))
        {
            string[] forbiddenJobPackages =
            [
                "PaladinAI.dll", "MonkAI.dll", "WarriorAI.dll",
                "DragoonAI.dll", "BardAI.dll", "WhiteMageAI.dll",
                "BlackMageAI.dll", "SummonerAI.dll", "NinjaAI.dll",
            ];
            foreach (var jobDll in forbiddenJobPackages)
                Assert.DoesNotContain(files, file => string.Equals(file, jobDll, StringComparison.OrdinalIgnoreCase));

            Assert.DoesNotContain(files, file =>
                file.StartsWith("timeline-api", StringComparison.OrdinalIgnoreCase)
                && (file.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
                    || file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)));
        }
    }
}
