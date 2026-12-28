using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// <see cref="DutyFlowCatalog"/> 显式内置物理文件列表与原子源同步行为测试（零临时目录复制、保留真实路径、哈希增量与版本号）。
/// </summary>
public sealed class DutyFlowCatalogSourcesTests
{
    private static void WriteFlowFile(string path, uint territoryId, uint conditionId, string dutyKey, string displayName)
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = territoryId,
            ContentFinderConditionId = conditionId,
            DutyKey = dutyKey,
            DisplayName = displayName,
            MinLevel = 50,
            PartySize = 4,
            Nodes =
            [
                new DutyFlowNode { Id = "n1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 1f, 0f) },
                new DutyFlowNode { Id = "n2", Kind = DutyFlowNodeKind.BossArena, Position = new DutyFlowVector3(10f, 1f, 0f) },
            ],
        };
        File.WriteAllText(path, JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument));
    }

    [Fact]
    public void LoadFromBundledFilesAndUserDirectoryOverridesDuplicateAndPreservesRealPaths()
    {
        var root = Directory.CreateTempSubdirectory("ae4-df-cat-src-").FullName;
        try
        {
            var bundledDir = Path.Combine(root, "bundled");
            var userDir = Path.Combine(root, "user");
            Directory.CreateDirectory(bundledDir);
            Directory.CreateDirectory(userDir);

            var bundled1 = Path.Combine(bundledDir, "1040.flow.json");
            var bundled2 = Path.Combine(bundledDir, "1062.flow.json");
            var userOverride = Path.Combine(userDir, "1040.flow.json");
            WriteFlowFile(bundled1, 1040u, 6u, "d_1040", "Bundled 1040");
            WriteFlowFile(bundled2, 1062u, 27u, "d_1062", "Bundled 1062");
            WriteFlowFile(userOverride, 1040u, 6u, "d_1040", "User 1040");

            var catalog = new DutyFlowCatalog();
            var count = catalog.LoadFromBundledFilesAndUserDirectory([bundled1, bundled2, bundled1], userDir, bundledDir);

            Assert.Equal(2, count);
            Assert.Equal(2, catalog.Documents.Count);
            Assert.True(catalog.TryGetByTerritory(1040u, out var doc1040));
            Assert.Equal("User 1040", doc1040.DisplayName);
            Assert.True(catalog.TryGetMetadata(1040u, out var meta1040));
            Assert.Equal(Path.GetFullPath(userOverride), meta1040.FilePath);

            Assert.True(catalog.TryGetMetadata(1062u, out var meta1062));
            Assert.Equal(Path.GetFullPath(bundled2), meta1062.FilePath);
            Assert.True(catalog.Version > 0);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TrySyncSourcesAtomicReusesInstancesWhenUnchangedAndBumpsVersionOnChange()
    {
        var root = Directory.CreateTempSubdirectory("ae4-df-cat-sync-").FullName;
        try
        {
            var bundledDir = Path.Combine(root, "bundled");
            var userDir = Path.Combine(root, "user");
            Directory.CreateDirectory(bundledDir);
            Directory.CreateDirectory(userDir);

            var bundled1 = Path.Combine(bundledDir, "1040.flow.json");
            var userOverride = Path.Combine(userDir, "1040.flow.json");
            WriteFlowFile(bundled1, 1040u, 6u, "d_1040", "Bundled 1040");

            var catalog = new DutyFlowCatalog();
            Assert.True(catalog.TrySyncSourcesAtomic([bundled1], bundledDir, userDir, out var firstResult, keepLastValidOnError: false));
            Assert.True(firstResult.Changed);
            var versionAfterFirst = catalog.Version;
            var firstDoc = Assert.Single(catalog.Documents);

            // 内容未变化时再次同步：Changed 为 false，Version 不变，且复用同一文档实例。
            Assert.True(catalog.TrySyncSourcesAtomic([bundled1], bundledDir, userDir, out var secondResult, keepLastValidOnError: false));
            Assert.False(secondResult.Changed);
            Assert.Equal(versionAfterFirst, catalog.Version);
            Assert.Same(firstDoc, Assert.Single(catalog.Documents));

            // 用户目录新增覆盖文件：Changed 为 true，Version 递增，内容切换为用户版本。
            WriteFlowFile(userOverride, 1040u, 6u, "d_1040", "User 1040 Override");
            Assert.True(catalog.TrySyncSourcesAtomic([bundled1], bundledDir, userDir, out var thirdResult, keepLastValidOnError: false));
            Assert.True(thirdResult.Changed);
            Assert.True(catalog.Version > versionAfterFirst);
            Assert.Equal("User 1040 Override", Assert.Single(catalog.Documents).DisplayName);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AdoptFromCopiesSnapshotAndOnlyBumpsVersionWhenEffectiveContentChanges()
    {
        var root = Directory.CreateTempSubdirectory("ae4-df-cat-adopt-").FullName;
        try
        {
            var bundledDir = Path.Combine(root, "bundled");
            Directory.CreateDirectory(bundledDir);
            var flowPath = Path.Combine(bundledDir, "1040.flow.json");
            WriteFlowFile(flowPath, 1040u, 6u, "d_1040", "Initial 1040");

            var staged1 = new DutyFlowCatalog();
            Assert.True(staged1.TrySyncSourcesAtomic([flowPath], bundledDir, null, out _, keepLastValidOnError: false));

            var target = new DutyFlowCatalog();
            Assert.True(target.AdoptFrom(staged1));
            Assert.Single(target.Documents);
            Assert.True(target.TryGetMetadata(1040u, out var meta));
            Assert.Equal(Path.GetFullPath(flowPath), meta.FilePath);
            var versionAfterFirstAdopt = target.Version;
            Assert.True(versionAfterFirstAdopt > 0);

            // 相同内容再次接管：changed=false，Version 不重复递增。
            var stagedSame = new DutyFlowCatalog();
            Assert.True(stagedSame.TrySyncSourcesAtomic([flowPath], bundledDir, null, out _, keepLastValidOnError: false));
            Assert.False(target.AdoptFrom(stagedSame));
            Assert.Equal(versionAfterFirstAdopt, target.Version);

            // 内容变化后再次接管：changed=true，Version 递增并更新文档。
            WriteFlowFile(flowPath, 1040u, 6u, "d_1040", "Updated 1040");
            var stagedUpdated = new DutyFlowCatalog();
            Assert.True(stagedUpdated.TrySyncSourcesAtomic([flowPath], bundledDir, null, out _, keepLastValidOnError: false));
            Assert.True(target.AdoptFrom(stagedUpdated));
            Assert.True(target.Version > versionAfterFirstAdopt);
            Assert.Equal("Updated 1040", Assert.Single(target.Documents).DisplayName);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
