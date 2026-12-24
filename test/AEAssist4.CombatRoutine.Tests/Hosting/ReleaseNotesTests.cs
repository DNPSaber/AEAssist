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

    [Fact]
    public void CatalogKeepsOnlyThreeMostRecentReleases()
    {
        using var stream = new MemoryStream("""
            {"1.0.1":[],"1.0.2":[],"1.0.9":[],"1.0.10":[],"1.2.0":[]}
            """u8.ToArray());
        var notes = ReleaseNotes.Read(stream, new Version(1, 2, 0));
        Assert.Equal(["1.2.0", "1.0.10", "1.0.9"], notes.Select(r => r.Version.ToString()));
    }

    private static Version LatestEmbeddedVersion()
    {
        var loaded = ReleaseNotes.Load(new Version(int.MaxValue, int.MaxValue, int.MaxValue));
        Assert.NotEmpty(loaded);
        return loaded[0].Version;
    }

    private static string PreviousMinorOrPatch(Version version) =>
        version.Build > 0
            ? $"{version.Major}.{version.Minor}.{version.Build - 1}"
            : version.Minor > 0
                ? $"{version.Major}.{version.Minor - 1}.0"
                : $"{version.Major - 1}.0.0";

    private static string NextPatch(Version version) =>
        $"{version.Major}.{version.Minor}.{version.Build + 1}";

    [Theory]
    [InlineData("none", false, false)]
    [InlineData("older", false, true)]
    [InlineData("current", false, false)]
    [InlineData("newer", false, false)]
    [InlineData("older", true, false)]
    [InlineData("none", true, false)]
    public void OnlyUpgradesScheduleNotesAndConstructionDoesNotMarkThemRead(
        string previousKind, bool debug, bool expectedPending)
    {
        var current = LatestEmbeddedVersion();
        var previous = previousKind switch
        {
            "none" => null,
            "older" => PreviousMinorOrPatch(current),
            "current" => current.ToString(),
            "newer" => NextPatch(current),
            _ => throw new ArgumentOutOfRangeException(nameof(previousKind), previousKind, null),
        };
        var expectedBaseline = previous ?? (debug ? null : current.ToString());

        using var directory = new TemporaryDirectory();
        var config = new Configuration { LastSeenReleaseVersion = previous };
        var page = new ReleaseNotesPage(config, new MockPluginInterface(null!, directory.Path),
            new StubLocalization(), new CoreVersionInfo($"v{current}", current.ToString(), debug));
        Assert.Equal(expectedPending, page.Pending);
        Assert.Equal(expectedBaseline, config.LastSeenReleaseVersion);
    }

    [Fact]
    public void UpgradeFromPreviousVersionSurvivesReloadBeforeFirstDraw()
    {
        var current = LatestEmbeddedVersion();
        var previous = PreviousMinorOrPatch(current);
        using var directory = new TemporaryDirectory();
        var version = new CoreVersionInfo($"v{current}", current.ToString(), false);
        var plugin = new MockPluginInterface(null!, directory.Path);
        var config = new Configuration { LastSeenReleaseVersion = previous };
        config.Save(plugin);

        var first = new ReleaseNotesPage(config, plugin, new StubLocalization(), version);
        Assert.True(first.Pending);

        var reloadedPlugin = new MockPluginInterface(null!, directory.Path);
        var saved = Assert.IsType<Configuration>(reloadedPlugin.GetPluginConfig());
        Assert.Equal(previous, saved.LastSeenReleaseVersion);
        Assert.True(new ReleaseNotesPage(saved, reloadedPlugin, new StubLocalization(), version).Pending);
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

    [Fact]
    public void EmbeddedReleaseNotesContainOnlyChineseFreeEnglishEntries()
    {
        var loaded = ReleaseNotes.Load(new Version(int.MaxValue, int.MaxValue, int.MaxValue));
        Assert.NotEmpty(loaded);
        for (var i = 0; i < loaded.Length; i++)
        {
            var release = loaded[i];
            foreach (var item in release.Items)
            {
                Assert.False(string.IsNullOrWhiteSpace(item.Zh), $"v{release.Version} has empty zh note");
                if (i == 0)
                    Assert.False(string.IsNullOrWhiteSpace(item.En), $"v{release.Version} missing en note for: {item.Zh}");
                Assert.False(ReleaseNotes.ContainsChinese(item.En), $"v{release.Version} en note contains Chinese: {item.En}");
            }

            foreach (var section in ReleaseNotes.GroupByCategoryAndPrefix(release.Items, chinese: false))
            {
                foreach (var group in section.Groups)
                {
                    if (group.Prefix is not null)
                        Assert.False(ReleaseNotes.ContainsChinese(group.Prefix), $"v{release.Version} en prefix contains Chinese: {group.Prefix}");
                    foreach (var entry in group.Entries)
                        Assert.False(ReleaseNotes.ContainsChinese(entry), $"v{release.Version} en entry contains Chinese: {entry}");
                }
            }
        }
    }

    [Fact]
    public void ReadAndGroupKeepUntranslatedForChineseAndFilterChineseOutForEnglish()
    {
        using var stream = new MemoryStream("""
            {"1.2.0":[
                {"zh":"\u754c\u9762\uff1a\u65b0\u589e\u5f00\u5173\u3002","en":"UI: Added toggle.","category":"feature"},
                {"zh":"\u6838\u5fc3\uff1a\u4ec5\u4e2d\u6587\u3002","en":"","category":"fix"},
                {"zh":"\u6218\u6597\uff1a\u8bef\u586b\u4e2d\u6587\u3002","en":"\u6218\u6597\uff1a\u8bef\u586b\u4e2d\u6587\u3002","category":"fix"}
            ]}
            """u8.ToArray());
        var loaded = ReleaseNotes.Read(stream, new Version(1, 2, 0));
        Assert.Single(loaded);
        Assert.Equal(3, loaded[0].Items.Length);

        var zhSections = ReleaseNotes.GroupByCategoryAndPrefix(loaded[0].Items, chinese: true);
        Assert.Equal(2, zhSections.Length);
        Assert.Equal(2, zhSections[1].Groups.Length);

        var enSections = ReleaseNotes.GroupByCategoryAndPrefix(loaded[0].Items, chinese: false);
        Assert.Single(enSections);
        Assert.Equal("feature", enSections[0].Category);
        Assert.Single(enSections[0].Groups);
        Assert.Equal("UI: Added toggle.", enSections[0].Groups[0].SingleFullText);
    }
}
