using System.Numerics;
using System.Runtime.CompilerServices;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>Wave 3 场地拓扑解析、内联危险元数据、移动球体组件与击退基类统一回归测试。</summary>
public sealed class Wave3ArenaAndComponentsTests
{
    private sealed class TestModule(ArenaBoundsSpec defaultBounds) : EncounterModule(defaultBounds)
    {
    }

    [Fact]
    public void HazardPrimitive_InlinesMetadataAndPreservesFromSpecs()
    {
        var spec = HazardSpec.Circle(
            new Vector2(3f, 4f),
            radiusYalms: 6f,
            startSec: 1f,
            endSec: 4f,
            id: 42u,
            actionId: 12345u) with
        {
            KnockbackDependent = true
        };

        var prim = spec.ToPrimitive();
        Assert.Equal(42u, prim.Id);
        Assert.Equal(12345u, prim.ActionId);
        Assert.True(prim.KnockbackDependent);
        Assert.Equal(HazardSourceKind.Declarative, prim.SourceKind);

        var updated = prim with { SourceKind = HazardSourceKind.AutoCast };
        Assert.Equal(HazardSourceKind.AutoCast, updated.SourceKind);
        Assert.Equal(12345u, updated.ActionId);

        var losSpec = new LineOfSightShelterSpec
        {
            Id = 77u,
            ActionId = 9988u,
            Mode = LineOfSightMode.Radial,
            OriginXZ = Vector2.Zero,
            StartSec = 0f,
            EndSec = 3f
        };
        var losPrim = losSpec.ToHazardPrimitive();
        Assert.Equal(9988u, losPrim.ActionId);
        Assert.Equal(77u, losPrim.Id);

        // 确保内联元数据后原语尺寸仍保持紧凑受控（零堆分配值类型）。
        Assert.True(Unsafe.SizeOf<HazardPrimitive>() <= 1024);
    }

    [Fact]
    public void ArenaTopologyResolver_ResolvesModifierDeathwallAndDeterministicFingerprint()
    {
        var resolver = new ArenaTopologyResolver();
        var baseArena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var modArena = ArenaBounds.CreateRect(new Vector2(2f, 0f), 15f, 15f);
        var deathwall = ArenaBounds.CreateCircle(Vector2.Zero, 18f);
        var unbounded = ArenaBounds.CreateUnbounded();

        var r1 = resolver.Resolve(in baseArena, hasArenaModifier: false, in unbounded, in unbounded);
        Assert.True(r1.Changed);
        Assert.True(r1.HasEffectiveBoundary);
        Assert.Equal(ArenaBoundsKind.Circle, r1.EffectiveArena.Kind);
        Assert.Equal(ArenaTopologyResolver.ComputeArenaFingerprint(in baseArena), ArenaTopologyResolver.ComputeArenaFingerprint(in baseArena));

        var r1Repeat = resolver.Resolve();
        Assert.False(r1Repeat.Changed);
        Assert.Equal(r1.ArenaFingerprint, r1Repeat.ArenaFingerprint);

        resolver.SetArenaModifier(in modArena);
        var r2 = resolver.Resolve();
        Assert.True(r2.Changed);
        Assert.Equal(ArenaBoundsKind.Rect, r2.EffectiveArena.Kind);
        Assert.NotEqual(r1.ArenaFingerprint, r2.ArenaFingerprint);

        resolver.SetLearnedDeathwall(in deathwall);
        var r3 = resolver.Resolve();
        Assert.True(r3.Changed);
        Assert.NotEqual(r2.ArenaFingerprint, r3.ArenaFingerprint);

        resolver.ClearArenaModifier();
        var r4 = resolver.Resolve();
        Assert.True(r4.Changed);
        Assert.Equal(ArenaBoundsKind.Circle, r4.EffectiveArena.Kind);

        var unboundedDomain = WalkableDomain.FromArena(unbounded);
        Assert.False(unboundedDomain.HasEffectiveBoundary);

        var learnedOnlyDomain = new WalkableDomain(unbounded, null, null, deathwall);
        Assert.True(learnedOnlyDomain.HasEffectiveBoundary);

        var corridorOnlyDomain = WalkableDomain.FromCorridor(new RollingWalkablePatch());
        Assert.True(corridorOnlyDomain.HasWalkableConstraint);
        Assert.False(corridorOnlyDomain.HasEffectiveBoundary);
    }

    [Fact]
    public void EncounterModule_SingleSlotSetAndClearArenaModifier_DrivesEmitAuthoritatively()
    {
        var defaultBounds = ArenaBoundsSpec.Circle(Vector2.Zero, 20f);
        var shrunkBounds = ArenaBoundsSpec.Circle(Vector2.Zero, 12f);
        var module = new TestModule(defaultBounds);
        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView { NowSec = 1f, PlayerSlot = 0, RunState = module.RunState };

        Assert.Equal(20f, module.EffectiveBounds.HalfWidthOrRadius);

        module.SetArenaModifier(in shrunkBounds);
        Assert.Equal(12f, module.EffectiveBounds.HalfWidthOrRadius);
        module.Emit(in world, sink);
        Assert.Equal(12f, sink.LastArena.HalfWidthOrRadius);

        module.ClearArenaModifier();
        Assert.Equal(20f, module.EffectiveBounds.HalfWidthOrRadius);
        module.Emit(in world, sink);
        Assert.Equal(20f, sink.LastArena.HalfWidthOrRadius);
    }

    [Fact]
    public void MovingOrbComponent_RegistersIdExtrapolatesVelocityPrunesAndAllocatesZero()
    {
        var module = new TestModule(ArenaBoundsSpec.Circle(Vector2.Zero, 20f));
        var orbComp = module.ActivatePersistentComponent(new MovingOrbComponent(
            module,
            orbDataIds: [0x1234u],
            radiusYalms: 2.5f,
            actionId: 45678u,
            maxLifetimeSec: 5f,
            speedHintYalmsPerSec: 4f,
            sweepHorizonSec: 1.5f));

        var sink = new RecordingMechanicSink();
        orbComp.RegisterOwnedIds(sink);
        Assert.Contains(45678u, sink.OwnedActionIds);

        var orbActor = new EncounterActor
        {
            EntityId = 0xAA01UL,
            DataId = 0x1234u,
            PositionYalms = Vector3.Zero,
            FacingRad = 0f // +Z
        };
        orbComp.OnActorCreated(in orbActor, nowSec: 0f);
        Assert.Equal(1, orbComp.ActiveOrbCount);

        var w0 = new EncounterWorldView { NowSec = 0.5f, PlayerSlot = 0, RunState = module.RunState };
        sink.Hazards.Clear();
        orbComp.Emit(in w0, sink);
        Assert.Equal(2, sink.Hazards.Count);
        Assert.Equal(HazardShape.Circle, sink.Hazards[0].Shape);
        Assert.True(sink.Hazards[0].IsMovingOrRotating);
        Assert.Equal(45678u, sink.Hazards[0].ActionId);
        Assert.True(Vector2.Distance(new Vector2(0f, 2f), sink.Hazards[0].OriginXZ) < 0.05f);
        Assert.Equal(HazardShape.Capsule, sink.Hazards[1].Shape);
        Assert.True(Vector2.Distance(new Vector2(0f, 8f), sink.Hazards[1].SecondaryXZ) < 0.05f);

        // 稳态零堆分配验证（预热后测量）。
        for (var i = 0; i < 4; i++)
        {
            sink.Hazards.Clear();
            var wWarm = new EncounterWorldView { NowSec = 0.6f + (i * 0.05f), PlayerSlot = 0, RunState = module.RunState };
            orbComp.Update(in wWarm);
            orbComp.Emit(in wWarm, sink);
        }
        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 32; i++)
        {
            sink.Hazards.Clear();
            var wLoop = new EncounterWorldView { NowSec = 1.0f + (i * 0.05f), PlayerSlot = 0, RunState = module.RunState };
            orbComp.Update(in wLoop);
            orbComp.Emit(in wLoop, sink);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;
        Assert.Equal(0L, allocated);

        // 过期自动裁剪。
        var wExpired = new EncounterWorldView { NowSec = 6.0f, PlayerSlot = 0, RunState = module.RunState };
        orbComp.Update(in wExpired);
        Assert.Equal(0, orbComp.ActiveOrbCount);

        // 死亡即时移除。
        orbComp.OnActorCreated(in orbActor, nowSec: 6.5f);
        Assert.Equal(1, orbComp.ActiveOrbCount);
        orbComp.OnActorDeath(in orbActor, nowSec: 7.0f);
        Assert.Equal(0, orbComp.ActiveOrbCount);
    }

    [Fact]
    public void KnockbackAndKnockbackComponent_ShareBaseAndEmitIdenticalKinematics()
    {
        var bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 20f);
        var module = new TestModule(bounds);
        var kb = new Knockback(module, actionId: 7777u, distanceYalms: 15f, isRadial: true, stopAtWall: true);
        var kbComp = new KnockbackComponent(module, actionId: 7777u, distanceYalms: 15f, isRadial: true, stopAtWall: true);

        Assert.IsAssignableFrom<KnockbackComponentBase>(kb);
        Assert.IsAssignableFrom<KnockbackComponentBase>(kbComp);

        var caster = new EncounterActor { EntityId = 0x10UL, PositionYalms = Vector3.Zero };
        var cast = new ActorCastInfo { ActionId = 7777u, EndSec = 4f };
        var world = new EncounterWorldView { NowSec = 1f, PlayerSlot = 0, RunState = module.RunState };

        kb.OnCastStarted(in caster, in cast, nowSec: 1f);
        kbComp.OnCastStarted(in caster, in cast, nowSec: 1f);

        var sinkA = new RecordingMechanicSink();
        var sinkB = new RecordingMechanicSink();
        kb.Emit(in world, sinkA);
        kbComp.Emit(in world, sinkB);

        var specA = Assert.Single(sinkA.Kinematics);
        var specB = Assert.Single(sinkB.Kinematics);
        Assert.Equal(specA.ActionId, specB.ActionId);
        Assert.Equal(specA.DistanceYalms, specB.DistanceYalms);
        Assert.Equal(specA.IsRadial, specB.IsRadial);
        Assert.Equal(specA.StopAtWall, specB.StopAtWall);

        var legacy = KnockbackComponent.CreateLegacy(module, actionId: 8888u, distanceYalms: 10f, hasSafeWall: true, safeWallDirectionRad: 0f);
        Assert.True(legacy.HasSafeWalls);
        Assert.Equal(1, legacy.SafeWallCount);
        Assert.True(legacy.StopAtWall);
    }

    [Fact]
    public void EncounterModule_Emit_FlushesArenaBoundsWhenComponentMutatesModifierDuringEmit()
    {
        var defaultBounds = ArenaBoundsSpec.Circle(Vector2.Zero, 20f);
        var shrunkBounds = ArenaBoundsSpec.Circle(Vector2.Zero, 10f);
        var module = new MutateInEmitModule(defaultBounds, shrunkBounds);
        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView { NowSec = 1f, PlayerSlot = 0, RunState = module.RunState };

        module.Emit(in world, sink);
        Assert.Equal(10f, sink.LastArena.HalfWidthOrRadius, precision: 2);
    }

    [Fact]
    public void EncounterWorldTracker_PrunesTethersOnDeathAndWipe_AndClampsRawCastEndSec()
    {
        var module = new TestModule(ArenaBoundsSpec.Circle(Vector2.Zero, 20f));
        var tracker = new EncounterWorldTracker();

        // 1. 死亡与灭团均须清理活跃连线表。
        var evTether = new AEAssist4.CombatRoutine.Contracts.CombatEvent(
            AEAssist4.CombatRoutine.Contracts.CombatEventKind.Tether,
            ActorObjectId: 100UL,
            ActionId: 57u,
            ObservedAtMs: 1_000L,
            SourceOrdinal: 1,
            SourceSequence: 1UL,
            TargetObjectId: 1UL);
        var entityAlive = new AEAssist4.CombatRoutine.Contracts.EntitySnapshot
        {
            ObjectId = 100UL,
            Category = AEAssist4.CombatRoutine.Contracts.CombatEntityCategory.Hostile,
            IsHostile = true,
            IsDead = false,
            CurrentHp = 1000,
            MaxHp = 1000
        };
        var frameAlive = new AEAssist4.CombatRoutine.Contracts.CombatFrame
        {
            Header = new AEAssist4.CombatRoutine.Contracts.CombatFrameHeader(1_000L, 999u, 1),
            Player = new AEAssist4.CombatRoutine.Contracts.PlayerSnapshot { ObjectId = 1UL },
            Entities = new[] { entityAlive },
            Events = new AEAssist4.CombatRoutine.Contracts.CombatEventBatch(1_000L, 1_000L, new AEAssist4.CombatRoutine.Contracts.EventLoss(AEAssist4.CombatRoutine.Contracts.EventLossKind.Complete, null), new[] { evTether })
        };
        tracker.ProcessFrame(in frameAlive, module);
        Assert.Equal(1, tracker.ActiveTetherCount);

        var entityDead = entityAlive with { IsDead = true, CurrentHp = 0 };
        var frameDead = frameAlive with
        {
            Header = new AEAssist4.CombatRoutine.Contracts.CombatFrameHeader(1_100L, 999u, 2),
            Entities = new[] { entityDead },
            Events = default
        };
        tracker.ProcessFrame(in frameDead, module);
        Assert.Equal(0, tracker.ActiveTetherCount);

        // 再建一条连线并通过 0x40000005 DirectorUpdate 灭团清理。
        var frameReTether = frameAlive with
        {
            Header = new AEAssist4.CombatRoutine.Contracts.CombatFrameHeader(2_000L, 999u, 3),
            Events = new AEAssist4.CombatRoutine.Contracts.CombatEventBatch(
                2_000L,
                2_000L,
                new AEAssist4.CombatRoutine.Contracts.EventLoss(AEAssist4.CombatRoutine.Contracts.EventLossKind.Complete, null),
                new[] { evTether with { ObservedAtMs = 2_000L, SourceSequence = 2UL } })
        };
        tracker.ProcessFrame(in frameReTether, module);
        Assert.Equal(1, tracker.ActiveTetherCount);

        var evWipe = new AEAssist4.CombatRoutine.Contracts.CombatEvent(
            AEAssist4.CombatRoutine.Contracts.CombatEventKind.DirectorUpdate,
            ActorObjectId: 0x80034000UL,
            ActionId: 0x40000005u,
            ObservedAtMs: 2_500L,
            SourceOrdinal: 1,
            SourceSequence: 3UL);
        var frameWipe = frameAlive with
        {
            Header = new AEAssist4.CombatRoutine.Contracts.CombatFrameHeader(2_500L, 999u, 4),
            Events = new AEAssist4.CombatRoutine.Contracts.CombatEventBatch(
                2_500L,
                2_500L,
                new AEAssist4.CombatRoutine.Contracts.EventLoss(AEAssist4.CombatRoutine.Contracts.EventLossKind.Complete, null),
                new[] { evWipe })
        };
        tracker.ProcessFrame(in frameWipe, module);
        Assert.Equal(0, tracker.ActiveTetherCount);

        // 2. BuildCastInfo 在延迟末帧（CastRemainingSec=0, EffectiveResolveRemainingSec=0.3）不得回退到 CastTotalSec。
        var method = typeof(EncounterWorldTracker).GetMethod("BuildCastInfo", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);
        var caster = new EncounterActor
        {
            EntityId = 100UL,
            IsCasting = true,
            CastActionId = 9999u,
            CastRemainingSec = 0f,
            EffectiveResolveRemainingSec = 0.3f,
            CastTotalSec = 4.0f
        };
        var castEv = new AEAssist4.CombatRoutine.Contracts.CombatEvent(
            AEAssist4.CombatRoutine.Contracts.CombatEventKind.CastStarted,
            ActorObjectId: 100UL,
            ActionId: 9999u,
            ObservedAtMs: 3_000L,
            SourceOrdinal: 1,
            SourceSequence: 4UL);
        var castInfo = (ActorCastInfo)method!.Invoke(null, [caster, castEv, 3.0f, false])!;
        Assert.Equal(3.3f, castInfo.EndSec, precision: 2);
        Assert.True(castInfo.RawCastEndSec <= castInfo.EndSec);
    }

    private sealed class MutateInEmitModule : EncounterModule
    {
        public MutateInEmitModule(ArenaBoundsSpec defaultBounds, ArenaBoundsSpec shrunkBounds) : base(defaultBounds)
        {
            ActivatePersistentComponent(new MutateOnceInEmitComponent(this, shrunkBounds));
        }

        private sealed class MutateOnceInEmitComponent(EncounterModule module, ArenaBoundsSpec target) : EncounterComponent(module)
        {
            private bool _applied;
            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_applied)
                    return;
                _applied = true;
                Module.SetArenaModifier(99, 10, ArenaModifierOp.ReplaceOuter, in target);
            }
        }
    }
}
