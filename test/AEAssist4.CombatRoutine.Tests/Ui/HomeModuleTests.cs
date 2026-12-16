using System.Text.Json;
using AEAssist4.Config;
using AEAssist4.Framework.Windows;
using AEAssist4.Home;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 首页快捷链接常量校验与双语文案完整性测试。
public sealed class HomeModuleTests
{
    [Fact]
    public void QuickLinkUrlsMatchExpectedTargetsAndPassValidation()
    {
        Assert.Equal("https://discord.gg/9zKsK9b6ba", HomeModule.DiscordInviteUrl);
        Assert.Equal("https://github.com/AEAssistDev/AEAssist", HomeModule.GitHubRepoUrl);
        Assert.Equal("https://ifdian.net/a/aeassist", HomeModule.AfdianSponsorUrl);

        Assert.True(AboutLayout.TryValidateExternalUrl(HomeModule.DiscordInviteUrl, out _));
        Assert.True(AboutLayout.TryValidateExternalUrl(HomeModule.GitHubRepoUrl, out _));
        Assert.True(AboutLayout.TryValidateExternalUrl(HomeModule.AfdianSponsorUrl, out _));
    }

    [Fact]
    public void QuickLinkLocKeysExistAndAreNonEmptyInBothLanguages()
    {
        string[] requiredKeys =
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
    }
}
