using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 登录标志和缓存的 PlayerState 不能代替当前本地角色。
public sealed class MemApiClientTests
{
    [Fact]
    public void CachedJobIsUnavailableWithoutALiveLoggedInCharacter()
    {
        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var present = false;
        var objects = DispatchProxyStub.Create<IObjectTable>((method, _) =>
            method.Name == "get_LocalPlayer" && present ? host.ObjectTable.LocalPlayer : DispatchProxyStub.Default(method.ReturnType));
        var client = new MemApiClient(host.ClientState, host.PlayerState, objects);

        Assert.True(client.IsLoggedIn);
        Assert.Equal((uint)JobId.Bard, host.PlayerState.ClassJob.RowId);
        Assert.Null(client.CurrentJob);
        Assert.Null(client.LocalPlayer);

        present = true;
        Assert.Equal(JobId.Bard, client.CurrentJob);
        Assert.Equal(JobId.Bard, client.LocalPlayer?.ClassJobId);

        world.SetLoggedIn(false);
        Assert.Null(client.CurrentJob);
        Assert.Null(client.LocalPlayer);
    }
}
