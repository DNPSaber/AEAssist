using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;
using ContractActionResult = AEAssist4.CombatRoutine.Contracts.ActionExecutionResult;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #330 宿主运行时共性修复回归测试：
/// 覆盖 S2（全职业位移空间硬约束门控）、S3-host（手动释放保护窗与 P5/P11 同帧手操撤销）、
/// S4（生存/多波疾跑最小驻留锁与手操追尾地火放行生存疾跑）、S6-host（未来 6s 安全窗场中靠拢）与 S7（PointAnchor 半径回退）。
/// </summary>
public sealed class Issue330HostRuntimeTests
{
    private const ulong PlayerId = 1001UL;
    private const ulong BossId = 2001UL;
    private const ulong H1Id = 3001UL;
    private const ulong H2Id = 3002UL;
    private const ulong SamLp1Id = 3003UL;
    private const ulong RprLp2Id = 3004UL;
    private const uint AetherialManipulationId = 155u;
    private const uint LeyLinesAnchorDataId = 2000181u;

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class EmptyGeometryData : IMemApiData
    {
        public string? GetActionName(uint id) => null;
        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint id) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info)
        {
            info = default;
            return false;
        }
    }

    private sealed class StubManualMovement : IMemApiMovement
    {
        public bool ManualActive { get; set; }
        public bool IsOverrideActive { get; private set; }
        public bool IsMovementLocked() => false;
        public Vector3? DesiredDirection => null;
        public Vector3? DesiredDestination => null;
        public void MoveInDirection(Vector3 worldDirection) => IsOverrideActive = true;
        public void MoveTowards(Vector3 worldDestination, float arrivalToleranceYalms = 0.3f) => IsOverrideActive = true;
        public void SetFacing(float radians) { }
        public void Stop() => IsOverrideActive = false;
        public bool TryJump() => false;
        public float? GetMovementSpeed() => 6.0f;
        public bool IsManualMovementActive() => ManualActive;
    }

    private sealed class RecordingCombatRoutineService : ICombatRoutineService
    {
        public List<SprintScheduleRequest> SubmittedSprints { get; } = [];
        public List<string?> CancelledSources { get; } = [];
        public SprintScheduleRequest? CurrentPending { get; private set; }

        public bool IsEnabled { get; set; } = true;
        public bool IsPaused { get; set; }
        public bool IsStopped { get; set; }
        public bool IsAutoMitigationEnabled { get; set; }
        public bool IsAutoPotionEnabled { get; set; }
        public bool IsBurstEnabled { get; set; }
        public bool IsAoeEnabled { get; set; }
        public bool IsAutoInterruptEnabled { get; set; }
        public bool IsProactiveAttackEnabled { get; set; }
        public CombatDutyMode DutyMode { get; set; }
        public CombatRoutineSnapshot Snapshot => throw new NotSupportedException();
        public ContractActionResult RequestSprint(string source = "ui-sprint") => new(true, ContractErrorCode.None, null);
        public bool InvokeNamedCommand(string name, string? invokerKey = null) => false;

        public ContractActionResult RequestSprintScheduled(in SprintScheduleRequest request)
        {
            SubmittedSprints.Add(request);
            CurrentPending = request;
            return new(true, ContractErrorCode.None, null);
        }

        public bool CancelScheduledSprint(string? source = null)
        {
            CancelledSources.Add(source);
            if (CurrentPending is not { } cur)
                return false;
            if (source is not null && !string.Equals(cur.Source, source, StringComparison.Ordinal))
                return false;
            CurrentPending = null;
            return true;
        }

        public SprintScheduleRequest? PendingScheduledSprint => CurrentPending;

        public bool TryExecutePausedSprintDirect(in SprintScheduleRequest request, bool actionsSuppressed, bool imminentSpecialBlocksAction) => false;
    }

    private sealed class RecordingExecutionHost(uint resolvedActionId) : IActionExecutionHost
    {
        public List<(uint ActionId, ResolvedActionTarget Target)> Submitted { get; } = [];

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame) =>
            new(ContractErrorCode.None, resolvedActionId, ResolvedActionTarget.ForObjectId(frame.Player.ObjectId));

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target) =>
            ContractErrorCode.None;

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Submitted.Add((actualId, target));
            return true;
        }
    }

    private static CombatFrame MakeFrame(
        long nowMs,
        JobId job,
        JobRole role,
        Vector3 playerPos,
        PartyPosition partyPosition = PartyPosition.D4,
        PartyMemberSnapshot[]? party = null,
        EntitySnapshot[]? entities = null,
        StatusSnapshot[]? statuses = null,
        ulong? currentTargetId = BossId,
        bool isCasting = false,
        long? castRemainingMs = null)
    {
        return new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = nowMs },
            Encounter = new EncounterSnapshot { TerritoryId = 1362u, InCombat = true, InBossBattle = true, IsPvp = false },
            Player = new PlayerSnapshot(
                ObjectId: PlayerId,
                JobId: job,
                Level: 100,
                PositionYalms: playerPos,
                FacingRadians: 0f,
                CurrentHp: 185_000u,
                MaxHp: 185_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                InCombat: true)
            {
                Role = role,
                PartyPosition = partyPosition,
                IsCasting = isCasting,
                CastRemainingMs = castRemainingMs
            },
            CurrentTarget = new CurrentTargetSnapshot { ObjectId = currentTargetId },
            Party = party ?? [],
            Entities = entities ?? [],
            Statuses = statuses ?? []
        };
    }

    private static EntitySnapshot MakeBoss(Vector3 pos, float hitbox = 3.0f) => new(
        ObjectId: BossId,
        DataId: 19905u,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: pos,
        HitboxRadiusYalms: hitbox,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 50_000_000u,
        MaxHp: 50_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: PlayerId)
    {
        IsBoss = true
    };

    private static EntitySnapshot MakeLeyLines(Vector3 pos) => new(
        ObjectId: 9001UL,
        DataId: LeyLinesAnchorDataId,
        Category: CombatEntityCategory.Friendly,
        PositionYalms: pos,
        HitboxRadiusYalms: 0.5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: false,
        IsHostile: false,
        IsDead: false,
        InCombat: false,
        CurrentHp: 0u,
        MaxHp: 0u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        OwnerObjectId = PlayerId
    };

    private static PartyMemberSnapshot MakeMember(byte slot, ulong id, JobId job, JobRole role, PartyPosition pos, Vector3 worldPos) =>
        new(slot, id, job, 100, 200_000u, 200_000u, 10_000u, 10_000u, false)
        {
            Role = role,
            ResolvedPartyPosition = pos,
            PositionYalms = worldPos,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true
        };

    [Fact]
    public void BetweenTheLines_BlockedByProbeAndHints_WhenLeyLinesOutsideActiveStackOrTower()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var clock = new ZeroClock();
        var host = new EncounterHost(config, computeClock: clock);
        var hintsChannel = new MechanicsWorldHintsChannel();
        var perception = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new EmptyGeometryData()));
        var objectiveBuilder = new CombatObjectiveBuilder(config, host);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var planner = new TacticalPlannerRuntime(config, host, dispatcher, new MechanicsUnplannedHitTracker());
        var bridge = new TacticalActuationBridge(config, host, hintsChannel);

        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var domain = WalkableDomain.FromArena(arena);
        var stackPos = new Vector2(108f, 100f);
        var leyLinesPos = new Vector2(103f, 100f); // 5.0y away from stack/tower (within old 6.0y anchor relaxation, outside 2.0y tower/stack)

        // 1. Normal-priority PointAnchor (non-exact, 2.0y deadband) at (108, 100): Ley Lines at (103, 100) is 5.0y away and must NOT be relaxed to 6.0y.
        var towerGoal = GoalSpec.CreatePointAnchor(stackPos, deadbandYalms: 2.0f, anchorWeight: 4.0f, requiresExactOccupancy: false);
        var hardConstraints = HardConstraintBuffer.Empty;
        hardConstraints.TryAddGoal(in towerGoal, HardConstraintPriority.Normal, id: 10u);

        var objective = new CombatObjectiveFrameOutput
        {
            HardConstraints = hardConstraints,
            EffectiveGoal = towerGoal,
            SolverGoal = towerGoal,
            GoalIsMandatory = false,
            IsTurretMode = true,
            MoveSpeedYalmsPerSec = 6.0f,
            HasValidTarget = true,
            EffectiveCombatValue = CombatValueField.CreateCaster(new Vector2(100f, 100f), 3.0f, false, 0f, 0f)
        };

        Assert.False(WorldHintsAndEdgeLogSystem.AreMandatorySpatialConstraintsSatisfied(in objective, leyLinesPos, nowSec: 20.0f));

        // 2. Execute bridge so live Probes (ProbeIsPositionSafe / ProbeDashCore) and WorldHints (IsStationAnchorCenterSafe / IsStationReturnPathSafe) all block BTL (7419).
        var frame = MakeFrame(
            nowMs: 20_000L,
            job: JobId.BlackMage,
            role: JobRole.MagicDps,
            playerPos: new Vector3(stackPos.X, 0f, stackPos.Y),
            entities: [MakeBoss(new Vector3(100f, 0f, 100f)), MakeLeyLines(new Vector3(leyLinesPos.X, 0f, leyLinesPos.Y))]);

        var perceptionSnap = new PerceptionFrameSnapshot
        {
            NowMs = 20_000L,
            NowSec = 20.0f,
            InCombat = true,
            ControlMovement = true,
            PlayerPos3D = new Vector3(stackPos.X, 0f, stackPos.Y),
            PlayerXZ = stackPos,
            Arena = arena,
            Domain = domain,
            HasActiveStationAnchor = true,
            ActiveStationCenterXZ = leyLinesPos,
            ActiveStationRadiusYalms = 2.85f,
            LocalPartyPosition = PartyPosition.D4
        };
        var solveOut = new TacticalSolveFrameOutput
        {
            Domain = domain,
            Result = new SolverResult
            {
                NeedsMove = false,
                PlanNeedsMove = false,
                Regime = CasterMovementRegime.TurretHold,
                TargetPoint = stackPos,
                NextWaypoint = stackPos,
                Tier = SolveTier.L0Stay
            }
        };

        bridge.Execute(in frame, perception, in perceptionSnap, objectiveBuilder, in objective, planner, in solveOut,
            controlMove: true, isCombatPaused: false, isCombatStopped: false);

        var mob = hintsChannel.LatestOutput.WorldHints.CasterMobility;
        Assert.False(mob.IsStationAnchorCenterSafe);
        Assert.False(mob.IsStationReturnPathSafe);
        Assert.False(hintsChannel.IsPositionSafe(in frame, new Vector3(leyLinesPos.X, 0f, leyLinesPos.Y)));
        Assert.False(hintsChannel.IsDashSafe(in frame, new Vector3(stackPos.X, 0f, stackPos.Y), new Vector3(leyLinesPos.X, 0f, leyLinesPos.Y), isBlink: false));
    }

    [Fact]
    public void GapCloser_IsDashSafe_FalseWhenLandingLeavesMandatoryStack()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var clock = new ZeroClock();
        var host = new EncounterHost(config, computeClock: clock);
        var hintsChannel = new MechanicsWorldHintsChannel();
        var perception = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new EmptyGeometryData()));
        var objectiveBuilder = new CombatObjectiveBuilder(config, host);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var planner = new TacticalPlannerRuntime(config, host, dispatcher, new MechanicsUnplannedHitTracker());
        var bridge = new TacticalActuationBridge(config, host, hintsChannel);

        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var domain = WalkableDomain.FromArena(arena);
        var bossPos = new Vector2(100f, 100f);
        var stackPos = new Vector2(112f, 100f); // Player is standing inside H2 stack 12y East of boss.
        var stackGoal = GoalSpec.CreateStackDisk(stackPos, 4.5f, soakWeight: 8f, targetEntityId: H2Id);
        var hardConstraints = HardConstraintBuffer.Empty;
        hardConstraints.TryAddGoal(in stackGoal, HardConstraintPriority.Critical, id: 1u);

        var objective = new CombatObjectiveFrameOutput
        {
            HardConstraints = hardConstraints,
            EffectiveGoal = stackGoal,
            SolverGoal = stackGoal,
            GoalIsMandatory = true,
            IsTurretMode = false,
            MoveSpeedYalmsPerSec = 6.0f,
            HasValidTarget = true,
            EffectiveCombatValue = CombatValueField.CreateMelee(bossPos, 3.0f, 0f, PositionalSide.Any)
        };

        // Samurai standing in mandatory stack at (112, 100), targeting boss at (100, 100): gap closer lands at (103, 100), leaving stack.
        var frame = MakeFrame(
            nowMs: 25_000L,
            job: JobId.Samurai,
            role: JobRole.MeleeDps,
            playerPos: new Vector3(stackPos.X, 0f, stackPos.Y),
            partyPosition: PartyPosition.D2,
            entities: [MakeBoss(new Vector3(bossPos.X, 0f, bossPos.Y), hitbox: 3.0f)]);

        var perceptionSnap = new PerceptionFrameSnapshot
        {
            NowMs = 25_000L,
            NowSec = 25.0f,
            InCombat = true,
            ControlMovement = true,
            PlayerPos3D = new Vector3(stackPos.X, 0f, stackPos.Y),
            PlayerXZ = stackPos,
            Arena = arena,
            Domain = domain,
            LocalPartyPosition = PartyPosition.D2
        };
        var solveOut = new TacticalSolveFrameOutput
        {
            Domain = domain,
            Result = new SolverResult
            {
                NeedsMove = false,
                PlanNeedsMove = false,
                TargetPoint = stackPos,
                NextWaypoint = stackPos,
                Tier = SolveTier.L0Stay
            }
        };

        bridge.Execute(in frame, perception, in perceptionSnap, objectiveBuilder, in objective, planner, in solveOut,
            controlMove: true, isCombatPaused: false, isCombatStopped: false);

        // Both WorldHints.IsDashSafe and live ProbeDashCore must reject dashing out of the mandatory stack.
        Assert.Equal(false, hintsChannel.LatestOutput.WorldHints.IsDashSafe);
        Assert.False(hintsChannel.IsDashSafe(in frame, new Vector3(stackPos.X, 0f, stackPos.Y), new Vector3(103f, 0f, 100f), isBlink: false));
        // Staying inside the stack (e.g. dashing to an ally inside stack at (111, 100)) remains allowed.
        Assert.True(hintsChannel.IsDashSafe(in frame, new Vector3(stackPos.X, 0f, stackPos.Y), new Vector3(111f, 0f, 100f), isBlink: false));
    }

    [Fact]
    public void RecommendedTeleportAlly_RejectsH1StackAllyForD4()
    {
        var config = new Configuration();
        var clock = new ZeroClock();
        var host = new EncounterHost(config, computeClock: clock);
        var perception = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new EmptyGeometryData()));
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(30.0f);

        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var domain = WalkableDomain.FromArena(arena);
        var playerXZ = new Vector2(86f, 100f); // D4 starts West of H1.
        var h1StackPos = new Vector2(94f, 100f); // H1/LP1 stack West (closer to player along the way!)
        var h2StackPos = new Vector2(108f, 100f); // H2/LP2 stack East (D4's assigned group)

        // Emit dual-healer stack slots (H1 West + H2 East).
        var slots = default(SlotCandidateBuffer8);
        var group1Mask = PartyPositionMask.MT | PartyPositionMask.H1 | PartyPositionMask.D1 | PartyPositionMask.D3;
        var group2Mask = PartyPositionMask.ST | PartyPositionMask.H2 | PartyPositionMask.D2 | PartyPositionMask.D4;
        slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = h1StackPos, CoreRadiusYalms = 4.8f, AllowedPositions = group1Mask, IsVitalSlot = true };
        slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = h2StackPos, CoreRadiusYalms = 4.8f, AllowedPositions = group2Mask, IsVitalSlot = true };
        sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = 50046u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.RoleBalancedPairStack,
            SlotCount = 2,
            Slots = slots,
            ResolveAtSec = 34.0f,
            AllowedPartyMask = PartyBitMask.All8
        });

        var h2Goal = GoalSpec.CreateStackDisk(h2StackPos, 4.8f, soakWeight: 8f, targetEntityId: H2Id);
        var hardConstraints = HardConstraintBuffer.Empty;
        hardConstraints.TryAddGoal(in h2Goal, HardConstraintPriority.Critical, id: 1u);

        var objective = new CombatObjectiveFrameOutput
        {
            HardConstraints = hardConstraints,
            EffectiveGoal = h2Goal,
            SolverGoal = h2Goal,
            GoalIsMandatory = true,
            IsTurretMode = true,
            MoveSpeedYalmsPerSec = 6.0f,
            HasValidTarget = true,
            EffectiveCombatValue = CombatValueField.CreateCaster(new Vector2(100f, 100f), 3.0f, false, 0f, 0f)
        };

        var roster = default(PartyRosterSnapshot);

        // Case 1: Only LP1 allies (H1 / SAM) exist in H1's stack -> MUST NOT recommend teleporting to H1/SAM!
        var partyH1Only = new[]
        {
            MakeMember(0, PlayerId, JobId.BlackMage, JobRole.MagicDps, PartyPosition.D4, new Vector3(playerXZ.X, 0f, playerXZ.Y)),
            MakeMember(1, H1Id, JobId.WhiteMage, JobRole.Healer, PartyPosition.H1, new Vector3(h1StackPos.X, 0f, h1StackPos.Y)),
            MakeMember(2, SamLp1Id, JobId.Samurai, JobRole.MeleeDps, PartyPosition.D1, new Vector3(h1StackPos.X + 0.5f, 0f, h1StackPos.Y))
        };
        var frameH1Only = MakeFrame(30_000L, JobId.BlackMage, JobRole.MagicDps, new Vector3(playerXZ.X, 0f, playerXZ.Y), PartyPosition.D4, party: partyH1Only);
        var percSnap = new PerceptionFrameSnapshot
        {
            NowMs = 30_000L,
            NowSec = 30.0f,
            InCombat = true,
            ControlMovement = true,
            PlayerPos3D = new Vector3(playerXZ.X, 0f, playerXZ.Y),
            PlayerXZ = playerXZ,
            Arena = arena,
            Domain = domain,
            PartyRoster = roster,
            LocalPartyPosition = PartyPosition.D4
        };
        var solveOut = new TacticalSolveFrameOutput
        {
            Domain = domain,
            Result = new SolverResult
            {
                NeedsMove = true,
                PlanNeedsMove = true,
                MovePermittedNow = true,
                Regime = CasterMovementRegime.PlannedInstant,
                TargetPoint = h2StackPos,
                NextWaypoint = h2StackPos,
                RequiredMoveDistanceYalms = Vector2.Distance(playerXZ, h2StackPos),
                EarliestThreatSec = 34.0f,
                TimeUntilMandatoryMoveSec = 1.0f,
                SlackToDeadlineSec = -0.2f,
                Tier = SolveTier.L0Analytic
            }
        };

        var hintsNoLp2 = WorldHintsAndEdgeLogSystem.BuildHintsContext(
            in frameH1Only, perception, in percSnap, in objective, in solveOut, sink,
            ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<HazardPrimitive>.Empty,
            default, SolverConfig.CasterTurret, 0.25f, takeoverActive: true, isNonHazardApproachOrDrift: false,
            stationDisplacedDurationMs: 0, 3_000L, 5_000L, 5_000L);
        Assert.Equal(0UL, hintsNoLp2.RecommendedTeleportAllyObjectId);
        Assert.False(hintsNoLp2.IsTeleportLandingSafe);

        // Case 2: Add H2/RPR inside H2's stack -> recommends LP2 ally (H2/RPR), NEVER H1/SAM.
        var partyBoth = new[]
        {
            MakeMember(0, PlayerId, JobId.BlackMage, JobRole.MagicDps, PartyPosition.D4, new Vector3(playerXZ.X, 0f, playerXZ.Y)),
            MakeMember(1, H1Id, JobId.WhiteMage, JobRole.Healer, PartyPosition.H1, new Vector3(h1StackPos.X, 0f, h1StackPos.Y)),
            MakeMember(2, SamLp1Id, JobId.Samurai, JobRole.MeleeDps, PartyPosition.D1, new Vector3(h1StackPos.X + 0.5f, 0f, h1StackPos.Y)),
            MakeMember(3, H2Id, JobId.Sage, JobRole.Healer, PartyPosition.H2, new Vector3(h2StackPos.X, 0f, h2StackPos.Y))
        };
        var frameBoth = MakeFrame(30_000L, JobId.BlackMage, JobRole.MagicDps, new Vector3(playerXZ.X, 0f, playerXZ.Y), PartyPosition.D4, party: partyBoth);
        var hintsWithLp2 = WorldHintsAndEdgeLogSystem.BuildHintsContext(
            in frameBoth, perception, in percSnap, in objective, in solveOut, sink,
            ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<HazardPrimitive>.Empty,
            default, SolverConfig.CasterTurret, 0.25f, takeoverActive: true, isNonHazardApproachOrDrift: false,
            stationDisplacedDurationMs: 0, 3_000L, 5_000L, 5_000L);
        Assert.True(hintsWithLp2.IsTeleportLandingSafe);
        Assert.Equal(H2Id, hintsWithLp2.RecommendedTeleportAllyObjectId);

        // Case 3: CombatObjectiveBuilder.BuildMobilityOptions also excludes H1-stack allies for D4.
        var mobOptions = CombatObjectiveBuilder.BuildMobilityOptions(
            in frameBoth, playerXZ, in domain, ReadOnlySpan<HazardPrimitive>.Empty, 30.0f, 0.25f,
            MobilityExecutionPolicy.Aggressive, hasAvoidanceContext: true, default(MobilityLease), actions: null,
            sink: sink, combatValue: objective.EffectiveCombatValue, hasRequiredPosition: true, solverHorizonSec: 6.0f,
            effectiveGoal: h2Goal, goalIsMandatory: true, hardConstraints: hardConstraints, selfPartyPosition: PartyPosition.D4);
        for (var i = 0; i < mobOptions.Count; i++)
        {
            if (mobOptions[i].TargetMode == MobilityEdgeTargetMode.TargetAlly)
            {
                Assert.NotEqual(H1Id, mobOptions[i].TargetEntityId);
                Assert.NotEqual(SamLp1Id, mobOptions[i].TargetEntityId);
            }
        }
    }

    [Fact]
    public void PostManualWalkToSafeSpot_SuppressesHardMobilityAndBtlForSettleWindow()
    {
        var movement = new StubManualMovement();
        var arbiter = new MovementArbiter(movement, new MockMemApiNavigation(new SimulatedCombatWorld()));
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Aggressive;

        var clock = new ZeroClock();
        var host = new EncounterHost(config, computeClock: clock);
        var hintsChannel = new MechanicsWorldHintsChannel();
        var perception = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new EmptyGeometryData()));
        var objectiveBuilder = new CombatObjectiveBuilder(config, host);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var planner = new TacticalPlannerRuntime(config, host, dispatcher, new MechanicsUnplannedHitTracker());
        var bridge = new TacticalActuationBridge(config, host, hintsChannel, movementArbiter: arbiter);

        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var domain = WalkableDomain.FromArena(arena);
        var playerPos = new Vector3(107.8f, 0f, 100.5f);
        var leyLinesPos = new Vector2(104.0f, 96.4f);
        var samPos = new Vector2(94.7f, 100.5f);

        // 1. User holds WASD at t=10.0s, releases at t=10.1s; 0.4s hysteresis expires at t=10.5s.
        movement.ManualActive = true;
        arbiter.Update(playerPos, MicroMovementRequest.None, MacroMovementRequest.None, nowSec: 10.0f);
        Assert.True(arbiter.IsManualTakeoverActive);

        movement.ManualActive = false;
        arbiter.Update(playerPos, MicroMovementRequest.None, MacroMovementRequest.None, nowSec: 10.55f);
        Assert.Equal(MovementOwner.None, arbiter.Owner);
        Assert.False(arbiter.IsManualTakeoverActive);
        // At t=11.15s (0.6s after hysteresis ended, matching Issue #330 F2 #6565): inside both 1.2s HardMobility and 2.5s BTL settle windows!
        Assert.True(arbiter.IsInPostManualWindow(nowSec: 11.15f, MobilityFsmSystem.PostManualSettleSec));
        Assert.True(arbiter.IsInPostManualWindow(nowSec: 11.15f, WorldHintsAndEdgeLogSystem.PostManualTeleportSuppressSec));

        var mobBuf = MobilityOptionBuffer.Empty;
        mobBuf.TryAdd(new MobilityEdgeOption
        {
            ActionId = AetherialManipulationId,
            TargetEntityId = SamLp1Id,
            FixedTargetPosXZ = samPos,
            TargetHitboxRadiusYalms = 0.5f,
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 25f,
            IsSurvivalOnly = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });
        var objective = new CombatObjectiveFrameOutput
        {
            MobilityOptions = mobBuf,
            IsTurretMode = true,
            MoveSpeedYalmsPerSec = 6.0f,
            HasValidTarget = true,
            EffectiveCombatValue = CombatValueField.CreateCaster(new Vector2(100f, 100f), 3.0f, false, 0f, 0f)
        };
        var solveOut = new TacticalSolveFrameOutput
        {
            Domain = domain,
            Result = new SolverResult
            {
                NeedsMove = true,
                PlanNeedsMove = true,
                MovePermittedNow = true,
                Regime = CasterMovementRegime.EmergencyBreak,
                TargetPoint = samPos,
                NextWaypoint = samPos,
                RequiredMoveDistanceYalms = 13.1f,
                SlackToDeadlineSec = -0.3f,
                Tier = SolveTier.L0Analytic,
                PlannedMobility = new PlannedMobilityAction
                {
                    HasAction = true,
                    ActionId = AetherialManipulationId,
                    EdgeKind = PlannedMobilityEdgeKind.Evade,
                    LandingPosXZ = samPos,
                    TargetEntityId = SamLp1Id,
                    ExecuteAtSec = 11.15f,
                    IsSurvivalMandatory = true
                }
            }
        };
        var frame = MakeFrame(
            nowMs: 11_150L,
            job: JobId.BlackMage,
            role: JobRole.MagicDps,
            playerPos: playerPos,
            entities: [MakeBoss(new Vector3(100f, 0f, 100f)), MakeLeyLines(new Vector3(leyLinesPos.X, 0f, leyLinesPos.Y))]);
        var percSnap = new PerceptionFrameSnapshot
        {
            NowMs = 11_150L,
            NowSec = 11.15f,
            InCombat = true,
            ControlMovement = true,
            PlayerPos3D = playerPos,
            PlayerXZ = new Vector2(playerPos.X, playerPos.Z),
            Arena = arena,
            Domain = domain,
            HasActiveStationAnchor = true,
            ActiveStationCenterXZ = leyLinesPos,
            ActiveStationRadiusYalms = 2.85f
        };

        // At t=11.15s (0.6s post-manual, no active lethal hazard underfoot): BOTH HardMobility AM and BTL return path are suppressed!
        bridge.Execute(in frame, perception, in percSnap, objectiveBuilder, in objective, planner, in solveOut,
            controlMove: true, isCombatPaused: false, isCombatStopped: false);
        Assert.Null(bridge.LastMobilityRequest);
        Assert.False(hintsChannel.LatestOutput.WorldHints.CasterMobility.IsStationReturnPathSafe);

        // At t=13.50s (>2.5s post-manual, calm L0Stay): BTL return path is allowed again.
        var calmSolve = solveOut with
        {
            Result = new SolverResult
            {
                NeedsMove = false,
                PlanNeedsMove = false,
                Regime = CasterMovementRegime.TurretHold,
                TargetPoint = new Vector2(playerPos.X, playerPos.Z),
                NextWaypoint = new Vector2(playerPos.X, playerPos.Z),
                Tier = SolveTier.L0Stay
            }
        };
        var laterFrame = frame with { Header = new CombatFrameHeader { SampledAtMs = 13_500L } };
        var laterPerc = percSnap with { NowMs = 13_500L, NowSec = 13.50f };
        bridge.Execute(in laterFrame, perception, in laterPerc, objectiveBuilder, in objective, planner, in calmSolve,
            controlMove: true, isCombatPaused: false, isCombatStopped: false);
        Assert.True(hintsChannel.LatestOutput.WorldHints.CasterMobility.IsStationReturnPathSafe);
    }

    [Fact]
    public void ManualInputOnSameFrame_CancelsQueuedHardMobility()
    {
        var actionsStub = new MockMemApiAction(new SimulatedCombatWorld());
        var scheduler = new CombatScheduler(
            new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actionsStub);

        var manualActive = true;
        scheduler.IsManualMovementActiveOverride = () => manualActive;

        var hardMobility = new MobilityScheduleRequest(
            ActionId: AetherialManipulationId,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Evade | MobilityUsageFlags.AllySnap,
            Policy: MobilityExecutionPolicy.Conservative,
            EarliestMs: 10_000L,
            PonrMs: 10_000L,
            DeadlineMs: 11_500L,
            TargetObjectId: SamLp1Id,
            IsSurvivalMandatory: true,
            HasActiveLease: false);
        var queued = scheduler.RequestMobilityActionScheduled(in hardMobility);
        Assert.True(queued.Succeeded);
        Assert.NotNull(scheduler.PendingScheduledMobility);

        var frame = MakeFrame(
            nowMs: 10_000L,
            job: JobId.BlackMage,
            role: JobRole.MagicDps,
            playerPos: new Vector3(107.8f, 0f, 100.5f),
            entities: [MakeBoss(new Vector3(100f, 0f, 100f))]);
        var hostState = new ExecutionHostState
        {
            NowMs = 10_000L,
            GcdCycle = 10,
            GcdDurationMs = 2_500L,
            GcdRemainingMs = 1_500L,
            AnimationLockMs = 0L,
            IsCasting = false
        };
        var execHost = new RecordingExecutionHost(AetherialManipulationId);

        // Same-frame manual movement active: scheduler must cancel _pendingMobility and NOT submit HardMobility 155.
        Assert.False(scheduler.RequiresHardPonrCastCancel(in frame));
        scheduler.ExecuteFrame(in frame, hostState, execHost, rotation: null, enabled: true, paused: false);
        Assert.Empty(execHost.Submitted);
        Assert.Null(scheduler.PendingScheduledMobility);
    }

    [Fact]
    public void ContingencySprint_MidCastOneFrameL0Stay_DoesNotCancelIn16ms()
    {
        var state = default(SprintSessionState);
        var routine = new RecordingCombatRoutineService();
        var goal = GoalSpec.None();
        var frame1 = MakeFrame(
            nowMs: 456_945L,
            job: JobId.BlackMage,
            role: JobRole.MagicDps,
            playerPos: new Vector3(103.2f, 0f, 92.9f),
            isCasting: true,
            castRemainingMs: 900L);

        ReadOnlySpan<TrajectorySegment> chasingMultiWave =
        [
            new TrajectorySegment { StartXZ = new Vector2(103f, 93f), EndXZ = new Vector2(111f, 93f), ArriveAtSec = 458.5f, DepartAtSec = 458.5f, MoveMode = TrajectoryMoveMode.Run, StageIndex = 0 },
            new TrajectorySegment { StartXZ = new Vector2(111f, 93f), EndXZ = new Vector2(119f, 93f), ArriveAtSec = 460.0f, DepartAtSec = 460.0f, MoveMode = TrajectoryMoveMode.Run, StageIndex = 1, Flags = TrajectorySegmentFlags.IsFutureLookahead }
        ];
        var stayResult = new SolverResult { NeedsMove = false, PlanNeedsMove = false, Tier = SolveTier.L0Stay };

        // Frame 1 (t=456,945ms): ContingencySafety window_preopen requested while BLM is mid-cast.
        SprintReservationSystem.Update(
            ref state, in frame1, in stayResult, in goal,
            goalIsMandatory: false, sinkWantSprint: false, sinkSuppressActions: false,
            chasingMultiWave, nowSec: 456.945f, nowMs: 456_945L,
            inCombat: true, isTurretMode: true, isCombatPaused: false,
            autoSprintEnabled: true, sprintAllowed: true, takeoverActive: true,
            isDelayingMobility: false, isMobilityReEngageOnly: false, isCombatRangeApproach: false,
            isSoftChoreographyDrift: false, hasTimelineOrStrategySprintReserve: false,
            playerXZ: new Vector2(103.2f, 92.9f), combatRoutine: routine);
        Assert.NotNull(routine.PendingScheduledSprint);
        Assert.Equal(SprintSchedulePriority.ContingencySafety, routine.PendingScheduledSprint!.Value.Priority);

        // Frame 2 (16ms later, t=456,961ms): solver returns transient L0Stay with empty segments -> MUST stay latched, NOT cancel in 16ms!
        var frame2 = frame1 with { Header = new CombatFrameHeader { SampledAtMs = 456_961L } };
        SprintReservationSystem.Update(
            ref state, in frame2, in stayResult, in goal,
            goalIsMandatory: false, sinkWantSprint: false, sinkSuppressActions: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 456.961f, nowMs: 456_961L,
            inCombat: true, isTurretMode: true, isCombatPaused: false,
            autoSprintEnabled: true, sprintAllowed: true, takeoverActive: false,
            isDelayingMobility: false, isMobilityReEngageOnly: false, isCombatRangeApproach: false,
            isSoftChoreographyDrift: false, hasTimelineOrStrategySprintReserve: false,
            playerXZ: new Vector2(103.2f, 92.9f), combatRoutine: routine);
        Assert.NotNull(routine.PendingScheduledSprint);
        Assert.Empty(routine.CancelledSources);

        // Frame 3 (>1000ms later, t=458,000ms): latch expires cleanly when mechanic is gone.
        var frame3 = frame1 with { Header = new CombatFrameHeader { SampledAtMs = 458_000L } };
        SprintReservationSystem.Update(
            ref state, in frame3, in stayResult, in goal,
            goalIsMandatory: false, sinkWantSprint: false, sinkSuppressActions: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 458.000f, nowMs: 458_000L,
            inCombat: true, isTurretMode: true, isCombatPaused: false,
            autoSprintEnabled: true, sprintAllowed: true, takeoverActive: false,
            isDelayingMobility: false, isMobilityReEngageOnly: false, isCombatRangeApproach: false,
            isSoftChoreographyDrift: false, hasTimelineOrStrategySprintReserve: false,
            playerXZ: new Vector2(103.2f, 92.9f), combatRoutine: routine);
        Assert.Null(routine.PendingScheduledSprint);
        Assert.NotEmpty(routine.CancelledSources);
    }

    [Fact]
    public void ManualKiteDuringChasingAoe_StillFiresMandatorySprint()
    {
        var movement = new StubManualMovement { ManualActive = true };
        var arbiter = new MovementArbiter(movement, new MockMemApiNavigation(new SimulatedCombatWorld()));
        var playerPos = new Vector3(104.1f, 0f, 94.4f);
        arbiter.Update(playerPos, MicroMovementRequest.None, MacroMovementRequest.None, nowSec: 458.138f);
        Assert.Equal(MovementOwner.UserManualOverride, arbiter.Owner);

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoSprintEnabled = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var clock = new ZeroClock();
        var host = new EncounterHost(config, computeClock: clock);
        var hintsChannel = new MechanicsWorldHintsChannel();
        var perception = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new EmptyGeometryData()));
        var objectiveBuilder = new CombatObjectiveBuilder(config, host);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var planner = new TacticalPlannerRuntime(config, host, dispatcher, new MechanicsUnplannedHitTracker());
        var routine = new RecordingCombatRoutineService();
        var bridge = new TacticalActuationBridge(config, host, hintsChannel, movementArbiter: arbiter);
        bridge.SetCombatRoutineServiceForTest(routine);

        // Chasing AoE active on sink (trailing wave hazard) while player is manually kiting.
        perception.Sink.BeginFrame(458.138f);
        perception.Sink.SubmitHazard(HazardSpec.Circle(
            new Vector2(101.8f, 88.7f),
            6.0f,
            458.0f,
            458.7f,
            id: 49993u,
            dangerWeight: 3.0f,
            isTrailingWave: true,
            actionId: 49993u));

        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var domain = WalkableDomain.FromArena(arena);
        var frame = MakeFrame(458_138L, JobId.BlackMage, JobRole.MagicDps, playerPos, entities: [MakeBoss(new Vector3(100f, 0f, 100f))]);
        var percSnap = new PerceptionFrameSnapshot
        {
            NowMs = 458_138L,
            NowSec = 458.138f,
            InCombat = true,
            ControlMovement = true,
            PlayerPos3D = playerPos,
            PlayerXZ = new Vector2(playerPos.X, playerPos.Z),
            Arena = arena,
            Domain = domain,
            HasSprintStatus = false
        };
        var objective = new CombatObjectiveFrameOutput
        {
            IsTurretMode = true,
            MoveSpeedYalmsPerSec = 6.0f,
            HasValidTarget = true,
            EffectiveCombatValue = CombatValueField.CreateCaster(new Vector2(100f, 100f), 3.0f, false, 0f, 0f)
        };
        var solveOut = new TacticalSolveFrameOutput
        {
            Domain = domain,
            Result = new SolverResult
            {
                NeedsMove = true,
                PlanNeedsMove = true,
                MovePermittedNow = true,
                WantSprint = true,
                UrgencyTier = GuideUrgencyTier.SprintRequired,
                Regime = CasterMovementRegime.EmergencyBreak,
                EarliestThreatSec = 458.7f,
                SlackToDeadlineSec = -0.15f,
                TimeUntilMandatoryMoveSec = 0f,
                RequiredMoveDistanceYalms = 8.0f,
                TargetPoint = new Vector2(110f, 99f),
                NextWaypoint = new Vector2(110f, 99f),
                Tier = SolveTier.L0Analytic
            }
        };

        bridge.Execute(in frame, perception, in percSnap, objectiveBuilder, in objective, planner, in solveOut,
            controlMove: true, isCombatPaused: false, isCombatStopped: false);

        Assert.NotNull(routine.PendingScheduledSprint);
        Assert.Equal(SprintSchedulePriority.MandatoryHard, routine.PendingScheduledSprint!.Value.Priority);
    }

    [Fact]
    public void CenterDrift_ActiveOnlyWhenFutureWindow6sSafe_AndSuppressedByFutureHazard()
    {
        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var domain = WalkableDomain.FromArena(arena);
        var wallPlayerXZ = new Vector2(118.5f, 100f); // SignedDistanceInside = 1.0y < 3.5y
        var hardConstraints = HardConstraintBuffer.Empty;

        // 1. Future 6s completely safe -> center drift ALLOWED.
        var allowed = CombatObjectiveBuilder.IsUpcomingWindowSafeForCenterDrift(
            in domain,
            wallPlayerXZ,
            activeHazards: ReadOnlySpan<HazardPrimitive>.Empty,
            futureHazards: ReadOnlySpan<HazardPrimitive>.Empty,
            nextStageSlotDeadlines: ReadOnlySpan<float>.Empty,
            nowSec: 50.0f,
            safetyMarginYalms: 0.25f,
            snapshotCushionSec: 0.30f,
            hasSinkGoal: false,
            hasSlotGoal: false,
            goalIsMandatory: false,
            in hardConstraints,
            activeBranchMask: 0,
            movementSuppressed: false,
            stillnessActive: false,
            facingPreLockActive: false,
            forbiddenDirectionsActive: false,
            hasActiveUnexemptLocalKb: false,
            isUserManualOverride: false,
            inPostManualSettle: false,
            isInsideActiveStationAnchor: false,
            isCastingOutsideSlidecast: false,
            isMovementCancellingChannelActive: false,
            holdPolicyMode: TimelineTurretHoldMode.Default,
            stochasticWindowHorizonMs: 0,
            out var deadband);
        Assert.True(allowed);
        Assert.InRange(deadband, 2.5f, 11.5f);

        // 2. Future hazard covering arena center within 6s (t=54.5s) -> SUPPRESSED!
        ReadOnlySpan<HazardPrimitive> centerFutureHazard =
        [
            HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 8.0f, startSec: 54.0f, endSec: 55.0f, id: 901u)
        ];
        var blockedByFutureCenter = CombatObjectiveBuilder.IsUpcomingWindowSafeForCenterDrift(
            in domain, wallPlayerXZ, ReadOnlySpan<HazardPrimitive>.Empty, centerFutureHazard,
            ReadOnlySpan<float>.Empty, 50.0f, 0.25f, 0.30f,
            false, false, false, in hardConstraints, 0, false, false, false, false, false,
            false, false, false, false, false, TimelineTurretHoldMode.Default, 0, out _);
        Assert.False(blockedByFutureCenter);

        // 3. Upcoming next-stage slot deadline within 6s (t=55.0s) -> SUPPRESSED!
        ReadOnlySpan<float> soonSlotDeadlines = [55.0f];
        var blockedByNextSlot = CombatObjectiveBuilder.IsUpcomingWindowSafeForCenterDrift(
            in domain, wallPlayerXZ, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<HazardPrimitive>.Empty,
            soonSlotDeadlines, 50.0f, 0.25f, 0.30f,
            false, false, false, in hardConstraints, 0, false, false, false, false, false,
            false, false, false, false, false, TimelineTurretHoldMode.Default, 0, out _);
        Assert.False(blockedByNextSlot);

        // 4. Stochastic window horizon < 6000ms -> SUPPRESSED!
        var blockedByShortHorizon = CombatObjectiveBuilder.IsUpcomingWindowSafeForCenterDrift(
            in domain, wallPlayerXZ, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<float>.Empty, 50.0f, 0.25f, 0.30f,
            false, false, false, in hardConstraints, 0, false, false, false, false, false,
            false, false, false, false, false, TimelineTurretHoldMode.Default, 3_500, out _);
        Assert.False(blockedByShortHorizon);

        // 5. Inside active Ley Lines or hard-casting -> SUPPRESSED!
        var blockedByLeyLines = CombatObjectiveBuilder.IsUpcomingWindowSafeForCenterDrift(
            in domain, wallPlayerXZ, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<float>.Empty, 50.0f, 0.25f, 0.30f,
            false, false, false, in hardConstraints, 0, false, false, false, false, false,
            false, false, isInsideActiveStationAnchor: true, false, false, TimelineTurretHoldMode.Default, 0, out _);
        Assert.False(blockedByLeyLines);

        var blockedByHardcast = CombatObjectiveBuilder.IsUpcomingWindowSafeForCenterDrift(
            in domain, wallPlayerXZ, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<float>.Empty, 50.0f, 0.25f, 0.30f,
            false, false, false, in hardConstraints, 0, false, false, false, false, false,
            false, false, false, isCastingOutsideSlidecast: true, false, TimelineTurretHoldMode.Default, 0, out _);
        Assert.False(blockedByHardcast);
    }

    [Fact]
    public void DungeonExit_UntargetableBossAndPartyLeaving_DoNotPullPlayerToCenter()
    {
        using var scene = new DungeonExitScene();
        var (objective, result) = scene.Step(outside: false, enemy: DungeonExitScene.DepartingBoss);

        Assert.Equal(GoalKind.None, objective.SolverGoal.Kind);
        Assert.False(result.NeedsMove);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DungeonExit_BossGoneAndPartyLeaving_ClearOldBoundaryRecovery(bool asyncSolver)
    {
        using var scene = new DungeonExitScene(asyncSolver);
        var before = scene.Step(outside: true, enemy: DungeonExitScene.DepartingBoss);
        Assert.True(before.Result.NeedsMove);

        var crossing = scene.Step(outside: true);
        Assert.False(crossing.Result.NeedsMove);
        Assert.False(crossing.Result.PlanNeedsMove);
        var downCorridor = scene.Step(outside: true, partyOffsetZ: -25f);
        Assert.False(downCorridor.Result.NeedsMove);
        Assert.False(downCorridor.Result.PlanNeedsMove);
    }

    [Theory]
    [InlineData(true, 21f)]
    [InlineData(true, 48f)]
    [InlineData(true, 1f)]
    [InlineData(false, 0f)]
    [InlineData(null, 0f)]
    public void DungeonExit_WithoutEvidenceOfDeparture_PreservesPhaseTransitionDrift(bool? dungeon, float partyOffsetZ)
    {
        using var scene = new DungeonExitScene();
        var (objective, result) = scene.Step(outside: false, enemy: DungeonExitScene.DepartingBoss,
            dungeon: dungeon, partyOffsetZ: partyOffsetZ);

        Assert.Equal(GoalKind.PointAnchor, objective.SolverGoal.Kind);
        Assert.True(result.NeedsMove);
    }

    [Fact]
    public void DungeonExit_EngagedAddCastOrMissingPartyEvidence_KeepBoundaryRecovery()
    {
        using var scene = new DungeonExitScene();
        var add = MakeBoss(new Vector3(-108.568f, 0f, -26.413f)) with { IsBoss = false };
        var casting = DungeonExitScene.DepartingBoss with { IsCasting = true, CastActionId = 901u };
        Assert.True(scene.Step(outside: false, enemy: casting).Result.NeedsMove);
        Assert.True(scene.Step(outside: true, enemy: add).Result.NeedsMove);
        Assert.True(scene.Step(outside: true, enemy: DungeonExitScene.DepartingBoss with { IsBoss = null }).Result.NeedsMove);
        Assert.True(scene.Step(outside: true, partyOffsetZ: 21f).Result.NeedsMove);
        Assert.True(scene.Step(outside: true, partyOffsetZ: 48f).Result.NeedsMove);
        Assert.True(scene.Step(outside: true, fallenAlly: true).Result.NeedsMove);
        var nextBoss = MakeBoss(new Vector3(-75f, 0f, -138f)) with { InCombat = false, CurrentTargetObjectId = null };
        Assert.False(scene.Step(outside: true, enemy: nextBoss).Result.NeedsMove);
    }

    [Theory]
    [InlineData(false, H1Id)]
    [InlineData(true, PlayerId)]
    public void DungeonExit_PartyPetCastDoesNotPullPlayerBack(bool outside, ulong ownerId)
    {
        using var scene = new DungeonExitScene();
        var pet = DungeonExitScene.CastingPet with { OwnerObjectId = ownerId };
        Assert.False(scene.Step(outside, enemy: pet).Result.NeedsMove);
    }

    [Fact]
    public void DungeonExit_UnconfirmedPetCastsAndRealHazardsKeepBoundaryRecovery()
    {
        using var scene = new DungeonExitScene();
        var pet = DungeonExitScene.CastingPet;
        Assert.True(scene.Step(outside: true, enemy: pet with { OwnerObjectId = null }).Result.NeedsMove);
        Assert.True(scene.Step(outside: true, enemy: pet with { OwnerObjectId = RprLp2Id }).Result.NeedsMove);
        Assert.True(scene.Step(outside: true, enemy: pet with { Category = CombatEntityCategory.Hostile }).Result.NeedsMove);
        Assert.True(scene.Step(outside: true, enemy: pet with { IsHostile = true }).Result.NeedsMove);
        Assert.True(scene.Step(outside: true, enemy: pet with { IsHostile = null }).Result.NeedsMove);
        Assert.True(scene.Step(outside: true, enemy: pet with { IsBoss = true }).Result.NeedsMove);
        Assert.True(scene.Step(outside: true, enemy: pet with { IsBoss = null }).Result.NeedsMove);
        Assert.True(scene.Step(outside: true, enemy: pet, submit: sink =>
            sink.SubmitFutureHazard(HazardSpec.Circle(DungeonExitScene.Arena.Center, 2f, 80f, 81f, id: 901u))).Result.NeedsMove);
    }

    [Fact]
    public void DungeonExit_MechanicsAndLearnedDeathwallsStillRequireMovement()
    {
        using var scene = new DungeonExitScene();
        var arena = DungeonExitScene.Arena;
        Assert.True(scene.Step(outside: true, submit: sink =>
            sink.SubmitFutureHazard(HazardSpec.Circle(arena.Center, 2f, 80f, 81f, id: 901u))).Result.NeedsMove);
        var mandatory = scene.Step(outside: true, submit: sink => sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.PointAnchor, TargetXZ = arena.Center, IsMandatory = true
        }));
        Assert.True(mandatory.Objective.GoalIsMandatory);
        Assert.True(mandatory.Result.NeedsMove);
        var domain = new WalkableDomain(arena, learnedDeathwall: arena);
        Assert.True(scene.Step(outside: true, domain: domain).Result.NeedsMove);
    }

    [Fact]
    public void DungeonExit_BlockedFloorStillRequiresRecovery()
    {
        using var scene = new DungeonExitScene();
        var blocked = new Vector2(-113.429f, -56.392f);
        var safe = blocked + Vector2.UnitY * 3f;
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(blocked, 0f);
        grid.SetCellState(safe, DynamicFloorCellState.Walkable);
        grid.SetCellState(blocked, DynamicFloorCellState.Blocked);
        grid.RecomputeConnectivity(safe, isArenaUnbounded: false);
        var domain = new WalkableDomain(DungeonExitScene.Arena, floorGrid: grid);
        Assert.True(scene.Step(outside: true, domain: domain).Result.NeedsMove);
    }

    private sealed class DungeonExitScene : IDisposable
    {
        public static readonly ArenaBounds Arena = ArenaBounds.CreateCircle(new Vector2(-111.88f, -33.945f), 22.37f);
        public static readonly EntitySnapshot DepartingBoss = MakeBoss(new Vector3(-108.568f, 0f, -26.413f)) with
        {
            IsTargetable = false, IsHostile = false, Category = CombatEntityCategory.Friendly,
            ObjectKind = EntityObjectKind.BattleNpc, CurrentHp = 6237u
        };
        public static readonly EntitySnapshot CastingPet = DepartingBoss with
        {
            IsBoss = false, IsCasting = true, CastActionId = 16867u, OwnerObjectId = H1Id
        };
        private readonly EncounterPerceptionPipeline _pipeline;
        private readonly CombatObjectiveBuilder _builder;
        private readonly EncounterHost _host;
        private readonly TacticalPlannerRuntime _planner;
        private long _nowMs = 77_661L;

        public DungeonExitScene(bool asyncSolver = false)
        {
            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.AsyncSolverEnabled = asyncSolver;
            var clock = new ZeroClock();
            _host = new EncounterHost(config, computeClock: clock);
            _pipeline = new EncounterPerceptionPipeline(config, _host, new AutoHazardSensor(new EmptyGeometryData()));
            _builder = new CombatObjectiveBuilder(config, _host);
            var dispatcher = new MechanicsSolveDispatcher(config, clock);
            _planner = new TacticalPlannerRuntime(config, _host, dispatcher, new MechanicsUnplannedHitTracker());
        }

        public void Dispose()
        {
            _planner.Dispose();
            _host.Dispose();
        }

        public (CombatObjectiveFrameOutput Objective, SolverResult Result) Step(
            bool outside, EntitySnapshot? enemy = null, bool? dungeon = true, float partyOffsetZ = 0f,
            bool fallenAlly = false, Action<EncounterMechanicSink>? submit = null, WalkableDomain? domain = null)
        {
            var player = outside ? new Vector3(-113.429f, 0f, -56.392f) : new Vector3(-113.008f, 0f, -54.542f);
            PartyMemberSnapshot[] party =
            [
                MakeMember(1, PlayerId, JobId.BlackMage, JobRole.MagicDps, PartyPosition.D4, player),
                MakeMember(2, H1Id, JobId.WhiteMage, JobRole.Healer, PartyPosition.H1, new Vector3(-114.488f, 0f, -55.436f + partyOffsetZ)),
                MakeMember(3, SamLp1Id, JobId.Samurai, JobRole.MeleeDps, PartyPosition.D1, new Vector3(-114.641f, 0f, -56.596f + partyOffsetZ)),
                MakeMember(4, H2Id, JobId.Sage, JobRole.Healer, PartyPosition.H2, new Vector3(-113.915f, 0f, -55.464f + partyOffsetZ))
            ];
            if (fallenAlly)
                party[2] = party[2] with { IsDead = true, CurrentHp = 0u };
            var corridorMob = MakeBoss(new Vector3(-113.454f, 0f, -151.601f)) with
            {
                ObjectId = BossId + 1, IsBoss = false, InCombat = false, CurrentTargetObjectId = null
            };
            var frame = MakeFrame(_nowMs, JobId.BlackMage, JobRole.MagicDps, player, party: party,
                entities: enemy is { } hostile ? [hostile, corridorMob] : [corridorMob], currentTargetId: null);
            frame = frame with { Encounter = frame.Encounter with { IsDungeon = dungeon, IsHighEndDuty = false } };
            var snapshot = new PerceptionFrameSnapshot
            {
                NowMs = _nowMs,
                NowSec = _nowMs / 1000f,
                InCombat = true,
                ControlMovement = true,
                PlayerPos3D = player,
                PlayerXZ = new Vector2(player.X, player.Z),
                Arena = Arena,
                Domain = domain ?? WalkableDomain.FromArena(Arena)
            };
            _nowMs += 16;
            _pipeline.Sink.BeginFrame(snapshot.NowSec);
            submit?.Invoke(_pipeline.Sink);
            var objective = _builder.Build(in frame, _pipeline, in snapshot, false, false, true, default);
            var solve = _planner.Solve(in frame, _pipeline, in snapshot, _builder, in objective);
            return (objective, solve.Result);
        }
    }

    [Fact]
    public void PointAnchor_FallsBackToRadiusYalmsWhenDeadbandZero()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10.0f);

        // 1. DeadbandYalms == 0, RadiusYalms == 2.0f -> falls back to RadiusYalms (2.0f) instead of 0.35f.
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.PointAnchor,
            TargetXZ = new Vector2(100f, 100f),
            RadiusYalms = 2.0f,
            DeadbandYalms = 0f,
            Weight = 3.0f
        });
        Assert.Equal(GoalKind.PointAnchor, sink.Goal.Kind);
        Assert.Equal(2.0f, sink.Goal.DeadbandYalms, precision: 4);

        // 2. Explicit DeadbandYalms > 0 still takes precedence over RadiusYalms.
        sink.BeginFrame(11.0f);
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.PointAnchor,
            TargetXZ = new Vector2(100f, 100f),
            RadiusYalms = 2.0f,
            DeadbandYalms = 1.25f,
            Weight = 3.0f
        });
        Assert.Equal(1.25f, sink.Goal.DeadbandYalms, precision: 4);

        // 3. Both zero -> preserves 0.35f fallback.
        sink.BeginFrame(12.0f);
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.PointAnchor,
            TargetXZ = new Vector2(100f, 100f),
            RadiusYalms = 0f,
            DeadbandYalms = 0f,
            Weight = 3.0f
        });
        Assert.Equal(0.35f, sink.Goal.DeadbandYalms, precision: 4);
    }
}
