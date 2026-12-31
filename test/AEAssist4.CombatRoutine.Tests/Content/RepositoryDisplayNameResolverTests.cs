using AEAssist4.ContentPacks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>第三方配置仓库与来源分组友好显示名解析、URL 短名提取、截断与悬停提示测试。</summary>
public sealed class RepositoryDisplayNameResolverTests
{
    [Fact]
    public void DeriveSlugFromUrlExtractsFriendlyNameForSelfHostedAndManifestUrls()
    {
        Assert.Equal(
            "dutyflow-pro",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://34-96-201-240.sslip.io:8443/repos/dutyflow-pro/trust-repo.json"));

        Assert.Equal(
            "community-packs",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://cdn.example.com/repo/community-packs/pack-index.json?v=2#section"));

        Assert.Equal(
            "team-flows",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://example.com/team-flows/releases/latest/download/team-flows.zip"));

        Assert.Equal(
            "my-pack",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://example.com/repos/my-pack/raw/main/manifest.json"));

        Assert.Equal(
            "local-pack",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("http://127.0.0.1:8080/repos/local-pack/index.json"));
    }

    [Fact]
    public void DeriveSlugFromUrlHandlesGitHubGiteeAndLongOwnerNames()
    {
        Assert.Equal(
            "org/my-flows",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://github.com/org/my-flows"));

        Assert.Equal(
            "org/my-flows",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://github.com/org/my-flows.git"));

        Assert.Equal(
            "org/my-flows",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://github.com/org/my-flows/tree/dev"));

        Assert.Equal(
            "org/my-flows",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://raw.githubusercontent.com/org/my-flows/main/trust-repo.json"));

        Assert.Equal(
            "org/my-flows",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://cdn.jsdelivr.net/gh/org/my-flows@main/trust-repo.json"));

        Assert.Equal(
            "bob/trust-flows",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://gitee.com/bob/trust-flows"));

        Assert.Equal(
            "my-flows",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://github.com/very-long-organization-name/my-flows"));
    }

    [Fact]
    public void DeriveSlugFromUrlFallsBackToHostnameWithoutPortWhenNoMeaningfulPathSegment()
    {
        Assert.Equal(
            "34-96-201-240.sslip.io",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://34-96-201-240.sslip.io:8443/trust-repo.json"));

        Assert.Equal(
            "example.com",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://example.com:8443/repos/main/repo.json"));

        Assert.Equal(
            "example.com",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("https://example.com:8443/"));

        Assert.Equal(
            "127.0.0.1",
            RepositoryDisplayNameResolver.DeriveSlugFromUrl("http://127.0.0.1:8080/index.json"));
    }

    [Fact]
    public void ResolveHonorsCustomLabelThenManifestNameThenUrlSlugAndIgnoresRawUrlsInLabel()
    {
        const string url = "https://34-96-201-240.sslip.io:8443/repos/dutyflow-pro/trust-repo.json";

        // 1. 显式自定义备注名优先于清单名与 URL 短名
        Assert.Equal(
            "My Pro Flows",
            RepositoryDisplayNameResolver.Resolve("My Pro Flows", "DutyFlow Pro Official", url));

        // 2. 备注名为空或为旧版保存的裸 URL 时，优先使用探查到的清单名
        Assert.Equal(
            "DutyFlow Pro Official",
            RepositoryDisplayNameResolver.Resolve(null, "DutyFlow Pro Official", url));
        Assert.Equal(
            "DutyFlow Pro Official",
            RepositoryDisplayNameResolver.Resolve(url, "DutyFlow Pro Official", url));

        // 3. 尚未探查清单且备注名为空/裸 URL 时，回退到 URL 干净短名
        Assert.Equal(
            "dutyflow-pro",
            RepositoryDisplayNameResolver.Resolve(null, null, url));
        Assert.Equal(
            "dutyflow-pro",
            RepositoryDisplayNameResolver.Resolve(url, null, url));
    }

    [Fact]
    public void TruncateCapsLongLabelsGracefullyWithEllipsis()
    {
        var exact24 = new string('a', RepositoryDisplayNameResolver.DefaultMaxTabLabelLength);
        Assert.Equal(exact24, RepositoryDisplayNameResolver.Truncate(exact24));

        var longName = "super-long-repository-display-name-for-dutyflow";
        var truncated = RepositoryDisplayNameResolver.Truncate(longName);
        Assert.Equal(RepositoryDisplayNameResolver.DefaultMaxTabLabelLength, truncated.Length);
        Assert.EndsWith("\u2026", truncated, StringComparison.Ordinal);
        Assert.Equal("super-long-repository-d\u2026", truncated);

        // 自定义长度截断与尾部空白清理
        Assert.Equal("Hello\u2026", RepositoryDisplayNameResolver.Truncate("Hello   World", maxLength: 7));
    }

    [Fact]
    public void ResolveFromSourceIdAndBuildTooltipHandleRepoAndTruncatedLabels()
    {
        const string url = "https://34-96-201-240.sslip.io:8443/repos/dutyflow-pro/trust-repo.json";

        Assert.Equal("dutyflow-pro", RepositoryDisplayNameResolver.ResolveFromSourceId($"repo:{url}"));
        Assert.Equal("my-pkg", RepositoryDisplayNameResolver.ResolveFromSourceId("pkg:my-pkg"));
        Assert.Equal("my-pack", RepositoryDisplayNameResolver.ResolveFromSourceId("pack:my-pack"));

        Assert.Equal(
            $"dutyflow-pro\n{url}",
            RepositoryDisplayNameResolver.BuildTooltip("dutyflow-pro", "dutyflow-pro", url));

        Assert.Equal(
            "Very Long Custom Repository Name",
            RepositoryDisplayNameResolver.BuildTooltip("Very Long Custom Repository Name", "Very Long Custom Reposi\u2026", url: null));

        Assert.Null(RepositoryDisplayNameResolver.BuildTooltip("Built-in", "Built-in", url: null));
    }
}
