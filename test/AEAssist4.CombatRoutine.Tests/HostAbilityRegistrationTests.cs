using AEAssist4.Framework.Services;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 包会话只释放自己注册成功且仍有效的命令与订阅。
public sealed class HostAbilityRegistrationTests
{
    [Fact]
    public void RejectedCommandDoesNotRemoveAnotherOwnersHandler()
    {
        var removals = 0;
        var commands = DispatchProxyStub.Create<ICommandManager>((method, _) =>
        {
            if (method.Name == nameof(ICommandManager.RemoveHandler)) removals++;
            return DispatchProxyStub.Default(method.ReturnType);
        });
        using var services = new ServiceCollection().AddSingleton<IClock, Clock>().BuildServiceProvider();
        using var pluginInterface = new MockPluginInterface(new MockUiBuilder());
        var host = new CombatRoutineHostAbilitiesFacade("test", commands, new MockChatGui(), new MockToastGui(),
            pluginInterface, services);
        using (host)
            Assert.Throws<InvalidOperationException>(() => host.Commands.Register("busy", _ => { }));
        Assert.Equal(0, removals);
    }

    [Fact]
    public void FailedCommandCleanupDoesNotSkipTheRemainingRegistrations()
    {
        var attempts = new List<string>();
        var commands = DispatchProxyStub.Create<ICommandManager>((method, args) =>
        {
            if (method.Name == nameof(ICommandManager.RemoveHandler))
            {
                attempts.Add((string)args![0]!);
                if (attempts.Count == 1) throw new InvalidOperationException("Already removed");
            }
            return true;
        });
        using var services = new ServiceCollection().AddSingleton<IClock, Clock>().BuildServiceProvider();
        using var pluginInterface = new MockPluginInterface(new MockUiBuilder());
        using (var host = new CombatRoutineHostAbilitiesFacade("test", commands, new MockChatGui(), new MockToastGui(),
            pluginInterface, services))
        {
            host.Commands.Register("first", _ => { });
            host.Commands.Register("second", _ => { });
        }
        Assert.Contains("/first", attempts);
        Assert.Contains("/second", attempts);
    }

    [Fact]
    public void UnsubscribingAReplacedHandleLeavesTheCurrentSubscriptionActive()
    {
        var removals = 0;
        var provider = DispatchProxyStub.Create<ICallGateProvider<string, string>>((method, _) =>
        {
            if (method.Name == "UnregisterAction") removals++;
            return DispatchProxyStub.Default(method.ReturnType);
        });
        var plugin = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) =>
            method.Name == nameof(IDalamudPluginInterface.GetIpcProvider) ? provider : DispatchProxyStub.Default(method.ReturnType));
        using var services = new ServiceCollection().AddSingleton<IClock, Clock>().BuildServiceProvider();
        using var host = new CombatRoutineHostAbilitiesFacade("test", new MockCommandManager(), new MockChatGui(), new MockToastGui(), plugin, services);
        using var old = host.Ipc.Subscribe("events", (_, _) => { });
        using var current = host.Ipc.Subscribe("events", (_, _) => { });
        host.Ipc.Unsubscribe(old);
        Assert.Equal(1, removals);
        host.Ipc.Unsubscribe(current);
        Assert.Equal(2, removals);
    }
}
