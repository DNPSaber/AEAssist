using System.Reflection;
using AEAssist4.Framework;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

// 版本显示由当前加载的 AEAssist4 程序集版本与构建日期决定。
public sealed class CoreVersionInfoTests
{
    [Theory]
    [InlineData(true, "2026-12-13", "v1.0.3 Debug · 2026-12-13")]
    [InlineData(false, "2026-12-13", "v1.0.3 · 2026-12-13")]
    [InlineData(false, null, "v1.0.3")]
    public void HeaderCombinesVersionAndBuildDate(bool debug, string? date, string expected)
        => Assert.Equal(expected, CoreVersionInfo.Format("1.0.3", debug, date));

    [Fact]
    public void LocalCoreHasStampedVersionAndDate()
    {
        var header = CoreVersionInfo.Create().DisplayText;
#if DEBUG
        var buildDate = typeof(CoreVersionInfo).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "BuildDate")?.Value;
        var pattern = string.IsNullOrEmpty(buildDate)
            ? @"^v\d+\.\d+\.\d+ Debug$"
            : @"^v\d+\.\d+\.\d+ Debug · \d{4}-\d{2}-\d{2}$";
        Assert.Matches(pattern, header);
#else
        Assert.Matches(@"^v\d+\.\d+\.\d+ · \d{4}-\d{2}-\d{2}$", header);
#endif
    }

    [Fact]
    public void FormatLogHeaderIncludesVersionAndOptionalMetadata()
    {
        var minimal = new CoreVersionInfo("v1.8.5", "1.8.5", IsDebug: false);
        Assert.Equal("# AEAssist4 version=v1.8.5 number=1.8.5", minimal.FormatLogHeader());
        Assert.Equal("# AEAssist4 version=v1.8.5 number=1.8.5", minimal.FormatLogHeader("-"));

        var full = new CoreVersionInfo("v1.8.5 · 2026-12-31", "1.8.5", IsDebug: false, BuildDate: "2026-12-31", GitCommit: "6b42933a1");
        Assert.Equal(
            "# AEAssist4 version=v1.8.5 · 2026-12-31 number=1.8.5 commit=6b42933a1 buildUtc=2027-01-01T05:59:00Z",
            full.FormatLogHeader("2027-01-01T05:59:00Z"));
    }
}
