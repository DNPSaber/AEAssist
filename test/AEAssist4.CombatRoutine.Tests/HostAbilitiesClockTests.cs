using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// ACR 日志通道（`IGameLogHost`）的限流是必填的：它依赖 `IClock`，缺钟的环境根本构造不出这个门面。
public sealed class HostAbilitiesClockTests
{
    // 缺钟时必须在构造期抛 `InvalidOperationException`，确保环境缺失不静默退化为无限流。
    [Fact]
    public void TheLogFacadeCannotBeBuiltInAnEnvironmentWithoutAClock()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        using var pluginInterface = new MockPluginInterface(new MockUiBuilder());
        Assert.Throws<InvalidOperationException>(() => new CombatRoutineHostAbilitiesFacade(
            "clockless",
            new MockCommandManager(),
            new MockChatGui(),
            new MockToastGui(),
            pluginInterface,
            services));
    }
}
