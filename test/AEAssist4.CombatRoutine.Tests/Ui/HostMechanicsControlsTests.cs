using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 验证机制门面的绘制生命周期、会话隔离、逐字段防翻转和官方配置写入限制。
public sealed class HostMechanicsControlsTests
{
    [Fact]
    public void MissingBackendOrInactiveDrawReturnsUnavailableReadsAndRejectsWrites()
    {
        var missing = new HostMechanicsControlsFacade(null);
        using (missing.BeginScope(PackageSessionKey.Create("missing"), null))
        {
            Assert.False(missing.IsAvailable);
            Assert.Empty(missing.GetConfig());
            Assert.Empty(missing.GetState());
            Assert.Equal(HostSettingWriteOutcome.Unavailable, missing.SetConfig("{}").Outcome);
        }

        var fixture = new Fixture();
        var facade = new HostMechanicsControlsFacade(fixture.Controls);
        Assert.False(facade.IsAvailable);
        Assert.Empty(facade.GetConfig());
        Assert.Empty(facade.GetState());
        Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetConfig("{bad").Outcome);
        Assert.Equal(0, fixture.Saves);
    }

    [Fact]
    public void ScopedPanelReadsNativeChangesAndWritesVisualFlagsWithoutEnablingMovement()
    {
        var fixture = new Fixture();
        var facade = new HostMechanicsControlsFacade(fixture.Controls);
        using (facade.BeginScope(PackageSessionKey.Create("sync"), "pkg::rotation"))
        {
            fixture.Config.Mechanics.Radar.ShowBossHitboxRings = false;
            Assert.True(facade.IsAvailable);
            using (var config = JsonDocument.Parse(facade.GetConfig()))
                Assert.False(config.RootElement.GetProperty("showBossHitboxRings").GetBoolean());

            Assert.True(facade.SetConfig("""{"radarEnabled":true,"showFuturePathSegments":false,"showKnockbackChevrons":false,"showTraversalGuides":false,"showBossHitboxRings":true}""").Accepted);
            Assert.False(fixture.Config.Mechanics.Enabled);
            Assert.False(fixture.Config.Mechanics.ControlMovement);
            Assert.False(fixture.Config.Mechanics.Radar.ShowFuturePathSegments);
            Assert.False(fixture.Config.Mechanics.Radar.ShowKnockbackChevrons);
            Assert.False(fixture.Config.Mechanics.Radar.ShowTraversalGuides);
            Assert.True(fixture.Config.Mechanics.Radar.ShowBossHitboxRings);
            using var state = JsonDocument.Parse(facade.GetState());
            Assert.Equal("VisualAssist", state.RootElement.GetProperty("mode").GetString());
            Assert.False(state.RootElement.GetProperty("isTakeoverConfigured").GetBoolean());
            Assert.Equal(1, fixture.Saves);
        }
        Assert.Empty(facade.GetConfig());
        Assert.Empty(facade.GetState());
        Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetConfig("{}").Outcome);
    }

    [Fact]
    public void DrawAllowsDisjointAndNormalizedIdempotentWritesButRejectsWholeConflictingPatch()
    {
        var fixture = new Fixture();
        var facade = new HostMechanicsControlsFacade(fixture.Controls);
        var session = PackageSessionKey.Create("rate-limit");
        using (facade.BeginScope(session, "pkg::rotation"))
        {
            Assert.True(facade.SetConfig("""{"showFuturePathSegments":false,"mobilityPolicy":"aggressive","activeStrategyProfileId":"wild-unified"}""").Accepted);
            Assert.True(facade.SetConfig("""{"showFuturePathSegments":true,"SHOWFUTUREPATHSEGMENTS":false,"mobilityPolicy":1,"activeStrategyProfileId":"WILDUNIFIED"}""").Accepted);
            Assert.Equal(1, fixture.Saves);
            Assert.True(facade.SetConfig("""{"showTraversalGuides":false}""").Accepted);
            Assert.Equal(2, fixture.Saves);
            Assert.Equal(HostSettingWriteOutcome.RateLimited, facade.SetConfig("""{"showKnockbackChevrons":false,"ShowFuturePathSegments":true}""").Outcome);
            Assert.True(fixture.Config.Mechanics.Radar.ShowKnockbackChevrons);
            Assert.False(fixture.Config.Mechanics.Radar.ShowFuturePathSegments);
            Assert.Equal(2, fixture.Saves);
        }
        using (facade.BeginScope(session, "pkg::rotation"))
            Assert.True(facade.SetConfig("""{"showFuturePathSegments":true}""").Accepted);
        Assert.True(fixture.Config.Mechanics.Radar.ShowFuturePathSegments);
        Assert.Equal(3, fixture.Saves);
    }

    [Fact]
    public void InvalidPatchDoesNotWriteOrReserveAnyFieldInDraw()
    {
        var fixture = new Fixture();
        var facade = new HostMechanicsControlsFacade(fixture.Controls);
        using var scope = facade.BeginScope(PackageSessionKey.Create("invalid"), null);
        Assert.Equal(HostSettingWriteOutcome.InvalidValue, facade.SetConfig("""{"enabled":true,"showFuturePathSegments":"false"}""").Outcome);
        Assert.Equal(HostSettingWriteOutcome.InvalidValue, facade.SetConfig("""{"enabled":true,"unknown":false}""").Outcome);
        Assert.False(fixture.Config.Mechanics.Enabled);
        Assert.Equal(0, fixture.Saves);
        Assert.True(facade.SetConfig("""{"enabled":false,"showFuturePathSegments":false}""").Accepted);
        Assert.Equal(1, fixture.Saves);
    }

    [Fact]
    public void ReplacedOrMissingSessionInvalidatesDrawUntilNextScope()
    {
        var fixture = new Fixture();
        var key = PackageSessionKey.Create("session");
        IRotationUiSession? active = Session(key);
        var ui = DispatchProxyStub.Create<IRotationUiService>((method, _) =>
            method.Name == "get_Current" ? active : DispatchProxyStub.Default(method.ReturnType));
        var facade = new HostMechanicsControlsFacade(fixture.Controls, ui);
        using (facade.BeginScope(key, null))
        {
            Assert.True(facade.IsAvailable);
            active = Session(PackageSessionKey.Create("replacement"));
            Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetConfig("""{"enabled":true}""").Outcome);
            Assert.Empty(facade.GetConfig());
            Assert.Empty(facade.GetState());
            active = Session(key);
            Assert.False(facade.IsAvailable);
        }
        using (facade.BeginScope(key, null))
        {
            Assert.True(facade.IsAvailable);
            active = null;
            Assert.False(facade.IsAvailable);
            Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetConfig("{}").Outcome);
        }
        Assert.False(fixture.Config.Mechanics.Enabled);
        Assert.Equal(0, fixture.Saves);
    }

    [Fact]
    public void SameKeySessionReplacementAndWrongRotationCannotAuthorizeOldDraw()
    {
        var fixture = new Fixture();
        var key = PackageSessionKey.Create("same-key");
        var identity = new RotationIdentity(new PackageId("pkg"), new RotationId("rotation"));
        IRotationUiSession? active = OwnedSession(key, identity);
        var ui = DispatchProxyStub.Create<IRotationUiService>((method, _) =>
            method.Name == "get_Current" ? active : DispatchProxyStub.Default(method.ReturnType));
        var facade = new HostMechanicsControlsFacade(fixture.Controls, ui);
        using (facade.BeginScope(key, identity.ToString()))
        {
            Assert.True(facade.IsAvailable);
            active = OwnedSession(key, identity);
            Assert.False(facade.IsAvailable);
            Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetConfig("""{"enabled":true}""").Outcome);
        }
        using (facade.BeginScope(key, "pkg::other-rotation"))
        {
            Assert.False(facade.IsAvailable);
            Assert.Empty(facade.GetConfig());
            Assert.Empty(facade.GetState());
        }
        Assert.False(fixture.Config.Mechanics.Enabled);
        Assert.Equal(0, fixture.Saves);
    }

    [Fact]
    public void OlderScopeDisposalCannotCloseNewDrawAndSeparatePanelsHaveIndependentScopes()
    {
        var fixture = new Fixture();
        var facade = new HostMechanicsControlsFacade(fixture.Controls);
        var otherPanel = new HostMechanicsControlsFacade(fixture.Controls);
        var key = PackageSessionKey.Create("scope-lifetime");
        var oldScope = facade.BeginScope(key, null);
        oldScope.Dispose();
        using (facade.BeginScope(key, null))
        {
            oldScope.Dispose();
            Assert.True(facade.IsAvailable);
            Assert.True(facade.SetConfig("""{"showTraversalGuides":false}""").Accepted);
            using (otherPanel.BeginScope(key, null))
                Assert.True(otherPanel.SetConfig("""{"showTraversalGuides":true}""").Accepted);
            Assert.True(facade.IsAvailable);
            Assert.False(otherPanel.IsAvailable);
        }
        Assert.False(facade.IsAvailable);
        Assert.Equal(2, fixture.Saves);
    }

    [Theory]
    [InlineData("enabled")]
    [InlineData("controlMovement")]
    [InlineData("radarEnabled")]
    public void BossModConflictRejectsEnablingAndEntireMixedPatch(string blockedKey)
    {
        var fixture = new Fixture();
        fixture.Plugins = [new MockExposedPlugin("BossModReborn", "BossModReborn", isLoaded: true)];
        using var guard = new MechanicsPluginConflictGuard(fixture.PluginInterface);
        var controls = new MechanicsControlService(fixture.PluginInterface, fixture.Config, conflictGuard: guard);
        var facade = new HostMechanicsControlsFacade(controls);
        using var scope = facade.BeginScope(PackageSessionKey.Create("blocked"), null);

        Assert.Equal(HostSettingWriteOutcome.Unavailable, facade.SetConfig($"{{\"showTraversalGuides\":false,\"{blockedKey}\":true}}").Outcome);
        Assert.True(fixture.Config.Mechanics.Radar.ShowTraversalGuides);
        Assert.False(fixture.Config.Mechanics.Enabled);
        Assert.False(fixture.Config.Mechanics.ControlMovement);
        Assert.False(fixture.Config.Mechanics.Radar.Enabled);
        Assert.Equal(0, fixture.Saves);
        Assert.True(facade.SetConfig("""{"showTraversalGuides":false}""").Accepted);
        using var state = JsonDocument.Parse(facade.GetState());
        Assert.True(state.RootElement.GetProperty("pluginConflictBlocked").GetBoolean());
        Assert.Equal("ConflictBlocked", state.RootElement.GetProperty("mode").GetString());
        Assert.Equal(1, fixture.Saves);
    }

    private static IRotationUiSession Session(PackageSessionKey key)
        => DispatchProxyStub.Create<IRotationUiSession>((method, _) =>
            method.Name == "get_SessionKey" ? key : DispatchProxyStub.Default(method.ReturnType));

    private static IRotationUiSession OwnedSession(PackageSessionKey key, RotationIdentity identity)
        => DispatchProxyStub.Create<IRotationUiSession>((method, _) => method.Name switch
        {
            "get_SessionKey" => key,
            "get_Owner" => new SettingsOwner(identity),
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    // 隔离插件配置保存和冲突列表，避免接触真实游戏或 ImGui。
    private sealed class Fixture
    {
        public Configuration Config { get; } = new();
        public int Saves { get; private set; }
        public IReadOnlyList<IExposedPlugin> Plugins { get; set; } = [];
        public IDalamudPluginInterface PluginInterface { get; }
        public MechanicsControlService Controls { get; }

        public Fixture()
        {
            PluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) =>
            {
                if (method.Name == "SavePluginConfig") Saves++;
                if (method.Name == "get_InstalledPlugins") return Plugins;
                return DispatchProxyStub.Default(method.ReturnType);
            });
            Controls = new MechanicsControlService(PluginInterface, Config);
        }
    }
}
