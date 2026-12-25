using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 宿主「取消自身状态」能力回归：ACR 经白名单取得 <see cref="IOwnStatusControl"/>，
/// 请求转发到 MemApi 适配层，零状态 id 在宿主侧直接拒绝。
/// </summary>
public sealed class OwnStatusControlTests
{
    private const uint HideStatusId = 614;

    [Fact]
    public void HostServicesExposesOwnStatusControl()
    {
        var control = DispatchProxyStub.Create<IOwnStatusControl>((method, _) =>
            DispatchProxyStub.Default(method.ReturnType));
        using var services = new ServiceCollection()
            .AddSingleton<IClock, Clock>()
            .AddSingleton(control)
            .BuildServiceProvider();
        using var host = new CombatRoutineHostAbilitiesFacade(
            "test",
            new MockCommandManager(),
            new MockChatGui(),
            new MockToastGui(),
            new MockPluginInterface(new MockUiBuilder()),
            services);

        Assert.Same(control, host.Services.Get<IOwnStatusControl>());
    }

    [Fact]
    public void CancelOwnStatusForwardsStatusIdToMemApi()
    {
        uint? forwarded = null;
        var status = DispatchProxyStub.Create<IMemApiStatus>((method, args) =>
        {
            if (method.Name == nameof(IMemApiStatus.CancelOwnStatus))
            {
                forwarded = (uint)args![0]!;
                return true;
            }

            return DispatchProxyStub.Default(method.ReturnType);
        });
        var control = new OwnStatusControl(status);

        Assert.True(control.CancelOwnStatus(HideStatusId));
        Assert.Equal(HideStatusId, forwarded);
    }

    [Fact]
    public void CancelOwnStatusRejectsZeroWithoutCallingMemApi()
    {
        var calls = 0;
        var status = DispatchProxyStub.Create<IMemApiStatus>((method, _) =>
        {
            calls++;
            return DispatchProxyStub.Default(method.ReturnType);
        });
        var control = new OwnStatusControl(status);

        Assert.False(control.CancelOwnStatus(0));
        Assert.Equal(0, calls);
    }
}
