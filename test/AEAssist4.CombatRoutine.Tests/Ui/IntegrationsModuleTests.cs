using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Integrations;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Ui;

// 校验插件联动页自动身位提示状态的判定规则：覆盖关闭、让位、AI 未开、暂停、未选预设、就绪与未知降级。
public sealed class IntegrationsModuleTests
{
    private static BossModStatusSnapshot Snapshot(
        bool pluginLoaded = true,
        bool? aiEnabled = true,
        bool? aiMovementPaused = false,
        string? activePresetName = "Movement Only") =>
        new(
            IntegrationEnabled: true,
            PluginLoaded: pluginLoaded,
            HasActiveModule: false,
            ActiveModuleName: null,
            ActiveModuleType: null,
            HoldCasts: false,
            ForceCancelCast: false,
            SuppressActions: false,
            SuppressTargetFacingActions: false,
            MaxCastTimeMs: null,
            SpecialMode: WorldSpecialMode.None,
            ForbiddenDirectionsActive: false,
            ForbiddenDirectionsNextInMs: null,
            ShouldCleansePlayers: false,
            IsPositionSafe: null,
            IsDashSafe: null,
            IsFixedDashSafe: null,
            IsBackdashSafe: null,
            RaidwideInMs: null,
            TankBusterInMs: null,
            KnockbackInMs: null,
            NextDowntimeInMs: null,
            NextVulnerableInMs: null,
            NextVulnerableEndInMs: null,
            AiEnabled: aiEnabled,
            AiMovementPaused: aiMovementPaused,
            ActivePresetName: activePresetName);

    [Fact]
    public void DisabledBridgeReturnsNone()
    {
        var status = Snapshot(aiEnabled: false);
        Assert.Equal(
            BmrPositionalNoticeState.None,
            IntegrationsModule.EvaluatePositionalNotice(true, false, false, in status));
    }

    [Fact]
    public void IntegrationDisabledOrPluginMissingOrUnknownAiFallsBackToUnknown()
    {
        var loadedOff = Snapshot(aiEnabled: false);
        Assert.Equal(
            BmrPositionalNoticeState.Unknown,
            IntegrationsModule.EvaluatePositionalNotice(false, true, false, in loadedOff));

        var notLoaded = Snapshot(pluginLoaded: false, aiEnabled: false);
        Assert.Equal(
            BmrPositionalNoticeState.Unknown,
            IntegrationsModule.EvaluatePositionalNotice(true, true, false, in notLoaded));

        var unknownAi = Snapshot(pluginLoaded: true, aiEnabled: null);
        Assert.Equal(
            BmrPositionalNoticeState.Unknown,
            IntegrationsModule.EvaluatePositionalNotice(true, true, false, in unknownAi));
    }

    [Fact]
    public void HostMovementYieldTakesPriorityOverAiWarnings()
    {
        var aiOff = Snapshot(aiEnabled: false, aiMovementPaused: true, activePresetName: null);
        Assert.Equal(
            BmrPositionalNoticeState.Yielded,
            IntegrationsModule.EvaluatePositionalNotice(true, true, true, in aiOff));
    }

    [Fact]
    public void EvaluatesAiOffMovementPausedNoPresetAndReadyInOrder()
    {
        var aiOff = Snapshot(aiEnabled: false, aiMovementPaused: true, activePresetName: null);
        Assert.Equal(
            BmrPositionalNoticeState.AiOff,
            IntegrationsModule.EvaluatePositionalNotice(true, true, false, in aiOff));

        var paused = Snapshot(aiEnabled: true, aiMovementPaused: true, activePresetName: null);
        Assert.Equal(
            BmrPositionalNoticeState.MovementPaused,
            IntegrationsModule.EvaluatePositionalNotice(true, true, false, in paused));

        var noPreset = Snapshot(aiEnabled: true, aiMovementPaused: false, activePresetName: "  ");
        Assert.Equal(
            BmrPositionalNoticeState.NoPreset,
            IntegrationsModule.EvaluatePositionalNotice(true, true, false, in noPreset));

        var ready = Snapshot(aiEnabled: true, aiMovementPaused: false, activePresetName: "Movement Only");
        Assert.Equal(
            BmrPositionalNoticeState.Ready,
            IntegrationsModule.EvaluatePositionalNotice(true, true, false, in ready));

        var readyUnknownPause = Snapshot(aiEnabled: true, aiMovementPaused: null, activePresetName: "Movement Only");
        Assert.Equal(
            BmrPositionalNoticeState.Ready,
            IntegrationsModule.EvaluatePositionalNotice(true, true, false, in readyUnknownPause));
    }

    [Fact]
    public void ConfigPositionalBridgeSkipsNoPresetRequirementWhileKeepingAiWarnings()
    {
        var aiOff = Snapshot(aiEnabled: false, aiMovementPaused: false, activePresetName: null) with { UsesConfigPositionalBridge = true };
        Assert.Equal(
            BmrPositionalNoticeState.AiOff,
            IntegrationsModule.EvaluatePositionalNotice(true, true, false, in aiOff));

        var paused = Snapshot(aiEnabled: true, aiMovementPaused: true, activePresetName: null) with { UsesConfigPositionalBridge = true };
        Assert.Equal(
            BmrPositionalNoticeState.MovementPaused,
            IntegrationsModule.EvaluatePositionalNotice(true, true, false, in paused));

        var ready = Snapshot(aiEnabled: true, aiMovementPaused: false, activePresetName: null) with { UsesConfigPositionalBridge = true };
        Assert.Equal(
            BmrPositionalNoticeState.Ready,
            IntegrationsModule.EvaluatePositionalNotice(true, true, false, in ready));
    }
}
