using AEAssist4.Framework.Windows;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 关于页外链合法性校验测试。
public sealed class AboutPageTests
{
    [Fact]
    public void AboutLinkUrlsPassValidation()
    {
        Assert.True(AboutLayout.TryValidateExternalUrl(AboutPage.GitHubRepoUrl, out _));
        Assert.True(AboutLayout.TryValidateExternalUrl(AboutPage.DiscordInviteUrl, out _));
        Assert.True(AboutLayout.TryValidateExternalUrl(AboutPage.AfdianSponsorUrl, out _));
        Assert.True(AboutLayout.TryValidateExternalUrl(AboutPage.ContributorsGraphUrl, out _));
    }
}
