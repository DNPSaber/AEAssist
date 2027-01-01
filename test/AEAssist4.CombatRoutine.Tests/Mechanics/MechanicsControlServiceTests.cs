using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Di;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

// 验证共享机制控制入口独立于 IPC 注册，并保留归一化、原子校验和幂等保存。
public sealed class MechanicsControlServiceTests
{
    [Fact]
    public void HostCompositionResolvesNarrowBackendAndDrawFacadeCanPersistAChange()
    {
        var saves = 0;
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) =>
        {
            if (method.Name == "SavePluginConfig") saves++;
            return DispatchProxyStub.Default(method.ReturnType);
        });
        var config = new Configuration();
        var services = new ServiceCollection();
        ServiceRegistrar.Register(services);
        services.AddSingleton(config);
        services.AddSingleton(plugins);
        services.AddSingleton<MechanicsCoordinator>(static _ => null!);
        services.AddSingleton<MovementArbiter>(static _ => null!);
        services.AddSingleton<MechanicsPluginConflictGuard>(static _ => null!);
        using var provider = services.BuildServiceProvider();

        var controls = provider.GetRequiredService<IMechanicsControlService>();
        Assert.Same(provider.GetRequiredService<MechanicsControlService>(), controls);
        var facade = new HostMechanicsControlsFacade(controls);
        using var scope = facade.BeginScope(PackageSessionKey.Create("registered"), null);
        Assert.True(facade.IsAvailable);
        Assert.True(facade.SetConfig("""{"showFuturePathSegments":false}""").Accepted);
        Assert.False(config.Mechanics.Radar.ShowFuturePathSegments);
        Assert.Equal(1, saves);
    }

    [Fact]
    public void ServiceNormalizesAndPersistsPatchesWithoutRegisteringIpcOrStartingSolver()
    {
        var saves = 0;
        var registrations = 0;
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) =>
        {
            if (method.Name == "SavePluginConfig") saves++;
            if (method.Name == "GetIpcProvider") registrations++;
            return DispatchProxyStub.Default(method.ReturnType);
        });
        var config = new Configuration
        {
            Mechanics = new MechanicsSettings
            {
                MobilityPolicy = (MobilityExecutionPolicy)99,
                OverworldMaturity = (OverworldMaturityPolicy)99,
            },
        };
        var controls = new MechanicsControlService(plugins, config);

        Assert.True(controls.SetConfig("""{"showFuturePathSegments":false,"activeStrategyProfileId":"wild-unified"}""").Accepted);
        Assert.Equal(MobilityExecutionPolicy.Conservative, config.Mechanics.MobilityPolicy);
        Assert.Equal(OverworldMaturityPolicy.VerifiedOnly, config.Mechanics.OverworldMaturity);
        Assert.Equal(MechanicsSettings.StrategyProfileWildUnified, config.Mechanics.ActiveStrategyProfileId);
        Assert.False(config.Mechanics.Enabled);
        Assert.False(config.Mechanics.ControlMovement);
        Assert.False(config.Mechanics.Radar.ShowFuturePathSegments);
        Assert.Equal(1, saves);
        Assert.True(controls.SetConfig(controls.GetConfig()).Accepted);
        Assert.Equal(1, saves);
        using var state = JsonDocument.Parse(controls.GetState());
        Assert.False(state.RootElement.GetProperty("asyncThreadRunning").GetBoolean());
        Assert.False(state.RootElement.GetProperty("takeoverActive").GetBoolean());
        Assert.Equal(0, registrations);
    }

    [Theory]
    [InlineData("{bad")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"enabled\":true,\"unknown\":false}")]
    [InlineData("{\"enabled\":true,\"showFuturePathSegments\":null}")]
    [InlineData("{\"enabled\":true,\"showKnockbackChevrons\":\"false\"}")]
    [InlineData("{\"enabled\":true,\"showTraversalGuides\":{}}")]
    [InlineData("{\"enabled\":true,\"showBossHitboxRings\":0}")]
    [InlineData("{\"enabled\":\"invalid\",\"Enabled\":false}")]
    public void InvalidPatchRejectsEveryFieldAndDoesNotSave(string json)
    {
        var saves = 0;
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) =>
        {
            if (method.Name == "SavePluginConfig") saves++;
            return DispatchProxyStub.Default(method.ReturnType);
        });
        var config = new Configuration();
        var controls = new MechanicsControlService(plugins, config);
        var before = controls.GetConfig();

        Assert.Equal(HostSettingWriteOutcome.InvalidValue, controls.SetConfig(json).Outcome);
        Assert.Equal(before, controls.GetConfig());
        Assert.Equal(0, saves);
    }
}
