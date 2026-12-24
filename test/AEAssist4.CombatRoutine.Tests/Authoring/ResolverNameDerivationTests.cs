using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// resolver 的命名与去重：同 lane 重名或重实现注册即抛，显式名字要合法。
public sealed class ResolverNameDerivationTests
{

    [Fact]
    public void DuplicateHandlerInSameLaneThrowsAtRegistration()
    {
        var rotation = Rotation.Create();
        rotation.Resolver(ResolverLane.Gcd, NamedResolver);
        Assert.Throws<ArgumentException>(() => rotation.Resolver(ResolverLane.Gcd, NamedResolver));
    }

    [Fact]
    public void SameHandlerInDifferentLanesIsAllowed()
    {
        var frozen = Rotation.Create()
            .Resolver(ResolverLane.Gcd, NamedResolver)
            .Resolver(ResolverLane.Ogcd, NamedResolver)
            .Freeze();
        Assert.Equal(2, frozen.Resolvers.Count);
        Assert.Equal(ResolverLane.Gcd, frozen.Resolvers[0].Lane);
        Assert.Equal(ResolverLane.Ogcd, frozen.Resolvers[1].Lane);
    }

    [Fact]
    public void ExplicitNameResolverGetsStableKey()
    {
        // 表驱动注册：诊断名显式给定，不随 handler 方法名/lambda 改变。
        var frozen = Rotation.Create()
            .Resolver(ResolverLane.Gcd, "apex-arrow", NamedResolver)
            .Freeze();
        Assert.Equal("Gcd:apex-arrow", frozen.Resolvers[0].Key);
    }

    [Fact]
    public void SameNameInDifferentLanesIsAllowed()
    {
        // 键含 lane 前缀，同名跨 lane 合法。
        var frozen = Rotation.Create()
            .Resolver(ResolverLane.Gcd, "rule", NamedResolver)
            .Resolver(ResolverLane.Ogcd, "rule", NamedResolver)
            .Freeze();
        Assert.Equal(2, frozen.Resolvers.Count);
        Assert.Equal("Gcd:rule", frozen.Resolvers[0].Key);
        Assert.Equal("Ogcd:rule", frozen.Resolvers[1].Key);
    }

    [Fact]
    public void DuplicateNameOrHandlerInSameLaneThrowsAtRegistration()
    {
        var rotation = Rotation.Create().Resolver(ResolverLane.Gcd, "rule", NamedResolver);
        // 同 lane 重复诊断名。
        Assert.Throws<ArgumentException>(() => rotation.Resolver(ResolverLane.Gcd, "rule", NamedResolver));
        // 同 lane 重复 handler（不同名也拒绝；规则表共享 Invoke 委托时由该检查兜底防呆）。
        Assert.Throws<ArgumentException>(() => rotation.Resolver(ResolverLane.Gcd, "other", NamedResolver));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a:b")]
    public void InvalidExplicitNameThrowsAtRegistration(string name)
    {
        var rotation = Rotation.Create();
        Assert.Throws<ArgumentException>(() => rotation.Resolver(ResolverLane.Gcd, name, NamedResolver));
    }

    private static ResolverResult NamedResolver(ICombatFrame _, IResolverContext __) => ResolverResult.NoDecision;
}
