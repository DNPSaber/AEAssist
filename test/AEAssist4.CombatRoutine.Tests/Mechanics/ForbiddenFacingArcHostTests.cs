using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>任意禁止朝向弧段（SubmitForbiddenFacingArc）在 Sink 与安全朝向求解器中的集成测试。</summary>
public sealed class ForbiddenFacingArcHostTests
{
    [Fact]
    public void EncounterMechanicSink_TimeShiftsCapsAndResetsForbiddenFacingArcs()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 10f);
        sink.SetEncounterTimeOffset(5f);

        sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
        {
            CenterAngleRad = 0f,
            HalfAngleRad = MathF.PI / 3f,
            ActivateAtSec = 5.2f, // 偏移后 = 10.2s，落在默认 0.30s pre-lock 窗口内
            ExpireAtSec = 6.5f,   // 偏移后 = 11.5s
            IsReturnStun = false,
        });

        Assert.True(sink.ForbiddenDirectionsActive);
        Assert.True(sink.SuppressTargetFacingActions);
        Assert.Equal(1, sink.ForbiddenFacingArcs.Length);
        Assert.Equal(10.2f, sink.ForbiddenFacingArcs[0].ActivateAtSec, precision: 3);
        Assert.Equal(11.5f, sink.ForbiddenFacingArcs[0].ExpireAtSec, precision: 3);

        // 超过 MaxForbiddenFacingArcs 后静默截断，不越界。
        for (var i = 0; i < EncounterMechanicSink.MaxForbiddenFacingArcs + 4; i++)
        {
            sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
            {
                CenterAngleRad = 1f,
                HalfAngleRad = 0.2f,
                ActivateAtSec = 50f,
                ExpireAtSec = 52f,
            });
        }
        Assert.Equal(EncounterMechanicSink.MaxForbiddenFacingArcs, sink.ForbiddenFacingArcs.Length);

        sink.BeginFrame(nowSec: 20f);
        Assert.Equal(0, sink.ForbiddenFacingArcs.Length);
        Assert.False(sink.ForbiddenDirectionsActive);
        Assert.False(sink.SuppressTargetFacingActions);
    }

    [Fact]
    public void EncounterMechanicSink_DoesNotSuppressTargetFacingOutsidePreLockWindow()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 1f);

        sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
        {
            CenterAngleRad = 0f,
            HalfAngleRad = MathF.PI / 4f,
            ActivateAtSec = 10f,
            ExpireAtSec = 11f,
            IsReturnStun = false,
        });

        Assert.True(sink.ForbiddenDirectionsActive);
        Assert.False(sink.SuppressTargetFacingActions);
        Assert.Equal(1, sink.ForbiddenFacingArcs.Length);
    }

    [Fact]
    public void SyncRealtimeGuard_SolvesMinimumSafeFacingOutsideSubmittedForbiddenArcs()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 5.0f);
        sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
        {
            CenterAngleRad = 0f,
            HalfAngleRad = MathF.PI / 2f,
            ActivateAtSec = 5.2f,
            ExpireAtSec = 6.0f,
            IsReturnStun = false,
        });

        var budget = LatencyBudgetModel.Default;
        var locked = SyncRealtimeGuard.TrySolveMinimumSafeFacing(
            currentFacingRad: 0.1f,
            nowSec: 5.0f,
            in budget,
            sink.ForbiddenFacingArcs,
            ReadOnlySpan<ForbiddenFacingArc>.Empty,
            out var safeFacingRad);

        Assert.True(locked);
        var distFromForbiddenCenter = MathF.Abs(MechanicsMath.WrapAngleRad(safeFacingRad - 0f));
        Assert.True(distFromForbiddenCenter >= MathF.PI / 2f - 1e-3f);
    }

    [Fact]
    public void AutoGazeNarrowArcAndGazeBuiltWideArcKeepActualWindowsInEffectiveUnion()
    {
        var caster = new EntitySnapshot(
            ObjectId: 4001UL,
            DataId: 1001u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(0f, 0f, 8f),
            HitboxRadiusYalms: 1f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: true,
            CastActionId: 12345u,
            CastRemainingMs: 2500L,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100u,
            MaxHp: 100u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: null);

        Assert.True(AutoHazardSensor.TryEmitAutoGazeHazard(
            in caster, actionId: 12345u, isAutoGaze: true, castRemainingSec: 2.5f, nowSec: 10f,
            playerXZ: Vector2.Zero, out var narrowArc, out var gazeSpec));

        // 同一施法进入接收槽的两路表示：窄 45° 弧提前 0.35s 生效；凝视规约构出的宽 72° 弧在判定时刻生效。
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 10f);
        sink.SubmitForbiddenFacingArc(in narrowArc);
        sink.SubmitKinematicsOverride(in gazeSpec);
        Assert.Equal(1, sink.ForbiddenFacingArcs.Length);
        Assert.Equal(1, sink.Gazes.Length);

        var wideDest = new ForbiddenFacingArc[2];
        var wideCount = CombatObjectiveBuilder.BuildGazeForbiddenArcs(sink.Gazes, Vector2.Zero, wideDest);
        Assert.Equal(1, wideCount);
        var wideArc = wideDest[0];
        Assert.Equal(MathF.PI * 0.40f, wideArc.HalfAngleRad, precision: 3);
        Assert.Equal(12.5f, wideArc.ActivateAtSec, precision: 3);
        Assert.Equal(12.75f, wideArc.ExpireAtSec, precision: 3);
        Assert.Equal(MathF.PI * 0.25f, narrowArc.HalfAngleRad, precision: 3);
        Assert.Equal(12.15f, narrowArc.ActivateAtSec, precision: 3);
        Assert.Equal(12.75f, narrowArc.ExpireAtSec, precision: 3);
        Assert.True(narrowArc.ActivateAtSec < wideArc.ActivateAtSec);
        Assert.Equal(narrowArc.ExpireAtSec, wideArc.ExpireAtSec);

        // 同观测按实际生效窗合并：先 45°（含 0.30s 提前锁向），宽弧生效后取并集 72°，失效后不延展。
        var snapshot = new FacingConstraintSnapshot();
        snapshot.Begin(10f);
        Assert.True(snapshot.TryAddArc(new FacingArcObservation
        {
            CenterAngleRad = narrowArc.CenterAngleRad,
            HalfAngleRad = narrowArc.HalfAngleRad,
            ActivateAtSec = narrowArc.ActivateAtSec,
            ExpireAtSec = narrowArc.ExpireAtSec,
            Reason = FacingConstraintReason.Gaze,
            ObservationKey = 9001UL
        }));
        Assert.True(snapshot.TryAddArc(new FacingArcObservation
        {
            CenterAngleRad = wideArc.CenterAngleRad,
            HalfAngleRad = wideArc.HalfAngleRad,
            ActivateAtSec = wideArc.ActivateAtSec,
            ExpireAtSec = wideArc.ExpireAtSec,
            Reason = FacingConstraintReason.Gaze,
            ObservationKey = 9001UL
        }));
        snapshot.Seal();

        var effective = snapshot.EffectiveArcs.ToArray();
        var preLock = LatencyBudgetModel.Default.ComputeFacingPreLockSec(isReturnStun: false);
        Assert.Equal(2, effective.Length);
        Assert.All(effective, arc => Assert.Equal(1, arc.ObservationCount));
        Assert.Equal(MathF.PI * 0.25f, effective[0].HalfAngleRad, precision: 3);
        Assert.Equal(narrowArc.ActivateAtSec - preLock, effective[0].StartSec, precision: 3);
        Assert.Equal(wideArc.ActivateAtSec - preLock, effective[0].EndSec, precision: 3);
        Assert.Equal(MathF.PI * 0.40f, effective[1].HalfAngleRad, precision: 3);
        Assert.Equal(wideArc.ActivateAtSec - preLock, effective[1].StartSec, precision: 3);
        Assert.Equal(12.75f, effective[1].EndSec, precision: 3);

        // 60° 目标仅在宽弧有效期间被该观测限制。
        FacingActionPreview At(float nowSec) => new()
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            TargetBearingRad = MathF.PI / 3f,
            AngularHalfWidthRad = 0f,
            StartSec = nowSec,
            EndSec = nowSec,
            DirectionKnown = true
        };
        Assert.Equal(FacingGateVerdict.Safe, snapshot.Evaluate(At(wideArc.ActivateAtSec - preLock - 0.1f)).Verdict);
        Assert.Equal(FacingGateVerdict.Forbidden, snapshot.Evaluate(At(12.4f)).Verdict);
        Assert.Equal(FacingGateVerdict.Safe, snapshot.Evaluate(At(12.8f)).Verdict);
    }

    [Fact]
    public void MultipleSubmittedArcsCoveringFullCircleReportNoSafeArcAndRealtimeGuardStillLocks()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 10f);
        sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
        {
            CenterAngleRad = 0f,
            HalfAngleRad = MathF.PI * 0.5f,
            ActivateAtSec = 9.9f,
            ExpireAtSec = 10.5f
        });
        sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
        {
            CenterAngleRad = MathF.PI,
            HalfAngleRad = MathF.PI * 0.5f,
            ActivateAtSec = 9.9f,
            ExpireAtSec = 10.5f
        });
        Assert.True(sink.SuppressTargetFacingActions);

        // 两条不同来源的禁弧保留独立观测（不会被去重）；整圆无安全朝向必须明确 NoSafeArc。
        var snapshot = new FacingConstraintSnapshot();
        snapshot.Begin(10f);
        foreach (var arc in sink.ForbiddenFacingArcs)
        {
            Assert.True(snapshot.TryAddArc(new FacingArcObservation
            {
                CenterAngleRad = arc.CenterAngleRad,
                HalfAngleRad = arc.HalfAngleRad,
                ActivateAtSec = arc.ActivateAtSec,
                ExpireAtSec = arc.ExpireAtSec,
                IsReturnStun = arc.IsReturnStun,
                Reason = FacingConstraintReason.ExplicitLock,
                ObservationKey = 0UL
            }));
        }
        snapshot.Seal();
        Assert.Equal(2, snapshot.EffectiveArcs.Length);
        var result = snapshot.Evaluate(new FacingActionPreview
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            TargetBearingRad = 0f,
            AngularHalfWidthRad = 0f,
            StartSec = 10f,
            EndSec = 10f,
            DirectionKnown = true
        });
        Assert.Equal(FacingGateVerdict.NoSafeArc, result.Verdict);
        Assert.True(result.IsBlocked);
        Assert.False(result.IsUnknown);

        // 实时护栏仍给出锁向，不因模型存在而绕过；兜底翻转不作为安全证明。
        var guard = new SyncRealtimeGuard();
        var decision = guard.Evaluate(
            new RealtimeGuardInput
            {
                CurrentEpoch = 1UL,
                SampledAtMs = 10_000L,
                NowSec = 10f,
                SelfPositionXZ = Vector2.Zero,
                SelfFacingRad = 0f,
                MoveSpeedYalmsPerSec = 6f,
                LatencyBudget = LatencyBudgetModel.Default,
                WalkableDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded()),
                Goal = GoalSpec.None(),
                SolverConfig = SolverConfig.Default,
                SkipReflexSolve = true
            },
            [],
            sink.ForbiddenFacingArcs);
        Assert.True(decision.HasFacingLock);
        Assert.True(decision.SuppressTargetFacingActions);

        // 共用门在 NoSafeArc 时阻断目标面向动作；快照不可用时回退旧禁向。
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 100u, 1UL),
            Player = new PlayerSnapshot(ObjectId: 3001UL, JobId: JobId.Warrior, Level: 100, PositionYalms: Vector3.Zero, FacingRadians: 0f, CurrentHp: 100u, MaxHp: 100u, CurrentMp: 10_000u, MaxMp: 10_000u, IsDead: false, InCombat: true),
            CurrentTarget = new CurrentTargetSnapshot(4001UL),
            Entities = new[]
            {
                new EntitySnapshot(4001UL, 1001u, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 5f), 1f, 0f, false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null)
            }
        };
        var host = new ExecutionHostState(10_000L, 3001UL, 0f, 2_500f, 0f, IsCasting: false)
        {
            SuppressTargetFacingActions = true,
            FacingGate = snapshot
        };
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in frame, in host, ActionTarget.CurrentTarget, ResolvedActionTarget.ForObjectId(4001UL), 0L));
        var fallbackHost = host with { FacingGate = null };
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in frame, in fallbackHost, ActionTarget.CurrentTarget, ResolvedActionTarget.ForObjectId(4001UL), 0L));
    }
}
