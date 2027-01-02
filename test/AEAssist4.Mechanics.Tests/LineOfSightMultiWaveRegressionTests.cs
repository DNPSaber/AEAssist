using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

// Regression tests for overlapping multi-wave LineOfSightAoeComponent casts (Issue #360, D043 Hermes 27836).
public sealed class LineOfSightMultiWaveRegressionTests
{
    private const uint TrueAeroIvLosActionId = 27836u;
    private const uint MeteorDataId = 0x348Cu;
    private const uint KarukeionDataId = 0x348Bu;
    private static readonly Vector2 ArenaCenter = new(0f, -50f);
    private static readonly Vector2 SurvivingMeteorPos = new(-13.02f, -47.01f);
    private static readonly Vector2 BrokenMeteorPos = new(2.98f, -37.00f);

    [Fact]
    public void OverlappingOrthogonalRectLineOfSightPreservesBothWavesAndMergesSameWaveCasters()
    {
        var arenaSpec = ArenaBoundsSpec.Circle(ArenaCenter, 20f);
        var module = new TestEncounterModule(arenaSpec);
        var los = new LineOfSightAoeComponent(
            module,
            actionId: TrueAeroIvLosActionId,
            maxRangeYalms: 50f,
            blockerDataIds: [MeteorDataId],
            mode: LineOfSightMode.Rect,
            safeInsideHitbox: false,
            blockersImpassable: true,
            excludeAnimState2: 1);
        module.ActivateStageComponent(los);

        var survivingMeteor = new EncounterActor
        {
            EntityId = 0x4000447CUL,
            DataId = MeteorDataId,
            PositionYalms = new Vector3(SurvivingMeteorPos.X, 0f, SurvivingMeteorPos.Y),
            HitboxRadius = 2.4f,
            AnimState2 = 0
        };
        var brokenMeteor = new EncounterActor
        {
            EntityId = 0x4000447DUL,
            DataId = MeteorDataId,
            PositionYalms = new Vector3(BrokenMeteorPos.X, 0f, BrokenMeteorPos.Y),
            HitboxRadius = 2.4f,
            AnimState2 = 1
        };

        // 第一波：东侧 4 个 Karukeion 向西 (-PI/2) 读条 27836u。
        var wave1Casters = new[]
        {
            MakeKarukeion(0x4000446AUL, 21.99f, -35.02f),
            MakeKarukeion(0x4000446BUL, 21.99f, -45.03f),
            MakeKarukeion(0x4000446CUL, 21.99f, -55.01f),
            MakeKarukeion(0x4000446DUL, 21.99f, -65.02f)
        };
        for (var i = 0; i < wave1Casters.Length; i++)
        {
            var cast = new ActorCastInfo
            {
                ActionId = TrueAeroIvLosActionId,
                LocationXZ = wave1Casters[i].PosXZ,
                HasLocation = true,
                RotationRad = -MathF.PI * 0.5f,
                EndSec = 3.70f
            };
            los.OnCastStarted(in wave1Casters[i], in cast, nowSec: 0f);
        }

        Assert.True(los.IsCastActive);
        Assert.Equal(4, los.ActiveCount);

        var sink = new RecordingMechanicSink();
        var worldT0 = new EncounterWorldView
        {
            NowSec = 0.5f,
            Player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(-17.04f, 0f, -47.50f) },
            Actors = [survivingMeteor, brokenMeteor, .. wave1Casters],
            Arena = arenaSpec,
            RunState = module.RunState
        };
        module.Emit(in worldT0, sink);

        var singleWave1 = Assert.Single(sink.LineOfSightShelters);
        Assert.Equal(TrueAeroIvLosActionId, singleWave1.Id);
        Assert.Equal(TrueAeroIvLosActionId, singleWave1.ActionId);
        Assert.Equal(-MathF.PI * 0.5f, singleWave1.FacingRad, precision: 3);
        Assert.Equal(3.70f, singleWave1.EndSec, precision: 3);
        Assert.Equal((byte)1, singleWave1.BlockerCount);

        // 第二波在第一波结算前 ~0.68s 开读：北侧 4 个 Karukeion 向南 (0) 读条 27836u。
        var wave2Casters = new[]
        {
            MakeKarukeion(0x40004469UL, -15.03f, -72.01f),
            MakeKarukeion(0x40004466UL, 15.00f, -72.01f),
            MakeKarukeion(0x40004467UL, 4.99f, -72.01f),
            MakeKarukeion(0x40004468UL, -5.02f, -72.01f)
        };
        for (var i = 0; i < wave2Casters.Length; i++)
        {
            var cast = new ActorCastInfo
            {
                ActionId = TrueAeroIvLosActionId,
                LocationXZ = wave2Casters[i].PosXZ,
                HasLocation = true,
                RotationRad = 0f,
                EndSec = 6.72f
            };
            los.OnCastStarted(in wave2Casters[i], in cast, nowSec: 3.02f);
        }

        Assert.Equal(8, los.ActiveCount);
        sink.Clear();
        var worldT3 = worldT0 with
        {
            NowSec = 3.05f,
            Actors = [survivingMeteor, brokenMeteor, .. wave1Casters, .. wave2Casters]
        };
        module.Emit(in worldT3, sink);

        Assert.Equal(2, sink.LineOfSightShelters.Count);
        var w1 = sink.LineOfSightShelters[0];
        var w2 = sink.LineOfSightShelters[1];
        Assert.Equal(TrueAeroIvLosActionId, w1.Id);
        Assert.Equal(TrueAeroIvLosActionId, w1.ActionId);
        Assert.Equal(-MathF.PI * 0.5f, w1.FacingRad, precision: 3);
        Assert.Equal(3.70f, w1.EndSec, precision: 3);

        Assert.NotEqual(w1.Id, w2.Id);
        Assert.Equal(TrueAeroIvLosActionId, w2.ActionId);
        Assert.Equal(0f, w2.FacingRad, precision: 3);
        Assert.Equal(6.72f, w2.EndSec, precision: 3);

        // 第一波结束后，第二波必须完整保留。
        for (var i = 0; i < wave1Casters.Length; i++)
        {
            var fin = new ActorCastInfo { ActionId = TrueAeroIvLosActionId };
            los.OnCastFinished(in wave1Casters[i], in fin, nowSec: 3.70f);
        }

        Assert.True(los.IsCastActive);
        Assert.Equal(4, los.ActiveCount);
        sink.Clear();
        var worldT38 = worldT0 with
        {
            NowSec = 3.80f,
            Actors = [survivingMeteor, brokenMeteor, .. wave2Casters]
        };
        module.Emit(in worldT38, sink);

        var remainingWave2 = Assert.Single(sink.LineOfSightShelters);
        Assert.Equal(TrueAeroIvLosActionId, remainingWave2.Id);
        Assert.Equal(TrueAeroIvLosActionId, remainingWave2.ActionId);
        Assert.Equal(0f, remainingWave2.FacingRad, precision: 3);
        Assert.Equal(6.72f, remainingWave2.EndSec, precision: 3);

        // 第二波全部结束后清空。
        for (var i = 0; i < wave2Casters.Length; i++)
        {
            var fin = new ActorCastInfo { ActionId = TrueAeroIvLosActionId };
            los.OnCastFinished(in wave2Casters[i], in fin, nowSec: 6.72f);
        }

        Assert.False(los.IsCastActive);
        Assert.Equal(0, los.ActiveCount);
        sink.Clear();
        module.Emit(in worldT38, sink);
        Assert.Empty(sink.LineOfSightShelters);
    }

    [Fact]
    public void UpdateKeepsActiveLineOfSightAliveWhileCasterIsStillCastingPastNominalEndSec()
    {
        var arenaSpec = ArenaBoundsSpec.Circle(ArenaCenter, 20f);
        var module = new TestEncounterModule(arenaSpec);
        var los = new LineOfSightAoeComponent(
            module,
            actionId: TrueAeroIvLosActionId,
            maxRangeYalms: 50f,
            blockerDataIds: [MeteorDataId],
            mode: LineOfSightMode.Rect,
            excludeAnimState2: 1);
        module.ActivateStageComponent(los);

        var caster = MakeKarukeion(0x4000446BUL, 21.99f, -45.03f);
        var cast = new ActorCastInfo
        {
            ActionId = TrueAeroIvLosActionId,
            LocationXZ = caster.PosXZ,
            HasLocation = true,
            RotationRad = -MathF.PI * 0.5f,
            EndSec = 3.70f
        };
        los.OnCastStarted(in caster, in cast, nowSec: 0f);

        // 客户端读条已过标称 EndSec + 0.15f，但施法者仍在读同一技能。
        var stillCasting = caster with
        {
            IsCasting = true,
            CastActionId = TrueAeroIvLosActionId,
            CastRemainingSec = 0.02f
        };
        var worldStill = new EncounterWorldView
        {
            NowSec = 3.90f,
            Actors = [stillCasting],
            Arena = arenaSpec,
            RunState = module.RunState
        };
        los.Update(in worldStill);

        Assert.True(los.IsCastActive);
        var sink = new RecordingMechanicSink();
        module.Emit(in worldStill, sink);
        var renewed = Assert.Single(sink.LineOfSightShelters);
        Assert.True(renewed.EndSec > worldStill.NowSec);

        // 施法者停止读条且超过续期后的 EndSec + 0.15f 后正常过期清理。
        var stopped = caster with { IsCasting = false, CastActionId = 0u, CastRemainingSec = 0f };
        var worldExpired = worldStill with
        {
            NowSec = renewed.EndSec + 0.20f,
            Actors = [stopped]
        };
        los.Update(in worldExpired);
        Assert.False(los.IsCastActive);
    }

    [Fact]
    public void SolverHoldsInsideFirstWaveMeteorShadowUntilFirstWaveResolvesThenMovesToSecondWaveShadow()
    {
        var arenaSpec = ArenaBoundsSpec.Circle(ArenaCenter, 20f);
        var domain = WalkableDomain.FromArena(arenaSpec.ToArenaBounds());
        var module = new TestEncounterModule(arenaSpec);
        var los = new LineOfSightAoeComponent(
            module,
            actionId: TrueAeroIvLosActionId,
            maxRangeYalms: 50f,
            blockerDataIds: [MeteorDataId],
            mode: LineOfSightMode.Rect,
            safeInsideHitbox: false,
            blockersImpassable: true,
            excludeAnimState2: 1);
        module.ActivateStageComponent(los);

        var meteor = new EncounterActor
        {
            EntityId = 0x4000447CUL,
            DataId = MeteorDataId,
            PositionYalms = new Vector3(SurvivingMeteorPos.X, 0f, SurvivingMeteorPos.Y),
            HitboxRadius = 2.4f,
            AnimState2 = 0
        };
        var wave1Caster = MakeKarukeion(0x4000446BUL, 21.99f, -45.03f);
        var wave2Caster = MakeKarukeion(0x40004469UL, -15.03f, -72.01f);
        var w1Cast = new ActorCastInfo
        {
            ActionId = TrueAeroIvLosActionId,
            LocationXZ = wave1Caster.PosXZ,
            HasLocation = true,
            RotationRad = -MathF.PI * 0.5f,
            EndSec = 3.70f
        };
        var w2Cast = new ActorCastInfo
        {
            ActionId = TrueAeroIvLosActionId,
            LocationXZ = wave2Caster.PosXZ,
            HasLocation = true,
            RotationRad = 0f,
            EndSec = 6.72f
        };
        los.OnCastStarted(in wave1Caster, in w1Cast, nowSec: 0f);
        los.OnCastStarted(in wave2Caster, in w2Cast, nowSec: 3.02f);

        // 玩家在 t=3.05s 已处于第一波陨石西侧阴影安全区 (-17.04, -47.50)。
        var playerPos = new Vector2(-17.04f, -47.50f);
        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView
        {
            NowSec = 3.05f,
            Player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) },
            Actors = [meteor, wave1Caster, wave2Caster],
            Arena = arenaSpec,
            RunState = module.RunState
        };
        module.Emit(in world, sink);
        Assert.Equal(2, sink.LineOfSightShelters.Count);

        var wave1Hazard = sink.LineOfSightShelters[0].ToHazardPrimitive();
        var wave2Hazard = sink.LineOfSightShelters[1].ToHazardPrimitive();
        Assert.True(wave1Hazard.SignedDistance(playerPos) >= 0f);
        Assert.True(wave2Hazard.SignedDistance(playerPos) < 0f);

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var player = SolverPlayerState.Standing(playerPos, 6.0f);
        var bothHazards = new[] { wave1Hazard, wave2Hazard };

        var resOverlap = solver.Solve(ws, in domain, bothHazards, GoalSpec.None(), in player, nowSec: 3.05f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, resOverlap.Tier);
        if (resOverlap.NeedsMove)
        {
            Assert.True(resOverlap.HasSippWait);
            Assert.True(resOverlap.WaitDurationSec > 0.2f);
            Assert.True(wave1Hazard.SignedDistance(resOverlap.NextWaypoint) >= 0f);
            Assert.True(Vector2.Distance(playerPos, resOverlap.NextWaypoint) <= 1.0f);
        }

        // 第一波结算完成后，仅剩第二波，玩家应立即移向陨石南侧阴影安全区。
        var fin = new ActorCastInfo { ActionId = TrueAeroIvLosActionId };
        los.OnCastFinished(in wave1Caster, in fin, nowSec: 3.70f);
        sink.Clear();
        var worldAfterWave1 = world with { NowSec = 3.80f, Actors = [meteor, wave2Caster] };
        module.Emit(in worldAfterWave1, sink);
        var onlyWave2 = Assert.Single(sink.LineOfSightShelters).ToHazardPrimitive();

        var wave2Only = new[] { onlyWave2 };
        var resWave2 = solver.Solve(ws, in domain, wave2Only, GoalSpec.None(), in player, nowSec: 3.80f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, resWave2.Tier);
        Assert.True(resWave2.NeedsMove);
        Assert.True(onlyWave2.SignedDistance(resWave2.TargetPoint) >= 0f);
        Assert.True(resWave2.TargetPoint.Y > SurvivingMeteorPos.Y + 2.4f);
    }

    [Fact]
    public void RadialLineOfSightFromDistinctCastersDoesNotMergeDifferentOrigins()
    {
        var arenaSpec = ArenaBoundsSpec.Circle(Vector2.Zero, 25f);
        var module = new TestEncounterModule(arenaSpec);
        var los = new LineOfSightAoeComponent(
            module,
            actionId: 43330u,
            maxRangeYalms: 40f,
            blockerDataIds: [MeteorDataId],
            mode: LineOfSightMode.Radial);
        module.ActivateStageComponent(los);

        var casterA = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(-8f, 0f, 0f) };
        var casterB = new EncounterActor { EntityId = 102UL, PositionYalms = new Vector3(8f, 0f, 0f) };
        var castA = new ActorCastInfo { ActionId = 43330u, LocationXZ = casterA.PosXZ, HasLocation = true, EndSec = 5.0f };
        var castB = new ActorCastInfo { ActionId = 43330u, LocationXZ = casterB.PosXZ, HasLocation = true, EndSec = 5.0f };

        los.OnCastStarted(in casterA, in castA, nowSec: 0f);
        los.OnCastStarted(in casterB, in castB, nowSec: 0f);

        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView
        {
            NowSec = 0.5f,
            Actors = [casterA, casterB],
            Arena = arenaSpec,
            RunState = module.RunState
        };
        module.Emit(in world, sink);
        Assert.Equal(2, sink.LineOfSightShelters.Count);
        Assert.Equal(43330u, sink.LineOfSightShelters[0].ActionId);
        Assert.Equal(43330u, sink.LineOfSightShelters[1].ActionId);

        // 仅取消/击杀 casterA 不得影响 casterB。
        los.OnCastCancelled(in casterA, in castA, nowSec: 1.0f);
        Assert.True(los.IsCastActive);
        Assert.Equal(1, los.ActiveCount);
        sink.Clear();
        module.Emit(in world, sink);
        var onlyB = Assert.Single(sink.LineOfSightShelters);
        Assert.Equal(casterB.EntityId, onlyB.OwnerEntityId);

        // 击杀 casterB 后清空。
        los.OnActorDeath(in casterB, nowSec: 1.5f);
        Assert.False(los.IsCastActive);
        Assert.Equal(0, los.ActiveCount);
    }

    [Fact]
    public void GateMapEffectClosedSuppressesZeroBlockerEmissionUntilOpened()
    {
        var arenaSpec = ArenaBoundsSpec.Circle(new Vector2(11f, -490f), 19.5f);
        var module = new TestEncounterModule(arenaSpec);
        var los = new LineOfSightAoeComponent(
            module,
            actionId: 25702u,
            maxRangeYalms: 60f,
            blockerDataIds: [0x3470u],
            mode: LineOfSightMode.Radial,
            safeInsideHitbox: false,
            blockersImpassable: true,
            gateMapEffectIndex: 0x05,
            gateMapEffectState: 0x00020001u,
            defaultDurationSec: 32f,
            blockerShadowRadiusScale: 0.55f);
        module.ActivateStageComponent(los);

        var boss = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(11f, -236f, -510f) };
        var cast = new ActorCastInfo { ActionId = 25702u, LocationXZ = boss.PosXZ, HasLocation = true, EndSec = 32f };
        var ice = new EncounterActor { EntityId = 2UL, DataId = 0x3470u, PositionYalms = new Vector3(11f, -236f, -490f), HitboxRadius = 6.5f };
        los.OnCastStarted(in boss, in cast, nowSec: 0f);

        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView
        {
            NowSec = 1.0f,
            Actors = [boss, ice],
            Arena = arenaSpec,
            RunState = module.RunState
        };

        // 门控尚未打开时不得提前发射零掩体必死 AoE。
        module.Emit(in world, sink);
        Assert.Empty(sink.LineOfSightShelters);

        // 收到匹配 MapEffect 后正常发射带遮挡体与缩放系数的危险。
        los.OnMapEffect(new MapEffectEvent { Index = 0x05, State = 0x00020001u });
        sink.Clear();
        module.Emit(in world, sink);
        var emitted = Assert.Single(sink.LineOfSightShelters);
        Assert.Equal(1, emitted.BlockerCount);
        Assert.Equal(0.55f, emitted.BlockerShadowRadiusScale, precision: 3);
    }

    [Fact]
    public void BlockerShadowRadiusScaleNarrowsShadowAngleWhileKeepingCollisionAndEscapeCandidates()
    {
        var origin = new Vector2(11f, -510f);
        var icePos = new Vector2(11f, -490f);
        var blockers = default(LineOfSightBlockerBuffer16);
        blockers[0] = new LineOfSightBlocker(icePos, 6.5f);
        var spec = new LineOfSightShelterSpec
        {
            Id = 25702u,
            ActionId = 25702u,
            Mode = LineOfSightMode.Radial,
            OriginXZ = origin,
            MaxRangeYalms = 60f,
            StartSec = 31.65f,
            EndSec = 32f,
            SafeInsideHitbox = false,
            BlockersImpassable = true,
            BlockerShadowRadiusScale = 0.55f,
            DangerWeight = 6f,
            TargetPartyMask = PartyBitMask.All8,
            Blockers = blockers,
            BlockerCount = 1
        };

        // 验证 HazardGeometrySoa 写入与 ReadPrimitive 往返不丢失 BlockerShadowRadiusScale。
        var soa = new HazardGeometrySoa(capacity: 8, polygonPoolCapacity: 0, loSPoolCapacity: 4, preImagePoolCapacity: 0);
        soa.CopyFrom([spec.ToHazardPrimitive()]);
        var roundTrip = soa.ReadPrimitive(0);
        Assert.Equal(0.55f, roundTrip.LoSBlockerShadowRadiusScale, precision: 3);

        // 碰撞圆洞内（距冰柱中心 < 6.5f）仍判不安全。
        Assert.True(roundTrip.SignedDistance(icePos + new Vector2(0f, 3f)) < 0f);
        // 实测必死外沿 (17.698, -487.644) 与惊险擦边 (17.113, -485.697) 均返回负 SDF。
        Assert.True(roundTrip.SignedDistance(new Vector2(17.698f, -487.644f)) < 0f);
        Assert.True(roundTrip.SignedDistance(new Vector2(17.113f, -485.697f)) < 0f);
        // 冰柱正后方核心阴影区 (11.1, -482.3) 返回正 SDF。
        Assert.True(roundTrip.SignedDistance(new Vector2(11.1f, -482.3f)) > 0f);

        // 逃生候选仍严格基于真实碰撞半径 6.5f 置于冰柱正南后方。
        Span<Vector2> candidates = stackalloc Vector2[8];
        var count = roundTrip.EmitAnalyticalFeaturePoints(new Vector2(18.178f, -491.192f), 0.25f, candidates);
        Assert.True(count > 0);
        Assert.True(Vector2.Distance(candidates[0], icePos) >= 6.5f);
        Assert.True(candidates[0].Y > icePos.Y + 6.5f);
    }

    [Fact]
    public void BlockerFilter_AliveOnlyIgnoresDead_PreferDeadOrUntargetableUsesCorpsesAndFallsBack()
    {
        const uint aidQuarrySwamp = 42285u;
        const uint oidBlooming = 0x4782u;
        var p1Arena = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f);

        // 复现 M7N 76.27s 日志坐标与实体属性：4 只已击杀不可选中花芽尸体（Hitbox=3.4）。
        var boss = new EncounterActor { EntityId = 1UL, DataId = 0x4781u, PositionYalms = new Vector3(93.492f, 0f, 105.18f), HitboxRadius = 7f };
        var cast = new ActorCastInfo { ActionId = aidQuarrySwamp, LocationXZ = boss.PosXZ, HasLocation = true, EndSec = 4.0f };
        var deadAdds = new EncounterActor[]
        {
            boss,
            new() { EntityId = 11UL, DataId = oidBlooming, PositionYalms = new Vector3(101.091f, 0f, 104.936f), HitboxRadius = 3.4f, IsDead = true, IsTargetable = false },
            new() { EntityId = 12UL, DataId = oidBlooming, PositionYalms = new Vector3(92.973f, 0f, 98.527f), HitboxRadius = 3.4f, IsDead = true, IsTargetable = false },
            new() { EntityId = 13UL, DataId = oidBlooming, PositionYalms = new Vector3(99.504f, 0f, 98.497f), HitboxRadius = 3.4f, IsDead = true, IsTargetable = false },
            new() { EntityId = 14UL, DataId = oidBlooming, PositionYalms = new Vector3(93.614f, 0f, 92.607f), HitboxRadius = 3.4f, IsDead = true, IsTargetable = false }
        };

        // 1) 默认 AliveOnly 必须忽略全部死亡实体。
        var modAlive = new TestEncounterModule(p1Arena);
        var losAlive = new LineOfSightAoeComponent(modAlive, aidQuarrySwamp, 60f, [oidBlooming], mode: LineOfSightMode.Radial);
        modAlive.ActivateStageComponent(losAlive);
        losAlive.OnCastStarted(in boss, in cast, nowSec: 0f);
        var sinkAlive = new RecordingMechanicSink();
        var worldDead = new EncounterWorldView { NowSec = 0.1f, Actors = deadAdds, Arena = p1Arena, RunState = modAlive.RunState };
        modAlive.Emit(in worldDead, sinkAlive);
        Assert.Equal(0, Assert.Single(sinkAlive.LineOfSightShelters).BlockerCount);

        // 2) PreferDeadOrUntargetable + blockersImpassable: false 识别全部 4 只花芽尸体并求解至掩体后方。
        var modDead = new TestEncounterModule(p1Arena);
        var losDead = new LineOfSightAoeComponent(
            modDead, aidQuarrySwamp, 60f, [oidBlooming],
            mode: LineOfSightMode.Radial,
            blockersImpassable: false,
            blockerFilter: LineOfSightBlockerFilter.PreferDeadOrUntargetable);
        modDead.ActivateStageComponent(losDead);
        losDead.OnCastStarted(in boss, in cast, nowSec: 0f);
        var sinkDead = new RecordingMechanicSink();
        var worldDead2 = new EncounterWorldView { NowSec = 0.1f, Actors = deadAdds, Arena = p1Arena, RunState = modDead.RunState };
        modDead.Emit(in worldDead2, sinkDead);
        var shelter = Assert.Single(sinkDead.LineOfSightShelters);
        Assert.Equal(4, shelter.BlockerCount);
        Assert.False(shelter.BlockersImpassable);

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(p1Arena.ToArenaBounds());
        var hazards = new[] { shelter.ToHazardPrimitive() };
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var player = SolverPlayerState.Standing(new Vector2(103.256f, 93.797f), 6.0f);
        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0.1f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(hazards[0].SignedDistance(res.TargetPoint) >= 0f, $"Expected safe shelter behind add, got {res.TargetPoint}");
        Assert.True(res.TargetPoint.X < 118f, $"Must shelter behind add instead of fleeing to arena corner {res.TargetPoint}");

        // 3) 场上同时存在存活与死亡实体时优先死亡/不可选中实体；若全为存活实体则回退至存活实体。
        var mixedAdds = new EncounterActor[]
        {
            boss,
            new() { EntityId = 21UL, DataId = oidBlooming, PositionYalms = new Vector3(105f, 0f, 100f), HitboxRadius = 3.4f, IsDead = false, IsTargetable = true },
            new() { EntityId = 22UL, DataId = oidBlooming, PositionYalms = new Vector3(95f, 0f, 95f), HitboxRadius = 3.4f, IsDead = true, IsTargetable = false }
        };
        sinkDead.Clear();
        modDead.Emit(new EncounterWorldView { NowSec = 0.1f, Actors = mixedAdds, Arena = p1Arena, RunState = modDead.RunState }, sinkDead);
        var mixedShelter = Assert.Single(sinkDead.LineOfSightShelters);
        Assert.Equal(1, mixedShelter.BlockerCount);
        Assert.Equal(new Vector2(95f, 95f), mixedShelter.Blockers[0].CenterXZ);

        var onlyAlive = new EncounterActor[]
        {
            boss,
            new() { EntityId = 31UL, DataId = oidBlooming, PositionYalms = new Vector3(105f, 0f, 100f), HitboxRadius = 3.4f, IsDead = false, IsTargetable = true }
        };
        sinkDead.Clear();
        modDead.Emit(new EncounterWorldView { NowSec = 0.1f, Actors = onlyAlive, Arena = p1Arena, RunState = modDead.RunState }, sinkDead);
        var fallbackShelter = Assert.Single(sinkDead.LineOfSightShelters);
        Assert.Equal(1, fallbackShelter.BlockerCount);
        Assert.Equal(new Vector2(105f, 100f), fallbackShelter.Blockers[0].CenterXZ);

        // 4) 复现 M7N 319.75s P3 场景：Boss (99.99, 4.99)，玩家 (107.12, 6.95)。
        var p3Arena = ArenaBoundsSpec.Rect(new Vector2(100f, 5f), 20f, 20f);
        var p3Boss = new EncounterActor { EntityId = 1UL, DataId = 0x4781u, PositionYalms = new Vector3(99.992f, -200f, 4.99f), HitboxRadius = 7f };
        var p3Cast = new ActorCastInfo { ActionId = aidQuarrySwamp, LocationXZ = p3Boss.PosXZ, HasLocation = true, EndSec = 4.0f };
        var p3Adds = new EncounterActor[]
        {
            p3Boss,
            new() { EntityId = 41UL, DataId = oidBlooming, PositionYalms = new Vector3(105.18f, -200f, 12.253f), HitboxRadius = 3.4f, IsDead = true, IsTargetable = false },
            new() { EntityId = 42UL, DataId = oidBlooming, PositionYalms = new Vector3(116.472f, -200f, -0.504f), HitboxRadius = 3.4f, IsDead = true, IsTargetable = false },
            new() { EntityId = 43UL, DataId = oidBlooming, PositionYalms = new Vector3(108.781f, -200f, 8.652f), HitboxRadius = 3.4f, IsDead = true, IsTargetable = false },
            new() { EntityId = 44UL, DataId = oidBlooming, PositionYalms = new Vector3(109.026f, -200f, 3.555f), HitboxRadius = 3.4f, IsDead = true, IsTargetable = false }
        };
        var modP3 = new TestEncounterModule(p3Arena);
        var losP3 = new LineOfSightAoeComponent(
            modP3, aidQuarrySwamp, 60f, [oidBlooming],
            mode: LineOfSightMode.Radial,
            blockersImpassable: false,
            blockerFilter: LineOfSightBlockerFilter.PreferDeadOrUntargetable);
        modP3.ActivateStageComponent(losP3);
        losP3.OnCastStarted(in p3Boss, in p3Cast, nowSec: 0f);
        var sinkP3 = new RecordingMechanicSink();
        modP3.Emit(new EncounterWorldView { NowSec = 0.1f, Actors = p3Adds, Arena = p3Arena, RunState = modP3.RunState }, sinkP3);
        var p3Shelter = Assert.Single(sinkP3.LineOfSightShelters);
        Assert.Equal(4, p3Shelter.BlockerCount);
        var p3Hazards = new[] { p3Shelter.ToHazardPrimitive() };
        var p3Domain = WalkableDomain.FromArena(p3Arena.ToArenaBounds());
        var p3Res = solver.Solve(ws, in p3Domain, p3Hazards, GoalSpec.None(), SolverPlayerState.Standing(new Vector2(107.118f, 6.949f), 6.0f), nowSec: 0.1f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, p3Res.Tier);
        Assert.True(p3Hazards[0].SignedDistance(p3Res.TargetPoint) >= 0f);
    }

    private static EncounterActor MakeKarukeion(ulong entityId, float x, float z) =>
        new()
        {
            EntityId = entityId,
            DataId = KarukeionDataId,
            PositionYalms = new Vector3(x, 0f, z)
        };
}
