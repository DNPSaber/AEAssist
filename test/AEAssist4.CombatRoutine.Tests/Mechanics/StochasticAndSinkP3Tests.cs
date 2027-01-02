using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// P3 随机多分支极小极大预站位、动态危险 4 子时刻采样、EncounterMechanicSink 五大存根实现、
/// Layer A 按 ID 抑制、阵亡队友槽位固定惩罚与稳态零堆分配回归测试。
/// </summary>
[Collection(RuntimePerfCollection.Name)]
public sealed class StochasticAndSinkP3Tests
{
    private const uint OwnedActionId = 30001u;
    private const uint ForeignActionId = 30002u;
    private static readonly WalkableDomain OpenArena =
        WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));

    [Fact]
    public void EncounterMechanicSinkImplementsAllFiveStubsBranchRegionsAndOwnedActionIds()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 10.0f);

        // Register engine-owned action IDs with duplicate ignored.
        sink.RegisterEngineOwnedActionId(OwnedActionId);
        sink.RegisterEngineOwnedActionId(OwnedActionId);
        sink.RegisterEngineOwnedActionId(0u);
        sink.RegisterEngineOwnedActionId(30003u);
        Assert.Equal(2, sink.EngineOwnedActionIds.Length);
        Assert.Equal(OwnedActionId, sink.EngineOwnedActionIds[0]);
        Assert.Equal(30003u, sink.EngineOwnedActionIds[1]);

        // 1. SubmitCoupledBand (PairDistanceBand emits hazard + optional SoakDisk goal).
        sink.SubmitCoupledBand(new CoupledBandSpec
        {
            RuleId = 101u,
            Kind = CoupledBandKind.PairDistanceBand,
            PartnerEntityId = 42UL,
            AnchorXZ = new Vector2(2f, 0f),
            MinDistanceYalms = 3f,
            MaxDistanceYalms = 10f,
            ExclusionRadiusYalms = 1f,
            StartSec = 10f,
            EndSec = 13f,
            Weight = 2f
        });
        Assert.Equal(1, sink.CoupledBands.Length);
        Assert.Equal(1, sink.Hazards.Length);
        Assert.True(sink.HasGoal);

        // 2. SubmitCloneProjection emits clone hazard primitive.
        sink.SubmitCloneProjection(new CloneProjectionSpec
        {
            CloneEntityId = 500UL,
            SourceEntityId = 100UL,
            OriginXZ = new Vector2(-4f, 4f),
            FacingRad = 0f,
            Shape = HazardShape.Circle,
            Param1 = 5f,
            ResolveAtSec = 12.5f
        });
        Assert.Equal(1, sink.CloneProjections.Length);
        Assert.Equal(2, sink.Hazards.Length);

        // 3. SubmitDebuffWave emits spread hazard + cleanse mask.
        sink.SubmitDebuffWave(new DebuffWaveSpec
        {
            WaveId = 202u,
            StatusId = 999u,
            AffectedPartyMask = PartyBitMask.FromSlot(1),
            TargetXZ = new Vector2(6f, 0f),
            RadiusYalms = 4.5f,
            ResolveAtSec = 14f,
            RequiresSpread = true,
            CleanseRequired = true
        });
        Assert.Equal(1, sink.DebuffWaves.Length);
        Assert.Equal(3, sink.Hazards.Length);
        Assert.True((sink.ShouldCleanseMask & (1 << 1)) != 0);

        // 4. SubmitTrailingWave emits ordered future steps skipping already-confirmed hits.
        sink.SubmitTrailingWave(new TrailingWaveSpec
        {
            WaveId = 303u,
            OriginXZ = new Vector2(0f, -8f),
            DirectionXZ = Vector2.UnitY,
            RadiusYalms = 3f,
            StepDistanceYalms = 3f,
            IntervalSec = 0.5f,
            FirstHitAtSec = 10.2f,
            RemainingSteps = 4,
            ActionEffectConfirmedAtSec = 10.3f
        });
        Assert.Equal(1, sink.TrailingWaves.Length);
        // Step 0 hit at 10.2s <= confirmed 10.3s, so steps 1..3 (3 hazards) remain.
        Assert.Equal(6, sink.Hazards.Length);

        // 5. SubmitBranchSafeRegion + SetBranchState tracks active mask and collapses stale branches.
        sink.SubmitBranchSafeRegion(new BranchSafeRegion
        {
            BranchId = 0,
            IsValid = true,
            SafeCenterXZ = new Vector2(-6f, 0f),
            SafeRadiusYalms = 2f,
            Probability = 0.5f,
            ResolveInSec = 5f
        });
        sink.SubmitBranchSafeRegion(new BranchSafeRegion
        {
            BranchId = 1,
            IsValid = true,
            SafeCenterXZ = new Vector2(6f, 0f),
            SafeRadiusYalms = 2f,
            Probability = 0.5f,
            ResolveInSec = 5f
        });
        sink.SetBranchState(activeBranchMask: 0b0011, hasResolvedBranch: false, resolvedBranchId: 0);
        Assert.False(sink.HasResolvedBranch);
        Assert.Equal((byte)0b0011, sink.ActiveBranchMask);
        Assert.True(sink.BranchRegions[0].IsValid);
        Assert.True(sink.BranchRegions[1].IsValid);

        sink.SetBranchState(activeBranchMask: 0b0011, hasResolvedBranch: true, resolvedBranchId: 1);
        Assert.True(sink.HasResolvedBranch);
        Assert.Equal((byte)1, sink.ResolvedBranchId);
        Assert.Equal((byte)0b0010, sink.ActiveBranchMask);
        Assert.False(sink.BranchRegions[0].IsValid);
        Assert.True(sink.BranchRegions[1].IsValid);

        // Locking branch 0 out of 0b0011 must collapse to 0b0001 and invalidate branch 1 (MECH-005).
        sink.SubmitBranchSafeRegion(new BranchSafeRegion
        {
            BranchId = 0,
            IsValid = true,
            SafeCenterXZ = new Vector2(-6f, 0f),
            SafeRadiusYalms = 2f,
            Probability = 0.5f,
            ResolveInSec = 5f
        });
        sink.SubmitBranchSafeRegion(new BranchSafeRegion
        {
            BranchId = 1,
            IsValid = true,
            SafeCenterXZ = new Vector2(6f, 0f),
            SafeRadiusYalms = 2f,
            Probability = 0.5f,
            ResolveInSec = 5f
        });
        sink.SetBranchState(activeBranchMask: 0b0011, hasResolvedBranch: true, resolvedBranchId: 0);
        Assert.True(sink.HasResolvedBranch);
        Assert.Equal((byte)0, sink.ResolvedBranchId);
        Assert.Equal((byte)0b0001, sink.ActiveBranchMask);
        Assert.True(sink.BranchRegions[0].IsValid);
        Assert.False(sink.BranchRegions[1].IsValid);

        sink.ClearEngineOwnedActionIds();
        Assert.Equal(0, sink.EngineOwnedActionIds.Length);
    }

    [Fact]
    public void BranchSafeRegionPreemptionHashMinimaxPrePositionAndStochasticHintsSurfaceCleanly()
    {
        // Verify TacticalInputSlot fixed buffer + preemption hash sensitivity.
        var slot = new TacticalInputSlot();
        slot.Clear();
        slot.Epoch = 1UL;
        slot.BranchRegions[0] = new BranchSafeRegion
        {
            BranchId = 0,
            IsValid = true,
            SafeCenterXZ = new Vector2(-8f, 0f),
            SafeRadiusYalms = 1.5f,
            Probability = 0.5f,
            ResolveInSec = 6f,
            SlidecastAllowanceSteps = 1
        };
        slot.BranchRegions[1] = new BranchSafeRegion
        {
            BranchId = 1,
            IsValid = true,
            SafeCenterXZ = new Vector2(8f, 0f),
            SafeRadiusYalms = 1.5f,
            Probability = 0.5f,
            ResolveInSec = 6f,
            SlidecastAllowanceSteps = 1
        };
        var hashNoMask = slot.ComputePreemptionEdgeHash();
        slot.ActiveBranchMask = 0b0011;
        var hashTwoBranches = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(hashNoMask, hashTwoBranches);

        slot.ResolvedBranchId = 1;
        var hashResolved = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(hashTwoBranches, hashResolved);

        // Tier D minimax: player at (-7, 0) near branch 0 must pre-position toward midpoint (0, 0)
        // when branches 0 (-8, 0) and 1 (+8, 0) are both active (worst-case alpha = 0.65f).
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;
        var player = new SolverPlayerState
        {
            Position = new Vector2(-7f, 0f),
            MoveSpeedYalmsPerSec = 6.0f,
            EffectiveGcdSec = 2.5f
        };
        ReadOnlySpan<BranchSafeRegion> branches = slot.BranchRegions;
        var result = solver.Solve(
            workspace,
            in OpenArena,
            ReadOnlySpan<HazardPrimitive>.Empty,
            GoalSpec.None(),
            in player,
            nowSec: 0f,
            in config,
            computeClock: null,
            branches,
            activeBranchMask: 0b0011,
            resolvedBranchId: 0);

        Assert.True(result.PlanNeedsMove);
        Assert.True(
            result.TargetPoint.X > -3.0f && result.TargetPoint.X < 3.0f,
            $"Expected minimax pre-position near midpoint between (-8,0) and (+8,0), got {result.TargetPoint}.");
        Assert.True(result.HasStochasticPrior);
        Assert.True(result.StochasticMoveDistanceP95Yalms > 0f);
        Assert.True(result.StochasticMoveDemandCvarGcds > 0f);

        // Verify derived stochastic fields surface through MechanicsSolverHintsAdapter into CasterMobilityHints.
        var adapted = MechanicsSolverHintsAdapter.Convert(
            in result,
            new MechanicsSolverHintsContext
            {
                SampledAtMs = 1_000L,
                HasActiveModule = true,
                IsTurretMode = true,
                HasStochasticPrior = true,
                StochasticMoveProb = 0.25f,
                StochasticMoveDistanceP95Yalms = 2.0f,
                StochasticMoveDemandCvarGcds = 0.5f,
                StochasticStationDwellProb = 0.90f,
                ExpectedInstantDemandMeanGcds = 0.2f
            });

        var mob = adapted.WorldHints.CasterMobility;
        Assert.True(mob.HasStochasticPrior);
        Assert.Equal(MathF.Max(result.StochasticMoveProb, 0.25f), mob.StochasticMoveProb, 1e-4f);
        Assert.Equal(MathF.Max(result.StochasticMoveDistanceP95Yalms, 2.0f), mob.StochasticMoveDistanceP95Yalms, 1e-4f);
        Assert.Equal(MathF.Max(result.StochasticMoveDemandCvarGcds, 0.5f), mob.StochasticMoveDemandCvarGcds, 1e-4f);
        Assert.Equal(MathF.Min(result.StochasticStationDwellProb, 0.90f), mob.StochasticStationDwellProb, 1e-4f);
        Assert.Equal(MathF.Max(result.ExpectedInstantDemandMeanGcds, 0.2f), mob.ExpectedInstantDemandMeanGcds, 1e-4f);
    }

    [Fact]
    public void DynamicHazardFourSubTimestampSamplingCatchesCrossingBetweenEndpoints()
    {
        // Hazard starts far at x=-12 at t=0, sweeps across player at x=0 near t=0.6s, ends far at x=+12 at t=1.2s.
        // At both endpoints t=0 and t=1.2, player at (0,0) is far outside the circle; only intermediate samples hit!
        var sweeping = HazardPrimitive.CreateCircle(
            origin: new Vector2(-12f, 0f),
            radiusYalms: 4.5f,
            startSec: 0f,
            endSec: 1.2f,
            isMoving: true,
            linearVelocity: new Vector2(20f, 0f),
            motionRefSec: 0f);

        Assert.True(sweeping.IsMovingOrRotating);
        Assert.True(sweeping.SignedDistanceAt(Vector2.Zero, 0f) > 5f);
        Assert.True(sweeping.SignedDistanceAt(Vector2.Zero, 1.2f) > 5f);

        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            EffectiveGcdSec = 2.5f
        };
        ReadOnlySpan<HazardPrimitive> hazards = [sweeping];

        var result = solver.Solve(workspace, in OpenArena, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);

        Assert.True(
            result.PlanNeedsMove,
            $"4-sub-timestamp sampling must detect sweeping hazard crossing (0,0) between endpoints. Got Tier={result.Tier}, NeedsMove={result.NeedsMove}, Target={result.TargetPoint}, MinSdf={result.TargetMinHazardSdf:F3}, Eval={result.EvaluatedCandidates}, Expanded={result.ExpandedSippNodes}, Wp={result.WaypointCount}.");
        Assert.True(
            Vector2.Distance(result.TargetPoint, Vector2.Zero) > 0.5f,
            $"Expected solver to move away from origin for dynamic sweeping hazard, got {result.TargetPoint}.");
    }

    [Fact]
    public void AutoHazardSensorPerIdSuppressionSkipsOwnedAndEmitsForeignGenericHazard()
    {
        var sensor = new AutoHazardSensor(new EmptyMemApiData());
        ReadOnlySpan<uint> ownedIds = [OwnedActionId];
        var destination = new HazardPrimitive[16];

        var frame = new CombatFrame
        {
            Events = new CombatEventBatch(
                WindowStartMs: 0L,
                WindowEndMs: 100L,
                Loss: new EventLoss(EventLossKind.Complete, null),
                Events: new CombatEvent[]
                {
                    new(
                        Kind: CombatEventKind.MapEffect,
                        ActorObjectId: 100UL,
                        ActionId: OwnedActionId,
                        ObservedAtMs: 10L,
                        SourceOrdinal: 1,
                        SourceSequence: 1,
                        AuxiliaryValue: 1)
                    {
                        EffectPositionYalms = new Vector3(5f, 0f, 5f)
                    },
                    new(
                        Kind: CombatEventKind.MapEffect,
                        ActorObjectId: 100UL,
                        ActionId: ForeignActionId,
                        ObservedAtMs: 20L,
                        SourceOrdinal: 1,
                        SourceSequence: 2,
                        AuxiliaryValue: 2)
                    {
                        EffectPositionYalms = new Vector3(-5f, 0f, -5f)
                    }
                })
        };

        var count = sensor.SenseHazards(
            in frame,
            destination,
            nowSec: 0f,
            sensorPolicy: ScriptSensorPolicy.FullGeneric,
            onlineAoeActions: null,
            engineOwnedActionIds: ownedIds);

        Assert.Equal(1, count);
        Assert.Equal(new Vector2(-5f, -5f), destination[0].Origin);
    }

    [Fact]
    public void CombinatorialSlotSolverAssignsFlatTenThousandCostToDeadAndIncapacitatedAllies()
    {
        var solver = new CombinatorialSlotSolver();
        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec
        {
            SlotIndex = 0,
            AnchorXZ = new Vector2(0f, 0f),
            CoreRadiusYalms = 1.5f,
            PreferredPosition = PartyPosition.D4,
            AllowedPositions = PartyPositionMask.All,
            IsVitalSlot = true
        };
        slots[1] = new SlotCandidateSpec
        {
            SlotIndex = 1,
            AnchorXZ = new Vector2(10f, 0f),
            CoreRadiusYalms = 1.5f,
            PreferredPosition = PartyPosition.None,
            AllowedPositions = PartyPositionMask.All,
            IsVitalSlot = true
        };

        var rule = new SlotAssignmentSpec
        {
            RuleId = 909u,
            StageIndex = 0,
            SlotCount = 2,
            ResolveAtSec = 10f,
            AllowedPartyMask = PartyBitMask.All8,
            Slots = slots
        };

        // Member 0 is dead/incapacitated D4 standing directly ON PreferredPosition D4 slot 0 (0,0).
        // Member 1 is alive D3 (no pref) at (4.5,0), closer to slot 0 than slot 1 (10,0).
        // With the old bug (10_000 + dist - 25), member 0 biased slot 0 by -35 vs slot 1, forcing alive member 1 to slot 1.
        // With flat 10_000f cost, alive member 1 must immediately claim closer slot 0 in both dead and incapacitated cases.
        ReadOnlySpan<SlotMemberState> members =
        [
            new SlotMemberState
            {
                EntityId = 1UL,
                PositionXZ = new Vector2(0f, 0f),
                PartyPosition = PartyPosition.D4,
                Role = JobRole.MagicDps,
                IsAlive = false,
                IsIncapacitated = false,
                IsSelf = false
            },
            new SlotMemberState
            {
                EntityId = 2UL,
                PositionXZ = new Vector2(4.5f, 0f),
                PartyPosition = PartyPosition.D3,
                Role = JobRole.RangedDps,
                IsAlive = true,
                IsIncapacitated = false,
                IsSelf = true
            }
        ];

        // First run with dead member standing right on slot 0 (distance=0, preferred=-25)
        // versus incapacitated member standing right on slot 0: alive self must claim slot 0 in both cases.
        var resDead = solver.Solve(in rule, DutyStrategyRuntime.Default, members, nowSec: 0f);
        Assert.Equal(0, resDead.SelfSlotIndex);

        var solverIncap = new CombinatorialSlotSolver();
        ReadOnlySpan<SlotMemberState> membersIncap =
        [
            members[0] with { IsAlive = true, IsIncapacitated = true },
            members[1]
        ];
        var resIncap = solverIncap.Solve(in rule, DutyStrategyRuntime.Default, membersIncap, nowSec: 0f);
        Assert.Equal(0, resIncap.SelfSlotIndex);
    }

    [Fact]
    public void HybridAvoidanceSolverWithActiveBranchSafeRegionsAllocatesZeroBytesInSteadyState()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var config = SolverConfig.CasterTurret;
        var stZones = SpatialValueZoneSet.Empty;
        var stZone = SpatialValueZone.CreateCircle(
            1u, new Vector2(-4f, 0f), 2.85f, 50.0f, ZonePriorityLayer.SelfAnchor,
            ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.IntersectActiveHazards | ZoneFlags.SuppressExtraClearance,
            edgeSoftWeightScale: 0.15f, safeHorizonSec: 10f, boundarySampleCount: 12);
        stZones.TryAdd(in stZone);
        var player = new SolverPlayerState
        {
            Position = new Vector2(-4f, 0f),
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.0f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f,
            ValueZones = stZones
        };

        BranchSafeRegionBuffer8 branchBuf = default;
        branchBuf[0] = new BranchSafeRegion
        {
            BranchId = 0,
            IsValid = true,
            SafeCenterXZ = new Vector2(-8f, 0f),
            SafeRadiusYalms = 1.5f,
            Probability = 0.4f,
            ResolveInSec = 5f,
            SlidecastAllowanceSteps = 1
        };
        branchBuf[1] = new BranchSafeRegion
        {
            BranchId = 1,
            IsValid = true,
            SafeCenterXZ = new Vector2(8f, 0f),
            SafeRadiusYalms = 1.5f,
            Probability = 0.4f,
            ResolveInSec = 5f,
            SlidecastAllowanceSteps = 1
        };
        branchBuf[2] = new BranchSafeRegion
        {
            BranchId = 2,
            IsValid = true,
            SafeCenterXZ = new Vector2(0f, 8f),
            SafeRadiusYalms = 2.0f,
            Probability = 0.2f,
            ResolveInSec = 6f,
            SlidecastAllowanceSteps = 2
        };
        ReadOnlySpan<BranchSafeRegion> branches = branchBuf;

        // Warm up JIT and internal buffers.
        _ = solver.Solve(workspace, in OpenArena, ReadOnlySpan<HazardPrimitive>.Empty, GoalSpec.None(), in player, 0f, in config, null, branches, 0b0111, 0);
        _ = solver.Solve(workspace, in OpenArena, ReadOnlySpan<HazardPrimitive>.Empty, GoalSpec.None(), in player, 0.05f, in config, null, branches, 0b0111, 0);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
        {
            _ = solver.Solve(workspace, in OpenArena, ReadOnlySpan<HazardPrimitive>.Empty, GoalSpec.None(), in player, 0.01f * i, in config, null, branches, 0b0111, 0);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    private sealed class EmptyMemApiData : IMemApiData
    {
        public string? GetActionName(uint actionId) => null;
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info)
        {
            info = default;
            return false;
        }
    }
}
