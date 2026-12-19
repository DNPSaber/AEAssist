using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Windows;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 从真实的配置快照和内嵌日志验证升级边界，不调用 ImGui。
public sealed class ReleaseNotesTests
{
    [Fact]
    public void CatalogIgnoresInvalidAndFutureVersionsAndOrdersNumerically()
    {
        using var stream = new MemoryStream("""
            {"1.0.9":[],"invalid":[],"1.0.11":[],"1.0.10":[{"zh":"a","en":"b","category":"fix"},{"zh":"c","en":"d"}],"1.0.1.2":[]}
            """u8.ToArray());
        var notes = ReleaseNotes.Read(stream, new Version(1, 0, 10));
        Assert.Equal(["1.0.10", "1.0.9"], notes.Select(r => r.Version.ToString()));
        Assert.Equal(new ReleaseNote("a", "b", "fix"), notes[0].Items[0]);
        Assert.Null(notes[0].Items[1].Category);
    }

    [Theory]
    [InlineData(null, false, false, "1.0.3")]
    [InlineData("1.0.1", false, true, "1.0.1")]
    [InlineData("1.0.3", false, false, "1.0.3")]
    [InlineData("1.0.10", false, false, "1.0.10")]
    [InlineData("1.0.1", true, false, "1.0.1")]
    [InlineData(null, true, false, null)]
    public void OnlyUpgradesScheduleNotesAndConstructionDoesNotMarkThemRead(
        string? previous, bool debug, bool expectedPending, string? expectedBaseline)
    {
        using var directory = new TemporaryDirectory();
        var config = new Configuration { LastSeenReleaseVersion = previous };
        var page = new ReleaseNotesPage(config, new MockPluginInterface(null!, directory.Path),
            new StubLocalization(), new CoreVersionInfo("v1.0.3", "1.0.3", debug));
        Assert.Equal(expectedPending, page.Pending);
        Assert.Equal(expectedBaseline, config.LastSeenReleaseVersion);
    }

    [Fact]
    public void UpgradeFromLegacyLoaderSurvivesReloadBeforeFirstDraw()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "runtime-state.json");
        File.WriteAllText(path, """
            {"releaseVersion":"1.0.3","pendingApply":{"hasPreviousSnapshot":true,"previousReleaseVersion":"1.0.1"}}
            """);
        var version = new CoreVersionInfo("v1.0.3", "1.0.3", false);
        Assert.Null(ReleaseNotes.PreviousInstallation(directory.Path, new Version(1, 0, 2)));
        var first = new ReleaseNotesPage(new Configuration(), new MockPluginInterface(null!, directory.Path), new StubLocalization(), version);
        Assert.True(first.Pending);
        File.Delete(path);
        var plugin = new MockPluginInterface(null!, directory.Path);
        var saved = Assert.IsType<Configuration>(plugin.GetPluginConfig());
        Assert.Equal("1.0.1", saved.LastSeenReleaseVersion);
        Assert.True(new ReleaseNotesPage(saved, plugin, new StubLocalization(), version).Pending);
    }

    [Theory]
    [InlineData("黑魔法师：优化冰火循环。", "黑魔法师", "优化冰火循环。")]
    [InlineData("战斗系统：新增「禁用 PVP」选项：默认开启。", "战斗系统", "新增「禁用 PVP」选项：默认开启。")]
    [InlineData("BLM: Fix Transpose transition race.", "BLM", "Fix Transpose transition race.")]
    [InlineData("White Mage: Plan healing by stack type.", "White Mage", "Plan healing by stack type.")]
    public void TrySplitPrefixExtractsValidPrefixes(string input, string expectedPrefix, string expectedBody)
    {
        Assert.True(ReleaseNotes.TrySplitPrefix(input, out var prefix, out var body));
        Assert.Equal(expectedPrefix, prefix);
        Assert.Equal(expectedBody, body);
    }

    [Theory]
    [InlineData("")]
    [InlineData("无前缀的一整句说明。")]
    [InlineData("https://github.com/AEAssistDev/AEAssist")]
    [InlineData("12:30 修复了时间显示")]
    [InlineData("新增「禁用 PVP」：默认开启")]
    [InlineData("这是一个超过二十四个字符上限的超长标题前缀不应该被拆分成徽章：内容")]
    [InlineData("黑魔法师：")]
    public void TrySplitPrefixRejectsInvalidInputs(string input)
    {
        Assert.False(ReleaseNotes.TrySplitPrefix(input, out var prefix, out var body));
        Assert.Empty(prefix);
        Assert.Empty(body);
    }

    [Fact]
    public void GroupByCategoryAndPrefixMergesWithinCategoryAndPreservesOrder()
    {
        ReleaseNote[] items =
        [
            new("黑魔法师：条目一。", "BLM: First.", "job"),
            new("赤魔法师：赤魔独立项。", "RDM: Single item.", "job"),
            new("黑魔法师：条目二。", "blm: Second.", "job"),
            new("无前缀条目。", "Unprefixed entry.", "job"),
            new("黑魔法师：修复了一个问题。", "BLM: Fixed a bug.", "fix"),
            new("旧版无分类项。", "Legacy item."),
        ];

        var zhSections = ReleaseNotes.GroupByCategoryAndPrefix(items, chinese: true);
        Assert.Equal(3, zhSections.Length);
        Assert.Equal(["job", "fix", null], zhSections.Select(s => s.Category));

        var jobGroups = zhSections[0].Groups;
        Assert.Equal(3, jobGroups.Length);
        Assert.Equal("黑魔法师", jobGroups[0].Prefix);
        Assert.Equal(["条目一。", "条目二。"], jobGroups[0].Entries);
        Assert.Equal("赤魔法师", jobGroups[1].Prefix);
        Assert.Equal(["赤魔独立项。"], jobGroups[1].Entries);
        Assert.Equal("赤魔法师：赤魔独立项。", jobGroups[1].SingleFullText);
        Assert.Null(jobGroups[2].Prefix);
        Assert.Equal("无前缀条目。", jobGroups[2].SingleFullText);

        Assert.Single(zhSections[1].Groups);
        Assert.Equal("黑魔法师", zhSections[1].Groups[0].Prefix);
        Assert.Equal("黑魔法师：修复了一个问题。", zhSections[1].Groups[0].SingleFullText);

        Assert.Single(zhSections[2].Groups);
        Assert.Null(zhSections[2].Groups[0].Prefix);
        Assert.Equal("旧版无分类项。", zhSections[2].Groups[0].SingleFullText);

        var enSections = ReleaseNotes.GroupByCategoryAndPrefix(items, chinese: false);
        Assert.Equal("BLM", enSections[0].Groups[0].Prefix);
        Assert.Equal(["First.", "Second."], enSections[0].Groups[0].Entries);
    }
}
