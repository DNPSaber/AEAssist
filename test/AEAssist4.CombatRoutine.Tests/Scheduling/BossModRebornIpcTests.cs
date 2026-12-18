using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 模拟 Dalamud 的插件装卸与 IPC 响应，验证每帧提示不会泄露到副本外。
public sealed class BossModRebornIpcTests
{
    [Fact]
    public void HintsExpireWhenLeavingDutyOrUnloadingThePlugin()
    {
        var loaded = true;
        var moving = true;
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => loaded,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var maxCastTime = 1.25f;
        var forceCancel = false;
        using var harness = CreateIpc(plugin, Gate(() => moving), Gate(() => 2.3f), Gate(() => 1.4f),
            Gate(() => 2.75f), Gate(() => 1.75f), Gate(() => maxCastTime), Gate(() => forceCancel));
        var ipc = harness.Ipc;
        var frame = DutyFrame();

        AssertScalarHints(ipc.Read(frame), 2_400, true, 2_750, 1_250, false, false, null);
        // 缓存命中时不再每帧枚举 InstalledPlugins。
        Assert.Equal(1, harness.InstalledPluginQueries);
        AssertScalarHints(ipc.Read(frame), 2_400, true, 2_750, 1_250, false, false, null);
        Assert.Equal(1, harness.InstalledPluginQueries);

        var outside = frame with { Encounter = frame.Encounter with { DutyState = DutyState.None } };
        Assert.Equal(default, ipc.Read(outside));
        var complete = frame with { Encounter = frame.Encounter with { DutyState = DutyState.Complete } };
        Assert.Equal(default, ipc.Read(complete));

        loaded = false; // IPC 对端仍可拿到句柄，但插件已不在运行。
        harness.NotifyPluginsChanged();
        Assert.Equal(default, ipc.Read(frame));
        Assert.Equal(2, harness.InstalledPluginQueries);

        loaded = true;
        moving = false;
        maxCastTime = 0;
        forceCancel = true;
        harness.NotifyPluginsChanged();
        AssertScalarHints(ipc.Read(frame with { Header = new(2_000, 1, 1) }), 3_400, false, 3_750, 0, true, false, null);
        Assert.Equal(3, harness.InstalledPluginQueries);

        maxCastTime = float.NaN;
        Assert.Null(ipc.Read(frame).MaxCastTimeMs);
        Assert.Null(ipc.Read(frame).WorldHints.MaxCastTimeMs);
        maxCastTime = float.MaxValue;
        Assert.Null(ipc.Read(frame).MaxCastTimeMs);
        Assert.Null(ipc.Read(frame).WorldHints.MaxCastTimeMs);
        Assert.Equal(3, harness.InstalledPluginQueries);

        ipc.Dispose();
        Assert.False(harness.HasSubscribers);
    }

    [Fact]
    public void FailedOrInvalidRaidwideEndpointsLeaveMovementAvailable()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var predicted = float.MaxValue;
        using var harness = CreateIpc(plugin, Gate(() => true),
            Gate<float>(() => throw new InvalidOperationException("Provider unloaded.")), Gate(() => predicted));
        var ipc = harness.Ipc;
        var frame = DutyFrame();

        AssertScalarHints(ipc.Read(frame), null, true, null, null, false, false, null);
        predicted = -0.2f;
        AssertScalarHints(ipc.Read(frame), null, true, null, null, false, false, null);
        predicted = 1.25f;
        AssertScalarHints(ipc.Read(frame), 2_250, true, null, null, false, false, null);
    }

    [Fact]
    public void ForceCancelCastReadsMechanicAndAiChannelsInOrOutOfCombatAndFallsBackOnError()
    {
        var loaded = true;
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => loaded,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var cancelMechanic = false;
        var cancelAi = false;
        var throwMechanic = false;
        using var harness = CreateIpc(plugin, Gate(() => false), Gate(() => float.MaxValue), Gate(() => float.MaxValue),
            forceCancelCast: Gate(() => throwMechanic ? throw new InvalidOperationException("Channel error.") : cancelMechanic),
            forceCancelCastAi: Gate(() => cancelAi));
        var ipc = harness.Ipc;
        var inCombat = DutyFrame();
        var outOfCombat = inCombat with { Encounter = inCombat.Encounter with { InCombat = false } };

        Assert.False(ipc.Read(inCombat).ForceCancelCast);
        cancelMechanic = true;
        Assert.True(ipc.Read(inCombat).ForceCancelCast);
        Assert.True(ipc.Read(outOfCombat).ForceCancelCast);

        // 主机制通道异常时仍读取 AI 强断通道。
        throwMechanic = true;
        Assert.False(ipc.Read(inCombat).ForceCancelCast);
        cancelAi = true;
        Assert.True(ipc.Read(inCombat).ForceCancelCast);

        // 退出副本或卸载插件后不再触发强断。
        Assert.False(ipc.Read(inCombat with { Encounter = inCombat.Encounter with { DutyState = DutyState.None } }).ForceCancelCast);
        loaded = false;
        harness.NotifyPluginsChanged();
        Assert.False(ipc.Read(inCombat).ForceCancelCast);
    }

    [Fact]
    public void PyreticSpecialModeSuppressesOnlyWithinLeadWindowOrWhileActive()
    {
        var loaded = true;
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => loaded,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var modeType = 0;
        var modeIn = float.MaxValue;
        var throwModeIn = false;
        using var harness = CreateIpc(plugin, Gate(() => false), Gate(() => float.MaxValue), Gate(() => float.MaxValue),
            specialModeType: Gate(() => modeType),
            specialModeIn: Gate(() => throwModeIn ? throw new InvalidOperationException("Channel error.") : modeIn));
        var ipc = harness.Ipc;
        var inCombat = DutyFrame();
        var outOfCombat = inCombat with { Encounter = inCombat.Encounter with { InCombat = false } };

        Assert.False(ipc.Read(inCombat).SuppressActions);

        // Pyretic 距离判定超过阈值时不停手。
        modeType = 1;
        modeIn = 2.5f;
        Assert.False(ipc.Read(inCombat).SuppressActions);

        // 进入 1.0s 前置窗或已生效（<= 0）时停手（副本内脱战前夕/中同样适用）。
        modeIn = 1.0f;
        Assert.True(ipc.Read(inCombat).SuppressActions);
        modeIn = 0.4f;
        Assert.True(ipc.Read(outOfCombat).SuppressActions);
        modeIn = 0f;
        Assert.True(ipc.Read(inCombat).SuppressActions);
        modeIn = -1.5f;
        Assert.True(ipc.Read(inCombat).SuppressActions);

        // 仅 Pyretic (1) 与 Freezing (3) 触发停手；Normal (0)、NoMovement (2) 与未知枚举值不触发整体停手。
        modeIn = 0.2f;
        foreach (var other in new[] { 0, 2, 4 })
        {
            modeType = other;
            Assert.False(ipc.Read(inCombat).SuppressActions);
        }
        modeType = 3;
        var freezingHints = ipc.Read(inCombat);
        Assert.True(freezingHints.SuppressActions);
        Assert.Equal(WorldSpecialMode.Freezing, freezingHints.WorldHints.ImminentSpecialMode);

        // 无效时间值或通道异常不触发停手。
        modeType = 1;
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue })
        {
            modeIn = invalid;
            Assert.False(ipc.Read(inCombat).SuppressActions);
        }
        throwModeIn = true;
        Assert.False(ipc.Read(inCombat).SuppressActions);

        // 退出副本或卸载插件后不触发停手。
        throwModeIn = false;
        modeIn = 0.2f;
        Assert.True(ipc.Read(inCombat).SuppressActions);
        Assert.False(ipc.Read(inCombat with { Encounter = inCombat.Encounter with { DutyState = DutyState.None } }).SuppressActions);
        loaded = false;
        harness.NotifyPluginsChanged();
        Assert.False(ipc.Read(inCombat).SuppressActions);
    }

    [Fact]
    public void KnockbackPredictionMergesTimelineAndHintsWithinLeadWindow()
    {
        var loaded = true;
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => loaded,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var kbTimeline = float.MaxValue;
        var kbHints = float.MaxValue;
        var throwTimeline = false;
        using var harness = CreateIpc(plugin, Gate(() => false), Gate(() => float.MaxValue), Gate(() => float.MaxValue),
            knockbackTimeline: Gate(() => throwTimeline ? throw new InvalidOperationException("Channel error.") : kbTimeline),
            knockbackPrediction: Gate(() => kbHints));
        var ipc = harness.Ipc;
        var frame = DutyFrame();

        Assert.Null(ipc.Read(frame).KnockbackAtMs);

        // 超过 3.0s、<= 0 或无效值忽略；3.0s 内取两者较早值。
        kbTimeline = 3.5f;
        kbHints = 3.1f;
        Assert.Null(ipc.Read(frame).KnockbackAtMs);

        kbTimeline = 2.4f;
        kbHints = 1.8f;
        Assert.Equal(2_800L, ipc.Read(frame).KnockbackAtMs);

        kbTimeline = 1.2f;
        Assert.Equal(2_200L, ipc.Read(frame).KnockbackAtMs);

        // 单侧异常或无效值时另一侧仍正常工作。
        throwTimeline = true;
        kbHints = 2.5f;
        Assert.Equal(3_500L, ipc.Read(frame).KnockbackAtMs);

        kbHints = -0.1f;
        Assert.Null(ipc.Read(frame).KnockbackAtMs);
        kbHints = float.NaN;
        Assert.Null(ipc.Read(frame).KnockbackAtMs);

        // 脱战、出本或卸载插件后返回 null。
        throwTimeline = false;
        kbTimeline = 1.5f;
        Assert.Null(ipc.Read(frame with { Encounter = frame.Encounter with { InCombat = false } }).KnockbackAtMs);
        Assert.Null(ipc.Read(frame with { Encounter = frame.Encounter with { DutyState = DutyState.None } }).KnockbackAtMs);
        loaded = false;
        harness.NotifyPluginsChanged();
        Assert.Null(ipc.Read(frame).KnockbackAtMs);
    }

    [Fact]
    public void UnavailablePluginListLeavesTheFrameWithoutBossModHints()
    {
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) =>
            throw new NotSupportedException(method.Name));
        using var ipc = new BossModRebornIpc(plugins);

        Assert.Equal(default, ipc.Read(DutyFrame()));
    }

    [Fact]
    public void ExtendedTimelineAndHintsPopulateWorldHintsInOrOutOfCombatInsideDuty()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var downtimeIn = 8.5f;
        var downtimeEndIn = 14.25f;
        var vulnerableIn = 3.2f;
        var vulnerableEndIn = 11.0f;
        var shouldCleanseMask = 0b101UL;
        var forbiddenDirections = 2;
        var queriedPos = Vector3.Zero;
        var queriedDashFrom = Vector3.Zero;
        var queriedDashTo = Vector3.Zero;
        var queriedFixedRange = 0f;
        var queriedFixedBackwards = false;
        var queriedBackdashEnemy = Vector3.Zero;
        var queriedBackdashRange = 0f;
        var positionSafe = true;
        var dashSafe = true;
        var fixedDashSafe = false;
        var backdashSafe = true;

        using var harness = CreateIpc(plugin, Gate(() => false), Gate(() => float.MaxValue), Gate(() => float.MaxValue),
            maxCastTime: Gate(() => 2.5f),
            downtimeIn: Gate(() => downtimeIn),
            downtimeEndIn: Gate(() => downtimeEndIn),
            vulnerableIn: Gate(() => vulnerableIn),
            vulnerableEndIn: Gate(() => vulnerableEndIn),
            shouldCleansePlayers: Gate(() => shouldCleanseMask),
            forbiddenDirectionsCount: Gate(() => forbiddenDirections),
            isPositionSafe: Gate<Vector3, bool>(pos => { queriedPos = pos; return positionSafe; }),
            isDashSafe: Gate<Vector3, Vector3, bool>((from, to) => { queriedDashFrom = from; queriedDashTo = to; return dashSafe; }),
            isFixedDashSafe: Gate<float, bool, bool>((range, backwards) => { queriedFixedRange = range; queriedFixedBackwards = backwards; return fixedDashSafe; }),
            isBackdashSafe: Gate<Vector3, float, bool>((enemyPos, range) => { queriedBackdashEnemy = enemyPos; queriedBackdashRange = range; return backdashSafe; }));
        var ipc = harness.Ipc;
        var playerPos = new Vector3(12f, 0f, -4f);
        var targetPos = new Vector3(22f, 0f, -4f);
        var targetEntity = new EntitySnapshot(
            99UL, 1000u, CombatEntityCategory.Hostile, targetPos, 2f, 0f,
            false, false, null, null, true, true, false, true, 100, 100, null, null, null);
        var inCombat = DutyFrame() with
        {
            Player = default(PlayerSnapshot) with { PositionYalms = playerPos },
            CurrentTarget = new(99UL),
            Entities = new ReadOnlyMemory<EntitySnapshot>([targetEntity])
        };
        var outOfCombat = inCombat with { Encounter = inCombat.Encounter with { InCombat = false } };

        var hints = ipc.Read(inCombat);
        Assert.Equal(playerPos, queriedPos);
        Assert.Equal(playerPos, queriedDashFrom);
        Assert.Equal(new Vector3(20f, 0f, -4f), queriedDashTo);
        Assert.Equal(15f, queriedFixedRange);
        Assert.False(queriedFixedBackwards);
        Assert.Equal(targetPos, queriedBackdashEnemy);
        Assert.Equal(15f, queriedBackdashRange);
        Assert.Equal(0b101UL, hints.ShouldCleanseMask);
        Assert.True(hints.WorldHints.IsAvailable);
        Assert.Equal(2_500L, hints.WorldHints.MaxCastTimeMs);
        Assert.Equal(8_500L, hints.WorldHints.NextDowntimeInMs);
        Assert.Equal(14_250L, hints.WorldHints.NextDowntimeEndInMs);
        Assert.Equal(3_200L, hints.WorldHints.NextVulnerableInMs);
        Assert.Equal(11_000L, hints.WorldHints.NextVulnerableEndInMs);
        Assert.Equal(WorldSpecialMode.None, hints.WorldHints.ImminentSpecialMode);
        Assert.True(hints.WorldHints.ForbiddenDirectionsActive);
        Assert.True(hints.WorldHints.ShouldCleansePlayers);
        Assert.True(hints.WorldHints.IsPositionSafe);
        Assert.True(hints.WorldHints.IsDashSafe);
        Assert.False(hints.WorldHints.IsFixedDashSafe);
        Assert.True(hints.WorldHints.IsBackdashSafe);

        // 副本进行中暂未进战时，WorldHints 仍应透传且 IsAvailable 为 true；战斗内伤害倒计时保持为 null。
        var oocHints = ipc.Read(outOfCombat);
        Assert.Null(oocHints.RaidwideAtMs);
        Assert.Null(oocHints.TankBusterAtMs);
        Assert.Null(oocHints.KnockbackAtMs);
        Assert.True(oocHints.WorldHints.IsAvailable);
        Assert.Equal(2_500L, oocHints.WorldHints.MaxCastTimeMs);
        Assert.Equal(8_500L, oocHints.WorldHints.NextDowntimeInMs);
        Assert.True(oocHints.WorldHints.ShouldCleansePlayers);

        // 无效时间轴值（<= 0 / NaN / Infinity / MaxValue）与 0 禁区退化为 null / false。
        downtimeIn = 0f;
        downtimeEndIn = -1f;
        vulnerableIn = float.NaN;
        vulnerableEndIn = float.MaxValue;
        shouldCleanseMask = 0UL;
        forbiddenDirections = 0;
        positionSafe = false;
        var invalidHints = ipc.Read(inCombat);
        Assert.True(invalidHints.WorldHints.IsAvailable);
        Assert.Null(invalidHints.WorldHints.NextDowntimeInMs);
        Assert.Null(invalidHints.WorldHints.NextDowntimeEndInMs);
        Assert.Null(invalidHints.WorldHints.NextVulnerableInMs);
        Assert.Null(invalidHints.WorldHints.NextVulnerableEndInMs);
        Assert.Equal(0UL, invalidHints.ShouldCleanseMask);
        Assert.False(invalidHints.WorldHints.ShouldCleansePlayers);
        Assert.False(invalidHints.WorldHints.ForbiddenDirectionsActive);
        Assert.False(invalidHints.WorldHints.IsPositionSafe);

        // PvP 或非进行中副本整体退化为 default（IsAvailable == false）。
        Assert.Equal(default, ipc.Read(inCombat with { Encounter = inCombat.Encounter with { IsPvp = true } }));
        Assert.Equal(default, ipc.Read(inCombat with { Encounter = inCombat.Encounter with { DutyState = DutyState.None } }));
    }

    [Fact]
    public void NoMovementSpecialModeDisablesDashFlagsWithoutSuppressingActions()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var modeType = 2;
        var modeIn = 0.8f;
        using var harness = CreateIpc(plugin, Gate(() => false), Gate(() => float.MaxValue), Gate(() => float.MaxValue),
            specialModeType: Gate(() => modeType),
            specialModeIn: Gate(() => modeIn),
            isDashSafe: Gate<Vector3, Vector3, bool>((_, _) => true),
            isFixedDashSafe: Gate<float, bool, bool>((_, _) => true),
            isBackdashSafe: Gate<Vector3, float, bool>((_, _) => true));
        var ipc = harness.Ipc;
        var targetEntity = new EntitySnapshot(
            99UL, 1000u, CombatEntityCategory.Hostile, new Vector3(10f, 0f, 0f), 1f, 0f,
            false, false, null, null, true, true, false, true, 100, 100, null, null, null);
        var frame = DutyFrame() with
        {
            Player = default(PlayerSnapshot) with { PositionYalms = Vector3.Zero },
            CurrentTarget = new(99UL),
            Entities = new ReadOnlyMemory<EntitySnapshot>([targetEntity])
        };

        var noMove = ipc.Read(frame);
        Assert.False(noMove.SuppressActions);
        Assert.Equal(WorldSpecialMode.NoMovement, noMove.WorldHints.ImminentSpecialMode);
        Assert.False(noMove.WorldHints.IsDashSafe);
        Assert.False(noMove.WorldHints.IsFixedDashSafe);
        Assert.False(noMove.WorldHints.IsBackdashSafe);

        // 超过提前窗时恢复原有安全判定。
        modeIn = 2.0f;
        var safeAgain = ipc.Read(frame);
        Assert.Equal(WorldSpecialMode.None, safeAgain.WorldHints.ImminentSpecialMode);
        Assert.True(safeAgain.WorldHints.IsDashSafe);
        Assert.True(safeAgain.WorldHints.IsFixedDashSafe);
        Assert.True(safeAgain.WorldHints.IsBackdashSafe);

        // Freezing (3) 在阈值内触发停手并暴露 Freezing 模式。
        modeType = 3;
        modeIn = 0.5f;
        var freezing = ipc.Read(frame);
        Assert.True(freezing.SuppressActions);
        Assert.Equal(WorldSpecialMode.Freezing, freezing.WorldHints.ImminentSpecialMode);
    }

    [Fact]
    public void MissingOrFailingExtendedChannelsDegradeIndependently()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        using var harness = CreateIpc(plugin, Gate(() => false), Gate(() => float.MaxValue), Gate(() => float.MaxValue),
            downtimeIn: Gate<float>(() => throw new InvalidOperationException("Missing timeline.")),
            vulnerableIn: Gate(() => 5.0f),
            shouldCleansePlayers: Gate<ulong>(() => throw new InvalidOperationException("Missing cleanse.")),
            forbiddenDirectionsCount: Gate(() => 1));
        var ipc = harness.Ipc;

        var hints = ipc.Read(DutyFrame());
        Assert.True(hints.WorldHints.IsAvailable);
        Assert.Null(hints.WorldHints.NextDowntimeInMs);
        Assert.Equal(5_000L, hints.WorldHints.NextVulnerableInMs);
        Assert.False(hints.WorldHints.ShouldCleansePlayers);
        Assert.True(hints.WorldHints.ForbiddenDirectionsActive);
        Assert.Null(hints.WorldHints.IsPositionSafe);
        Assert.Null(hints.WorldHints.IsDashSafe);
    }

    [Fact]
    public void IsMovementActionSafeCoversAllMovementKindsSkipListAndNoMovement()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var dashSafeResult = true;
        var fixedSafeResult = true;
        var backdashSafeResult = true;
        var positionSafeResult = true;
        Vector3 lastDashFrom = default, lastDashTo = default;
        float lastFixedRange = 0f;
        bool lastFixedBackwards = false;
        Vector3 lastBackdashEnemy = default;
        float lastBackdashRange = 0f;
        Vector3 lastPosCheck = default;

        using var harness = CreateIpc(plugin, Gate(() => false), Gate(() => float.MaxValue), Gate(() => float.MaxValue),
            isPositionSafe: Gate<Vector3, bool>(pos => { lastPosCheck = pos; return positionSafeResult; }),
            isDashSafe: Gate<Vector3, Vector3, bool>((from, to) => { lastDashFrom = from; lastDashTo = to; return dashSafeResult; }),
            isFixedDashSafe: Gate<float, bool, bool>((r, b) => { lastFixedRange = r; lastFixedBackwards = b; return fixedSafeResult; }),
            isBackdashSafe: Gate<Vector3, float, bool>((e, r) => { lastBackdashEnemy = e; lastBackdashRange = r; return backdashSafeResult; }));
        var ipc = harness.Ipc;

        var playerPos = new Vector3(0f, 0f, 0f);
        var enemyPos = new Vector3(0f, 0f, 12f);
        var enemyEntity = new EntitySnapshot(
            55UL, 200u, CombatEntityCategory.Hostile, enemyPos, 2f, 0f,
            false, false, null, null, true, true, false, true, 100, 100, null, null, null);
        var frame = DutyFrame() with
        {
            Player = default(PlayerSnapshot) with { PositionYalms = playerPos, JobId = JobId.RedMage },
            CurrentTarget = new(55UL),
            Entities = new ReadOnlyMemory<EntitySnapshot>([enemyEntity])
        };
        var enemyTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(55UL);

        // 1. TargetDash（赤魔 Corps-a-corps = 7506）：校验扣除 hitbox 半径后的目标边缘坐标。
        dashSafeResult = false;
        Assert.False(ipc.IsMovementActionSafe(in frame, 7506u, enemyTarget, enemyEntity, null));
        Assert.Equal(playerPos, lastDashFrom);
        Assert.Equal(new Vector3(0f, 0f, 10f), lastDashTo);

        // 加入跳过列表后放行，且 Read 的 IsDashSafe 因该职业 TargetDash 全被跳过而退回 null。
        var skipped = new HashSet<uint> { 7506u };
        Assert.True(ipc.IsMovementActionSafe(in frame, 7506u, enemyTarget, enemyEntity, null, skipped));
        Assert.Null(ipc.Read(in frame, skipped).WorldHints.IsDashSafe);

        // 2. BackdashFromTarget（赤魔 Displacement = 7515，15m / 武士 Yaten = 7493，10m）。
        backdashSafeResult = false;
        Assert.False(ipc.IsMovementActionSafe(in frame, 7515u, enemyTarget, enemyEntity, null));
        Assert.Equal(enemyPos, lastBackdashEnemy);
        Assert.Equal(15f, lastBackdashRange);

        Assert.False(ipc.IsMovementActionSafe(in frame, 7493u, enemyTarget, enemyEntity, null));
        Assert.Equal(10f, lastBackdashRange);

        // 3. FixedDash（龙骑 Elusive Jump = 94，15m backwards=true；舞者 En Avant = 16010，10m backwards=false）。
        fixedSafeResult = false;
        Assert.False(ipc.IsMovementActionSafe(in frame, 94u, AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(1UL), null, null));
        Assert.Equal(15f, lastFixedRange);
        Assert.True(lastFixedBackwards);

        Assert.False(ipc.IsMovementActionSafe(in frame, 16010u, AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(1UL), null, null));
        Assert.Equal(10f, lastFixedRange);
        Assert.False(lastFixedBackwards);

        // 4. ObjectTeleport（黑魔 Between the Lines = 7419，OwnedObjectDataId = 0x179）。
        dashSafeResult = true;
        positionSafeResult = false;
        var leyLinesPos = new Vector3(-5f, 0f, -5f);
        var source = DispatchProxyStub.Create<ICombatFrameSnapshotSource>((method, args) =>
        {
            if (method.Name == nameof(ICombatFrameSnapshotSource.TryReadOwnedObjectPosition) && (uint)args![0]! == 0x179u)
            {
                args[1] = leyLinesPos;
                return true;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });
        Assert.False(ipc.IsMovementActionSafe(in frame, 7419u, AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(1UL), null, source));
        Assert.Equal(leyLinesPos, lastPosCheck);

        // 5. GroundTeleport（忍者 Shukuchi = 2262，Location）。
        positionSafeResult = true;
        dashSafeResult = false;
        var groundLoc = new Vector3(8f, 0f, 8f);
        Assert.False(ipc.IsMovementActionSafe(in frame, 2262u, AEAssist4.Framework.MemApi.ResolvedActionTarget.ForLocation(groundLoc), null, null));
        Assert.Equal(playerPos, lastDashFrom);
        Assert.Equal(groundLoc, lastDashTo);

        // 6. NoMovement 特殊模式下即使接口返回 true 也拒绝位移技能。
        dashSafeResult = true;
        var noMoveFrame = frame with { WorldHints = frame.WorldHints with { ImminentSpecialMode = WorldSpecialMode.NoMovement } };
        Assert.False(ipc.IsMovementActionSafe(in noMoveFrame, 7506u, enemyTarget, enemyEntity, null));
    }

    private static void AssertScalarHints(BossModFrameHints actual, long? raidwideAtMs, bool holdCasts, long? tankBusterAtMs,
        long? maxCastTimeMs, bool forceCancelCast, bool suppressActions, long? knockbackAtMs)
    {
        Assert.Equal(raidwideAtMs, actual.RaidwideAtMs);
        Assert.Equal(holdCasts, actual.HoldCasts);
        Assert.Equal(tankBusterAtMs, actual.TankBusterAtMs);
        Assert.Equal(maxCastTimeMs, actual.MaxCastTimeMs);
        Assert.Equal(forceCancelCast, actual.ForceCancelCast);
        Assert.Equal(suppressActions, actual.SuppressActions);
        Assert.Equal(knockbackAtMs, actual.KnockbackAtMs);
        Assert.Equal(maxCastTimeMs, actual.WorldHints.MaxCastTimeMs);
        Assert.True(actual.WorldHints.IsAvailable);
    }

    private static CombatFrame DutyFrame() => default(CombatFrame) with
    {
        Header = new(1_000, 1, 1),
        Encounter = default(EncounterSnapshot) with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress }
    };

    private static IpcHarness CreateIpc(IExposedPlugin plugin, ICallGateSubscriber<bool> movement,
        ICallGateSubscriber<float> timeline, ICallGateSubscriber<float> prediction,
        ICallGateSubscriber<float>? tankTimeline = null, ICallGateSubscriber<float>? tankPrediction = null,
        ICallGateSubscriber<float>? maxCastTime = null,
        ICallGateSubscriber<bool>? forceCancelCast = null,
        ICallGateSubscriber<bool>? forceCancelCastAi = null,
        ICallGateSubscriber<int>? specialModeType = null,
        ICallGateSubscriber<float>? specialModeIn = null,
        ICallGateSubscriber<float>? knockbackTimeline = null,
        ICallGateSubscriber<float>? knockbackPrediction = null,
        ICallGateSubscriber<float>? downtimeIn = null,
        ICallGateSubscriber<float>? downtimeEndIn = null,
        ICallGateSubscriber<float>? vulnerableIn = null,
        ICallGateSubscriber<float>? vulnerableEndIn = null,
        ICallGateSubscriber<ulong>? shouldCleansePlayers = null,
        ICallGateSubscriber<int>? forbiddenDirectionsCount = null,
        ICallGateSubscriber<Vector3, bool>? isPositionSafe = null,
        ICallGateSubscriber<Vector3, Vector3, bool>? isDashSafe = null,
        ICallGateSubscriber<float, bool, bool>? isFixedDashSafe = null,
        ICallGateSubscriber<Vector3, float, bool>? isBackdashSafe = null) =>
        new(plugin, movement, timeline, prediction, tankTimeline, tankPrediction, maxCastTime, forceCancelCast, forceCancelCastAi,
            specialModeType, specialModeIn, knockbackTimeline, knockbackPrediction, downtimeIn, downtimeEndIn, vulnerableIn, vulnerableEndIn,
            shouldCleansePlayers, forbiddenDirectionsCount, isPositionSafe, isDashSafe, isFixedDashSafe, isBackdashSafe);

    private sealed class IpcHarness : IDisposable
    {
        private IDalamudPluginInterface.ActivePluginsChangedDelegate? _activePluginsChanged;

        public IpcHarness(IExposedPlugin plugin, ICallGateSubscriber<bool> movement,
            ICallGateSubscriber<float> timeline, ICallGateSubscriber<float> prediction,
            ICallGateSubscriber<float>? tankTimeline, ICallGateSubscriber<float>? tankPrediction,
            ICallGateSubscriber<float>? maxCastTime,
            ICallGateSubscriber<bool>? forceCancelCast,
            ICallGateSubscriber<bool>? forceCancelCastAi,
            ICallGateSubscriber<int>? specialModeType,
            ICallGateSubscriber<float>? specialModeIn,
            ICallGateSubscriber<float>? knockbackTimeline,
            ICallGateSubscriber<float>? knockbackPrediction,
            ICallGateSubscriber<float>? downtimeIn,
            ICallGateSubscriber<float>? downtimeEndIn,
            ICallGateSubscriber<float>? vulnerableIn,
            ICallGateSubscriber<float>? vulnerableEndIn,
            ICallGateSubscriber<ulong>? shouldCleansePlayers,
            ICallGateSubscriber<int>? forbiddenDirectionsCount,
            ICallGateSubscriber<Vector3, bool>? isPositionSafe,
            ICallGateSubscriber<Vector3, Vector3, bool>? isDashSafe,
            ICallGateSubscriber<float, bool, bool>? isFixedDashSafe,
            ICallGateSubscriber<Vector3, float, bool>? isBackdashSafe)
        {
            var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) =>
            {
                switch (method.Name)
                {
                    case "get_InstalledPlugins":
                        InstalledPluginQueries++;
                        return new[] { plugin };
                    case "add_ActivePluginsChanged":
                        _activePluginsChanged += (IDalamudPluginInterface.ActivePluginsChangedDelegate)args![0]!;
                        return null;
                    case "remove_ActivePluginsChanged":
                        _activePluginsChanged -= (IDalamudPluginInterface.ActivePluginsChangedDelegate)args![0]!;
                        return null;
                    case "GetIpcSubscriber":
                        return args?[0] switch
                        {
                            "BossMod.Movement.IsMoving" => movement,
                            "BossMod.Timeline.NextRaidwideIn" => timeline,
                            "BossMod.Hints.NextRaidwideDamageIn" => prediction,
                            "BossMod.Timeline.NextTankbusterIn" => tankTimeline,
                            "BossMod.Hints.NextTankbusterDamageIn" => tankPrediction,
                            "BossMod.Hints.MaxCastTime" => maxCastTime,
                            "BossMod.Hints.ForceCancelCastMechanic" => forceCancelCast,
                            "BossMod.Hints.ForceCancelCastMechanicAI" => forceCancelCastAi,
                            "BossMod.Hints.SpecialModeType" => specialModeType,
                            "BossMod.Hints.SpecialModeIn" => specialModeIn,
                            "BossMod.Timeline.NextKnockbackIn" => knockbackTimeline,
                            "BossMod.Hints.NextKnockbackIn" => knockbackPrediction,
                            "BossMod.Timeline.NextDowntimeIn" => downtimeIn,
                            "BossMod.Timeline.NextDowntimeEndIn" => downtimeEndIn,
                            "BossMod.Timeline.NextVulnerableIn" => vulnerableIn,
                            "BossMod.Timeline.NextVulnerableEndIn" => vulnerableEndIn,
                            "BossMod.Hints.ShouldCleansePlayers" => shouldCleansePlayers,
                            "BossMod.Hints.ForbiddenDirectionsCount" => forbiddenDirectionsCount,
                            "BossMod.Hints.IsPositionSafe" => isPositionSafe,
                            "BossMod.Hints.IsDashSafe" => isDashSafe,
                            "BossMod.Hints.IsFixedDashSafe" => isFixedDashSafe,
                            "BossMod.Hints.IsBackdashSafe" => isBackdashSafe,
                            _ => throw new InvalidOperationException("Unexpected IPC.")
                        };
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });
            Ipc = new BossModRebornIpc(plugins);
        }

        public BossModRebornIpc Ipc { get; }
        public int InstalledPluginQueries { get; private set; }
        public bool HasSubscribers => _activePluginsChanged is not null;

        public void NotifyPluginsChanged() => _activePluginsChanged?.Invoke(null!);

        public void Dispose() => Ipc.Dispose();
    }

    private static ICallGateSubscriber<T> Gate<T>(Func<T> invoke) =>
        DispatchProxyStub.Create<ICallGateSubscriber<T>>((method, _) => method.Name switch
        {
            "get_HasFunction" => true,
            "InvokeFunc" => invoke(),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

    private static ICallGateSubscriber<TArg, T> Gate<TArg, T>(Func<TArg, T> invoke) =>
        DispatchProxyStub.Create<ICallGateSubscriber<TArg, T>>((method, args) => method.Name switch
        {
            "get_HasFunction" => true,
            "InvokeFunc" => invoke((TArg)args![0]!),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

    private static ICallGateSubscriber<TArg1, TArg2, T> Gate<TArg1, TArg2, T>(Func<TArg1, TArg2, T> invoke) =>
        DispatchProxyStub.Create<ICallGateSubscriber<TArg1, TArg2, T>>((method, args) => method.Name switch
        {
            "get_HasFunction" => true,
            "InvokeFunc" => invoke((TArg1)args![0]!, (TArg2)args[1]!),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
}
