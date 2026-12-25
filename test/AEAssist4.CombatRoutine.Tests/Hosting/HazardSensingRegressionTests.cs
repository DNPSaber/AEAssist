using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>副本机制感知回归测试：覆盖 CastLocation 原点与朝向回退、不可选中助手自咏唱确定性分类及多源未计划受击游标隔离。</summary>
public sealed class HazardSensingRegressionTests
{
    private const uint PodBurstActionId = 38518u;
    private const uint WrithingRiotLeftTelegraphId = 36466u;
    private const uint HelperActorId = 1073762311u;
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong PartyAllyId = 268637224UL;

    private sealed class CastLocationConeModule : EncounterModule
    {
        private readonly uint _actionId;

        public CastLocationConeModule(uint actionId)
            : base(ArenaBoundsSpec.Unbounded())
        {
            _actionId = actionId;
            Cone = ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                actionId,
                HazardShape.Cone,
                param1: 6f,
                param2: 0.785f,
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 5f,
                dangerWeight: 2f));
        }

        public SimpleAoeComponent Cone { get; private set; }

        protected override void OnInitializeComponents()
        {
            Cone = ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                _actionId,
                HazardShape.Cone,
                param1: 6f,
                param2: 0.785f,
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 5f,
                dangerWeight: 2f));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    [Fact]
    public void SimpleAoeCastLocationUsesActorCastLocationAndCastRotationWhenEventPositionIsMissing()
    {
        var tracker = new EncounterWorldTracker();
        var module = new CastLocationConeModule(PodBurstActionId);
        var sink = new EncounterMechanicSink();

        var actorPos = new Vector3(-83.5f, -120f, -185.0f);
        var castLoc = new Vector3(-76.9f, -120f, -177.3f);
        const float actorFacing = 0.1f;
        const float castRotation = 2.25f;

        var helperEntity = new EntitySnapshot(
            ObjectId: HelperActorId,
            DataId: 16774u,
            Category: CombatEntityCategory.Friendly,
            PositionYalms: actorPos,
            HitboxRadiusYalms: 0.5f,
            FacingRadians: actorFacing,
            IsMoving: false,
            IsCasting: true,
            CastActionId: PodBurstActionId,
            CastRemainingMs: 4950L,
            IsTargetable: false,
            IsHostile: false,
            IsDead: false,
            InCombat: false,
            CurrentHp: 100u,
            MaxHp: 100u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastLocation = castLoc,
            CastRotation = castRotation,
            CastTotalMs = 5000L
        };

        // Case 1: ev.EffectPositionYalms is null -> must read src.CastLocationXZ and src.CastRotationRad.
        CombatEvent[] eventsWithoutPos =
        [
            new(CombatEventKind.CastStarted, HelperActorId, PodBurstActionId, 10_000L, SourceOrdinal: 3, SourceSequence: 1)
        ];
        var frame1 = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1208u, 1UL),
            Entities = new[] { helperEntity },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), eventsWithoutPos)
        };
        var world = tracker.ProcessFrame(in frame1, activeModule: module);

        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);

        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(new Vector2(castLoc.X, castLoc.Z), sink.Hazards[0].Origin);
        Assert.Equal(castRotation, sink.Hazards[0].FacingRadians, precision: 4);

        // Case 2: ev.EffectPositionYalms is populated -> explicit event position takes precedence.
        module.ResetRun();
        tracker.Reset();
        var explicitPos = new Vector3(-74.0f, -120f, -180.5f);
        CombatEvent[] eventsWithPos =
        [
            new(CombatEventKind.CastStarted, HelperActorId, PodBurstActionId, 20_000L, SourceOrdinal: 3, SourceSequence: 2)
            {
                EffectPositionYalms = explicitPos
            }
        ];
        var frame2 = new CombatFrame
        {
            Header = new CombatFrameHeader(20_000L, 1208u, 1UL),
            Entities = new[] { helperEntity },
            Events = new CombatEventBatch(19_984L, 20_000L, new EventLoss(EventLossKind.Complete, null), eventsWithPos)
        };
        var world2 = tracker.ProcessFrame(in frame2, activeModule: module);

        sink.BeginFrame(world2.NowSec);
        module.Update(in world2);
        module.Emit(in world2, sink);

        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(new Vector2(explicitPos.X, explicitPos.Z), sink.Hazards[0].Origin);
        Assert.Equal(castRotation, sink.Hazards[0].FacingRadians, precision: 4);
    }

    [Fact]
    public void AutoHazardSensorTreatsUntargetableFriendlyHelperSelfCastAsDeterministicStaticNotAllyOwned()
    {
        var data = new StubActionGeometryData(
            WrithingRiotLeftTelegraphId,
            new ActionGeometryInfo(CastType: 13, EffectRange: 25, XAxisModifier: 0));
        var sensor = new AutoHazardSensor(data);

        var playerPos = new Vector3(-76.94f, -120f, -177.29f);
        var helperPos = new Vector3(-89.31f, -120f, -194.42f);

        var helper = new EntitySnapshot(
            ObjectId: HelperActorId,
            DataId: 16774u,
            Category: CombatEntityCategory.Friendly,
            PositionYalms: helperPos,
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0.62f,
            IsMoving: false,
            IsCasting: true,
            CastActionId: WrithingRiotLeftTelegraphId,
            CastRemainingMs: 2000L,
            IsTargetable: false,
            IsHostile: false,
            IsDead: false,
            InCombat: false,
            CurrentHp: 100u,
            MaxHp: 100u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: HelperActorId)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastTargetObjectId = HelperActorId,
            CastRotation = 0.62f,
            CastTotalMs = 2000L
        };

        var ally = new PartyMemberSnapshot(1, PartyAllyId, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = new Vector3(-88f, -120f, -180f),
            IsTargetable = true
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(50_935L, 1208u, 1UL),
            Player = new PlayerSnapshot(
                LocalPlayerId, JobId.Summoner, 100, playerPos, 0f,
                100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = new[] { helper },
            Party = new[] { ally }
        };

        Span<HazardPrimitive> sensed = new HazardPrimitive[8];
        var count = sensor.SenseHazards(in frame, sensed, nowSec: 50.935f);

        Assert.Equal(1, count);
        Assert.Equal(HazardCertainty.DeterministicStatic, sensed[0].Certainty);

        // CooperativeHazardResolver must emit DeterministicStatic immediately (never swallow under SRD TrustOwner).
        var resolver = new CooperativeHazardResolver();
        var kinematics = new AllyKinematicsTracker();
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];
        var output = resolver.Resolve(
            sensed[..count],
            kinematics,
            SrdResolverOptions.Default,
            new Vector2(playerPos.X, playerPos.Z),
            selfSpeedYalmsPerSec: 6.0f,
            nowSec: 50.935f,
            safetyMarginYalms: 0.25f,
            resolved,
            visuals);

        Assert.Equal(1, output.ResolvedHazardCount);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[0].Certainty);

        // Contrast 1: a static boss cone targeting a party ally remains DeterministicStatic (never shifted by ally kinematics).
        var allyTargetedCone = helper with
        {
            CastTargetObjectId = PartyAllyId,
            CurrentTargetObjectId = PartyAllyId
        };
        var allyConeFrame = frame with { Entities = new[] { allyTargetedCone } };
        var allyConeCount = sensor.SenseHazards(in allyConeFrame, sensed, nowSec: 50.935f);

        Assert.Equal(1, allyConeCount);
        Assert.Equal(HazardCertainty.DeterministicStatic, sensed[0].Certainty);

        // Contrast 2: a target-centered circle (CastType=2, Range>0) targeting an actual party ally MUST remain AllyOwnedDynamic.
        const uint AllySpreadActionId = 37921u;
        var spreadSensor = new AutoHazardSensor(new StubActionGeometryData(
            AllySpreadActionId,
            new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 30, TargetArea: false)));
        var allyTargetedSpread = allyTargetedCone with { CastActionId = AllySpreadActionId };
        var allySpreadFrame = frame with { Entities = new[] { allyTargetedSpread } };
        var allySpreadCount = spreadSensor.SenseHazards(in allySpreadFrame, sensed, nowSec: 50.935f);

        Assert.Equal(1, allySpreadCount);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, sensed[0].Certainty);
    }

    [Fact]
    public void UnplannedHitTrackerIsolatesSequenceCursorsPerSourceOrdinal()
    {
        var tracker = new MechanicsUnplannedHitTracker();
        var player = new PlayerSnapshot(
            LocalPlayerId, JobId.Summoner, 100, new Vector3(-76.94f, -120f, -177.29f), 0f,
            100_000u, 100_000u, 10_000u, 10_000u, InCombat: true);

        // Frame 1: higher sequence events arrive on SourceOrdinal = 1 (e.g., diff / action sequence track).
        CombatEvent[] highSeqDiffEvents =
        [
            new(CombatEventKind.CastStarted, HelperActorId, PodBurstActionId, 24_963L, SourceOrdinal: 1, SourceSequence: 500)
        ];
        var frame1 = new CombatFrame
        {
            Header = new CombatFrameHeader(24_963L, 1208u, 1UL),
            Player = player,
            Events = new CombatEventBatch(24_947L, 24_963L, new EventLoss(EventLossKind.Complete, null), highSeqDiffEvents)
        };
        tracker.ObserveFrame(in frame1, playerThoughtSafe: true, "tier=L0Stay");
        Assert.Equal(0, tracker.TotalHitCount);

        // Frame 2: unplanned ActionEffect arrives on SourceOrdinal = 0 with lower sequence number (98 < 500).
        CombatEvent[] hitEvents =
        [
            new(
                CombatEventKind.ActionEffect,
                HelperActorId,
                PodBurstActionId,
                29_940L,
                SourceOrdinal: 0,
                SourceSequence: 98,
                TargetObjectId: LocalPlayerId,
                AuxiliaryValue: 68_481u)
        ];
        var frame2 = new CombatFrame
        {
            Header = new CombatFrameHeader(29_940L, 1208u, 1UL),
            Player = player,
            Events = new CombatEventBatch(29_924L, 29_940L, new EventLoss(EventLossKind.Complete, null), hitEvents)
        };
        tracker.ObserveFrame(in frame2, playerThoughtSafe: true, "tier=L0Stay");

        Assert.Equal(1, tracker.TotalHitCount);
        var recent = new UnplannedHitRecord[4];
        var copied = tracker.CopyRecent(recent);
        Assert.Equal(1, copied);
        Assert.Equal(PodBurstActionId, recent[0].ActionId);
        Assert.Equal(68_481L, recent[0].Damage);

        // Replaying the exact same sequence on SourceOrdinal = 0 must still be deduplicated.
        tracker.ObserveFrame(in frame2, playerThoughtSafe: true, "tier=L0Stay");
        Assert.Equal(1, tracker.TotalHitCount);

        // After Reset(), cursors clear so a new pull starting at lower sequence is tracked again.
        tracker.Reset();
        tracker.ObserveFrame(in frame2, playerThoughtSafe: true, "tier=L0Stay");
        Assert.Equal(2, tracker.TotalHitCount);
    }

    private sealed class StubActionGeometryData(uint actionId, ActionGeometryInfo geometry) : IMemApiData
    {
        public string? GetActionName(uint id) => null;
        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info)
        {
            if (id == actionId)
            {
                info = geometry;
                return true;
            }
            info = default;
            return false;
        }
    }
}
