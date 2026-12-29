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
    public void NotLoadedStateIsRecheckedWithoutPluginChangeEvent()
    {
        var loaded = false;
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => loaded,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        using var harness = CreateIpc(plugin, Gate(() => true), Gate(() => float.MaxValue), Gate(() => float.MaxValue));
        var ipc = harness.Ipc;
        var frame = DutyFrame();

        Assert.Equal(default, ipc.Read(frame));
        Assert.Equal(1, harness.InstalledPluginQueries);

        // 未加载结果只在短窗内缓存，同一窗口内不重复枚举插件列表。
        Assert.Equal(default, ipc.Read(frame with { Header = new(1_500, 1, 1) }));
        Assert.Equal(1, harness.InstalledPluginQueries);

        // 超过重查窗口后，即使没有 ActivePluginsChanged 事件也能发现晚加载的 BMR。
        loaded = true;
        Assert.True(ipc.Read(frame with { Header = new(2_100, 1, 1) }).HoldCasts);
        Assert.Equal(2, harness.InstalledPluginQueries);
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

        // 仅 Pyretic (1) 触发整体停手；Normal (0)、NoMovement (2)、Freezing (3) 与未知枚举值不触发整体停手。
        modeIn = 0.2f;
        foreach (var other in new[] { 0, 2, 4 })
        {
            modeType = other;
            Assert.False(ipc.Read(inCombat).SuppressActions);
        }
        modeType = 3;
        var freezingHints = ipc.Read(inCombat);
        Assert.False(freezingHints.SuppressActions);
        Assert.False(freezingHints.ForceCancelCast);
        Assert.Equal(0L, freezingHints.MaxCastTimeMs);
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

        // Freezing (3) 在阈值内暴露 Freezing 模式并仅禁止站桩读条（MaxCastTimeMs == 0），不触发整体停手。
        modeType = 3;
        modeIn = 0.5f;
        var freezing = ipc.Read(frame);
        Assert.False(freezing.SuppressActions);
        Assert.False(freezing.ForceCancelCast);
        Assert.Equal(0L, freezing.MaxCastTimeMs);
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

    [Fact]
    public void GenericDamageFallbackAndTankbusterPlayerMasksFeedHints()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var nextDamageIn = 2.0f;
        var nextDamageType = 3; // Shared -> Raidwide
        var predictedPlayers = 0b1010UL;
        var tbPlayers = 0UL;
        using var harness = CreateIpc(
            plugin,
            Gate(() => false),
            Gate(() => float.MaxValue),
            Gate(() => float.MaxValue),
            nextDamageIn: Gate(() => nextDamageIn),
            nextDamageType: Gate(() => nextDamageType),
            predictedDamagePlayers: Gate(() => predictedPlayers),
            nextTankbusterDamagePlayers: Gate(() => tbPlayers));
        var ipc = harness.Ipc;

        // Shared 通用预测兜底进入 RaidwideAtMs。
        var frame1 = DutyFrame() with { Header = new(2_000, 1, 1) };
        var hints1 = ipc.Read(frame1);
        Assert.Equal(4_000L, hints1.RaidwideAtMs);
        Assert.Null(hints1.TankBusterAtMs);
        Assert.Equal(0UL, hints1.TankBusterPlayersMask);

        // Tankbuster 通用预测兜底进入 TankBusterAtMs 并回退到 PredictedDamagePlayers。
        nextDamageType = 1;
        nextDamageIn = 3.5f;
        var frame2 = DutyFrame() with { Header = new(3_000, 1, 1) };
        var hints2 = ipc.Read(frame2);
        Assert.Null(hints2.RaidwideAtMs);
        Assert.Equal(6_500L, hints2.TankBusterAtMs);
        Assert.Equal(0b1010UL, hints2.TankBusterPlayersMask);

        // 有 NextTankbusterDamagePlayers 时优先使用该通道掩码。
        tbPlayers = 0b0001UL;
        var frame3 = DutyFrame() with { Header = new(3_200, 1, 1) };
        Assert.Equal(0b0001UL, ipc.Read(frame3).TankBusterPlayersMask);
    }

    [Fact]
    public void HasActiveModuleQueriesStatusSnapshotLazilyWithoutAllocatingInRead()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var hasModule = true;
        var moduleNameQueries = 0;
        var moduleTypeQueries = 0;
        using var harness = CreateIpc(
            plugin,
            Gate(() => false),
            Gate(() => 2.5f),
            Gate(() => float.MaxValue),
            vulnerableIn: Gate(() => 0.0f),
            vulnerableEndIn: Gate(() => 10.0f),
            hasActiveModule: Gate(() => hasModule),
            activeModuleName: Gate<string?>(() => { moduleNameQueries++; return "M8S Phase 1"; }),
            activeModuleType: Gate<string?>(() => { moduleTypeQueries++; return "BossMod.Dawntrail.Savage.M8S"; }));
        var ipc = harness.Ipc;

        var hints = ipc.Read(DutyFrame() with { Header = new(5_000, 1, 1) });
        Assert.True(hints.HasActiveModule);
        Assert.Equal(0, moduleNameQueries);
        Assert.Equal(0, moduleTypeQueries);

        var status = ipc.ReadStatusSnapshot(integrationEnabled: true, nowMs: 5_200);
        Assert.True(status.IntegrationEnabled);
        Assert.True(status.PluginLoaded);
        Assert.True(status.HasActiveModule);
        Assert.Equal("M8S Phase 1", status.ActiveModuleName);
        Assert.Equal("BossMod.Dawntrail.Savage.M8S", status.ActiveModuleType);
        Assert.Equal(2_300L, status.RaidwideInMs);
        Assert.Equal(10_000L, status.NextVulnerableEndInMs);
        Assert.Equal(1, moduleNameQueries);
        Assert.Equal(1, moduleTypeQueries);

        // 同一关卡内再次读取状态直接命中缓存。
        _ = ipc.ReadStatusSnapshot(integrationEnabled: true, nowMs: 5_300);
        Assert.Equal(1, moduleNameQueries);

        var disabledStatus = ipc.ReadStatusSnapshot(integrationEnabled: false, nowMs: 5_400);
        Assert.False(disabledStatus.IntegrationEnabled);
        Assert.False(disabledStatus.HasActiveModule);
        Assert.Null(disabledStatus.ActiveModuleName);
    }

    [Fact]
    public void UnsafePositionAndForbiddenDirectionsClampMaxCastAndBlockGazeDash()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var posSafe = false;
        var nextZoneIn = 1.25f;
        var forbiddenDirs = 0;
        var nextDirIn = float.MaxValue;
        using var harness = CreateIpc(
            plugin,
            Gate(() => false),
            Gate(() => float.MaxValue),
            Gate(() => float.MaxValue),
            forbiddenDirectionsCount: Gate(() => forbiddenDirs),
            isPositionSafe: Gate<Vector3, bool>(_ => posSafe),
            isDashSafe: Gate<Vector3, Vector3, bool>((_, _) => true),
            isBackdashSafe: Gate<Vector3, float, bool>((_, _) => true),
            forbiddenZonesNextActivation: Gate(() => nextZoneIn),
            forbiddenDirectionsNextActivation: Gate(() => nextDirIn));
        var ipc = harness.Ipc;

        var enemyPos = new Vector3(0f, 0f, 10f);
        var enemyEntity = new EntitySnapshot(
            55UL, 200u, CombatEntityCategory.Hostile, enemyPos, 2f, 0f,
            false, false, null, null, true, true, false, true, 100, 100, null, null, null);
        var frame = DutyFrame() with
        {
            Header = new(2_000, 1, 1),
            Player = default(PlayerSnapshot) with { PositionYalms = Vector3.Zero, JobId = JobId.RedMage },
            CurrentTarget = new(55UL),
            Entities = new ReadOnlyMemory<EntitySnapshot>([enemyEntity])
        };

        // 1. 脚下危险时，MaxCastTimeMs 按 ForbiddenZonesNextActivation - 0.5s 收紧为 750ms。
        var unsafeHints = ipc.Read(in frame);
        Assert.False(unsafeHints.WorldHints.IsPositionSafe);
        Assert.Equal(750L, unsafeHints.MaxCastTimeMs);
        Assert.False(unsafeHints.SuppressTargetFacingActions);

        // 2. 凝视在 0.6s 内爆发时，MaxCastTimeMs 压为 0ms，开启防面向目标停手，且突进/后跳均拦截。
        posSafe = true;
        forbiddenDirs = 1;
        nextDirIn = 0.6f;
        var gazeHints = ipc.Read(frame with { Header = new(2_100, 1, 1) });
        Assert.True(gazeHints.WorldHints.ForbiddenDirectionsActive);
        Assert.Equal(600L, gazeHints.ForbiddenDirectionsNextInMs);
        Assert.Equal(0L, gazeHints.MaxCastTimeMs);
        Assert.True(gazeHints.SuppressTargetFacingActions);
        Assert.False(gazeHints.WorldHints.IsDashSafe);
        Assert.False(gazeHints.WorldHints.IsBackdashSafe);

        var gazeFrame = frame with { WorldHints = gazeHints.WorldHints };
        var enemyTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(55UL);
        Assert.False(ipc.IsMovementActionSafe(in gazeFrame, 7506u, enemyTarget, enemyEntity, null));
        Assert.False(ipc.IsMovementActionSafe(in gazeFrame, 7515u, enemyTarget, enemyEntity, null));
    }

    [Fact]
    public void AllDeclaredIpcChannelsSubscribeWithExpectedSignatures()
    {
        var expectedChannels = new Dictionary<string, Type[]>(StringComparer.Ordinal)
        {
            ["BossModReborn.ApiVersion"] = [typeof((int, int))],
            ["BossModReborn.Movement.IsMoving"] = [typeof(bool)],
            ["BossModReborn.Timeline.NextRaidwideIn"] = [typeof(float)],
            ["BossModReborn.Hints.NextRaidwideDamageIn"] = [typeof(float)],
            ["BossModReborn.Timeline.NextTankbusterIn"] = [typeof(float)],
            ["BossModReborn.Hints.NextTankbusterDamageIn"] = [typeof(float)],
            ["BossModReborn.Hints.MaxCastTime"] = [typeof(float)],
            ["BossModReborn.Hints.ForceCancelCastMechanic"] = [typeof(bool)],
            ["BossModReborn.Hints.ForceCancelCastMechanicAI"] = [typeof(bool)],
            ["BossModReborn.Hints.SpecialModeType"] = [typeof(int)],
            ["BossModReborn.Hints.SpecialModeIn"] = [typeof(float)],
            ["BossModReborn.Timeline.NextKnockbackIn"] = [typeof(float)],
            ["BossModReborn.Hints.NextKnockbackIn"] = [typeof(float)],
            ["BossModReborn.Timeline.NextDowntimeIn"] = [typeof(float)],
            ["BossModReborn.Timeline.NextDowntimeEndIn"] = [typeof(float)],
            ["BossModReborn.Timeline.NextVulnerableIn"] = [typeof(float)],
            ["BossModReborn.Timeline.NextVulnerableEndIn"] = [typeof(float)],
            ["BossModReborn.Hints.ShouldCleansePlayers"] = [typeof(ulong)],
            ["BossModReborn.Hints.ForbiddenDirectionsCount"] = [typeof(int)],
            ["BossModReborn.Hints.IsPositionSafe"] = [typeof(Vector3), typeof(bool)],
            ["BossModReborn.Hints.IsDashSafe"] = [typeof(Vector3), typeof(Vector3), typeof(bool)],
            ["BossModReborn.Hints.IsFixedDashSafe"] = [typeof(float), typeof(bool), typeof(bool)],
            ["BossModReborn.Hints.IsBackdashSafe"] = [typeof(Vector3), typeof(float), typeof(bool)],
            ["BossModReborn.Hints.NextDamageIn"] = [typeof(float)],
            ["BossModReborn.Hints.NextDamageType"] = [typeof(int)],
            ["BossModReborn.Hints.PredictedDamagePlayers"] = [typeof(ulong)],
            ["BossModReborn.Hints.NextTankbusterDamagePlayers"] = [typeof(ulong)],
            ["BossModReborn.Hints.ForbiddenZonesNextActivation"] = [typeof(float)],
            ["BossModReborn.Hints.ForbiddenDirectionsNextActivation"] = [typeof(float)],
            ["BossModReborn.HasActiveModule"] = [typeof(bool)],
            ["BossModReborn.ActiveModuleName"] = [typeof(string)],
            ["BossModReborn.ActiveModuleType"] = [typeof(string)],
            ["BossModReborn.AI.IsEnabled"] = [typeof(bool)],
            ["BossModReborn.AI.IsMovementPaused"] = [typeof(bool)],
        };

        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var subscribed = new Dictionary<string, Type[]>(StringComparer.Ordinal);
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) =>
        {
            switch (method.Name)
            {
                case "get_InstalledPlugins":
                    return new[] { plugin };
                case "GetIpcSubscriber":
                    var channel = (string)args![0]!;
                    var typeArgs = method.GetGenericArguments();
                    subscribed[channel] = typeArgs;
                    return CreateChannelSubscriberStub(channel, typeArgs);
                default:
                    return DispatchProxyStub.Default(method.ReturnType);
            }
        });

        using var ipc = new BossModRebornIpc(plugins);
        var enemyEntity = new EntitySnapshot(
            55UL, 200u, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 10f), 2f, 0f,
            false, false, null, null, true, true, false, true, 100, 100, null, null, null);
        var frame = DutyFrame() with
        {
            Header = new(2_000, 1, 1),
            Player = default(PlayerSnapshot) with { PositionYalms = Vector3.Zero },
            CurrentTarget = new(55UL),
            Entities = new ReadOnlyMemory<EntitySnapshot>([enemyEntity])
        };

        var hints = ipc.Read(in frame);
        Assert.True(hints.HasActiveModule);
        var status = ipc.ReadStatusSnapshot(integrationEnabled: true, nowMs: 2_100);
        Assert.True(status.HasActiveModule);

        Assert.Equal(expectedChannels.Count, subscribed.Count);
        foreach (var (channel, expectedArgs) in expectedChannels)
        {
            Assert.True(subscribed.TryGetValue(channel, out var actualArgs), $"Missing IPC subscription for {channel}");
            Assert.Equal(expectedArgs, actualArgs);
        }
    }

    [Fact]
    public void PyreticSpecialModeForcesCancelCastEvenWhenMechanicChannelReturnsFalse()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var modeType = 1; // Pyretic
        var modeIn = 2.0f;
        using var harness = CreateIpc(
            plugin,
            Gate(() => false),
            Gate(() => float.MaxValue),
            Gate(() => float.MaxValue),
            forceCancelCast: Gate(() => false),
            forceCancelCastAi: Gate(() => false),
            specialModeType: Gate(() => modeType),
            specialModeIn: Gate(() => modeIn));
        var ipc = harness.Ipc;
        var frame = DutyFrame();

        Assert.False(ipc.Read(frame).ForceCancelCast);

        modeIn = 0.8f;
        var hints = ipc.Read(frame);
        Assert.True(hints.SuppressActions);
        Assert.True(hints.ForceCancelCast);

        // 非热病（如 Freezing）不强制本地置位 ForceCancelCast。
        modeType = 3;
        Assert.False(ipc.Read(frame).ForceCancelCast);
    }

    [Fact]
    public void BossModInternalNameVariantAndCaseInsensitiveDetectionWorks()
    {
        var internalName = "BossMod";
        var loaded = true;
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => internalName,
            "get_IsLoaded" => loaded,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        using var harness = CreateIpc(plugin, Gate(() => true), Gate(() => float.MaxValue), Gate(() => float.MaxValue));
        var ipc = harness.Ipc;
        var frame = DutyFrame();

        Assert.True(ipc.Read(frame).HoldCasts);

        internalName = "bossmodreborn";
        harness.NotifyPluginsChanged();
        Assert.True(ipc.Read(frame with { Header = new(1_100, 1, 1) }).HoldCasts);

        loaded = false;
        harness.NotifyPluginsChanged();
        Assert.Equal(default, ipc.Read(frame with { Header = new(1_200, 1, 1) }));
    }

    [Fact]
    public void ReflectionFallbackReadsForbiddenDirectionsAndTankbusterPlayersWhenCustomIpcMissing()
    {
        var now = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        var fakeWs = new FakeWorldState { CurrentTime = now };
        var fakeHints = new FakeAIHints();
        fakeHints.ForbiddenDirections.Add((0f, 0.78f, now.AddSeconds(0.55)));
        fakeHints.PredictedDamage.Add(new FakeDamagePrediction(new FakeBitMask(0b11111111UL), now.AddSeconds(0.4), FakePredictedDamageType.Raidwide));
        fakeHints.PredictedDamage.Add(new FakeDamagePrediction(new FakeBitMask(0b00000100UL), now.AddSeconds(1.2), FakePredictedDamageType.Tankbuster));
        FakeActionManagerEx.Instance = new FakeActionManagerEx(fakeHints, fakeWs);

        try
        {
            var fallback = new BossModRebornReflectionFallback(
                assemblyProvider: () => [typeof(FakeActionManagerEx).Assembly],
                actionManagerExTypeName: typeof(FakeActionManagerEx).FullName!,
                filterByBossModAssemblyName: false);

            var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
            {
                "get_InternalName" => "BossModReborn",
                "get_IsLoaded" => true,
                _ => DispatchProxyStub.Default(method.ReturnType)
            });

            IDalamudPluginInterface.ActivePluginsChangedDelegate? pluginsChanged = null;
            var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) =>
            {
                switch (method.Name)
                {
                    case "get_InstalledPlugins":
                        return new[] { plugin };
                    case "add_ActivePluginsChanged":
                        pluginsChanged += (IDalamudPluginInterface.ActivePluginsChangedDelegate)args![0]!;
                        return null;
                    case "remove_ActivePluginsChanged":
                        pluginsChanged -= (IDalamudPluginInterface.ActivePluginsChangedDelegate)args![0]!;
                        return null;
                    case "GetIpcSubscriber":
                        var channel = (string)args![0]!;
                        return channel switch
                        {
                            "BossMod.Hints.ForbiddenDirectionsCount" => Gate(() => 1),
                            "BossMod.Hints.ForbiddenDirectionsNextActivation" => MissingGate<float>(),
                            "BossMod.Timeline.NextTankbusterIn" => Gate(() => 1.2f),
                            "BossMod.Hints.NextTankbusterDamagePlayers" => MissingGate<ulong>(),
                            "BossMod.Hints.NextDamageType" => Gate(() => 2), // Raidwide 首条，防止走 PredictedDamagePlayers 兜底
                            "BossMod.Hints.NextDamageIn" => Gate(() => 0.4f),
                            "BossMod.Hints.IsDashSafe" => Gate<Vector3, Vector3, bool>((_, _) => true),
                            "BossMod.Hints.IsBackdashSafe" => Gate<Vector3, float, bool>((_, _) => true),
                            _ => CreateMissingSubscriberStub(method.GetGenericArguments())
                        };
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });

            using var ipc = new BossModRebornIpc(plugins, fallback);
            var enemyEntity = new EntitySnapshot(
                55UL, 200u, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 10f), 2f, 0f,
                false, false, null, null, true, true, false, true, 100, 100, null, null, null);
            var frame = DutyFrame() with
            {
                Header = new(2_000, 1, 1),
                Player = default(PlayerSnapshot) with { PositionYalms = Vector3.Zero, JobId = JobId.RedMage },
                CurrentTarget = new(55UL),
                Entities = new ReadOnlyMemory<EntitySnapshot>([enemyEntity])
            };

            var hints = ipc.Read(in frame);
            Assert.True(hints.WorldHints.ForbiddenDirectionsActive);
            Assert.InRange(hints.ForbiddenDirectionsNextInMs!.Value, 540L, 560L);
            Assert.Equal(0L, hints.MaxCastTimeMs);
            Assert.True(hints.SuppressTargetFacingActions);
            Assert.False(hints.WorldHints.IsDashSafe);
            Assert.False(hints.WorldHints.IsBackdashSafe);
            Assert.Equal(0b00000100UL, hints.TankBusterPlayersMask);

            // 插件变化后重置反射缓存，后续更新的新数据仍能正确读出。
            fakeHints.PredictedDamage.Clear();
            fakeHints.PredictedDamage.Add(new FakeDamagePrediction(new FakeBitMask(0b00010000UL), now.AddSeconds(1.0), FakePredictedDamageType.Tankbuster));
            pluginsChanged?.Invoke(null!);
            var reloaded = ipc.Read(frame with { Header = new(2_200, 1, 1) });
            Assert.Equal(0b00010000UL, reloaded.TankBusterPlayersMask);
        }
        finally
        {
            FakeActionManagerEx.Instance = null;
        }
    }

    [Fact]
    public void OriginalBmrCompatibilityAppliesAndClearsTemporaryConfigOverrides()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var customChannelsPresent = false;
        var setCalls = new List<(string Owner, string Path, string Value)>();
        var clearCalls = new List<string>();
        IDalamudPluginInterface.ActivePluginsChangedDelegate? pluginsChanged = null;

        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) =>
        {
            switch (method.Name)
            {
                case "get_InstalledPlugins":
                    return new[] { plugin };
                case "add_ActivePluginsChanged":
                    pluginsChanged += (IDalamudPluginInterface.ActivePluginsChangedDelegate)args![0]!;
                    return null;
                case "remove_ActivePluginsChanged":
                    pluginsChanged -= (IDalamudPluginInterface.ActivePluginsChangedDelegate)args![0]!;
                    return null;
                case "GetIpcSubscriber":
                    return (string)args![0]! switch
                    {
                        "BossMod.Hints.ForbiddenDirectionsNextActivation" => DispatchProxyStub.Create<ICallGateSubscriber<float>>(
                            (m, _) => m.Name == "get_HasFunction" ? customChannelsPresent : DispatchProxyStub.Default(m.ReturnType)),
                        "BossMod.Hints.NextKnockbackIn" => DispatchProxyStub.Create<ICallGateSubscriber<float>>(
                            (m, _) => m.Name == "get_HasFunction" ? customChannelsPresent : DispatchProxyStub.Default(m.ReturnType)),
                        "BossMod.Config.SetTemporary" => DispatchProxyStub.Create<ICallGateSubscriber<string, string, string, bool>>((m, a) =>
                        {
                            if (m.Name == "get_HasFunction")
                                return true;
                            if (m.Name == "InvokeFunc")
                            {
                                setCalls.Add(((string)a![0]!, (string)a[1]!, (string)a[2]!));
                                return true;
                            }
                            return DispatchProxyStub.Default(m.ReturnType);
                        }),
                        "BossMod.Config.ClearTemporary" => DispatchProxyStub.Create<ICallGateSubscriber<string, int>>((m, a) =>
                        {
                            if (m.Name == "get_HasFunction")
                                return true;
                            if (m.Name == "InvokeFunc")
                            {
                                clearCalls.Add((string)a![0]!);
                                return 2;
                            }
                            return DispatchProxyStub.Default(m.ReturnType);
                        }),
                        _ => throw new InvalidOperationException($"Unexpected IPC channel {args[0]}")
                    };
                default:
                    return DispatchProxyStub.Default(method.ReturnType);
            }
        });

        using var ipc = new BossModRebornIpc(plugins);

        // 原版 BMR（无定制通道）：写入两条临时让权配置，节流窗口内不重复写入。
        ipc.SyncOriginalBmrCompatibility(loopActive: true, integrationEnabled: true, nowMs: 1_000);
        ipc.SyncOriginalBmrCompatibility(loopActive: true, integrationEnabled: true, nowMs: 1_200);
        Assert.Equal(
        [
            ("AEAssist4.Compatibility", "actions.tweaks.SmartTargeting", "false"),
            ("AEAssist4.Compatibility", "actions.tweaks.PreventMovingWhileCasting", "false"),
        ], setCalls);

        // 停手时自动清理。
        ipc.SyncOriginalBmrCompatibility(loopActive: false, integrationEnabled: true, nowMs: 1_300);
        Assert.Equal(["AEAssist4.Compatibility"], clearCalls);

        // 再次开启后遇插件变化也应清理。
        ipc.SyncOriginalBmrCompatibility(loopActive: true, integrationEnabled: true, nowMs: 2_000);
        pluginsChanged?.Invoke(null!);
        Assert.Equal(["AEAssist4.Compatibility", "AEAssist4.Compatibility"], clearCalls);

        // 定制版 BMR（有定制通道）：不应写入临时覆盖。
        setCalls.Clear();
        customChannelsPresent = true;
        ipc.SyncOriginalBmrCompatibility(loopActive: true, integrationEnabled: true, nowMs: 3_000);
        Assert.Empty(setCalls);
    }

    [Fact]
    public void ReflectionFallbackSelectsEarliestUnsortedForbiddenDirectionAndClearsThrowingDelegate()
    {
        var now = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        var fakeWs = new FakeWorldState { CurrentTime = now };
        var fakeHints = new FakeAIHints();
        // 乱序列表：最早一条在索引 1（0.35s），而非索引 0（2.5s）。
        fakeHints.ForbiddenDirections.Add((0f, 0.78f, now.AddSeconds(2.50)));
        fakeHints.ForbiddenDirections.Add((1f, 0.78f, now.AddSeconds(0.35)));
        fakeHints.ForbiddenDirections.Add((2f, 0.78f, now.AddSeconds(1.20)));
        FakeActionManagerEx.Instance = new FakeActionManagerEx(fakeHints, fakeWs);

        try
        {
            var fallback = new BossModRebornReflectionFallback(
                assemblyProvider: () => [typeof(FakeActionManagerEx).Assembly],
                actionManagerExTypeName: typeof(FakeActionManagerEx).FullName!,
                filterByBossModAssemblyName: false);

            var sec = fallback.TryReadForbiddenDirectionsNextActivation(1_000L);
            Assert.NotNull(sec);
            Assert.InRange(sec!.Value, 0.34f, 0.36f);

            // 验证运行期异常后清空委托不再重复触发（须有至少一条禁区才不会在 Count == 0 处早退）。
            FakeThrowingActionManagerEx.ResetCount();
            var throwingHints = new FakeAIHints();
            throwingHints.ForbiddenDirections.Add((0f, 0.78f, now.AddSeconds(0.50)));
            FakeThrowingActionManagerEx.Instance = new FakeThrowingActionManagerEx(throwingHints, new ThrowingWorldState());
            var throwingFallback = new BossModRebornReflectionFallback(
                assemblyProvider: () => [typeof(FakeThrowingActionManagerEx).Assembly],
                actionManagerExTypeName: typeof(FakeThrowingActionManagerEx).FullName!,
                filterByBossModAssemblyName: false);

            Assert.Null(throwingFallback.TryReadForbiddenDirectionsNextActivation(1_000L));
            Assert.Null(throwingFallback.TryReadForbiddenDirectionsNextActivation(2_000L));
            Assert.Equal(1, FakeThrowingActionManagerEx.ReadAttempts);
        }
        finally
        {
            FakeActionManagerEx.Instance = null;
            FakeThrowingActionManagerEx.Instance = null;
        }
    }

    [Fact]
    public void ReflectionFallbackRetriesAfterThrottleWhenAssemblyInitiallyMissing()
    {
        var ready = false;
        var calls = 0;
        var now = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        var fakeWs = new FakeWorldState { CurrentTime = now };
        var fakeHints = new FakeAIHints();
        fakeHints.ForbiddenDirections.Add((0f, 0.78f, now.AddSeconds(0.80)));
        FakeActionManagerEx.Instance = new FakeActionManagerEx(fakeHints, fakeWs);

        try
        {
            var fallback = new BossModRebornReflectionFallback(
                assemblyProvider: () =>
                {
                    calls++;
                    return ready ? [typeof(FakeActionManagerEx).Assembly] : [];
                },
                actionManagerExTypeName: typeof(FakeActionManagerEx).FullName!,
                filterByBossModAssemblyName: false);

            // 初次未找到，节流期内不重复扫程序集。
            Assert.Null(fallback.TryReadForbiddenDirectionsNextActivation(1_000L));
            Assert.Equal(1, calls);
            Assert.Null(fallback.TryReadForbiddenDirectionsNextActivation(1_500L));
            Assert.Equal(1, calls);

            // 超过节流窗口后重试成功绑定。
            ready = true;
            var sec = fallback.TryReadForbiddenDirectionsNextActivation(3_100L);
            Assert.NotNull(sec);
            Assert.InRange(sec!.Value, 0.79f, 0.81f);
            Assert.Equal(2, calls);
        }
        finally
        {
            FakeActionManagerEx.Instance = null;
        }
    }

    private sealed class ThrowingWorldState
    {
        public DateTime CurrentTime => FakeThrowingActionManagerEx.ReadCurrentTimeAndThrow();
    }

    private sealed class FakeThrowingActionManagerEx(FakeAIHints hints, ThrowingWorldState ws)
    {
        public static FakeThrowingActionManagerEx? Instance;
        public static int ReadAttempts { get; private set; }
        private readonly FakeAIHints _hints = hints;
        private readonly ThrowingWorldState _ws = ws;

        public static void ResetCount() => ReadAttempts = 0;

        public static DateTime ReadCurrentTimeAndThrow()
        {
            ReadAttempts++;
            throw new InvalidOperationException("Simulated signature drift.");
        }
    }

    [Fact]
    public void ReadStatusSnapshotReadsAiStateFromIpcAndCachesWithinPollWindow()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var aiEnabled = "true";
        var forbidMovement = "false";
        var preset = "Movement Only";
        var configQueries = 0;
        var presetQueries = 0;

        using var harness = CreateIpc(
            plugin,
            Gate(() => false),
            Gate(() => float.MaxValue),
            Gate(() => float.MaxValue),
            activePreset: Gate<string?>(() => { presetQueries++; return preset; }),
            getConfig: Gate<string, string?>(path =>
            {
                configQueries++;
                return path switch
                {
                    "ai.Enabled" => aiEnabled,
                    "ai.ForbidMovement" => forbidMovement,
                    _ => null,
                };
            }));

        var first = harness.Ipc.ReadStatusSnapshot(integrationEnabled: true, nowMs: 1_000);
        Assert.True(first.AiEnabled);
        Assert.False(first.AiMovementPaused);
        Assert.Equal("Movement Only", first.ActivePresetName);
        Assert.Equal(2, configQueries);
        Assert.Equal(1, presetQueries);

        // 500ms 轮询窗内直接命中缓存。
        aiEnabled = "false";
        forbidMovement = "true";
        preset = "";
        var cached = harness.Ipc.ReadStatusSnapshot(integrationEnabled: true, nowMs: 1_400);
        Assert.True(cached.AiEnabled);
        Assert.False(cached.AiMovementPaused);
        Assert.Equal("Movement Only", cached.ActivePresetName);
        Assert.Equal(2, configQueries);
        Assert.Equal(1, presetQueries);

        // 超过轮询窗口后刷新最新状态。
        var refreshed = harness.Ipc.ReadStatusSnapshot(integrationEnabled: true, nowMs: 1_500);
        Assert.False(refreshed.AiEnabled);
        Assert.True(refreshed.AiMovementPaused);
        Assert.Null(refreshed.ActivePresetName);
        Assert.Equal(4, configQueries);
        Assert.Equal(2, presetQueries);

        // 关闭联动时应清空 AI 状态字段。
        var disabled = harness.Ipc.ReadStatusSnapshot(integrationEnabled: false, nowMs: 2_000);
        Assert.Null(disabled.AiEnabled);
        Assert.Null(disabled.AiMovementPaused);
        Assert.Null(disabled.ActivePresetName);
    }

    [Fact]
    public void ReadStatusSnapshotFallsBackToReflectionForAiManagerAndLegacyAiConfig()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        IDalamudPluginInterface.ActivePluginsChangedDelegate? pluginsChanged = null;
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
        {
            "get_InstalledPlugins" => new[] { plugin },
            "add_ActivePluginsChanged" => AddDelegate(ref pluginsChanged, args![0]!),
            "remove_ActivePluginsChanged" => RemoveDelegate(ref pluginsChanged, args![0]!),
            "GetIpcSubscriber" => (string)args![0]! switch
            {
                "BossMod.Config.Get" => Gate<string, string?>(_ => null),
                "BossMod.Presets.GetActive" => Gate<string?>(() => "Movement Only"),
                _ => MissingGate<string?>(),
            },
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        try
        {
            // 官方 BMR 形态：AIManager.Instance.Beh != null 表示 AI 已开启，且支持异步延迟初始化与实例重置后自动重绑。
            FakeAiManager.Instance = null;
            var managerFallback = new BossModRebornReflectionFallback(
                assemblyProvider: () => [typeof(FakeAiManager).Assembly],
                actionManagerExTypeName: "NonExistent.ActionManagerEx",
                filterByBossModAssemblyName: false,
                aiManagerTypeName: typeof(FakeAiManager).FullName!,
                serviceTypeName: "NonExistent.Service",
                aiConfigTypeName: "NonExistent.AIConfig");

            using (var ipc = new BossModRebornIpc(plugins, managerFallback))
            {
                // 异步构造尚未完成时首次返回 null，但不能永久锁死缓存。
                Assert.Null(ipc.ReadStatusSnapshot(true, 1_000).AiEnabled);

                FakeAiManager.Instance = new FakeAiManager { Beh = null };
                Assert.False(ipc.ReadStatusSnapshot(true, 1_600).AiEnabled);

                FakeAiManager.Instance.Beh = new FakeAiBehaviour();
                Assert.True(ipc.ReadStatusSnapshot(true, 2_200).AiEnabled);

                // 热重载期间旧实例置 null，新实例就绪后无需依赖插件变化事件即可自动恢复读取。
                FakeAiManager.Instance = null;
                Assert.Null(ipc.ReadStatusSnapshot(true, 2_800).AiEnabled);

                FakeAiManager.Instance = new FakeAiManager { Beh = new FakeAiBehaviour() };
                Assert.True(ipc.ReadStatusSnapshot(true, 3_400).AiEnabled);

                FakeAiManager.Instance.Beh = null;
                pluginsChanged?.Invoke(null!);
                Assert.False(ipc.ReadStatusSnapshot(true, 3_500).AiEnabled);
            }

            // 原版 vbm 形态：Service.Config.Get<AIConfig>().Enabled。
            var legacyConfig = new FakeAiConfig { Enabled = false };
            FakeBossModService.Config = new FakeConfigRoot(legacyConfig);
            var legacyFallback = new BossModRebornReflectionFallback(
                assemblyProvider: () => [typeof(FakeBossModService).Assembly],
                actionManagerExTypeName: "NonExistent.ActionManagerEx",
                filterByBossModAssemblyName: false,
                aiManagerTypeName: "NonExistent.AIManager",
                serviceTypeName: typeof(FakeBossModService).FullName!,
                aiConfigTypeName: typeof(FakeAiConfig).FullName!);

            using (var legacyIpc = new BossModRebornIpc(plugins, legacyFallback))
            {
                Assert.False(legacyIpc.ReadStatusSnapshot(true, 1_000).AiEnabled);

                legacyConfig.Enabled = true;
                Assert.True(legacyIpc.ReadStatusSnapshot(true, 1_600).AiEnabled);
            }
        }
        finally
        {
            FakeAiManager.Instance = null;
            FakeBossModService.Config = null;
        }

        static object? AddDelegate(ref IDalamudPluginInterface.ActivePluginsChangedDelegate? target, object handler)
        {
            target += (IDalamudPluginInterface.ActivePluginsChangedDelegate)handler;
            return null;
        }

        static object? RemoveDelegate(ref IDalamudPluginInterface.ActivePluginsChangedDelegate? target, object handler)
        {
            target -= (IDalamudPluginInterface.ActivePluginsChangedDelegate)handler;
            return null;
        }
    }

    private sealed class FakeAiBehaviour;

    private sealed class FakeAiManager
    {
        public static FakeAiManager? Instance;
        public FakeAiBehaviour? Beh;
    }

    private sealed class FakeAiConfig
    {
        public bool Enabled;
    }

    private sealed class FakeConfigRoot(object aiConfig)
    {
        private readonly object _aiConfig = aiConfig;

        public T Get<T>() => (T)_aiConfig;
    }

    private sealed class FakeBossModService
    {
        public static FakeConfigRoot? Config;
    }

    private static ICallGateSubscriber<T> MissingGate<T>() =>
        DispatchProxyStub.Create<ICallGateSubscriber<T>>((method, _) => method.Name switch
        {
            "get_HasFunction" => false,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

    private static ICallGateSubscriber<TArg, T> MissingGate<TArg, T>() =>
        DispatchProxyStub.Create<ICallGateSubscriber<TArg, T>>((method, _) => method.Name switch
        {
            "get_HasFunction" => false,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

    private static ICallGateSubscriber<TArg1, TArg2, T> MissingGate<TArg1, TArg2, T>() =>
        DispatchProxyStub.Create<ICallGateSubscriber<TArg1, TArg2, T>>((method, _) => method.Name switch
        {
            "get_HasFunction" => false,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

    private static object CreateMissingSubscriberStub(Type[] typeArgs) =>
        typeArgs.Length switch
        {
            1 => typeof(BossModRebornIpcTests)
                .GetMethod(nameof(MissingGate), 1, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, null, Type.EmptyTypes, null)!
                .MakeGenericMethod(typeArgs)
                .Invoke(null, null)!,
            2 => typeof(BossModRebornIpcTests)
                .GetMethod(nameof(MissingGate), 2, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, null, Type.EmptyTypes, null)!
                .MakeGenericMethod(typeArgs)
                .Invoke(null, null)!,
            3 => typeof(BossModRebornIpcTests)
                .GetMethod(nameof(MissingGate), 3, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, null, Type.EmptyTypes, null)!
                .MakeGenericMethod(typeArgs)
                .Invoke(null, null)!,
            _ => throw new InvalidOperationException($"Unexpected GetIpcSubscriber arity {typeArgs.Length}")
        };

    private enum FakePredictedDamageType
    {
        None = 0,
        Tankbuster = 1,
        Raidwide = 2,
    }

    private readonly struct FakeBitMask(ulong raw)
    {
        public readonly ulong Raw = raw;
    }

    private readonly struct FakeDamagePrediction(FakeBitMask players, DateTime activation, FakePredictedDamageType type)
    {
        public readonly FakeBitMask Players = players;
        public readonly DateTime Activation = activation;
        public readonly FakePredictedDamageType Type = type;
    }

    private sealed class FakeActor(ulong instanceId)
    {
        public readonly ulong InstanceID = instanceId;
    }

    private sealed class FakePartyState
    {
        public FakeActor?[] _actors = new FakeActor?[8];
    }

    private sealed class FakeWorldState
    {
        public DateTime CurrentTime { get; set; }
        public FakePartyState Party { get; } = new();
    }

    private sealed class FakeAIHints
    {
        public readonly List<(float Center, float HalfWidth, DateTime Activation)> ForbiddenDirections = [];
        public readonly List<FakeDamagePrediction> PredictedDamage = [];
    }

    private sealed class FakeActionManagerEx(FakeAIHints hints, FakeWorldState ws)
    {
        public static FakeActionManagerEx? Instance;
        private readonly FakeAIHints _hints = hints;
        private readonly FakeWorldState _ws = ws;
    }

    private static object CreateChannelSubscriberStub(string channel, Type[] typeArgs)
    {
        var suffix = channel.StartsWith("BossModReborn.", StringComparison.Ordinal)
            ? channel["BossModReborn.".Length..]
            : channel.StartsWith("BossMod.", StringComparison.Ordinal)
                ? channel["BossMod.".Length..]
                : channel;
        object ReturnForInvoke() => suffix switch
        {
            "Hints.ForceCancelCastMechanic" => false,
            "Hints.IsPositionSafe" => false,
            "Hints.ForbiddenDirectionsCount" => 1,
            "Hints.ForbiddenDirectionsNextActivation" => 5.0f,
            "Timeline.NextTankbusterIn" => 1.0f,
            "Hints.NextTankbusterDamagePlayers" => 0UL,
            "Hints.NextDamageType" => 1,
            "Hints.NextDamageIn" => 1.0f,
            "HasActiveModule" => true,
            "ActiveModuleName" => "TestModule",
            "ActiveModuleType" => "BossMod.TestModule",
            "Presets.GetActive" => "Movement Only",
            "Config.Get" => "false",
            "AI.IsEnabled" => true,
            "AI.IsMovementPaused" => false,
            _ => DispatchProxyStub.Default(typeArgs[^1])!
        };

        Func<object> getValue = ReturnForInvoke;

        return typeArgs.Length switch
        {
            1 => typeof(BossModRebornIpcTests)
                .GetMethod(nameof(CreateStub1), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .MakeGenericMethod(typeArgs)
                .Invoke(null, [getValue])!,
            2 => typeof(BossModRebornIpcTests)
                .GetMethod(nameof(CreateStub2), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .MakeGenericMethod(typeArgs)
                .Invoke(null, [getValue])!,
            3 => typeof(BossModRebornIpcTests)
                .GetMethod(nameof(CreateStub3), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .MakeGenericMethod(typeArgs)
                .Invoke(null, [getValue])!,
            _ => throw new InvalidOperationException($"Unexpected GetIpcSubscriber arity {typeArgs.Length} for {channel}")
        };
    }

    private static ICallGateSubscriber<T> CreateStub1<T>(Func<object> getValue) =>
        Gate(() => (T)getValue());

    private static ICallGateSubscriber<TArg, T> CreateStub2<TArg, T>(Func<object> getValue) =>
        Gate<TArg, T>(_ => (T)getValue());

    private static ICallGateSubscriber<TArg1, TArg2, T> CreateStub3<TArg1, TArg2, T>(Func<object> getValue) =>
        Gate<TArg1, TArg2, T>((_, _) => (T)getValue());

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
        ICallGateSubscriber<Vector3, float, bool>? isBackdashSafe = null,
        ICallGateSubscriber<float>? nextDamageIn = null,
        ICallGateSubscriber<int>? nextDamageType = null,
        ICallGateSubscriber<ulong>? predictedDamagePlayers = null,
        ICallGateSubscriber<ulong>? nextTankbusterDamagePlayers = null,
        ICallGateSubscriber<float>? forbiddenZonesNextActivation = null,
        ICallGateSubscriber<float>? forbiddenDirectionsNextActivation = null,
        ICallGateSubscriber<bool>? hasActiveModule = null,
        ICallGateSubscriber<string?>? activeModuleName = null,
        ICallGateSubscriber<string?>? activeModuleType = null,
        ICallGateSubscriber<string?>? activePreset = null,
        ICallGateSubscriber<string?>? aiPreset = null,
        ICallGateSubscriber<string, string?>? getConfig = null) =>
        new(plugin, movement, timeline, prediction, tankTimeline, tankPrediction, maxCastTime, forceCancelCast, forceCancelCastAi,
            specialModeType, specialModeIn, knockbackTimeline, knockbackPrediction, downtimeIn, downtimeEndIn, vulnerableIn, vulnerableEndIn,
            shouldCleansePlayers, forbiddenDirectionsCount, isPositionSafe, isDashSafe, isFixedDashSafe, isBackdashSafe,
            nextDamageIn, nextDamageType, predictedDamagePlayers, nextTankbusterDamagePlayers, forbiddenZonesNextActivation,
            forbiddenDirectionsNextActivation, hasActiveModule, activeModuleName, activeModuleType, activePreset, aiPreset, getConfig);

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
            ICallGateSubscriber<Vector3, float, bool>? isBackdashSafe,
            ICallGateSubscriber<float>? nextDamageIn,
            ICallGateSubscriber<int>? nextDamageType,
            ICallGateSubscriber<ulong>? predictedDamagePlayers,
            ICallGateSubscriber<ulong>? nextTankbusterDamagePlayers,
            ICallGateSubscriber<float>? forbiddenZonesNextActivation,
            ICallGateSubscriber<float>? forbiddenDirectionsNextActivation,
            ICallGateSubscriber<bool>? hasActiveModule,
            ICallGateSubscriber<string?>? activeModuleName,
            ICallGateSubscriber<string?>? activeModuleType,
            ICallGateSubscriber<string?>? activePreset,
            ICallGateSubscriber<string?>? aiPreset,
            ICallGateSubscriber<string, string?>? getConfig)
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
                            "BossMod.Hints.NextDamageIn" => nextDamageIn,
                            "BossMod.Hints.NextDamageType" => nextDamageType,
                            "BossMod.Hints.PredictedDamagePlayers" => predictedDamagePlayers,
                            "BossMod.Hints.NextTankbusterDamagePlayers" => nextTankbusterDamagePlayers,
                            "BossMod.Hints.ForbiddenZonesNextActivation" => forbiddenZonesNextActivation,
                            "BossMod.Hints.ForbiddenDirectionsNextActivation" => forbiddenDirectionsNextActivation,
                            "BossMod.HasActiveModule" => hasActiveModule,
                            "BossMod.ActiveModuleName" => activeModuleName,
                            "BossMod.ActiveModuleType" => activeModuleType,
                            "BossMod.Presets.GetActive" => activePreset,
                            "BossMod.AI.GetPreset" => aiPreset,
                            "BossMod.Config.Get" => getConfig,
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

    [Fact]
    public void ReadsRebornPrefixEndpointsIncludingCustomHintsAndNativeAiStatus()
    {
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
        {
            "get_InstalledPlugins" => new[] { plugin },
            "GetIpcSubscriber" => (string)args![0]! switch
            {
                "BossModReborn.ApiVersion" => Gate(() => (1, 0)),
                "BossModReborn.Movement.IsMoving" => Gate(() => true),
                "BossModReborn.Hints.ForceCancelCastMechanic" => Gate(() => false),
                "BossModReborn.Hints.ForceCancelCastMechanicAI" => Gate(() => false),
                "BossModReborn.Hints.SpecialModeType" => Gate(() => 0),
                "BossModReborn.Hints.SpecialModeIn" => Gate(() => float.MaxValue),
                "BossModReborn.Hints.MaxCastTime" => Gate(() => 1.5f),
                "BossModReborn.Timeline.NextDowntimeIn" => Gate(() => 12f),
                "BossModReborn.Timeline.NextDowntimeEndIn" => Gate(() => float.MaxValue),
                "BossModReborn.Timeline.NextVulnerableIn" => Gate(() => float.MaxValue),
                "BossModReborn.Timeline.NextVulnerableEndIn" => Gate(() => float.MaxValue),
                "BossModReborn.HasActiveModule" => Gate(() => true),
                "BossModReborn.ActiveModuleName" => Gate<string?>(() => "M8S"),
                "BossModReborn.ActiveModuleType" => Gate<string?>(() => "BossMod.Dawntrail.Savage.M08S"),
                "BossModReborn.Hints.ShouldCleansePlayers" => Gate(() => 0UL),
                "BossModReborn.Hints.ForbiddenDirectionsCount" => Gate(() => 1),
                "BossModReborn.Hints.ForbiddenDirectionsNextActivation" => Gate(() => 1.2f),
                "BossModReborn.Timeline.NextRaidwideIn" => Gate(() => float.MaxValue),
                "BossModReborn.Timeline.NextTankbusterIn" => Gate(() => 2.0f),
                "BossModReborn.Timeline.NextKnockbackIn" => Gate(() => float.MaxValue),
                "BossModReborn.Hints.NextDamageIn" => Gate(() => float.MaxValue),
                "BossModReborn.Hints.NextDamageType" => Gate(() => 0),
                "BossModReborn.Hints.NextRaidwideDamageIn" => Gate(() => float.MaxValue),
                "BossModReborn.Hints.NextTankbusterDamageIn" => Gate(() => 2.0f),
                "BossModReborn.Hints.NextKnockbackIn" => Gate(() => 1.8f),
                "BossModReborn.Hints.NextTankbusterDamagePlayers" => Gate(() => 0b101UL),
                "BossModReborn.AI.IsEnabled" => Gate(() => true),
                "BossModReborn.AI.IsMovementPaused" => Gate(() => false),
                _ => throw new InvalidOperationException($"Unexpected IPC channel: {args[0]}"),
            },
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        using var ipc = new BossModRebornIpc(plugins);
        var hints = ipc.Read(DutyFrame());
        Assert.True(hints.HoldCasts);
        Assert.Equal(450L, hints.MaxCastTimeMs); // 受凝视 1.2s - 0.75s = 0.45s 约束。
        Assert.Equal(1_200L, hints.ForbiddenDirectionsNextInMs);
        Assert.Equal(3_000L, hints.TankBusterAtMs);
        Assert.Equal(2_800L, hints.KnockbackAtMs);
        Assert.Equal(0b101UL, hints.TankBusterPlayersMask);
        Assert.True(hints.HasActiveModule);
        Assert.Equal(12_000L, hints.WorldHints.NextDowntimeInMs);

        var status = ipc.ReadStatusSnapshot(integrationEnabled: true, nowMs: 1_000);
        Assert.True(status.AiEnabled);
        Assert.False(status.AiMovementPaused);
        Assert.True(status.UsesConfigPositionalBridge);
        Assert.Null(status.ActivePresetName);
        Assert.Equal("M8S", status.ActiveModuleName);
        Assert.Equal("BossMod.Dawntrail.Savage.M08S", status.ActiveModuleType);
    }

    [Fact]
    public void RemapPartyMaskAlignsBmrPlayerSlotZeroWhenLocalPlayerIsNotSlotOne()
    {
        var party = new PartyMemberSnapshot[]
        {
            new(1, 101UL, JobId.Pictomancer, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.MagicDps, IsTargetable = true },
            new(2, 202UL, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.Tank, IsTargetable = true },
            new(3, 303UL, JobId.Monk, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.MeleeDps, IsTargetable = true },
            new(4, 404UL, JobId.Scholar, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.Healer, IsTargetable = true }
        };
        var frame = DutyFrame() with
        {
            Header = new(2_000, 1, 1),
            Player = default(PlayerSnapshot) with { ObjectId = 202UL, JobId = JobId.Warrior, Role = JobRole.Tank, IsDead = false },
            Party = party
        };

        var tbMask = 0b0001UL;
        var cleanseMask = 0b0001UL;
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        using var harness = CreateIpc(
            plugin,
            Gate(() => false),
            Gate(() => float.MaxValue),
            Gate(() => float.MaxValue),
            shouldCleansePlayers: Gate(() => cleanseMask),
            tankPrediction: Gate(() => 2.0f),
            nextTankbusterDamagePlayers: Gate(() => tbMask));

        // BMR bit 0 代表本地玩家（frame.Party 中 Slot 2 -> bit 1）。
        var selfHints = harness.Ipc.Read(in frame);
        Assert.Equal(1UL << 1, selfHints.TankBusterPlayersMask);
        Assert.Equal(1UL << 1, selfHints.ShouldCleanseMask);

        // BMR bit 1 代表首个非本地队友（frame.Party 中 Slot 1 DPS 101 -> bit 0）。
        tbMask = 0b0010UL;
        var allyHints = harness.Ipc.Read(frame with { Header = new(2_100, 1, 1) });
        Assert.Equal(1UL << 0, allyHints.TankBusterPlayersMask);
    }

    [Fact]
    public void ReflectionFallbackRemapsPartyMaskByWorldStatePartyEntityIds()
    {
        var now = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
        var fakeWs = new FakeWorldState { CurrentTime = now };
        // BMR PartyState 含空槽且与 frame.Party 顺序不同：slot 0 = 202(WAR)，slot 1 = null，slot 2 = 404(SCH)，slot 3 = 101(PCT)。
        fakeWs.Party._actors[0] = new FakeActor(202UL);
        fakeWs.Party._actors[2] = new FakeActor(404UL);
        fakeWs.Party._actors[3] = new FakeActor(101UL);

        var fakeHints = new FakeAIHints();
        fakeHints.PredictedDamage.Add(new FakeDamagePrediction(new FakeBitMask((1UL << 0) | (1UL << 2)), now.AddSeconds(2.0), FakePredictedDamageType.Tankbuster));
        FakeActionManagerEx.Instance = new FakeActionManagerEx(fakeHints, fakeWs);
        try
        {
            var fallback = new BossModRebornReflectionFallback(
                assemblyProvider: static () => [typeof(BossModRebornIpcTests).Assembly],
                actionManagerExTypeName: typeof(FakeActionManagerEx).FullName!,
                filterByBossModAssemblyName: false);

            var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
            {
                "get_InternalName" => "BossMod",
                "get_IsLoaded" => true,
                _ => DispatchProxyStub.Default(method.ReturnType)
            });
            var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
            {
                "get_InstalledPlugins" => new[] { plugin },
                "GetIpcSubscriber" => (string)args![0]! switch
                {
                    "BossMod.Timeline.NextTankbusterIn" => Gate(() => 2.0f),
                    "BossMod.Hints.ShouldCleansePlayers" => Gate(() => 1UL << 3),
                    _ => CreateMissingSubscriberStub(method.GetGenericArguments())
                },
                _ => DispatchProxyStub.Default(method.ReturnType)
            });

            var party = new PartyMemberSnapshot[]
            {
                new(1, 101UL, JobId.Pictomancer, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.MagicDps, IsTargetable = true },
                new(2, 202UL, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.Tank, IsTargetable = true },
                new(4, 404UL, JobId.Scholar, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.Healer, IsTargetable = true }
            };
            var frame = DutyFrame() with
            {
                Header = new(2_000, 1, 1),
                Player = default(PlayerSnapshot) with { ObjectId = 202UL, JobId = JobId.Warrior, Role = JobRole.Tank, IsDead = false },
                Party = party
            };

            using var ipc = new BossModRebornIpc(plugins, fallback);
            var hints = ipc.Read(in frame);
            // BMR bit 0 (202) -> Slot 2 (bit 1)；BMR bit 2 (404) -> Slot 4 (bit 3)；BMR bit 3 (101) -> Slot 1 (bit 0)。
            Assert.Equal((1UL << 1) | (1UL << 3), hints.TankBusterPlayersMask);
            Assert.Equal(1UL << 0, hints.ShouldCleanseMask);
        }
        finally
        {
            FakeActionManagerEx.Instance = null;
        }
    }

    [Fact]
    public void AsyncLoadResolvesRebornPrefixAfterProbeWindowWithoutLockingUnavailable()
    {
        var ready = false;
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
        {
            "get_InstalledPlugins" => new[] { plugin },
            "GetIpcSubscriber" => (string)args![0]! switch
            {
                "BossModReborn.Movement.IsMoving" => DispatchProxyStub.Create<ICallGateSubscriber<bool>>((m, _) => m.Name switch
                {
                    "get_HasFunction" => ready,
                    "InvokeFunc" => true,
                    _ => DispatchProxyStub.Default(m.ReturnType),
                }),
                "BossModReborn.Hints.ForceCancelCastMechanic"
                    or "BossModReborn.Hints.ForceCancelCastMechanicAI"
                    => DispatchProxyStub.Create<ICallGateSubscriber<bool>>((m, _) => m.Name switch
                    {
                        "get_HasFunction" => ready,
                        "InvokeFunc" => false,
                        _ => DispatchProxyStub.Default(m.ReturnType),
                    }),
                "BossModReborn.Hints.SpecialModeType"
                    or "BossModReborn.Hints.ForbiddenDirectionsCount"
                    or "BossModReborn.Hints.NextDamageType"
                    => DispatchProxyStub.Create<ICallGateSubscriber<int>>((m, _) => m.Name switch
                    {
                        "get_HasFunction" => ready,
                        "InvokeFunc" => 0,
                        _ => DispatchProxyStub.Default(m.ReturnType),
                    }),
                "BossModReborn.Hints.ShouldCleansePlayers"
                    => DispatchProxyStub.Create<ICallGateSubscriber<ulong>>((m, _) => m.Name switch
                    {
                        "get_HasFunction" => ready,
                        "InvokeFunc" => 0UL,
                        _ => DispatchProxyStub.Default(m.ReturnType),
                    }),
                "BossModReborn.HasActiveModule"
                    => DispatchProxyStub.Create<ICallGateSubscriber<bool>>((m, _) => m.Name switch
                    {
                        "get_HasFunction" => ready,
                        "InvokeFunc" => false,
                        _ => DispatchProxyStub.Default(m.ReturnType),
                    }),
                _ when ((string)args[0]!).StartsWith("BossModReborn.", StringComparison.Ordinal)
                    && (string)args[0]! is not "BossModReborn.ApiVersion"
                    => DispatchProxyStub.Create<ICallGateSubscriber<float>>((m, _) => m.Name switch
                    {
                        "get_HasFunction" => ready,
                        "InvokeFunc" => float.MaxValue,
                        _ => DispatchProxyStub.Default(m.ReturnType),
                    }),
                _ => DispatchProxyStub.Create<ICallGateSubscriber<bool>>((m, _) => m.Name switch
                {
                    "get_HasFunction" => false,
                    _ => DispatchProxyStub.Default(m.ReturnType),
                }),
            },
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        using var ipc = new BossModRebornIpc(plugins);
        var frame1 = DutyFrame() with { Header = new(1_000, 1, 1) };
        Assert.False(ipc.Read(frame1).HoldCasts);

        ready = true;
        var frame2 = DutyFrame() with { Header = new(1_600, 2, 2) };
        Assert.True(ipc.Read(frame2).HoldCasts);
    }

    [Fact]
    public void SyncOriginalBmrCompatibilityUsesRebornPrefixAndClearsOnStop()
    {
        var setCalls = new List<(string Owner, string Path, string Value)>();
        var clearCalls = new List<string>();
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
        {
            "get_InstalledPlugins" => new[] { plugin },
            "GetIpcSubscriber" => (string)args![0]! switch
            {
                "BossModReborn.ApiVersion" => Gate(() => (1, 0)),
                "BossModReborn.Config.SetTemporary" => DispatchProxyStub.Create<ICallGateSubscriber<string, string, string, bool>>((m, a) => m.Name switch
                {
                    "get_HasFunction" => true,
                    "InvokeFunc" => RecordSet(setCalls, (string)a![0]!, (string)a[1]!, (string)a[2]!),
                    _ => DispatchProxyStub.Default(m.ReturnType),
                }),
                "BossModReborn.Config.ClearTemporary" => DispatchProxyStub.Create<ICallGateSubscriber<string, int>>((m, a) => m.Name switch
                {
                    "get_HasFunction" => true,
                    "InvokeFunc" => RecordClear(clearCalls, (string)a![0]!),
                    _ => DispatchProxyStub.Default(m.ReturnType),
                }),
                _ => throw new InvalidOperationException($"Missing IPC channel: {args[0]}"),
            },
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        using var ipc = new BossModRebornIpc(plugins);
        ipc.SyncOriginalBmrCompatibility(loopActive: true, integrationEnabled: true, nowMs: 1_000);
        Assert.Equal(
        [
            ("AEAssist4.Compatibility", "actions.tweaks.SmartTargeting", "false"),
            ("AEAssist4.Compatibility", "actions.tweaks.PreventMovingWhileCasting", "false"),
        ], setCalls);

        ipc.SyncOriginalBmrCompatibility(loopActive: false, integrationEnabled: true, nowMs: 2_000);
        Assert.Equal(["AEAssist4.Compatibility"], clearCalls);

        static bool RecordSet(List<(string, string, string)> list, string owner, string path, string value)
        {
            list.Add((owner, path, value));
            return true;
        }

        static int RecordClear(List<string> list, string owner)
        {
            list.Add(owner);
            return 1;
        }
    }

    [Fact]
    public void ReflectionFallbackReadsPrivateStaticActionManagerExInstance()
    {
        var now = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
        var fakeWs = new FakeWorldState { CurrentTime = now };
        var fakeHints = new FakeAIHints();
        fakeHints.ForbiddenDirections.Add((0f, 0.78f, now.AddSeconds(0.65)));
        FakePrivateInstanceActionManagerEx.SetInstance(new FakePrivateInstanceActionManagerEx(fakeHints, fakeWs));

        try
        {
            var fallback = new BossModRebornReflectionFallback(
                assemblyProvider: () => [typeof(FakePrivateInstanceActionManagerEx).Assembly],
                actionManagerExTypeName: typeof(FakePrivateInstanceActionManagerEx).FullName!,
                filterByBossModAssemblyName: false);

            var sec = fallback.TryReadForbiddenDirectionsNextActivation(1_000L);
            Assert.NotNull(sec);
            Assert.InRange(sec!.Value, 0.64f, 0.66f);
        }
        finally
        {
            FakePrivateInstanceActionManagerEx.SetInstance(null);
        }
    }

    private sealed class FakePrivateInstanceActionManagerEx(FakeAIHints hints, FakeWorldState ws)
    {
        private static FakePrivateInstanceActionManagerEx? Instance;
        private readonly FakeAIHints _hints = hints;
        private readonly FakeWorldState _ws = ws;

        public static void SetInstance(FakePrivateInstanceActionManagerEx? value) => Instance = value;
    }

    private static ICallGateSubscriber<TArg1, TArg2, T> Gate<TArg1, TArg2, T>(Func<TArg1, TArg2, T> invoke) =>
        DispatchProxyStub.Create<ICallGateSubscriber<TArg1, TArg2, T>>((method, args) => method.Name switch
        {
            "get_HasFunction" => true,
            "InvokeFunc" => invoke((TArg1)args![0]!, (TArg2)args[1]!),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
}
