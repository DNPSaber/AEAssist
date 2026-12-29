using AEAssist4.Framework.MemApi;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 相机读取失败只影响当帧提示。
public sealed class MemApiWorldProjectionTests
{
    [Fact]
    public void ReturnsFalseWhenProjectionSourceIsUnavailable()
    {
        var framework = DispatchProxyStub.Create<IFramework>((method, _) =>
            method.Name == "get_IsInFrameworkUpdateThread" ? true : DispatchProxyStub.Default(method.ReturnType));
        var objects = DispatchProxyStub.Create<IObjectTable>((_, _) => throw new InvalidOperationException());
        var projection = new MemApiWorldProjection(objects, framework);

        Assert.False(projection.TryGetProjection(out var result));
        Assert.Equal(default(WorldProjection), result);
    }

    [Fact]
    public void PropagatesUnexpectedProjectionSourceError()
    {
        var framework = DispatchProxyStub.Create<IFramework>((method, _) =>
            method.Name == "get_IsInFrameworkUpdateThread" ? true : DispatchProxyStub.Default(method.ReturnType));
        var objects = DispatchProxyStub.Create<IObjectTable>((_, _) => throw new ArgumentException());
        var projection = new MemApiWorldProjection(objects, framework);

        Assert.Throws<ArgumentException>(() => projection.TryGetProjection(out _));
    }
}
