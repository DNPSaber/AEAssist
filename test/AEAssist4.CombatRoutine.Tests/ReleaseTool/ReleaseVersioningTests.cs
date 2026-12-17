using AEAssist4.ReleaseTool.Core;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.ReleaseTool;

// 版本号文件与 versions.json：语义化解析、自增、滚动保留最近三个版本。
public sealed class ReleaseVersioningTests
{
    [Theory]
    [InlineData("1.0.0", 1, 0, 0)]
    [InlineData("1.10.3", 1, 10, 3)]
    public void ParsesStrictSemanticVersions(string value, int major, int minor, int patch)
    {
        Assert.True(ReleaseSemanticVersion.TryParse(value, out var version));
        Assert.Equal(new ReleaseSemanticVersion(major, minor, patch), version);
        Assert.Equal(value, version.ToString());
    }

    [Theory]
    [InlineData("1")]
    [InlineData("1.0")]
    [InlineData("01.0.0")]
    [InlineData("1.0.0-beta")]
    [InlineData("v1.0.0")]
    public void RejectsNonSemanticVersions(string value)
    {
        Assert.False(ReleaseSemanticVersion.TryParse(value, out _));
    }

    [Fact]
    public void NextPatchBumpsOnlyThePatchPart()
    {
        Assert.Equal("1.0.1", ReleaseSemanticVersion.Parse("1.0.0").NextPatch().ToString());
        Assert.Equal("2.3.1", ReleaseSemanticVersion.Parse("2.3.0").NextPatch().ToString());
    }

    [Fact]
    public void BumpSupportsRegularSmallAndMajorModes()
    {
        var baseVersion = ReleaseSemanticVersion.Parse("1.2.5");
        Assert.Equal("1.3.0", baseVersion.NextMinor().ToString());
        Assert.Equal("1.2.6", baseVersion.NextPatch().ToString());
        Assert.Equal("2.0.0", baseVersion.NextMajor().ToString());
        Assert.Equal("1.3.0", baseVersion.Bump(ReleaseVersionBump.Minor).ToString());
        Assert.Equal("1.2.6", baseVersion.Bump(ReleaseVersionBump.Patch).ToString());
        Assert.Equal("2.0.0", baseVersion.Bump(ReleaseVersionBump.Major).ToString());
        Assert.True(ReleaseSemanticVersion.TryParseBump("MINOR", out var minor));
        Assert.Equal(ReleaseVersionBump.Minor, minor);
        Assert.Equal(ReleaseVersionBump.Patch, ReleaseSemanticVersion.ParseBump("patch"));
        Assert.Equal(ReleaseVersionBump.Major, ReleaseSemanticVersion.ParseBump("major"));
        Assert.False(ReleaseSemanticVersion.TryParseBump("invalid", out _));
        Assert.Throws<FormatException>(() => ReleaseSemanticVersion.ParseBump("invalid"));
    }

    [Fact]
    public void VersionFileRoundTripsWithSchema()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "version.json");

        ReleaseVersionFile.WriteVersion(path, ReleaseSemanticVersion.Parse("1.0.8"));

        var doc = ReleaseVersionFile.Read(path);
        Assert.Equal(ReleaseVersionFile.CurrentSchemaVersion, doc.SchemaVersion);
        Assert.Equal("1.0.8", doc.Version);
        Assert.Equal("1.1.0", doc.ResolveTargetVersion(ReleaseVersionBump.Minor).ToString());
        Assert.Equal("1.0.9", doc.ResolveTargetVersion(ReleaseVersionBump.Patch).ToString());
        Assert.Equal("2.0.0", doc.ResolveTargetVersion(ReleaseVersionBump.Major).ToString());
        Assert.Equal("1.1.0", doc.ResolveNextStoredVersion(ReleaseSemanticVersion.Parse("1.1.0"), ReleaseVersionBump.Minor).ToString());
        var text = File.ReadAllText(path);
        Assert.Contains("\"schemaVersion\": 2", text);
        Assert.DoesNotContain("\\n", text);
    }

    [Fact]
    public void LegacySchemaV1VersionFileStaysCompatible()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "version.json");

        ReleaseVersionFile.WriteVersion(path, ReleaseSemanticVersion.Parse("1.0.2"), ReleaseVersionFile.LegacyNextVersionSchemaVersion);

        var doc = ReleaseVersionFile.Read(path);
        Assert.Equal(1, doc.SchemaVersion);
        Assert.Equal("1.0.2", doc.ResolveTargetVersion(ReleaseVersionBump.Minor).ToString());
        Assert.Equal("1.0.2", doc.ResolveTargetVersion(ReleaseVersionBump.Patch).ToString());
        Assert.Equal("1.1.0", doc.ResolveNextStoredVersion(ReleaseSemanticVersion.Parse("1.0.2"), ReleaseVersionBump.Minor).ToString());
        Assert.Equal("1.0.3", doc.ResolveNextStoredVersion(ReleaseSemanticVersion.Parse("1.0.2"), ReleaseVersionBump.Patch).ToString());
    }

    [Fact]
    public void IndexKeepsNewestThreeAndDropsOlderOnes()
    {
        var index = new ReleaseVersionIndex();
        foreach (var version in new[] { "1.0.0", "1.0.1", "1.0.2", "1.0.3" })
        {
            index.Upsert(new ReleaseVersionEntry
            {
                Version = version,
                ReleaseId = version,
                FileCount = 1,
                TotalBytes = 1,
            });
        }

        var removed = index.Trim(3);

        Assert.Equal(["1.0.3", "1.0.2", "1.0.1"], index.Versions.Select(item => item.Version));
        Assert.Equal("1.0.3", index.Latest);
        Assert.Single(removed);
        Assert.Equal("1.0.0", removed[0].Version);
    }

    [Fact]
    public void IndexRoundTripsThroughJson()
    {
        var index = new ReleaseVersionIndex();
        index.Upsert(new ReleaseVersionEntry
        {
            Version = "1.0.0",
            ReleaseId = "r1",
            FileCount = 2,
            TotalBytes = 3,
        });

        var parsed = ReleaseVersionIndex.ReadFromJson(index.Serialize());

        Assert.Equal("1.0.0", parsed.Latest);
        Assert.Equal("r1", parsed.Versions[0].ReleaseId);
        Assert.Equal(2, parsed.Versions[0].FileCount);
    }
}
