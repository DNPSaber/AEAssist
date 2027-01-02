using AEAssist4.ContentPacks;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>
/// 验证 Pack v2 构建期索引生成与 <c>--if-stale</c> 增量判定：
/// 原始 <c>duties/</c> + <c>global/</c> 生成可通过校验的索引、未变更时保留 mtime、单文件变动/缺失/脏分片触发重建。
/// </summary>
public sealed class PackIndexBuildTimeTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ae4-pack-buildtime-").FullName;

    public PackIndexBuildTimeTests()
    {
        WriteRawOfficialLikePack(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void IndexIfStaleBuildsValidPackV2IndexFromRawDirectories()
    {
        Assert.False(File.Exists(Path.Combine(_root, "pack.json")));
        Assert.False(Directory.Exists(Path.Combine(_root, "index")));

        var exit = Program.Main(["index", "--pack", _root, "--pack-id", "demo", "--if-stale"]);
        Assert.Equal(0, exit);
        Assert.True(File.Exists(Path.Combine(_root, "pack.json")));
        Assert.True(Directory.Exists(Path.Combine(_root, "index")));

        var validation = ContentPackValidator.Validate(_root, new ContentPackRoots(_root));
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => i.Format())));
        Assert.Single(validation.DutyBuckets);
        Assert.Contains(validation.Entries, e => e.Role == ContentPackRoles.EncounterScript && e.DutyKey == "test_duty");
        Assert.Contains(validation.Entries, e => e.Role == ContentPackRoles.Static && e.Variant == "duties/manifest");
    }

    [Fact]
    public void IndexIfStalePreservesMtimesWhenPackIsFresh()
    {
        Assert.Equal(0, Program.Main(["index", "--pack", _root, "--pack-id", "demo"]));

        var trackedFiles = GetIndexFiles(_root);
        Assert.True(trackedFiles.Count >= 2);
        var sentinelTime = DateTime.UtcNow.AddMinutes(-10);
        foreach (var file in trackedFiles)
            File.SetLastWriteTimeUtc(file, sentinelTime);

        var exit = Program.Main(["index", "--pack", _root, "--pack-id", "demo", "--if-stale"]);
        Assert.Equal(0, exit);

        foreach (var file in trackedFiles)
            Assert.Equal(sentinelTime, File.GetLastWriteTimeUtc(file));
    }

    [Fact]
    public void IndexIfStaleRegeneratesOnSingleFileModification()
    {
        Assert.Equal(0, Program.Main(["index", "--pack", _root, "--pack-id", "demo"]));

        var packJsonPath = Path.Combine(_root, "pack.json");
        var beforePackJson = File.ReadAllText(packJsonPath);
        var sentinelTime = DateTime.UtcNow.AddMinutes(-10);
        foreach (var file in GetIndexFiles(_root))
            File.SetLastWriteTimeUtc(file, sentinelTime);

        var scriptPath = Path.Combine(_root, "duties", "test_duty", "scripts", "Example.cs");
        File.WriteAllText(scriptPath, """
            public sealed class Example
            {
                public int Radius => 10;
            }
            """);

        var exit = Program.Main(["index", "--pack", _root, "--pack-id", "demo", "--if-stale"]);
        Assert.Equal(0, exit);

        Assert.NotEqual(beforePackJson, File.ReadAllText(packJsonPath));
        Assert.True(File.GetLastWriteTimeUtc(packJsonPath) > sentinelTime);

        var validation = ContentPackValidator.Validate(_root, new ContentPackRoots(_root));
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => i.Format())));
    }

    [Fact]
    public void IndexIfStaleRegeneratesWhenIndexDirMissingOrContainsStaleShard()
    {
        Assert.Equal(0, Program.Main(["index", "--pack", _root, "--pack-id", "demo"]));

        var indexDir = Path.Combine(_root, "index");
        var staleShard = Path.Combine(indexDir, "duties", "stale.index.json");
        File.WriteAllText(staleShard, "{}");

        Assert.Equal(0, Program.Main(["index", "--pack", _root, "--pack-id", "demo", "--if-stale"]));
        Assert.False(File.Exists(staleShard));

        Directory.Delete(indexDir, recursive: true);
        Assert.Equal(0, Program.Main(["index", "--pack", _root, "--pack-id", "demo", "--if-stale"]));
        Assert.True(Directory.Exists(indexDir));

        var validation = ContentPackValidator.Validate(_root, new ContentPackRoots(_root));
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => i.Format())));
    }

    private static List<string> GetIndexFiles(string packRoot)
    {
        var files = new List<string> { Path.Combine(packRoot, "pack.json") };
        var indexDir = Path.Combine(packRoot, "index");
        if (Directory.Exists(indexDir))
            files.AddRange(Directory.EnumerateFiles(indexDir, "*.json", SearchOption.AllDirectories));
        files.Sort(StringComparer.Ordinal);
        return files;
    }

    private static void WriteRawOfficialLikePack(string packRoot)
    {
        var globalDuties = Path.Combine(packRoot, "global", "duties");
        Directory.CreateDirectory(globalDuties);
        File.WriteAllText(Path.Combine(globalDuties, "manifest.json"), """
            {
              "dataVersion": "1.2.3",
              "entries": [
                {
                  "dutyKey": "test_duty",
                  "territoryId": 999,
                  "contentFinderConditionId": 888,
                  "hasCustomScript": true
                }
              ]
            }
            """);
        File.WriteAllText(Path.Combine(globalDuties, "metadata.json"), """
            {
              "duties": [
                {
                  "dutyKey": "test_duty",
                  "expansion": "Dawntrail"
                }
              ]
            }
            """);

        var scriptDir = Path.Combine(packRoot, "duties", "test_duty", "scripts");
        Directory.CreateDirectory(scriptDir);
        File.WriteAllText(Path.Combine(scriptDir, "Example.cs"), """
            public sealed class Example
            {
                public int Radius => 8;
            }
            """);
    }
}
