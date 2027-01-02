using System.Numerics;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>PausableTimer、SetPosPullState 与 DutyFlowTravelMode 基础契约单元测试。</summary>
public sealed class DutyFlowPrimitivesStateMachineTests
{
    [Fact]
    public void PausableTimerTracksElapsedAndRemainsInvariantAcrossPauseAndShift()
    {
        var timer = PausableTimer.Inactive;
        Assert.False(timer.IsRunning);
        Assert.False(timer.IsPaused);
        Assert.Equal(0f, timer.Elapsed(10f));
        Assert.False(timer.HasElapsed(10f, 0f));

        timer.Start(10f);
        Assert.True(timer.IsRunning);
        Assert.Equal(0f, timer.Elapsed(10f));
        Assert.Equal(2.5f, timer.Elapsed(12.5f), 4);
        Assert.True(timer.HasElapsed(12.5f, 2.5f));
        Assert.False(timer.HasElapsed(12.4f, 2.5f));

        // 连续调用 StartIfNotRunning 不覆盖已有起始时刻。
        timer.StartIfNotRunning(15f);
        Assert.Equal(5f, timer.Elapsed(15f), 4);

        // 暂停期间多帧累积偏移，Elapsed 冻结在进入暂停的累计值。
        timer.AccumulatePause(15f);
        Assert.True(timer.IsPaused);
        Assert.Equal(5f, timer.Elapsed(20f), 4);

        timer.AccumulatePause(18f);
        timer.AccumulatePause(22f);
        Assert.Equal(5f, timer.Elapsed(25f), 4);

        // 外部 Shift 同时平移起始时刻与暂停锚点，恢复后继续保持暂停不变性。
        timer.Shift(10f);
        Assert.Equal(5f, timer.Elapsed(35f), 4);

        timer.AccumulatePause(35f);
        timer.Resume();
        Assert.False(timer.IsPaused);
        Assert.Equal(5f, timer.Elapsed(35f), 4);
        Assert.Equal(7.5f, timer.Elapsed(37.5f), 4);

        // 忽略非法或非正增量。
        timer.Shift(0f);
        timer.Shift(-5f);
        timer.Shift(float.NaN);
        timer.Shift(float.PositiveInfinity);
        Assert.Equal(7.5f, timer.Elapsed(37.5f), 4);

        timer.Reset();
        Assert.False(timer.IsRunning);
        Assert.False(timer.IsPaused);
        Assert.Equal(0f, timer.Elapsed(100f));
    }

    [Fact]
    public void SetPosPullStateTransitionsPreserveGuardsAndCompletedWaypoint()
    {
        var state = new SetPosPullState();
        Assert.Equal(SetPosPullPhase.Inactive, state.Phase);
        Assert.False(state.IsHoverActive);
        Assert.False(state.IsPendingCombatLanding);
        Assert.False(state.BlocksForwardNodeSkip);
        Assert.False(state.SuppressesHealerWait);
        Assert.False(state.IsControllingMovement);

        var ground = new Vector3(10f, 0f, 20f);
        var hover = new Vector3(10f, 60f, 20f);
        state.BeginHover(waypointIndex: 2, ground, hover, nowSec: 5f);
        Assert.Equal(SetPosPullPhase.Hovering, state.Phase);
        Assert.True(state.IsHoverActive);
        Assert.False(state.HasRelowered);
        Assert.True(state.BlocksForwardNodeSkip);
        Assert.True(state.SuppressesHealerWait);
        Assert.True(state.IsControllingMovement);
        Assert.Equal(2, state.WaypointIndex);

        var lowered = new Vector3(10f, 15f, 20f);
        state.BeginRelower(lowered, nowSec: 8f);
        Assert.Equal(SetPosPullPhase.Relowering, state.Phase);
        Assert.True(state.IsHoverActive);
        Assert.True(state.HasRelowered);
        Assert.Equal(lowered, state.HoverPos);
        Assert.Equal(0f, state.HoverTimer.Elapsed(8f), 4);

        state.ShiftTimers(3f);
        Assert.Equal(1f, state.HoverTimer.Elapsed(12f), 4);

        state.CompleteHover(waypointIndex: 2, armPendingLanding: true);
        Assert.Equal(SetPosPullPhase.PendingCombatLanding, state.Phase);
        Assert.False(state.IsHoverActive);
        Assert.True(state.IsPendingCombatLanding);
        Assert.True(state.BlocksForwardNodeSkip);
        Assert.True(state.SuppressesHealerWait);
        Assert.True(state.IsControllingMovement);
        Assert.Equal(ground, state.GroundTarget);
        Assert.Equal(2, state.CompletedWaypointIndex);

        state.ClearLandingState();
        Assert.Equal(SetPosPullPhase.Done, state.Phase);
        Assert.False(state.IsPendingCombatLanding);
        Assert.False(state.BlocksForwardNodeSkip);
        Assert.False(state.SuppressesHealerWait);
        Assert.False(state.IsControllingMovement);
        Assert.Equal(2, state.CompletedWaypointIndex);

        // Settle timers block forward skip until cleared.
        state.Phase = SetPosPullPhase.WaypointSettle;
        state.WaypointSettleTimer.Start(20f);
        Assert.True(state.BlocksForwardNodeSkip);
        state.ClearWaypointSettleTimer();
        Assert.Equal(SetPosPullPhase.Done, state.Phase);
        Assert.False(state.BlocksForwardNodeSkip);

        state.Phase = SetPosPullPhase.PostLandingSettle;
        state.PostLandingTimer.Start(25f);
        Assert.True(state.BlocksForwardNodeSkip);
        state.ClearPostLandingTimer();
        Assert.Equal(SetPosPullPhase.Done, state.Phase);
        Assert.False(state.BlocksForwardNodeSkip);

        state.Reset();
        Assert.Equal(SetPosPullPhase.Inactive, state.Phase);
        Assert.Equal(-1, state.CompletedWaypointIndex);
        Assert.Equal(-1, state.WaypointIndex);
    }

    [Fact]
    public void EngineEmitsExpectedTravelModesForNavexAutoSlopeAndExplicitDirectWalk()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 900u,
            DutyKey = "travel_mode_test",
            DisplayName = "Travel Mode Test",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "navex_flat",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(0f, 0f, 20f),
                    NavigationMode = DutyFlowNavigationMode.Navex
                },
                new DutyFlowNode
                {
                    Id = "auto_slope",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(0f, 4f, 40f),
                    NavigationMode = DutyFlowNavigationMode.Auto
                },
                new DutyFlowNode
                {
                    Id = "explicit_direct",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(0f, 4f, 60f),
                    NavigationMode = DutyFlowNavigationMode.DirectWalk
                }
            ]
        };

        var engine = new DutyFlowEngine(new DummyPort());
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f).IsValid);

        var rNavex = engine.Tick(MakeCtx(Vector3.Zero, 0f));
        Assert.Equal(DutyFlowTravelMode.NavexPath, rNavex.MoveRequest.TravelMode);

        var rSlope = engine.Tick(MakeCtx(new Vector3(0f, 0f, 20f), 1f));
        Assert.Equal(DutyFlowTravelMode.AutoSlopeDirect, rSlope.MoveRequest.TravelMode);

        var rDirect = engine.Tick(MakeCtx(new Vector3(0f, 4f, 40f), 2f));
        Assert.Equal(DutyFlowTravelMode.DirectWalkExplicit, rDirect.MoveRequest.TravelMode);

        Assert.Equal(DutyFlowTravelMode.NavexPath, DutyFlowMoveRequest.None.TravelMode);
    }

    private static DutyFlowContext MakeCtx(Vector3 pos, float nowSec) => new()
    {
        NowSec = nowSec,
        TerritoryId = 900u,
        InDuty = true,
        IsDutyStarted = true,
        PlayerRole = DutyFlowRoleCategory.Melee,
        PlayerGameObjectId = 1UL,
        PlayerPosition = pos
    };

    private sealed class DummyPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }
}
