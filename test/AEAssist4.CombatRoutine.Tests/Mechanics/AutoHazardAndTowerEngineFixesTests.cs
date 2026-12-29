using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 覆盖共享机制引擎与宿主共性修复回归测试：
/// 1) AutoHazardSensor 对自目标/无实体目标 CastType 10/11/12/13/14 使用 CastLocation 作为原点（并保持 CastType 3/4 与点名读条锚定施法者）；
/// 2) AutoHazardSensor 保留正向 CastRemainingMs 对应的服务端读条结算延迟穿尾窗口，并在 ActionEffect 抵达时即时清除且不误复武装；
/// 3) GoalSpec.ComputeSafeSoakRadius、EncounterMechanicSink 与 CombatObjectiveBuilder 强制踩塔内收安全余量，杜绝贴边停步漏踩；
/// 4) CombinatorialSlotSolver 同 StageIndex 多 RuleId 并发隔离，杜绝 100 Hz 互清与 InitialAssignment 刷屏；
/// 5) CombatObjectiveBuilder 并发互斥 SubmitGoal 与 SubmitSlotAssignment 强制约束降级裁决；
/// 6) MechanicsUnplannedHitTracker 多塔分配预期承伤、零伤护盾单发分散延迟减益与同帧 AutoCast 复盘覆盖归类。
/// </summary>
public sealed class AutoHazardAndTowerEngineFixesTests
{
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong Ally1Id = 268607326UL;
    private const ulong Ally2Id = 268621898UL;
    private const ulong Helper1Id = 1073760010UL;
    private const ulong Helper2Id = 1073760009UL;

    [Fact]
    public void AutoHazardSensor_CastType12And10SelfTargetedUsesCastLocation_WhileEntityTargetedAndCastType3StayAtCaster()
    {
        const uint aidLineCenter = 43880u;
        const uint aidLineCurtain = 43881u;
        const uint aidDonutSector = 50000u;
        const uint aidConeWithHitbox = 310u;

        var data = CreateGeometryData(
            (aidLineCenter, new ActionGeometryInfo(CastType: 12, EffectRange: 40, XAxisModifier: 8, Range: 0, TargetArea: false, OmenId: 689)),
            (aidLineCurtain, new ActionGeometryInfo(CastType: 12, EffectRange: 40, XAxisModifier: 4, Range: 0, TargetArea: false, OmenId: 2)),
            (aidDonutSector, new ActionGeometryInfo(CastType: 10, EffectRange: 25, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 247, ConeHalfAngleRad: MathF.PI * 0.5f, DonutInnerRatio: 0.4f, HasOmenPath: true)),
            (aidConeWithHitbox, new ActionGeometryInfo(CastType: 3, EffectRange: 15, XAxisModifier: 0, Range: 15, TargetArea: false, OmenId: 206)));
        var sensor = new AutoHazardSensor(data);

        var ally = MakePartyMember(1, Ally1Id, new Vector3(112f, 0f, 95f), JobId.Paladin, JobRole.Tank);

        // 1. Self-targeted invisible helper casts CastType 12 from actor=(100,100), cast=(99.992,119.982), rot=-PI.
        //    Victim at (97.622, 109.071) MUST be inside the emitted Rect (SDF < 0).
        var h43880 = MakeHelperCaster(
            Helper1Id, aidLineCenter,
            pos: new Vector3(100f, 0f, 100f),
            castLoc: new Vector3(99.992f, -0.015f, 119.982f),
            castRot: -MathF.PI,
            castTargetId: Helper1Id,
            castRemMs: 3475L);
        var h43881 = MakeHelperCaster(
            Helper2Id, aidLineCurtain,
            pos: new Vector3(110f, 0f, 100f),
            castLoc: new Vector3(110.002f, -0.015f, 119.982f),
            castRot: -MathF.PI,
            castTargetId: Helper2Id,
            castRemMs: 980L);
        var h50000 = MakeHelperCaster(
            1073760011UL, aidDonutSector,
            pos: new Vector3(100f, 0f, 100f),
            castLoc: new Vector3(110.948f, 0f, 114.275f),
            castRot: -1.964f,
            castTargetId: 0UL,
            castRemMs: 2000L);

        // 2. Regression guards:
        //    (a) CastType 12 with null CastLocation falls back to casterPos;
        //    (b) CastType 12 targeting an ally stays pinned to casterPos (not target/stale castLoc);
        //    (c) CastType 3 (hitbox cone, !TargetArea) stays pinned to casterPos even when self-targeted with non-zero castLoc.
        var h12NoLoc = MakeHelperCaster(
            1073760012UL, aidLineCenter,
            pos: new Vector3(85f, 0f, 90f),
            castLoc: null,
            castRot: 0f,
            castTargetId: 1073760012UL,
            castRemMs: 2000L);
        var h12TargetAlly = MakeHelperCaster(
            1073760013UL, aidLineCenter,
            pos: new Vector3(95f, 0f, 95f),
            castLoc: new Vector3(112f, 0f, 95f),
            castRot: 0f,
            castTargetId: Ally1Id,
            castRemMs: 2000L);
        var h3Self = MakeHelperCaster(
            1073760014UL, aidConeWithHitbox,
            pos: new Vector3(92f, 0f, 88f),
            castLoc: new Vector3(115f, 0f, 115f),
            castRot: 0f,
            castTargetId: 1073760014UL,
            castRemMs: 2000L);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(287_000L, 1300u, 1UL),
            Player = MakePlayer(new Vector3(97.622f, 0f, 109.071f)),
            Entities = new[] { h43880, h43881, h50000, h12NoLoc, h12TargetAlly, h3Self },
            Party = new[] { MakePartyMember(0, LocalPlayerId, new Vector3(97.622f, 0f, 109.071f), JobId.Gunbreaker, JobRole.Tank), ally }
        };

        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        var n = sensor.SenseHazards(in frame, dest, nowSec: 287.0f);
        Assert.Equal(6, n);

        Assert.Equal(HazardKind.Rect, dest[0].Kind);
        Assert.Equal(99.992f, dest[0].Origin.X, precision: 3);
        Assert.Equal(119.982f, dest[0].Origin.Y, precision: 3);
        Assert.True(dest[0].SignedDistance(new Vector2(97.622f, 109.071f)) < 0f,
            "Rect anchored at CastLocation must cover player at (97.622, 109.071).");

        Assert.Equal(HazardKind.Rect, dest[1].Kind);
        Assert.Equal(110.002f, dest[1].Origin.X, precision: 3);
        Assert.Equal(119.982f, dest[1].Origin.Y, precision: 3);
        Assert.True(dest[1].SignedDistance(new Vector2(108.582f, 113.163f)) < 0f,
            "Curtain Rect anchored at CastLocation must cover player at (108.582, 113.163).");

        Assert.Equal(HazardKind.DonutSector, dest[2].Kind);
        Assert.Equal(110.948f, dest[2].Origin.X, precision: 3);
        Assert.Equal(114.275f, dest[2].Origin.Y, precision: 3);

        // Regression guards: all three stay anchored at casterPos.
        Assert.Equal(new Vector2(85f, 90f), dest[3].Origin);
        Assert.Equal(new Vector2(95f, 95f), dest[4].Origin);
        Assert.Equal(new Vector2(92f, 88f), dest[5].Origin);
    }

    [Fact]
    public void AutoHazardSensor_PositiveCastRemainingPreservesNpcFinishDelayInTrailing_AndPrunesOnActionEffect()
    {
        const uint aidLine = 43881u;
        var data = CreateGeometryData(
            (aidLine, new ActionGeometryInfo(CastType: 12, EffectRange: 40, XAxisModifier: 4, Range: 0, TargetArea: false, OmenId: 2)));
        var sensor = new AutoHazardSensor(data);

        var party = new[] { MakePartyMember(0, LocalPlayerId, new Vector3(108f, 0f, 110f), JobId.Gunbreaker, JobRole.Tank) };
        var castingHelper = MakeHelperCaster(
            Helper1Id, aidLine,
            pos: new Vector3(110f, 0f, 100f),
            castLoc: new Vector3(110f, 0f, 120f),
            castRot: -MathF.PI,
            castTargetId: Helper1Id,
            castRemMs: 300L);

        // Frame 1 (t=10.00s): live cast with positive CastRemainingMs=300 (NPC finish delay window).
        var f1 = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1300u, 1UL),
            Player = MakePlayer(new Vector3(108f, 0f, 110f)),
            Entities = new[] { castingHelper },
            Party = party
        };
        Span<HazardPrimitive> dest = new HazardPrimitive[4];
        var n1 = sensor.SenseHazards(in f1, dest, nowSec: 10.00f);
        Assert.Equal(1, n1);
        Assert.InRange(dest[0].EndSec, 10.29f, 10.31f);

        // Frame 2 (t=10.02s): IsCasting flips false BEFORE ActionEffect arrives -> trailing keeps full 300ms delay (EndSec ~ 10.30s, not truncated to 10.14s).
        var idleHelper = castingHelper with { IsCasting = false, CastActionId = null, CastRemainingMs = null };
        var f2 = f1 with
        {
            Header = new CombatFrameHeader(10_020L, 1300u, 1UL),
            Entities = new[] { idleHelper }
        };
        var n2 = sensor.SenseHazards(in f2, dest, nowSec: 10.02f);
        Assert.Equal(1, n2);
        Assert.True(dest[0].EndSec >= 10.29f, $"Expected trailing EndSec to preserve NPC cast delay (>= 10.29s), got {dest[0].EndSec:F3}s.");

        // Frame 3 (t=10.25s): still alive prior to ActionEffect.
        var f3 = f2 with { Header = new CombatFrameHeader(10_250L, 1300u, 1UL) };
        Assert.Equal(1, sensor.SenseHazards(in f3, dest, nowSec: 10.25f));

        // Frame 4 (t=10.28s): ActionEffect arrives -> pruned immediately.
        var f4 = f2 with
        {
            Header = new CombatFrameHeader(10_280L, 1300u, 1UL),
            Events = new CombatEventBatch(10_250L, 10_280L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[] { new(CombatEventKind.ActionEffect, Helper1Id, aidLine, 10_280L, SourceOrdinal: 2, SourceSequence: 1) })
        };
        Assert.Equal(0, sensor.SenseHazards(in f4, dest, nowSec: 10.28f));

        // Frame 5-6: same-frame ActionEffect while IsCasting is still briefly true must NOT arm a phantom trailing hazard on the next frame.
        var f5 = f1 with
        {
            Header = new CombatFrameHeader(20_000L, 1300u, 1UL),
            Events = new CombatEventBatch(19_980L, 20_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[] { new(CombatEventKind.ActionEffect, Helper1Id, aidLine, 20_000L, SourceOrdinal: 2, SourceSequence: 2) })
        };
        sensor.SenseHazards(in f5, dest, nowSec: 20.00f);

        var f6 = f2 with { Header = new CombatFrameHeader(20_020L, 1300u, 1UL) };
        Assert.Equal(0, sensor.SenseHazards(in f6, dest, nowSec: 20.02f));
    }

    [Fact]
    public void TowerSoakSafeInnerMargin_RejectsRazorEdgeStopAndKeepsSmallTowersReachable()
    {
        // Formula check across tower radii.
        Assert.Equal(3.45f, GoalSpec.ComputeSafeSoakRadius(4.0f), precision: 3);
        Assert.Equal(2.55f, GoalSpec.ComputeSafeSoakRadius(3.0f), precision: 3);
        Assert.Equal(1.70f, GoalSpec.ComputeSafeSoakRadius(2.0f), precision: 3);
        Assert.Equal(0.50f, GoalSpec.ComputeSafeSoakRadius(0.5f), precision: 3);
        Assert.Equal(0.35f, GoalSpec.ComputeSafeSoakRadius(0.2f), precision: 3);

        // Incident #8 coordinates: tank tower 43854 at (101.976, 89.982) r=4.0y; ME stopped at (98.739, 92.329) (d=3.998y).
        var towerCenter = new Vector2(101.976f, 89.982f);
        var razorEdgeStop = new Vector2(98.739f, 92.329f);
        var solidInterior = new Vector2(101.19f, 88.67f);

        // 1. Single-tower SoakDisk via EncounterMechanicSink.
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(394.5f);
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.SoakDisk,
            TargetXZ = towerCenter,
            RadiusYalms = 4.0f,
            IsMandatory = true,
            StartSec = 384.0f,
            EndSec = 397.0f
        });
        Assert.False(sink.Goal.IsSatisfiedAt(razorEdgeStop), "SoakDisk must NOT be satisfied at razor edge d=3.998y on r=4.0y tower.");
        Assert.True(sink.Goal.IsSatisfiedAt(solidInterior), "SoakDisk must be satisfied cleanly inside at d=1.56y.");

        // 2. Multi-tower vital slot via CombatObjectiveBuilder.EvaluateSlotsForSpecs.
        var config = CreateEnabledConfig();
        using var host = new EncounterHost(config);
        var builder = new CombatObjectiveBuilder(config, host);
        var allyKin = new AllyKinematicsTracker();

        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = new Vector2(96f, 112f), CoreRadiusYalms = 4.0f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = towerCenter, CoreRadiusYalms = 4.0f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        ReadOnlySpan<SlotAssignmentSpec> specs =
        [
            new SlotAssignmentSpec
            {
                RuleId = 43854u,
                StageIndex = 0,
                SlotCount = 2,
                Slots = slots,
                ResolveAtSec = 397.0f,
                AllowedPartyMask = PartyBitMask.All8,
                IsSingleSoakerTowerSet = true
            }
        ];
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(394_563L, 1300u, 1UL),
            Player = MakePlayer(new Vector3(razorEdgeStop.X, 0f, razorEdgeStop.Y)),
            Party = new[]
            {
                MakePartyMember(0, LocalPlayerId, new Vector3(razorEdgeStop.X, 0f, razorEdgeStop.Y), JobId.Gunbreaker, JobRole.Tank),
                MakePartyMember(1, Ally1Id, new Vector3(96f, 0f, 112f), JobId.Paladin, JobRole.Tank)
            }
        };
        var roster = PartyPositionResolver.ResolveDeterministic(in frame);
        Span<Vector2> nextAnchors = stackalloc Vector2[4];
        Span<float> nextDeadlines = stackalloc float[4];

        var hasSlot = builder.EvaluateSlotsForSpecs(
            specs, in frame, in roster, allyKin, razorEdgeStop, 394.563f,
            false, false, Vector2.Zero, 0f,
            out var slotGoal, out var slotMandatory, out _, nextAnchors, nextDeadlines, out _, sink);

        Assert.True(hasSlot);
        Assert.True(slotMandatory);
        Assert.Equal(towerCenter, slotGoal.TargetPosition);
        Assert.False(slotGoal.IsSatisfiedAt(razorEdgeStop), "Vital tower slot goal must reject d=3.998y on r=4.0y tower.");
        Assert.True(slotGoal.IsSatisfiedAt(solidInterior), "Vital tower slot goal must accept solid interior d=1.56y.");
        Assert.True(sink.IsExpectedSoakActive(397.5f), "Assigned multi-tower soak must extend EncounterMechanicSink ExpectedSoakActive.");
    }

    [Fact]
    public void CombinatorialSlotSolver_ConcurrentSameStageDistinctRules_DoNotThrashOrSpamInitialAssignment()
    {
        var solver = new CombinatorialSlotSolver();
        var strategy = DutyStrategyCatalog.Empty.CreateRuntime(default);

        var tankSlots = default(SlotCandidateBuffer8);
        tankSlots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = new Vector2(96f, 112f), CoreRadiusYalms = 4.0f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        tankSlots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(102f, 90f), CoreRadiusYalms = 4.0f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        var ruleTankTowers = new SlotAssignmentSpec
        {
            RuleId = 43854u,
            StageIndex = 0,
            SlotCount = 2,
            Slots = tankSlots,
            ResolveAtSec = 149.5f,
            AllowedPartyMask = PartyBitMask.All8,
            IsSingleSoakerTowerSet = true
        };

        var partySlots = default(SlotCandidateBuffer8);
        partySlots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = new Vector2(108f, 108f), CoreRadiusYalms = 2.0f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        partySlots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(110f, 98f), CoreRadiusYalms = 2.0f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        partySlots[2] = new SlotCandidateSpec { SlotIndex = 2, AnchorXZ = new Vector2(90f, 92f), CoreRadiusYalms = 2.0f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        partySlots[3] = new SlotCandidateSpec { SlotIndex = 3, AnchorXZ = new Vector2(88f, 104f), CoreRadiusYalms = 2.0f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        var rulePartyTowers = new SlotAssignmentSpec
        {
            RuleId = 43853u,
            StageIndex = 0,
            SlotCount = 4,
            Slots = partySlots,
            ResolveAtSec = 149.5f,
            AllowedPartyMask = PartyBitMask.All8,
            IsSingleSoakerTowerSet = true
        };

        SlotMemberState[] members =
        [
            new() { EntityId = LocalPlayerId, PartySlotIndex = 0, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, PositionXZ = new Vector2(101f, 91f), IsAlive = true, MoveSpeedYalmsPerSec = 6f, IsSelf = true },
            new() { EntityId = Ally1Id, PartySlotIndex = 1, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionXZ = new Vector2(96f, 112f), IsAlive = true, MoveSpeedYalmsPerSec = 6f },
            new() { EntityId = Ally2Id, PartySlotIndex = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionXZ = new Vector2(108f, 108f), IsAlive = true, MoveSpeedYalmsPerSec = 6f },
            new() { EntityId = 3003UL, PartySlotIndex = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, PositionXZ = new Vector2(110f, 98f), IsAlive = true, MoveSpeedYalmsPerSec = 6f },
            new() { EntityId = 3004UL, PartySlotIndex = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionXZ = new Vector2(88f, 104f), IsAlive = true, MoveSpeedYalmsPerSec = 6f }
        ];

        var tankInitCount = 0;
        var partyInitCount = 0;
        for (var f = 0; f < 50; f++)
        {
            var t = 136.6f + (f * 0.01f);
            var rTank = solver.Solve(in ruleTankTowers, strategy, members, t);
            var rParty = solver.Solve(in rulePartyTowers, strategy, members, t);
            if (rTank.RebindReason == SlotRebindReason.InitialAssignment) tankInitCount++;
            if (rParty.RebindReason == SlotRebindReason.InitialAssignment) partyInitCount++;
        }

        Assert.Equal(1, tankInitCount);
        Assert.Equal(1, partyInitCount);

        Assert.True(solver.TryGetStageDebugState(0, 43854u, 137.1f, out var ridTank, out var slotTank, out _, out _, out _, out _));
        Assert.Equal(43854u, ridTank);
        Assert.Equal(1, slotTank);

        Assert.True(solver.TryGetStageDebugState(0, 43853u, 137.1f, out var ridParty, out var slotParty, out _, out _, out _, out _));
        Assert.Equal(43853u, ridParty);
        Assert.Equal(2, slotParty);

        // Zero allocations in steady state.
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 32; i++)
        {
            solver.Solve(in ruleTankTowers, strategy, members, 137.2f + (i * 0.01f));
            solver.Solve(in rulePartyTowers, strategy, members, 137.2f + (i * 0.01f));
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void CombatObjectiveBuilder_DisjointMandatoryGoalAndSlotGoal_ResolvesToSingleCritical()
    {
        var gTank = GoalSpec.CreateSoakDisk(new Vector2(102f, 90f), 3.45f);
        var gParty = GoalSpec.CreatePointAnchor(new Vector2(90f, 92f), 1.70f);
        var gOverlap = GoalSpec.CreatePointAnchor(new Vector2(100f, 90f), 1.70f);
        Assert.True(CombatObjectiveBuilder.AreSpatialGoalsDisjoint(in gTank, in gParty));
        Assert.False(CombatObjectiveBuilder.AreSpatialGoalsDisjoint(in gTank, in gOverlap));

        var config = CreateEnabledConfig();
        using var host = new EncounterHost(config);
        var hintsChannel = new MechanicsWorldHintsChannel();
        var perceptionPipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(CreateGeometryData()), hintsChannel);
        var builder = new CombatObjectiveBuilder(config, host);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(390_000L, 1300u, 1UL),
            Player = MakePlayer(new Vector3(100f, 0f, 95f)),
            Party = new[]
            {
                MakePartyMember(0, LocalPlayerId, new Vector3(100f, 0f, 95f), JobId.Gunbreaker, JobRole.Tank),
                MakePartyMember(1, Ally1Id, new Vector3(108f, 0f, 108f), JobId.Paladin, JobRole.Tank)
            }
        };
        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var roster = PartyPositionResolver.ResolveDeterministic(in frame);
        var perception = new PerceptionFrameSnapshot
        {
            IsActive = true,
            IsFrameExecutable = true,
            InCombat = true,
            ControlMovement = true,
            HasEncounterEngine = true,
            NowSec = 390.0f,
            NowMs = 390_000L,
            SafetyMarginYalms = 0.25f,
            PlayerPos3D = new Vector3(100f, 0f, 95f),
            PlayerXZ = new Vector2(100f, 95f),
            LocalPlayerSlot = 0,
            Arena = arena,
            LearnedDeathwall = ArenaBounds.CreateUnbounded(),
            Domain = WalkableDomain.FromArena(arena),
            PartyRoster = roster,
            LocalPartyPosition = PartyPosition.ST
        };

        // Case A: Same deadline -> sink mandatory SoakDisk stays Critical, disjoint slotGoal downgraded to Normal.
        perceptionPipe.Sink.BeginFrame(390.0f);
        perceptionPipe.Sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.SoakDisk,
            TargetXZ = new Vector2(102f, 90f),
            RadiusYalms = 4.0f,
            IsMandatory = true,
            StartSec = 390.0f,
            EndSec = 397.0f
        });
        var partySlots = default(SlotCandidateBuffer8);
        partySlots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = new Vector2(90f, 92f), CoreRadiusYalms = 2.0f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        partySlots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(108f, 108f), CoreRadiusYalms = 2.0f, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        perceptionPipe.Sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = 43853u,
            StageIndex = 0,
            SlotCount = 2,
            Slots = partySlots,
            ResolveAtSec = 397.0f,
            AllowedPartyMask = PartyBitMask.All8,
            IsSingleSoakerTowerSet = true
        });

        var objSame = builder.Build(in frame, perceptionPipe, in perception, false, false, true, default);
        var critCountSame = 0;
        for (var i = 0; i < objSame.HardConstraints.Count; i++)
        {
            if (objSame.HardConstraints[i].Priority == HardConstraintPriority.Critical)
                critCountSame++;
        }
        Assert.Equal(1, critCountSame);
        Assert.Equal(new Vector2(102f, 90f), objSame.HardConstraints.PrimaryGoal.TargetPosition);

        // Case B: Slot goal resolves strictly earlier (393s vs 397s) -> slotGoal wins Critical and sink goal downgrades to Normal.
        perceptionPipe.Sink.BeginFrame(390.5f);
        perceptionPipe.Sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.SoakDisk,
            TargetXZ = new Vector2(102f, 90f),
            RadiusYalms = 4.0f,
            IsMandatory = true,
            StartSec = 390.5f,
            EndSec = 397.0f
        });
        perceptionPipe.Sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = 43853u,
            StageIndex = 0,
            SlotCount = 2,
            Slots = partySlots,
            ResolveAtSec = 393.0f,
            AllowedPartyMask = PartyBitMask.All8,
            IsSingleSoakerTowerSet = true
        });

        var percLater = perception with { NowSec = 390.5f, NowMs = 390_500L };
        var objEarlierSlot = builder.Build(in frame, perceptionPipe, in percLater, false, false, true, default);
        var critCountEarlier = 0;
        for (var i = 0; i < objEarlierSlot.HardConstraints.Count; i++)
        {
            if (objEarlierSlot.HardConstraints[i].Priority == HardConstraintPriority.Critical)
                critCountEarlier++;
        }
        Assert.Equal(1, critCountEarlier);
        Assert.Equal(new Vector2(90f, 92f), objEarlierSlot.HardConstraints.PrimaryGoal.TargetPosition);
    }

    [Fact]
    public void MechanicsUnplannedHitTracker_SuppressesShieldedSelfSpreadDelayedDebuff_WhileCatchingOverlapAndAvoidableHits()
    {
        const uint aidSpread = 43866u;
        const uint statusMagicVuln = 2941u;
        const uint aidAvoidable = 43880u;
        const uint statusVulnUp = 1789u;

        var tracker = new MechanicsUnplannedHitTracker();
        var playerPos = new Vector3(100.23f, 0f, 89.02f);
        var party = new[]
        {
            MakePartyMember(0, LocalPlayerId, playerPos, JobId.Gunbreaker, JobRole.Tank),
            MakePartyMember(1, Ally1Id, new Vector3(110.8f, 0f, 100.8f), JobId.Paladin, JobRole.Tank)
        };
        var helper = MakeHelperCaster(Helper1Id, aidSpread, new Vector3(100f, 0f, 100f), null, 0f, LocalPlayerId, 500L);
        var baseFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(182_839L, 1300u, 1UL),
            Player = MakePlayer(playerPos),
            Entities = new[] { helper },
            Party = party
        };

        ReadOnlySpan<uint> owned = [aidSpread, aidAvoidable];
        ReadOnlySpan<uint> spreads = [aidSpread];
        ReadOnlySpan<ulong> spreadOwners = [LocalPlayerId];

        // 1. Frame f: shielded 0-damage single self-spread ActionEffect (43866, aux=0).
        var fSpread0 = baseFrame with
        {
            Events = new CombatEventBatch(182_820L, 182_839L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, Helper1Id, aidSpread, 182_839L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: LocalPlayerId, AuxiliaryValue: 0u) { TargetsLocalPlayer = true }
                })
        };
        var ctxSpread = new UnplannedHitContext
        {
            NowSec = 182.839f,
            PlayerThoughtSafe = true,
            ControlMovement = true,
            Arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f),
            EngineOwnedActionIds = owned,
            KnownSpreadActionIds = spreads,
            KnownSpreadOwnerIds = spreadOwners
        };
        tracker.ObserveFrame(in fSpread0, in ctxSpread);
        Assert.Equal(0, tracker.TotalHitCount);

        // 2. Frame f+1 (+13ms): unavoidable self-spread debuff 2941 from the same helper correlates to expected shielded spread -> suppressed.
        var fDebuff = baseFrame with
        {
            Header = new CombatFrameHeader(182_852L, 1300u, 1UL),
            Events = new CombatEventBatch(182_839L, 182_852L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.StatusApplied, Helper1Id, statusMagicVuln, 182_852L, SourceOrdinal: 1, SourceSequence: 1, TargetObjectId: LocalPlayerId, AuxiliaryValue: 1u) { TargetsLocalPlayer = true }
                })
        };
        tracker.ObserveFrame(in fDebuff, ctxSpread with { NowSec = 182.852f });
        Assert.Equal(0, tracker.TotalHitCount);

        // 3. Double-overlapping shielded spread (2x 0-dmg hits in same frame) followed by 2941 MUST still report!
        var fDoubleSpread = baseFrame with
        {
            Header = new CombatFrameHeader(200_000L, 1300u, 1UL),
            Events = new CombatEventBatch(199_980L, 200_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, Helper1Id, aidSpread, 200_000L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: LocalPlayerId, AuxiliaryValue: 0u) { TargetsLocalPlayer = true },
                    new(CombatEventKind.ActionEffect, Helper2Id, aidSpread, 200_000L, SourceOrdinal: 2, SourceSequence: 3, TargetObjectId: LocalPlayerId, AuxiliaryValue: 0u) { TargetsLocalPlayer = true }
                })
        };
        tracker.ObserveFrame(in fDoubleSpread, ctxSpread with { NowSec = 200.0f });
        var fOverlapDebuff = baseFrame with
        {
            Header = new CombatFrameHeader(200_013L, 1300u, 1UL),
            Events = new CombatEventBatch(200_000L, 200_013L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.StatusApplied, Helper1Id, statusMagicVuln, 200_013L, SourceOrdinal: 1, SourceSequence: 2, TargetObjectId: LocalPlayerId, AuxiliaryValue: 1u) { TargetsLocalPlayer = true }
                })
        };
        tracker.ObserveFrame(in fOverlapDebuff, ctxSpread with { NowSec = 200.013f });
        Assert.Equal(1, tracker.TotalHitCount);

        // 4. Unplanned avoidable AoE shielded to 0-dmg followed by 1789 Vuln Up MUST still report!
        var fAvoidable0 = baseFrame with
        {
            Header = new CombatFrameHeader(290_228L, 1300u, 1UL),
            Events = new CombatEventBatch(290_210L, 290_228L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, Helper2Id, aidAvoidable, 290_228L, SourceOrdinal: 2, SourceSequence: 4, TargetObjectId: LocalPlayerId, AuxiliaryValue: 0u) { TargetsLocalPlayer = true }
                })
        };
        tracker.ObserveFrame(in fAvoidable0, ctxSpread with { NowSec = 290.228f });
        var fVuln = baseFrame with
        {
            Header = new CombatFrameHeader(290_241L, 1300u, 1UL),
            Events = new CombatEventBatch(290_228L, 290_241L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.StatusApplied, Helper2Id, statusVulnUp, 290_241L, SourceOrdinal: 1, SourceSequence: 3, TargetObjectId: LocalPlayerId, AuxiliaryValue: 1u) { TargetsLocalPlayer = true }
                })
        };
        tracker.ObserveFrame(in fVuln, ctxSpread with { NowSec = 290.241f });
        Assert.Equal(2, tracker.TotalHitCount);

        // 5. Same-frame ActionEffect after AutoHazardSensor prunes a resolved AutoCast hazard:
        //    prior-frame AutoCast covering player MUST still classify as hit-inside (preventing ExpectedSoak suppression).
        const uint aidAutoLine = 43881u;
        var autoLine = HazardPrimitive.CreateRect(
            new Vector2(110f, 120f), -MathF.PI, 40f, 2f, 0f,
            startSec: 307.65f, endSec: 308.00f, id: 777u);
        ReadOnlySpan<HazardPrimitive> prevHaz = [autoLine];
        ReadOnlySpan<HazardMetadata> prevMeta = [new HazardMetadata(aidAutoLine, 0u, HazardSourceKind.AutoCast)];
        var victimPos = new Vector3(108.582f, 0f, 113.163f);

        var fPrev = baseFrame with
        {
            Header = new CombatFrameHeader(307_983L, 1300u, 1UL),
            Player = MakePlayer(victimPos),
            Events = new CombatEventBatch(307_970L, 307_983L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        ReadOnlySpan<uint> ownedWithAuto = [aidSpread, aidAvoidable, aidAutoLine];
        tracker.ObserveFrame(in fPrev, new UnplannedHitContext
        {
            NowSec = 307.983f,
            PlayerThoughtSafe = true,
            ControlMovement = true,
            Arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f),
            ActiveHazards = prevHaz,
            ActiveHazardMeta = prevMeta,
            EngineOwnedActionIds = ownedWithAuto,
            ExpectedSoakActive = true
        });

        // Next frame (+12ms): AutoHazardSensor already cleared aidAutoLine upon ActionEffect, leaving ActiveHazards empty.
        var fHit = fPrev with
        {
            Header = new CombatFrameHeader(307_995L, 1300u, 1UL),
            Events = new CombatEventBatch(307_983L, 307_995L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, Helper1Id, aidAutoLine, 307_995L, SourceOrdinal: 2, SourceSequence: 5, TargetObjectId: LocalPlayerId, AuxiliaryValue: 18_600u) { TargetsLocalPlayer = true }
                })
        };
        tracker.ObserveFrame(in fHit, new UnplannedHitContext
        {
            NowSec = 307.995f,
            PlayerThoughtSafe = true,
            ControlMovement = true,
            Arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f),
            ActiveHazards = ReadOnlySpan<HazardPrimitive>.Empty,
            ActiveHazardMeta = ReadOnlySpan<HazardMetadata>.Empty,
            EngineOwnedActionIds = ownedWithAuto,
            ExpectedSoakActive = true
        });
        Assert.Equal(3, tracker.TotalHitCount);
    }

    private static Configuration CreateEnabledConfig()
    {
        var cfg = new Configuration();
        cfg.Mechanics.Enabled = true;
        cfg.Mechanics.ControlMovement = true;
        return cfg;
    }

    private static PlayerSnapshot MakePlayer(Vector3 pos) =>
        new(LocalPlayerId, JobId.Gunbreaker, 100, pos, 0f, 301_974u, 301_974u, 10_000u, 10_000u, InCombat: true)
        {
            Role = JobRole.Tank,
            PartyPosition = PartyPosition.ST
        };

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong id, Vector3 pos, JobId job, JobRole role) =>
        new(slot, id, job, 100, 200_000u, 200_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = pos,
            IsTargetable = true,
            Role = role
        };

    private static EntitySnapshot MakeHelperCaster(
        ulong entityId,
        uint actionId,
        Vector3 pos,
        Vector3? castLoc,
        float? castRot,
        ulong castTargetId,
        long castRemMs) =>
        new(entityId, 9020u, CombatEntityCategory.Friendly, pos, 0.5f, castRot ?? 0f,
            false, true, actionId, castRemMs, false, false, false, false,
            100u, 100u, 0u, 0u, castTargetId == 0UL ? null : castTargetId)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastLocation = castLoc,
            CastRotation = castRot,
            CastTargetObjectId = castTargetId == 0UL ? null : castTargetId,
            CastTotalMs = Math.Max(100L, castRemMs - 280L)
        };

    private static IMemApiData CreateGeometryData(params (uint ActionId, ActionGeometryInfo Info)[] entries)
    {
        var map = new Dictionary<uint, ActionGeometryInfo>();
        foreach (var (id, info) in entries)
            map[id] = info;

        return DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 } && args[0] is uint aid)
            {
                if (map.TryGetValue(aid, out var info))
                {
                    args[1] = info;
                    return true;
                }
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });
    }
}
