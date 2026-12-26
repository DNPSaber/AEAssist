using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 日志排查组件根因修复回归测试：覆盖 Chains 相对拉断距离、CombatHints 头标与无读条全屏结算 ID、
/// BaitAway 去重/未绑定错峰结算/跨源断线误清、SharedTankbuster/LineStack 施法者归属与障碍物保护 ActionId 透传。
/// </summary>
public sealed class LogTriageComponentRegressionTests
{
    private sealed class TestModule : EncounterModule
    {
        public TestModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 30f)) { }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var builder = new EncounterStateMachineBuilder();
            builder.Phase("P1", b => b.Timeout(1u, 999f, "p1_idle"));
            return builder.Build();
        }
    }

    private sealed class RecordingSink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<GoalHintSpec> Goals { get; } = [];
        public List<CoupledBandSpec> CoupledBands { get; } = [];
        public List<CombatHintSpec> CombatHints { get; } = [];
        public List<uint> OwnedActionIds { get; } = [];
        public List<uint> OwnedHeadmarkerIds { get; } = [];
        public List<uint> OwnedTetherIds { get; } = [];

        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitGoal(in GoalHintSpec goal) => Goals.Add(goal);
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
        public void SubmitCoupledBand(in CoupledBandSpec band) => CoupledBands.Add(band);
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) { }
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) => CombatHints.Add(hint);
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
        public void RegisterOwnedActionId(uint actionId) => OwnedActionIds.Add(actionId);
        public void RegisterOwnedHeadmarkerId(uint headmarkerId) => OwnedHeadmarkerIds.Add(headmarkerId);
        public void RegisterOwnedTetherId(uint tetherId) => OwnedTetherIds.Add(tetherId);
    }

    private static EncounterWorldView BuildWorld(
        TestModule module,
        float nowSec,
        in EncounterActor self,
        EncounterActor[] party,
        EncounterActor[] actors,
        in EncounterActor primaryBoss,
        bool hasPrimaryBoss = true) =>
        new()
        {
            NowSec = nowSec,
            Player = self,
            PlayerSlot = self.PartySlot,
            PrimaryBoss = primaryBoss,
            HasPrimaryBoss = hasPrimaryBoss,
            Party = party,
            Actors = actors,
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

    [Fact]
    public void Chains_AddsRelativeDeltaWhenInitialDistanceExceedsAbsoluteThreshold_AndDefaultsTo15s()
    {
        var module = new TestModule();
        var chains = new Chains(module, tetherId: 9u, breakDistanceYalms: 20f, actionId: 4148u, relativeBreakDeltaYalms: 12f);

        Assert.Equal(15f, chains.DurationSec);

        var regSink = new RecordingSink();
        chains.RegisterOwnedIds(regSink);
        Assert.Contains(9u, regSink.OwnedTetherIds);
        Assert.Contains(4148u, regSink.OwnedActionIds);

        // 复现 T1066 教皇厅 Chain 2：建链初始间距 25.68y 已大于绝对阈值 20y。
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 0f), Role = JobRole.MagicDps, PartySlot = 0 };
        var partner = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(25.68f, 0f, 0f), Role = JobRole.Healer, PartySlot = 1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(12f, 0f, -5f), IsHostile = true, PartySlot = -1 };

        chains.OnTethered(in self, new ActorTetherEvent { TetherId = 9u, TargetEntityId = partner.EntityId }, nowSec: 10.0f);

        var world = BuildWorld(module, 10.1f, self, [self, partner], [self, partner, boss], boss);
        chains.Update(in world);

        var sink = new RecordingSink();
        chains.Emit(in world, sink);

        var band = Assert.Single(sink.CoupledBands);
        var goal = Assert.Single(sink.Goals);
        Assert.Equal(37.68f, band.MinDistanceYalms, precision: 2);
        Assert.Equal(37.68f, goal.RadiusYalms, precision: 2);

        // 超过旧默认值 8s 但未满 15s 时仍应保持活跃。
        var worldAt12 = BuildWorld(module, 22.0f, self, [self, partner], [self, partner, boss], boss);
        chains.Update(in worldAt12);
        var sinkAt12 = new RecordingSink();
        chains.Emit(in worldAt12, sinkAt12);
        Assert.Single(sinkAt12.Goals);

        // 超过 15s 后自动失效清理。
        var worldExpired = BuildWorld(module, 25.2f, self, [self, partner], [self, partner, boss], boss);
        chains.Update(in worldExpired);
        var sinkExpired = new RecordingSink();
        chains.Emit(in worldExpired, sinkExpired);
        Assert.Empty(sinkExpired.Goals);
    }

    [Fact]
    public void Chains_KeepsThresholdWhenBoundClose_AndSupportsExplicitRelativeMode()
    {
        var module = new TestModule();
        var defaultChains = new Chains(module, tetherId: 9u, breakDistanceYalms: 20f);
        var relativeChains = new Chains(module, tetherId: 9u, breakDistanceYalms: 20f, durationSec: 15f, actionId: 4148u, relativeBreakDeltaYalms: 13f, useRelativeBreakDistance: true);

        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 0f), Role = JobRole.MagicDps, PartySlot = 0 };
        var partner = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(8.56f, 0f, 0f), Role = JobRole.Healer, PartySlot = 1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(0f, 0f, -10f), IsHostile = true, PartySlot = -1 };
        var world = BuildWorld(module, 10.1f, self, [self, partner], [self, partner, boss], boss);

        defaultChains.OnTethered(in self, new ActorTetherEvent { TetherId = 9u, TargetEntityId = partner.EntityId }, nowSec: 10.0f);
        defaultChains.Update(in world);
        var defaultSink = new RecordingSink();
        defaultChains.Emit(in world, defaultSink);
        Assert.Equal(20f, Assert.Single(defaultSink.CoupledBands).MinDistanceYalms, precision: 2);

        relativeChains.OnTethered(in self, new ActorTetherEvent { TetherId = 9u, TargetEntityId = partner.EntityId }, nowSec: 10.0f);
        relativeChains.Update(in world);
        var relativeSink = new RecordingSink();
        relativeChains.Emit(in world, relativeSink);
        Assert.Equal(21.56f, Assert.Single(relativeSink.CoupledBands).MinDistanceYalms, precision: 2);
    }

    [Fact]
    public void TetherComponent_Chains_AddsRelativeDeltaWhenInitialDistanceExceedsThreshold()
    {
        var module = new TestModule();
        var tether = new TetherComponent(module, tetherId: 9u, TetherMechanicKind.Chains, distanceYalms: 20f, actionId: 4148u, relativeBreakDeltaYalms: 12f);
        Assert.Equal(15f, tether.DurationSec);

        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 0f), Role = JobRole.MagicDps, PartySlot = 0 };
        var partner = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(25.68f, 0f, 0f), Role = JobRole.Healer, PartySlot = 1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(12f, 0f, -5f), IsHostile = true, PartySlot = -1 };
        var world = BuildWorld(module, 10.1f, self, [self, partner], [self, partner, boss], boss);

        tether.OnTethered(in self, new ActorTetherEvent { TetherId = 9u, TargetEntityId = partner.EntityId }, nowSec: 10.0f);
        tether.Update(in world);

        var sink = new RecordingSink();
        tether.RegisterOwnedIds(sink);
        tether.Emit(in world, sink);

        Assert.Contains(4148u, sink.OwnedActionIds);
        Assert.Equal(37.68f, Assert.Single(sink.CoupledBands).MinDistanceYalms, precision: 2);
        Assert.Equal(37.68f, Assert.Single(sink.Goals).RadiusYalms, precision: 2);
    }

    [Fact]
    public void CombatHintsComponent_RegistersHeadmarkerAndEmitsRaidwideResolveActionWithoutOwningIt()
    {
        var module = new TestModule();
        var hints = new CombatHintsComponent(module, [
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 25248u, HeadmarkerId = 198u, Severity = 4, HintCode = "tankbuster" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 49965u, ResolveActionId = 49966u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47552u, ResolveActionId = 47557u, Severity = 3, HintCode = "raidwide_resolve" }
        ]);

        var regSink = new RecordingSink();
        hints.RegisterOwnedIds(regSink);
        Assert.Contains(25248u, regSink.OwnedActionIds);
        Assert.Contains(198u, regSink.OwnedHeadmarkerIds);
        Assert.Contains(49965u, regSink.OwnedActionIds);
        Assert.Contains(47552u, regSink.OwnedActionIds);
        Assert.DoesNotContain(49966u, regSink.OwnedActionIds);
        Assert.DoesNotContain(47557u, regSink.OwnedActionIds);

        var self = new EncounterActor { EntityId = 100UL, PositionYalms = Vector3.Zero, Role = JobRole.MagicDps, PartySlot = 0 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(0f, 0f, -10f), IsHostile = true, PartySlot = -1 };
        hints.OnCastStarted(in boss, new ActorCastInfo { ActionId = 49965u, EndSec = 14.0f }, nowSec: 10.0f);

        var emitSink = new RecordingSink();
        hints.Emit(BuildWorld(module, 10.5f, self, [self], [self, boss], boss), emitSink);
        Assert.Equal(2, emitSink.CombatHints.Count);
        Assert.Contains(emitSink.CombatHints, h => h.Kind == CombatHintKind.Raidwide && h.ActionOrStatusId == 49965u && h.TriggerAtSec == 14.0f);
        Assert.Contains(emitSink.CombatHints, h => h.Kind == CombatHintKind.Raidwide && h.ActionOrStatusId == 49966u && h.TriggerAtSec == 14.0f);
    }

    [Fact]
    public void BaitAwayComponent_Bound60HzEventCastClearsExactAndNearSimultaneousButPreservesStaggeredTarget()
    {
        var module = new TestModule();
        var bait = new BaitAwayComponent(module, HazardShape.Cone, param1: 40f, param2: 0.4f, actionId: 42695u, iconId: 471u, isTankBuster: true);

        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 10f), Role = JobRole.MagicDps, PartySlot = 0 };
        var mt = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(0f, 0f, -10f), Role = JobRole.Tank, PartySlot = 1 };
        var st = new EncounterActor { EntityId = 102UL, PositionYalms = new Vector3(10f, 0f, 0f), Role = JobRole.Tank, PartySlot = 2 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = Vector3.Zero, IsHostile = true, PartySlot = -1 };

        // 模拟 60Hz：帧间执行 Update() 绑定 SourceId 后，首击命中 mt 不得误清错峰 1.0s 的后续目标 st。
        bait.OnEventIcon(in mt, iconId: 471u, targetEntityId: mt.EntityId, nowSec: 10.0f);
        var frame1World = BuildWorld(module, 10.016f, self, [self, mt, st], [self, mt, st, boss], boss);
        bait.Update(in frame1World);
        bait.OnEventIcon(in st, iconId: 471u, targetEntityId: st.EntityId, nowSec: 11.0f);
        var frame2World = BuildWorld(module, 11.016f, self, [self, mt, st], [self, mt, st, boss], boss);
        bait.Update(in frame2World);

        bait.OnEventCast(in boss, new ActorCastInfo { ActionId = 42695u, TargetEntityId = mt.EntityId }, nowSec: 15.0f);

        var sink = new RecordingSink();
        bait.Emit(BuildWorld(module, 15.1f, self, [self, mt, st], [self, mt, st, boss], boss), sink);
        var remaining = Assert.Single(sink.Hazards);
        Assert.Equal(st.EntityId, remaining.OwnerEntityId);
    }

    [Fact]
    public void BaitAwayComponent_DeduplicatesBySourceTargetPairAndPreservesDistinctEnemies()
    {
        var module = new TestModule();
        var bait = new BaitAwayComponent(module, HazardShape.Rect, param1: 30f, param2: 3f, actionId: 51001u, tetherId: 84u);

        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 10f), Role = JobRole.MagicDps, PartySlot = 0 };
        var tank = new EncounterActor { EntityId = 101UL, PositionYalms = Vector3.Zero, Role = JobRole.Tank, PartySlot = 1 };
        var add1 = new EncounterActor { EntityId = 901UL, PositionYalms = new Vector3(-10f, 0f, 0f), IsHostile = true, PartySlot = -1 };
        var add2 = new EncounterActor { EntityId = 902UL, PositionYalms = new Vector3(10f, 0f, 0f), IsHostile = true, PartySlot = -1 };

        bait.OnTethered(in add1, new ActorTetherEvent { TetherId = 84u, TargetEntityId = tank.EntityId }, nowSec: 10.0f);
        bait.OnTethered(in add2, new ActorTetherEvent { TetherId = 84u, TargetEntityId = tank.EntityId }, nowSec: 10.0f);

        var world = BuildWorld(module, 10.1f, self, [self, tank], [self, tank, add1, add2], add1);
        var sink = new RecordingSink();
        bait.Emit(in world, sink);

        Assert.Equal(2, sink.Hazards.Count);
        Assert.NotEqual(sink.Hazards[0].Id, sink.Hazards[1].Id);
        Assert.Contains(sink.Hazards, h => h.OriginXZ == add1.PosXZ);
        Assert.Contains(sink.Hazards, h => h.OriginXZ == add2.PosXZ);

        // 仅断开 add1 连线后，add2 引导应保留。
        bait.OnUntethered(in add1, new ActorTetherEvent { TetherId = 84u, TargetEntityId = tank.EntityId }, nowSec: 10.2f);
        var sinkAfter = new RecordingSink();
        bait.Emit(in world, sinkAfter);
        var remaining = Assert.Single(sinkAfter.Hazards);
        Assert.Equal(add2.PosXZ, remaining.OriginXZ);
    }

    [Fact]
    public void BaitAwayComponent_OnUntetheredDoesNotClearIconBait()
    {
        var module = new TestModule();
        var bait = new BaitAwayComponent(module, HazardShape.Circle, param1: 5f, actionId: 51002u, iconId: 200u, tetherId: 84u);

        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 10f), Role = JobRole.MagicDps, PartySlot = 0 };
        var mt = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(-5f, 0f, 0f), Role = JobRole.Tank, PartySlot = 1 };
        var st = new EncounterActor { EntityId = 102UL, PositionYalms = new Vector3(5f, 0f, 0f), Role = JobRole.Tank, PartySlot = 2 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = Vector3.Zero, IsHostile = true, PartySlot = -1 };

        bait.OnEventIcon(in mt, iconId: 200u, targetEntityId: mt.EntityId, nowSec: 10.0f);
        bait.OnTethered(in boss, new ActorTetherEvent { TetherId = 84u, TargetEntityId = st.EntityId }, nowSec: 10.0f);

        // TetherBroken(TetherId=0) 作用于头标目标 mt 不应跨源误清头标引导；作用于 st 才应清除连线引导。
        bait.OnUntethered(in mt, new ActorTetherEvent { TetherId = 0u, TargetEntityId = boss.EntityId }, nowSec: 10.1f);
        bait.OnUntethered(in st, new ActorTetherEvent { TetherId = 0u, TargetEntityId = boss.EntityId }, nowSec: 10.1f);

        var sink = new RecordingSink();
        bait.Emit(BuildWorld(module, 10.2f, self, [self, mt, st], [self, mt, st, boss], boss), sink);
        var remaining = Assert.Single(sink.Hazards);
        Assert.Equal(mt.EntityId, remaining.OwnerEntityId);
    }

    [Fact]
    public void SharedTankbusterAndLineStack_DoNotAttributePartyActorAsSource()
    {
        var module = new TestModule();
        var sharedTb = new SharedTankbusterComponent(module, radiusYalms: 5f, actionId: 30001u, iconId: 301u);
        var lineStack = new LineStackComponent(module, iconId: 302u, resolveActionId: 30002u, castActionId: 30003u);

        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 10f), Role = JobRole.MagicDps, PartySlot = 0 };
        var mt = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(0f, 0f, -5f), Role = JobRole.Tank, PartySlot = 1 };
        var healer = new EncounterActor { EntityId = 102UL, PositionYalms = new Vector3(8f, 0f, 0f), Role = JobRole.Healer, PartySlot = 2 };
        var oldAdd = new EncounterActor { EntityId = 901UL, PositionYalms = new Vector3(-20f, 0f, -20f), IsHostile = true, PartySlot = -1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = Vector3.Zero, IsHostile = true, PartySlot = -1 };

        sharedTb.OnEventIcon(in mt, iconId: 301u, targetEntityId: mt.EntityId, nowSec: 10.0f);
        var tbBefore = new RecordingSink();
        sharedTb.Emit(BuildWorld(module, 10.05f, self, [self, mt, healer], [self, mt, healer, boss], boss), tbBefore);
        Assert.Equal(0UL, Assert.Single(tbBefore.CombatHints).SourceEntityId);

        var tbWorld = BuildWorld(module, 10.1f, self, [self, mt, healer], [self, mt, healer, boss], boss);
        sharedTb.Update(in tbWorld);
        var tbAfter = new RecordingSink();
        sharedTb.Emit(in tbWorld, tbAfter);
        Assert.Equal(boss.EntityId, Assert.Single(tbAfter.CombatHints).SourceEntityId);

        // 先触发旧小怪咏唱，再由新头标点名 healer，不应残留旧小怪原点。
        lineStack.OnCastStarted(in oldAdd, new ActorCastInfo { ActionId = 30003u, TargetEntityId = mt.EntityId, EndSec = 14.0f }, nowSec: 10.0f);
        lineStack.OnEventIcon(in healer, iconId: 302u, targetEntityId: healer.EntityId, nowSec: 15.0f);
        var lsSink = new RecordingSink();
        lineStack.Emit(BuildWorld(module, 15.1f, self, [self, mt, healer], [self, mt, healer, oldAdd, boss], boss), lsSink);
        Assert.Equal(boss.PosXZ, Assert.Single(lsSink.Goals).OriginXZ);
    }

    [Fact]
    public void ObstacleProtectionHelper_PropagatesExplicitActionId()
    {
        var module = new TestModule();
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = Vector3.Zero, Role = JobRole.MagicDps, PartySlot = 0 };
        var rock = new EncounterActor { EntityId = 500UL, DataId = 777u, HitboxRadius = 2f, PositionYalms = new Vector3(10f, 0f, 0f), PartySlot = -1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = Vector3.Zero, IsHostile = true, PartySlot = -1 };
        var world = BuildWorld(module, 10.0f, self, [self], [self, rock, boss], boss);
        ReadOnlySpan<uint> protectedIds = [777u];

        var sink = new RecordingSink();
        ObstacleProtectionHelper.EmitCircleProtectionZones(in world, sink, protectedIds, dangerRadiusYalms: 5f, startSec: 10.0f, endSec: 14.0f, baseHazardId: 1u, actionId: 41001u);
        ObstacleProtectionHelper.EmitLineStackProtectionCones(in world, sink, boss.PosXZ, protectedIds, halfWidthYalms: 2.5f, maxRangeYalms: 40f, startSec: 10.0f, endSec: 14.0f, baseHazardId: 2u, actionId: 41002u);

        Assert.Equal(2, sink.Hazards.Count);
        Assert.Contains(sink.Hazards, h => h.Shape == HazardShape.Circle && h.ActionId == 41001u);
        Assert.Contains(sink.Hazards, h => h.Shape == HazardShape.Cone && h.ActionId == 41002u);
    }

    [Fact]
    public void ChasingAoeComponent_TetherWave2ReusesActiveSlotWithoutRegressingToInitialDelay()
    {
        var module = new TestModule();
        var chasing = new ChasingAoeComponent(
            module,
            firstActionId: 48475u,
            repeatActionId: 49993u,
            radiusYalms: 6f,
            intervalSec: 0.7f,
            numHits: 4,
            iconId: 172u,
            tetherId: 404u,
            initialDelaySec: 6.0f);

        var regSink = new RecordingSink();
        chasing.RegisterOwnedIds(regSink);
        Assert.Contains(404u, regSink.OwnedTetherIds);
        Assert.Contains(172u, regSink.OwnedHeadmarkerIds);

        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 10f), Role = JobRole.MagicDps, PartySlot = 0 };
        var ally1 = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(-4f, 0f, 0f), Role = JobRole.Healer, PartySlot = 1 };
        var ally2 = new EncounterActor { EntityId = 102UL, PositionYalms = new Vector3(4f, 0f, 0f), Role = JobRole.Tank, PartySlot = 2 };
        var chaserSrc = new EncounterActor { EntityId = 901UL, PositionYalms = new Vector3(-10f, 0f, 0f), IsHostile = true, PartySlot = -1 };

        // 同时挂一个头标追踪槽位，验证 TetherBroken(0) 不跨源误清。
        chasing.OnEventIcon(in ally1, iconId: 172u, targetEntityId: ally1.EntityId, nowSec: 10.0f);
        chasing.OnTethered(in chaserSrc, new ActorTetherEvent { TetherId = 404u, TargetEntityId = ally1.EntityId }, nowSec: 10.0f);

        // 首波首次结算时间应为 10.0 + 6.0 = 16.0s。
        var sinkWave1 = new RecordingSink();
        chasing.Emit(BuildWorld(module, 10.1f, self, [self, ally1, ally2], [self, ally1, ally2, chaserSrc], chaserSrc), sinkWave1);
        Assert.Contains(sinkWave1.Hazards, h => h.OwnerEntityId == ally1.EntityId && MathF.Abs(h.EndSec - 16.0f) < 0.01f);

        // 波次间 TetherBroken(0) 与 TetherBroken(404) 均不应清空追踪槽位。
        chasing.OnUntethered(in chaserSrc, new ActorTetherEvent { TetherId = 0u, TargetEntityId = ally1.EntityId }, nowSec: 16.5f);
        chasing.OnUntethered(in chaserSrc, new ActorTetherEvent { TetherId = 404u, TargetEntityId = ally1.EntityId }, nowSec: 16.6f);

        // 二段连线复用槽位，按 intervalSec=0.7s（17.4s）推进，不得回退到 16.7 + 6.0 = 22.7s。
        chasing.OnTethered(in chaserSrc, new ActorTetherEvent { TetherId = 404u, TargetEntityId = ally2.EntityId }, nowSec: 16.7f);
        var sinkWave2 = new RecordingSink();
        chasing.Emit(BuildWorld(module, 16.8f, self, [self, ally1, ally2], [self, ally1, ally2, chaserSrc], chaserSrc), sinkWave2);
        Assert.Contains(sinkWave2.Hazards, h => h.OwnerEntityId == ally2.EntityId && MathF.Abs(h.EndSec - 17.4f) < 0.01f);
        Assert.DoesNotContain(sinkWave2.Hazards, h => h.OwnerEntityId == ally2.EntityId && h.EndSec > 20.0f);
    }

    [Fact]
    public void WildChargeComponent_DoesNotTreatHostileWithDefaultPartySlotAsPartyLike()
    {
        var module = new TestModule();
        var charge = new WildChargeComponent(module, actionId: 52001u, halfWidthYalms: 4f, lengthYalms: 50f, iconId: 101u, inverse: false);

        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 0f), Role = JobRole.Tank, PartySlot = 0 };
        var target = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(20f, 0f, 0f), Role = JobRole.Healer, PartySlot = 1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(0f, 0f, -20f), IsHostile = true, PartySlot = -1 };
        // 故意不设 PartySlot（struct 默认 0），验证 IsHostile=true 不会被误判为队友。
        var add = new EncounterActor { EntityId = 901UL, PositionYalms = new Vector3(10f, 0f, 0f), IsHostile = true };

        charge.OnEventIcon(in add, iconId: 101u, targetEntityId: target.EntityId, nowSec: 10.0f);
        var sink = new RecordingSink();
        charge.Emit(BuildWorld(module, 10.1f, self, [self, target], [self, target, boss, add], boss), sink);

        // 坦克目标点应落在 add(10,0) -> target(20,0) 连线上（x=14, z=0），而不是 boss(0,-20) -> target(20,0)。
        var goal = Assert.Single(sink.Goals);
        Assert.Equal(14f, goal.TargetXZ.X, precision: 2);
        Assert.Equal(0f, goal.TargetXZ.Y, precision: 2);
    }
}
