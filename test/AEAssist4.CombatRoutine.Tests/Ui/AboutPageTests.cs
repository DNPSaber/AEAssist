using System.Text.Json;
using AEAssist4.Config;
using AEAssist4.Framework.Windows;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 关于页外链常量校验与双语文案完整性测试。
public sealed class AboutPageTests
{
    [Fact]
    public void AboutLinkUrlsMatchExpectedTargetsAndPassValidation()
    {
        Assert.Equal("https://github.com/AEAssistDev/AEAssist", AboutPage.GitHubRepoUrl);
        Assert.Equal("https://discord.gg/9zKsK9b6ba", AboutPage.DiscordInviteUrl);
        Assert.Equal("https://ifdian.net/a/aeassist", AboutPage.AfdianSponsorUrl);
        Assert.Equal("https://github.com/AEAssistDev/AEAssist/graphs/contributors", AboutPage.ContributorsGraphUrl);

        Assert.True(AboutLayout.TryValidateExternalUrl(AboutPage.GitHubRepoUrl, out _));
        Assert.True(AboutLayout.TryValidateExternalUrl(AboutPage.DiscordInviteUrl, out _));
        Assert.True(AboutLayout.TryValidateExternalUrl(AboutPage.AfdianSponsorUrl, out _));
        Assert.True(AboutLayout.TryValidateExternalUrl(AboutPage.ContributorsGraphUrl, out _));
    }

    [Fact]
    public void AboutLinkLocKeysExistAndRemovedHomeLinkKeysAreAbsent()
    {
        string[] requiredKeys =
        [
            "about.github_button",
            "about.discord_button",
            "about.afdian_button",
        ];
        string[] removedKeys =
        [
            "home.link_discord",
            "home.link_github",
            "home.link_afdian",
        ];

        var assembly = typeof(Configuration).Assembly;
        using var zhStream = assembly.GetManifestResourceStream("AEAssist4.Config.loc.zh-cn.json")!;
        using var enStream = assembly.GetManifestResourceStream("AEAssist4.Config.loc.en.json")!;
        var zh = JsonSerializer.Deserialize<Dictionary<string, string>>(zhStream)!;
        var en = JsonSerializer.Deserialize<Dictionary<string, string>>(enStream)!;

        foreach (var key in requiredKeys)
        {
            Assert.True(zh.TryGetValue(key, out var zhValue) && !string.IsNullOrWhiteSpace(zhValue), $"Missing zh-cn loc key: {key}");
            Assert.True(en.TryGetValue(key, out var enValue) && !string.IsNullOrWhiteSpace(enValue), $"Missing en loc key: {key}");
        }

        foreach (var key in removedKeys)
        {
            Assert.False(zh.ContainsKey(key), $"Removed zh-cn loc key still exists: {key}");
            Assert.False(en.ContainsKey(key), $"Removed en loc key still exists: {key}");
        }
    }
}
