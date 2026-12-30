using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>跨副本协同 SRD 晋升与通用机制组件快照时机回归测试。</summary>
public sealed class CrossDutyComponentTimingTests
{
    private const ulong SelfId = 100UL;
    private const ulong Ally1Id = 201UL;
    private const ulong Ally2Id = 202UL;
    private const ulong BossId = 900UL;

    private static EncounterWorldView BuildWorld(
        EncounterModule module,
        float nowSec,
        EncounterActor self,
        EncounterActor[] party,
        EncounterActor[]? extraActors = null,
        EncounterActor? primaryBoss = null)
    {
        var actors = extraActors is { Length: > 0 }
            ? [.. party, .. extraActors]
            : party;
        return new EncounterWorldView
        {
            NowSec = nowSec,
            DeltaSec = 0.1f,
            Player = self,
            PlayerSlot = 0,
            Party = party,
            Actors = actors,
            HasPrimaryBoss = primaryBoss.HasValue,
            PrimaryBoss = primaryBoss ?? default,
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
    }

    [Fact]
    public void CooperativeHazardResolverPromotesMultiAllySimultaneousSpreadsWhilePreservingSingleNonTankSrd()
    {
        var resolver = new CooperativeHazardResolver();
        var kinematics = new AllyKinematicsTracker();
        var selfPos = new Vector2(0f, 0f);
        AllySnapshot[] allies =
        [
            new() { EntityId = Ally1Id, Position = new Vector2(1f, 0f), Role = JobRole.Healer },
            new() { EntityId = Ally2Id, Position = new Vector2(10f, 0f), Role = JobRole.MeleeDps }
        ];
        kinematics.Update(allies, Vector2.Zero, nowSec: 10.0f);
        Assert.Equal(2, kinematics.TrackedCount);

        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];

        // 1. Single non-tank ally dynamic bait with >4s remaining stays on SRD TrustOwner (not emitted hard early).
        ReadOnlySpan<HazardPrimitive> singleBait =
        [
            HazardPrimitive.CreateCircle(new Vector2(1f, 0f), 6f, startSec: 14.65f, endSec: 15.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 1u)
        ];
        var singleOut = resolver.Resolve(singleBait, kinematics, SrdResolverOptions.Default, selfPos, 6f, 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(0, singleOut.ResolvedHazardCount);
        Assert.Equal(CooperativeHazardState.TrustOwner, visuals[0].State);

        // 2. Simultaneous >= 2 distinct non-tank ally dynamic spreads promote ALL immediately to DeterministicStatic.
        resolver.Reset();
        ReadOnlySpan<HazardPrimitive> multiSpread =
        [
            HazardPrimitive.CreateCircle(new Vector2(1f, 0f), 6f, startSec: 14.65f, endSec: 15.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 1u),
            HazardPrimitive.CreateCircle(new Vector2(10f, 0f), 6f, startSec: 14.65f, endSec: 15.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 2u)
        ];
        var multiOut = resolver.Resolve(multiSpread, kinematics, SrdResolverOptions.Default, selfPos, 6f, 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(2, multiOut.ResolvedHazardCount);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[0].Certainty);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[1].Certainty);
        Assert.Equal(CooperativeHazardState.FallbackEvade, visuals[0].State);
    }

    [Fact]
    public void CooperativeHazardResolverPromotesUnownedAndNonPartyBossOwnersWhilePreservingEmptyTrackerCompatibility()
    {
        var resolver = new CooperativeHazardResolver();
        var selfPos = new Vector2(0f, 0f);
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];

        // 1. Empty kinematics tracker (synthetic unit-test double) + single non-zero owner keeps SRD TrustOwner.
        var emptyTracker = new AllyKinematicsTracker();
        Assert.Equal(0, emptyTracker.TrackedCount);
        ReadOnlySpan<HazardPrimitive> syntheticSingle =
        [
            HazardPrimitive.CreateCircle(new Vector2(1f, 0f), 6f, startSec: 14.65f, endSec: 15.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 10u)
        ];
        var emptyOut = resolver.Resolve(syntheticSingle, emptyTracker, SrdResolverOptions.Default, selfPos, 6f, 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(0, emptyOut.ResolvedHazardCount);

        // 2. OwnerEntityId == 0UL (unowned AllyOwnedDynamic) promotes immediately even with empty tracker.
        resolver.Reset();
        ReadOnlySpan<HazardPrimitive> unowned =
        [
            HazardPrimitive.CreateRect(new Vector2(0f, -5f), 0f, 60f, 3f, 0f, startSec: 14.65f, endSec: 15.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: 0UL, id: 11u)
        ];
        var unownedOut = resolver.Resolve(unowned, emptyTracker, SrdResolverOptions.Default, selfPos, 6f, 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(1, unownedOut.ResolvedHazardCount);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[0].Certainty);

        // 3. Populated kinematics tracker + non-party Boss owner promotes immediately (no ally owner exists to trust).
        resolver.Reset();
        var liveTracker = new AllyKinematicsTracker();
        liveTracker.Update([new AllySnapshot { EntityId = Ally1Id, Position = new Vector2(8f, 0f), Role = JobRole.Healer }], Vector2.Zero, 10.0f);
        ReadOnlySpan<HazardPrimitive> bossOwned =
        [
            HazardPrimitive.CreateCircle(new Vector2(0f, 0f), 8f, startSec: 14.65f, endSec: 15.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: BossId, id: 12u)
        ];
        var bossOut = resolver.Resolve(bossOwned, liveTracker, SrdResolverOptions.Default, selfPos, 6f, 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(1, bossOut.ResolvedHazardCount);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[0].Certainty);
    }

    [Fact]
    public void StackComponentsUseDonutInnerHoleRadiusDeterministicSnapshotAnd2Point3SecMultiHitRenewal()
    {
        var module = new TestEncounterModule();
        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(14f, 0f, 0f), Role = JobRole.MagicDps };
        var ally = new EncounterActor { EntityId = Ally1Id, PositionYalms = Vector3.Zero, Role = JobRole.Healer };
        var boss = new EncounterActor { EntityId = BossId, PositionYalms = new Vector3(0f, 0f, -5f), IsHostile = true };
        EncounterActor[] party = [self, ally];
        var sink = new RecordingMechanicSink();

        // 1. StackWithIconComponent donut stack (outer=20y, inner=10y) + multi-hit renewal.
        var iconStack = new StackWithIconComponent(module, iconId: 384u, resolveActionId: 31901u, radiusYalms: 20f,
            durationSec: 8f, repeatCount: 3, isDonutStack: true, donutInnerRadiusYalms: 10f);
        iconStack.OnEventIcon(in ally, 384u, Ally1Id, nowSec: 10.0f);
        iconStack.Emit(BuildWorld(module, 10.5f, self, party, [boss], boss), sink);

        var donut = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Donut, donut.Shape);
        Assert.Equal(HazardCertainty.DeterministicStatic, donut.Certainty);
        Assert.InRange(donut.StartSec, 17.64f, 17.66f);
        Assert.InRange(donut.EndSec, 17.99f, 18.01f);
        var goal = Assert.Single(sink.Goals);
        Assert.Equal(GoalHintKind.StackOnAlly, goal.Kind);
        Assert.Equal(9.5f, goal.RadiusYalms, precision: 2);

        // Multi-hit renewal must extend to now + 2.3f (surviving 2.1s multi-hit cadences).
        iconStack.OnEventCast(in boss, new ActorCastInfo { ActionId = 31901u }, nowSec: 18.0f);
        sink.Clear();
        iconStack.Emit(BuildWorld(module, 20.1f, self, party, [boss], boss), sink);
        Assert.Single(sink.Goals);
        Assert.InRange(sink.Goals[0].EndSec, 20.29f, 20.31f);

        // 2. StackWithCastComponent donut stack (outer=8y, inner=4y) + multi-hit renewal.
        var castStack = new StackWithCastComponent(module, actionId: 24343u, radiusYalms: 8f,
            repeatActionId: 24344u, repeatCount: 2, isDonutStack: true, donutInnerRadiusYalms: 4f, defaultDurationSec: 8f);
        castStack.OnCastStarted(in boss, new ActorCastInfo { ActionId = 24343u, TargetEntityId = Ally1Id, EndSec = 18.0f }, nowSec: 10.0f);
        sink.Clear();
        castStack.Emit(BuildWorld(module, 10.5f, self, party, [boss], boss), sink);

        var castDonut = Assert.Single(sink.Hazards);
        Assert.Equal(HazardCertainty.DeterministicStatic, castDonut.Certainty);
        Assert.InRange(castDonut.StartSec, 17.64f, 17.66f);
        Assert.Equal(3.5f, Assert.Single(sink.Goals).RadiusYalms, precision: 2);

        castStack.OnEventCast(in boss, new ActorCastInfo { ActionId = 24343u }, nowSec: 18.0f);
        sink.Clear();
        castStack.Emit(BuildWorld(module, 20.1f, self, party, [boss], boss), sink);
        Assert.InRange(Assert.Single(sink.Goals).EndSec, 20.29f, 20.31f);
    }

    [Fact]
    public void TetherChainsBaitAwayCleaveProteanTowersTileGridAndChasingAoeHaveAccurateOwnershipAndSnapshotTiming()
    {
        var module = new TestEncounterModule();
        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(4f, 0f, 0f), Role = JobRole.MagicDps };
        var ally = new EncounterActor { EntityId = Ally1Id, PositionYalms = new Vector3(-4f, 0f, 0f), Role = JobRole.Healer };
        var boss = new EncounterActor { EntityId = BossId, PositionYalms = new Vector3(0f, 0f, -8f), TargetId = Ally1Id, IsHostile = true };
        EncounterActor[] party = [self, ally];
        var sink = new RecordingMechanicSink();

        // 1. TetherComponent and Chains register owned tether IDs.
        var tetherComp = new TetherComponent(module, tetherId: 84u, TetherMechanicKind.StretchTether, distanceYalms: 20f);
        var chainsComp = new Chains(module, tetherId: 91u, breakDistanceYalms: 20f);
        tetherComp.RegisterOwnedIds(sink);
        chainsComp.RegisterOwnedIds(sink);
        Assert.Contains(84u, sink.OwnedTetherIds);
        Assert.Contains(91u, sink.OwnedTetherIds);

        // 2. BaitAwayComponent non-TB line bait assigns ally target (not boss) as OwnerEntityId.
        sink.Clear();
        var bait = new BaitAwayComponent(module, HazardShape.Rect, 40f, 3f, actionId: 5001u, isTankBuster: false);
        bait.OnCastStarted(in boss, new ActorCastInfo { ActionId = 5001u, TargetEntityId = Ally1Id, EndSec = 15.0f }, nowSec: 10.0f);
        bait.Emit(BuildWorld(module, 10.5f, self, party, [boss], boss), sink);
        var baitHz = Assert.Single(sink.Hazards);
        Assert.Equal(Ally1Id, baitHz.OwnerEntityId);
        Assert.InRange(baitHz.StartSec, 14.64f, 14.66f);

        // 3. Cleave uses snapshot StartSec during active cast, and immediate StartSec=nowSec for continuous (!ActiveOnlyDuringCast) cleave.
        sink.Clear();
        var castCleave = new Cleave(module, actionId: 5002u, HazardShape.Cone, 15f, 0.785f, activeOnlyDuringCast: true);
        castCleave.OnCastStarted(in boss, new ActorCastInfo { ActionId = 5002u, EndSec = 15.0f }, nowSec: 10.0f);
        castCleave.Emit(BuildWorld(module, 10.5f, self, party, [boss], boss), sink);
        Assert.InRange(Assert.Single(sink.Hazards).StartSec, 14.64f, 14.66f);

        sink.Clear();
        var continuousCleave = new Cleave(module, actionId: 5003u, HazardShape.Cone, 15f, 0.785f, activeOnlyDuringCast: false);
        continuousCleave.Emit(BuildWorld(module, 10.5f, self, party, [boss], boss), sink);
        Assert.Equal(10.5f, Assert.Single(sink.Hazards).StartSec, precision: 2);

        // 4. Protean uses DeterministicStatic and snapshot StartSec.
        sink.Clear();
        var protean = new Protean(module, actionId: 5004u, radiusYalms: 30f, halfAngleRad: 0.4f);
        protean.OnCastStarted(in boss, new ActorCastInfo { ActionId = 5004u, EndSec = 15.0f }, nowSec: 10.0f);
        protean.Emit(BuildWorld(module, 10.5f, self, party, [boss], boss), sink);
        var protHz = Assert.Single(sink.Hazards);
        Assert.Equal(HazardCertainty.DeterministicStatic, protHz.Certainty);
        Assert.InRange(protHz.StartSec, 14.64f, 14.66f);

        // 5. Towers forbidden tower uses snapshot StartSec (not TTI=0).
        sink.Clear();
        var towers = new Towers(module, actionId: 5005u);
        towers.AddTower(new TowerSpec
        {
            PosXZ = Vector2.Zero,
            RadiusYalms = 3f,
            ResolveAtSec = 15.0f,
            ForbiddenSoakers = PartyBitMask.FromSlot(0)
        });
        towers.Emit(BuildWorld(module, 10.5f, self, party, [boss], boss), sink);
        Assert.InRange(Assert.Single(sink.Hazards).StartSec, 14.64f, 14.66f);

        // 6. TileGridMapEffectComponent warning tile uses snapshot StartSec while broken tile remains immediate StartSec=nowSec.
        sink.Clear();
        var tileCfg = TileGridMapEffectConfig.CreateCustomCells(
            ArenaBoundsSpec.Rect(Vector2.Zero, 20f, 20f),
            [new TileGridCellDef(1, Vector2.Zero, 5f, 5f), new TileGridCellDef(2, new Vector2(10f, 0f), 5f, 5f)],
            brokenStates: [0x00020001u],
            warnStates: [0x00200010u],
            warnLeadTimeSec: 3.0f,
            applyBrokenAsCutouts: false,
            emitBrokenAsVoidzone: true,
            emitWarnAsHazard: true);
        var tileGrid = new TileGridMapEffectComponent(module, in tileCfg);
        tileGrid.OnMapEffect(new MapEffectEvent { Index = 1, State = 0x00200010u, ObservedAtSec = 10.0f });
        tileGrid.OnMapEffect(new MapEffectEvent { Index = 2, State = 0x00020001u, ObservedAtSec = 10.0f });
        tileGrid.Emit(BuildWorld(module, 10.5f, self, party, [boss], boss), sink);
        Assert.Equal(2, sink.Hazards.Count);
        var warnHz = Assert.Single(sink.Hazards, h => h.OriginXZ == Vector2.Zero);
        var brokenHz = Assert.Single(sink.Hazards, h => h.OriginXZ == new Vector2(10f, 0f));
        Assert.InRange(warnHz.StartSec, 12.64f, 12.66f);
        Assert.Equal(10.5f, brokenHz.StartSec, precision: 2);

        // 7. ChasingAoeComponent marks self-targeted drops DeterministicStatic and ally-targeted drops AllyOwnedDynamic.
        sink.Clear();
        var chasing = new ChasingAoeComponent(module, firstActionId: 6001u, repeatActionId: 6002u, radiusYalms: 4f, intervalSec: 1.5f, numHits: 3, iconId: 197u);
        chasing.OnEventIcon(in self, 197u, SelfId, nowSec: 10.0f);
        chasing.OnEventIcon(in ally, 197u, Ally1Id, nowSec: 10.0f);
        var w = BuildWorld(module, 10.1f, self, party, [boss], boss);
        chasing.Update(in w);
        chasing.Emit(in w, sink);
        Assert.Equal(2, sink.Hazards.Count);
        Assert.Equal(HazardCertainty.DeterministicStatic, Assert.Single(sink.Hazards, h => h.OwnerEntityId == SelfId).Certainty);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, Assert.Single(sink.Hazards, h => h.OwnerEntityId == Ally1Id).Certainty);
    }

    [Fact]
    public void Cleave_CircleShape_HonorsOriginAtTargetFalseAndTrue()
    {
        var module = new TestEncounterModule();
        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(0f, 0f, 15f), PartySlot = 0, Role = JobRole.RangedDps };
        var tank = new EncounterActor { EntityId = Ally1Id, PositionYalms = new Vector3(10f, 0f, 4f), PartySlot = 1, Role = JobRole.Tank };
        var boss = new EncounterActor { EntityId = 900UL, DataId = 0x1ABu, PositionYalms = new Vector3(-3f, 0f, -2f), TargetId = Ally1Id, IsHostile = true };
        var world = BuildWorld(module, 10.5f, self, [self, tank], [self, tank, boss], boss);

        var sinkBossCentered = new RecordingMechanicSink();
        var bossCircle = new CleaveComponent(
            module, actionId: 1528u, HazardShape.Circle, 5f, 0f,
            activeOnlyDuringCast: false, enemyOids: [0x1ABu], originAtTarget: false);
        bossCircle.Emit(in world, sinkBossCentered);
        var hzBoss = Assert.Single(sinkBossCentered.Hazards);
        Assert.Equal(HazardShape.Circle, hzBoss.Shape);
        Assert.Equal(new Vector2(-3f, -2f), hzBoss.OriginXZ);

        var sinkTargetCentered = new RecordingMechanicSink();
        var targetCircle = new CleaveComponent(
            module, actionId: 980u, HazardShape.Circle, 6f, 0f,
            activeOnlyDuringCast: false, enemyOids: [0x1ABu], originAtTarget: true);
        targetCircle.Emit(in world, sinkTargetCentered);
        var hzTarget = Assert.Single(sinkTargetCentered.Hazards);
        Assert.Equal(HazardShape.Circle, hzTarget.Shape);
        Assert.Equal(new Vector2(10f, 4f), hzTarget.OriginXZ);
    }
}
