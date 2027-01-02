using System.Numerics;
using AEAssist4.Actions;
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

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 近战身位与机制避险深度协同回归测试：
/// 覆盖 2026-12-27 T1345 实战日志六大故障复现（0017 读条身位 60Hz 抖动、0020 活跃危险区抢目标/疾跑误触/提前卡 GCD 真北、
/// 0014 场内贴墙普通 Boss 真北抑制与 3808 全向状态、0014 7.5y 远距绕背/1.4s 提前窗/4人本小怪/手动让权/避险稳定期、
/// 0014 同帧与冷却期内 ForceCancelCast 重交死循环、0016 Aftermath 边界 28 帧 L0↔L2 乒乓）。
/// </summary>
public sealed class PositionalAvoidanceCoordinationTests
{
    private const ulong PlayerId = 7101UL;
    private const ulong BossId = 8101UL;
    private const ulong HazardCasterId = 8102UL;
    private const uint FlankCircleActionId = 99601u;

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class CoordTestGeometry : IMemApiData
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
            if (id == FlankCircleActionId)
            {
                info = new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0);
                return true;
            }
            info = default;
            return false;
        }
    }

    private sealed class StubActionApi(uint tnCharges = 2u) : IMemApiAction
    {
        public float AnimationLock => 0f;
        public uint? SkillSpeed => 420;
        public uint? SpellSpeed => 420;
        public uint? CriticalHit => 2000;
        public uint? DirectHit => 1500;
        public uint? Determination => 1500;
        public bool IsUnlocked(uint spellId) => true;
        public bool IsReady(uint spellId) => spellId != JobActionPositional.TrueNorthActionId || tnCharges > 0;
        public bool AreUseConditionsMet(uint spellId, bool targetSelf = false) => IsReady(spellId);
        public bool IsLevelEnough(uint spellId) => true;
        public bool IsActionOffCooldown(uint spellId) => IsReady(spellId);
        public bool IsResourceSufficient(uint spellId) => true;
        public float GetGCDDurationMs() => 2150f;
        public float GetRemainingGCDMs() => 1200f;
        public float GetCooldownMs(uint spellId) => 0f;
        public float GetNextChargeMs(uint spellId) => 0f;
        public TimeSpan GetRecastTime(uint spellId) => TimeSpan.FromSeconds(45);
        public uint CurrentCharges(uint spellId) => spellId == JobActionPositional.TrueNorthActionId ? tnCharges : 1u;
        public int MaxCharges(uint spellId) => spellId == JobActionPositional.TrueNorthActionId ? 2 : 1;
        public uint CheckActionChange(uint spellId) => spellId;
        public ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget) => ActionRangeCheck.Ok;
        public float GetActionRange(uint spellId) => 3f;
        public ushort? RecastGroup(uint spellId) => 57;
        public uint CurrentCastingActionId() => 0u;
        public long GetCastTimeMs(uint spellId) => 0L;
        public bool CanQueueGcd(uint spellId, float cooldownMs, ulong? targetId = null) => false;
        public bool IsReadyOnTarget(uint spellId, ulong targetId) => true;
        public ItemStateRead ReadItemState(uint itemId) => new(true, true, 0f, 0f);
        public ActionSequenceRead ReadActionSequence() => new(true, false, 0, 0);
        public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target)
            => new(true, ActionUseFailureKind.None, null);
        public bool TryCancelCast(ulong playerObjectId) => true;
        public int ReadDutyActions(Span<DutyActionSlotSnapshot> destination) => 0;
        public uint? GetAdjustedDutyActionId(int slotIndex) => null;
    }

    private sealed class SingleTargetPublisherSource(long nowMs, EntitySnapshot target, StatusSnapshot[] statuses) : ICombatFrameSnapshotSource
    {
        public long MonotonicTimeMs => nowMs;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1345u, 1UL);
        public PlayerSnapshot? ReadPlayer() => new(
            PlayerId, JobId.Samurai, 100, new Vector3(0f, 0f, 4f), 0f,
            100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
        {
            Role = JobRole.MeleeDps
        };
        public bool TryReadCurrentTarget(out CurrentTargetSnapshot current)
        {
            current = new CurrentTargetSnapshot(target.ObjectId);
            return true;
        }
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count)
        {
            destination[0] = target;
            count = 1;
            return true;
        }
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count)
        {
            count = 0;
            return true;
        }
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count)
        {
            statuses.AsSpan().CopyTo(destination);
            count = statuses.Length;
            return true;
        }
        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            loss = default;
            return 0;
        }
        public bool TryReadEncounter(out EncounterSnapshot encounter)
        {
            encounter = new EncounterSnapshot(true, 5_000L, null, 1345u, null, DutyState.InProgress, 0, false, false, false, null)
            {
                InBossBattle = true,
                IsDungeon = true
            };
            return true;
        }
    }

    /// <summary>
    /// 复现 T1345 F0017 484ms 读条居合术前 60Hz 身位启停震荡：
    /// Step[0] 标记 IsCastGcd 时，必须彻底抑制 Step[1] 预站位与提前真北，连续 20 帧零移动翻转；
    /// 同时校验 WalkAndFacingArbiterSystem 强制非危险步行 AllowMoveWhileCasting=false / AllowEmergencyBreak=false。
    /// </summary>
    [Fact]
    public void T1345_F0017_484ms_CastGcdPrevents60HzPositionalOscillation()
    {
        var config = CreateEnabledConfig();
        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new CoordTestGeometry()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            actions: new StubActionApi(2u),
            positionalPlanChannel: planChannel);

        ReadOnlySpan<MeleePositionalStep> castThenRear =
        [
            new MeleePositionalStep(300, JobActionPositional.None, 0, flags: MeleePositionalStepFlags.IsCastGcd),
            new MeleePositionalStep(2_450, JobActionPositional.Rear, 50, flags: MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.WeaveCongested)
        ];
        planChannel.Publish(MeleePositionalPlan.Create(BossId, 10_000, MeleePositionalPlanFlags.BurstWeaveCongested, castThenRear));

        var startPos = new Vector3(3.5f, 0f, -2.0f);
        var moveFlips = 0;
        var prevActive = false;
        for (var i = 0; i < 20; i++)
        {
            var nowMs = 10_000L + i * 16L;
            var remMs = Math.Max(0L, 300L - i * 16L);
            var frame = MakeSamFrame(nowMs, startPos, bossFacingRad: 0f, gcdRemainingMs: remMs, remainingWeaveCapacity: 1);
            coord.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

            Assert.Equal(PositionalExecutionState.DeferToMechanic, coord.LastPositionalExecutionState);
            Assert.False(coord.LastTakeoverActive);
            Assert.False(coord.LatestMicroRequest.IsActive);

            var fb = hintsChannel.LatestOutput.WorldHints.MeleePositional;
            Assert.True(fb.IsAvailable);
            Assert.False(fb.IsPrePositioningNextSlot);
            Assert.False(fb.IsActivelyMovingToPositional);
            Assert.Equal(TrueNorthDirectiveMode.None, fb.TrueNorthDirective);

            if (i > 0 && coord.LatestMicroRequest.IsActive != prevActive)
                moveFlips++;
            prevActive = coord.LatestMicroRequest.IsActive;
        }

        Assert.Equal(0, moveFlips);

        // 验证非危险平静身位移动永不设置 AllowEmergencyBreak，且使用角度扇区停步（不设 0.08y 死区）。
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_200, missedPotency: 50, publishedAtMs: 12_000));
        var calmFrame = MakeSamFrame(12_000L, startPos, bossFacingRad: 0f, gcdRemainingMs: 1_200L, remainingWeaveCapacity: 1);
        coord.OnCombatFrame(in calmFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coord.LatestMicroRequest.IsActive);
        Assert.True(coord.LatestMicroRequest.AllowMoveWhileCasting);
        Assert.False(coord.LatestMicroRequest.AllowEmergencyBreak);
        Assert.Null(coord.LatestMicroRequest.ArrivalToleranceYalms);
    }

    /// <summary>
    /// 复现 T1345 F0020 111s–112.7s 三联故障：
    /// 1) 活跃危险区期间身位降格为 <=1.2y 平手微调、SolverGoal 为 MeleeTargetRing、不打破 L0Stay、不触发 P0Critical 抢占哈希抖动；
    /// 2) 近战疾跑预约要求有限且迫近威胁（封堵 ttiSec=-1/+Inf 与远期预告）且需 250ms 稳定落点（跳变 >=2y 重置）；
    /// 3) 托管自动真北的武士在步行 107ms < 765ms 可到位时，宿主紧急窗绝不提前卡 GCD 抢交真北，仅对未预见甩头放行。
    /// </summary>
    [Fact]
    public void T1345_F0020_111s_ActiveHazardsDemotePositional_NoSprintChurn_NoPrematureEmergencyTnClip()
    {
        var config = CreateEnabledConfig();
        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var pipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new CoordTestGeometry()), hintsChannel);
        var builder = new CombatObjectiveBuilder(config, host, positionalPlanChannel: planChannel);
        using var runtime = new TacticalPlannerRuntime(config, host, dispatcher, new MechanicsUnplannedHitTracker());

        // 1. 活跃危险区在 Boss 左前方 (6, 4)，玩家安全站在侧面攻击环内 (3.8, -0.5) 但需要背面身位。
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_100, missedPotency: 50, publishedAtMs: 10_000));
        var hazardCaster = new EntitySnapshot(
            HazardCasterId, 2001u, CombatEntityCategory.Hostile, new Vector3(8.5f, 0f, 5.0f), 1.0f, 0f,
            false, true, FlankCircleActionId, 1_800L, true, true, false, true, 100_000u, 100_000u, 0u, 0u, null)
        {
            CastTotalMs = 2_500L
        };
        var frame = MakeSamFrame(
            atMs: 10_000L,
            playerPos: new Vector3(3.8f, 0f, -0.5f),
            bossFacingRad: 0f,
            gcdRemainingMs: 1_100L,
            remainingWeaveCapacity: 1,
            extraEntity: hazardCaster);
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var perception = pipe.EnsurePerceivedForFrame(in frame) with { Arena = arena, Domain = WalkableDomain.FromArena(arena) };
        Assert.True(pipe.BaseHazards.Length >= 1);

        var obj = builder.Build(in frame, pipe, in perception, isCombatPaused: false, isCombatStopped: false, combatRoutineEnabled: true, default);
        Assert.Equal(PositionalExecutionState.DeferToMechanic, obj.PositionalExecutionState);
        Assert.False(obj.IsCalmPositionalSteer);
        Assert.Equal(GoalKind.MeleeTargetRing, obj.SolverGoal.Kind);
        Assert.True(obj.EffectiveCombatValue.BasePositionalWeight <= 0.85f);
        Assert.True(obj.EffectiveCombatValue.MaxPositionalCostCap <= 1.25f);

        // 活跃危险区下玩家原地已安全且在攻击环内：HybridAvoidanceSolver 必须保持 L0Stay，绝不为了身位乱跑！
        var solveOut = runtime.Solve(in frame, pipe, in perception, builder, in obj);
        Assert.Equal(SolveTier.L0Stay, solveOut.Result.Tier);
        Assert.False(solveOut.Result.NeedsMove);

        // 活跃危险区期间 Boss 面向/期望身位变化绝不改写 TacticalInputSlot 的 P0Critical 抢占边沿哈希。
        var activeHazard = HazardPrimitive.CreateCircle(new Vector2(8.5f, 5.0f), 5.0f, 9.5f, 11.8f, id: 1u);
        var cvRear = CombatValueField.CreateMelee(Vector2.Zero, 3.0f, 0f, PositionalSide.Rear);
        var cvFlank = CombatValueField.CreateMelee(Vector2.Zero, 3.0f, 0.35f, PositionalSide.Flank);
        var cfg = SolverConfig.Default;
        var goal = GoalSpec.CreateMeleeTargetRing(Vector2.Zero, 1.0f, 5.85f);
        var slot = new TacticalInputSlot
        {
            ArenaSummary = new TacticalArenaSummary { Arena = arena },
            SelfPositionXZ = new Vector2(3.8f, -0.5f),
            HazardCount = 1,
            Goal = goal,
            HardConstraints = HardConstraintBuffer.Empty,
            CombatValue = cvRear,
            SolverConfig = cfg
        };
        slot.Hazards[0] = activeHazard;
        var hash1 = slot.ComputePreemptionEdgeHash();
        slot.CombatValue = cvFlank;
        var hash2 = slot.ComputePreemptionEdgeHash();
        Assert.Equal(hash1, hash2);

        // 2. 近战疾跑：ttiSec=-1/+Inf（0020 111.59s）与远期 14.2s 威胁（150.33s）均被拒绝；目标点跳变 >=2y 重置 250ms 稳定计时。
        var infTtiResult = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            UrgencyTier = GuideUrgencyTier.Comfortable,
            EarliestThreatSec = float.PositiveInfinity,
            SlackToDeadlineSec = float.PositiveInfinity,
            TimeUntilMandatoryMoveSec = float.PositiveInfinity,
            RequiredMoveDistanceYalms = 7.2f,
            TargetPoint = new Vector2(7.2f, 0f)
        };
        Assert.False(SprintReservationSystem.TryBuildSprintScheduleRequest(
            in frame, in infTtiResult, in goal, false, false, ReadOnlySpan<TrajectorySegment>.Empty,
            nowSec: 10.0f, nowMs: 10_000L, inCombat: true, isTurretMode: false, hasTimelineOrStrategySprintReserve: false, out _));

        var distantThreatResult = infTtiResult with
        {
            EarliestThreatSec = 24.2f,
            SlackToDeadlineSec = 6.5f,
            TimeUntilMandatoryMoveSec = 10.0f
        };
        Assert.False(SprintReservationSystem.TryBuildSprintScheduleRequest(
            in frame, in distantThreatResult, in goal, false, false, ReadOnlySpan<TrajectorySegment>.Empty,
            nowSec: 10.0f, nowMs: 10_000L, inCombat: true, isTurretMode: false, hasTimelineOrStrategySprintReserve: false, out _));

        var sprintState = default(SprintSessionState);
        var validSprintA = infTtiResult with
        {
            EarliestThreatSec = 13.0f,
            SlackToDeadlineSec = 1.5f,
            TimeUntilMandatoryMoveSec = 2.5f,
            TargetPoint = new Vector2(7.0f, 0f)
        };
        var validSprintB = validSprintA with { TargetPoint = new Vector2(7.0f, 3.0f) }; // 跳变 3.0y >= 2.0y
        SprintReservationSystem.Update(ref sprintState, in frame, in validSprintA, in goal, false, false, false, ReadOnlySpan<TrajectorySegment>.Empty, 10.0f, 10_000L, true, false, false, true, true, true, false, false, false, false, false, Vector2.Zero, null);
        Assert.False(sprintState.HasActiveSchedule);
        SprintReservationSystem.Update(ref sprintState, in frame, in validSprintB, in goal, false, false, false, ReadOnlySpan<TrajectorySegment>.Empty, 10.15f, 10_150L, true, false, false, true, true, true, false, false, false, false, false, Vector2.Zero, null);
        Assert.False(sprintState.HasActiveSchedule); // 跳变重置计时
        SprintReservationSystem.Update(ref sprintState, in frame, in validSprintB, in goal, false, false, false, ReadOnlySpan<TrajectorySegment>.Empty, 10.30f, 10_300L, true, false, false, true, true, true, false, false, false, false, false, Vector2.Zero, null);
        Assert.False(sprintState.HasActiveSchedule); // 仅稳定 150ms < 250ms
        SprintReservationSystem.Update(ref sprintState, in frame, in validSprintB, in goal, false, false, false, ReadOnlySpan<TrajectorySegment>.Empty, 10.42f, 10_420L, true, false, false, true, true, true, false, false, false, false, false, Vector2.Zero, null);
        Assert.True(sprintState.HasActiveSchedule);  // 稳定 270ms >= 250ms 才放行

        // 3. 复现 0020 112.7s：托管武士距到位仅 107ms < 765ms GCD 剩余，紧急真北窗绝不提前卡 GCD 抢交；未预见甩头导致来不及到达才放行。
        var almostArrivedFb = new MeleePositionalFeedback
        {
            Flags = MeleePositionalFeedbackFlags.IsAvailable,
            EffectiveDesiredSide = JobActionPositional.Flank,
            TrueNorthDirective = TrueNorthDirectiveMode.None,
            TimeToReachRequiredMs = 107
        };
        Assert.False(CombatScheduler.ShouldAllowAfterRotationTrueNorth(
            in almostArrivedFb,
            normalAllowed: false,
            emergencyAllowed: true,
            gcdRemainingMs: 765L,
            out _, out _, out _,
            rotationManagesAutoTrueNorth: true,
            hadRecentUnpredictedBossSpin: false));

        var suddenSpinFb = almostArrivedFb with { TimeToReachRequiredMs = 560 };
        Assert.True(CombatScheduler.ShouldAllowAfterRotationTrueNorth(
            in suddenSpinFb,
            normalAllowed: false,
            emergencyAllowed: true,
            gcdRemainingMs: 650L,
            out _, out _, out _,
            rotationManagesAutoTrueNorth: true,
            hadRecentUnpredictedBossSpin: true));
    }

    /// <summary>
    /// 复现 T1345 F0014 26.9s &amp; 92.2s 场内贴墙普通 Boss 真北被误抑制，以及 Status 3808（免除方向要求）双向映射：
    /// 1) Boss 中心在场内 (245.0, 555.084) 贴近北墙 z=555 时：IsRearWallBlocked=true、IsTrulyOmnidirectional=false，
    ///    背面请求正常触发 WeaveNow 真北，侧面请求仍正常步行；
    /// 2) 实体带 Status 3808 时：CombatFramePublisher 映射为 IsOmnidirectional=true，且状态机/规划器双双抑制走位与真北。
    /// </summary>
    [Fact]
    public void T1345_F0014_26s_92s_WallPinnedNormalBossTriggersTrueNorth_AndStatus3808SuppressesBoth()
    {
        var config = CreateEnabledConfig();
        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();

        using var host = new EncounterHost(config, computeClock: clock);
        var pipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new CoordTestGeometry()), hintsChannel);
        var builder = new CombatObjectiveBuilder(config, host, positionalPlanChannel: planChannel);

        // T1345 1 号 Boss 矩形场地 X∈[225, 265], Z∈[555, 595]；Boss 贴北墙位于场内 (245.0, 555.084) 面向南 (+Z, 0 rad)。
        var t1345Boss1Arena = ArenaBounds.CreateRect(new Vector2(245f, 575f), halfWidthYalms: 20f, halfLengthYalms: 20f);
        var bossPos = new Vector3(245f, 0f, 555.084f);
        var playerPos = new Vector3(248.5f, 0f, 557.5f); // 侧面安全站位

        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 900, missedPotency: 50, publishedAtMs: 10_000));
        var rearFrame = MakeSamFrame(
            atMs: 10_000L,
            playerPos: playerPos,
            bossFacingRad: 0f,
            bossPos: bossPos,
            bossHitbox: 3.0f,
            gcdRemainingMs: 900L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2);
        var rearPerception = MakePerception(in rearFrame, in t1345Boss1Arena);
        pipe.Sink.BeginFrame(rearPerception.NowSec);

        var rearObj = builder.Build(in rearFrame, pipe, in rearPerception, false, false, true, default);
        Assert.True(rearObj.MeleePositionalFeedback.IsAvailable);
        Assert.False(rearObj.MeleePositionalFeedback.IsWallOrGeometricallyOmni);
        Assert.Equal(PositionalLockReason.ArenaWall, rearObj.MeleePositionalFeedback.LockReason);
        Assert.Equal(TrueNorthDirectiveMode.WeaveNow, rearObj.MeleePositionalFeedback.TrueNorthDirective);
        Assert.False(rearObj.IsCalmPositionalSteer);

        // 验证直接评估器字段分离：场内贴墙普通 Boss -> IsRearWallBlocked=true, IsTrulyOmnidirectional=false。
        var domain = WalkableDomain.FromArena(t1345Boss1Arena);
        var rearPlan = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 900, missedPotency: 50, publishedAtMs: 10_000);
        var feas = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty,
            new Vector2(bossPos.X, bossPos.Z), 0f, 3.0f, 2.85f, new Vector2(playerPos.X, playerPos.Z), 6.0f, 10.0f,
            0.25f, 0.45f, bossIsOmnidirectional: false, in rearPlan);
        Assert.True(feas.IsRearWallBlocked);
        Assert.False(feas.IsTrulyOmnidirectional);
        Assert.False(feas.IsWallOrGeometricallyOmni);

        // Status 3808（免除方向要求）：CombatFramePublisher 自动写入 IsOmnidirectional=true，且 Builder/Planner 双双抑制。
        var nonOmniBoss = new EntitySnapshot(
            BossId, 1002u, CombatEntityCategory.Hostile, Vector3.Zero, 3.0f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true,
            IsOmnidirectional = false
        };
        var status3808 = new StatusSnapshot(BossId, JobActionPositional.OmnidirectionalStatusId, BossId, 30_000L, 0);
        var publisher = new CombatFramePublisher(new SingleTargetPublisherSource(11_000L, nonOmniBoss, [status3808]), new TargetMemory());
        var publishedOmni = false;
        Assert.True(publisher.TryPublish((in CombatFrame f) =>
        {
            publishedOmni = f.Entities.Span[0].IsOmnidirectional == true
                && JobActionPositional.IsTargetOmnidirectional(in f, in f.Entities.Span[0]);
        }));
        Assert.True(publishedOmni);

        // 即使跳过 Publisher 直接构造带 3808 状态的合成帧，Builder 仍须识别为 FreeOmniOrBuff 并抑制走位与真北。
        builder.Reset();
        var omniFrame = MakeSamFrame(
            atMs: 12_000L,
            playerPos: new Vector3(3.5f, 0f, -2.0f),
            bossFacingRad: 0f,
            gcdRemainingMs: 1_100L,
            remainingWeaveCapacity: 1,
            statuses: [status3808]);
        var circleArena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var omniPerception = MakePerception(in omniFrame, in circleArena);
        pipe.Sink.BeginFrame(omniPerception.NowSec);
        var omniObj = builder.Build(in omniFrame, pipe, in omniPerception, false, false, true, default);
        Assert.Equal(PositionalExecutionState.FreeOmniOrBuff, omniObj.PositionalExecutionState);
        Assert.False(omniObj.IsCalmPositionalSteer);
        Assert.Equal(TrueNorthDirectiveMode.SuppressDowntimeOrOmni, omniObj.MeleePositionalFeedback.TrueNorthDirective);
    }

    /// <summary>
    /// 复现 M10S（T1323）实机常驻无倒计时 Status 3808（免除方向要求，RemainingMs == 0L）：
    /// 1) CombatFramePublisher 对 RemainingMs == 0L 与 null 的 3808 均写入 IsOmnidirectional = true，而 RemainingMs == -1L 不触发；
    /// 2) 绕过 Publisher 的合成帧携带 RemainingMs == 0L 的 3808 时，Builder、FrameworkActionDecision.SelectTrueNorth（含 trustPlannerDirective/emergencyWindow）
    ///    与 MeleePositionalAdvisor.Evaluate 均正确识别全向并抑制身位与真北。
    /// </summary>
    [Fact]
    public void Status3808_WithZeroOrNullRemainingMs_SuppressesPositionalAndTrueNorth_WhileNegativeDoesNot()
    {
        var nonOmniBoss = new EntitySnapshot(
            BossId, 1002u, CombatEntityCategory.Hostile, Vector3.Zero, 3.0f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true,
            IsOmnidirectional = false
        };

        foreach (var (remainingMs, expectedOmni, isPermanent) in new (long? RemainingMs, bool Expected, bool IsPermanent)[] { (0L, true, true), (0L, false, false), (null, true, false), (-1L, false, false) })
        {
            var status = new StatusSnapshot(BossId, JobActionPositional.OmnidirectionalStatusId, null, remainingMs, 0) { IsPermanent = isPermanent };
            var publisher = new CombatFramePublisher(new SingleTargetPublisherSource(11_000L, nonOmniBoss, [status]), new TargetMemory());
            bool? entityOmni = null;
            var helperOmni = false;
            Assert.True(publisher.TryPublish((in CombatFrame f) =>
            {
                entityOmni = f.Entities.Span[0].IsOmnidirectional;
                helperOmni = JobActionPositional.IsTargetOmnidirectional(in f, in f.Entities.Span[0]);
            }));
            Assert.Equal(expectedOmni, entityOmni == true);
            Assert.Equal(expectedOmni, helperOmni);
        }

        // 绕过 Publisher 的合成帧：实体 IsOmnidirectional=false，但携带实机常驻 RemainingMs=0L 的 Status 3808。
        var permanentStatus3808 = new StatusSnapshot(BossId, JobActionPositional.OmnidirectionalStatusId, null, 0L, 0) { IsPermanent = true };
        var config = CreateEnabledConfig();
        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        var pipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new CoordTestGeometry()), hintsChannel);
        var builder = new CombatObjectiveBuilder(config, host, positionalPlanChannel: planChannel);
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 800, missedPotency: 50, publishedAtMs: 12_000));

        // 站正面 (+Z, facing=0) 且处于末段可穿插窗：若未识别 3808 必然触发真北与身位提示。
        var frame = MakeSamFrame(
            atMs: 12_000L,
            playerPos: new Vector3(0f, 0f, 4.0f),
            bossFacingRad: 0f,
            gcdRemainingMs: 800L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2,
            statuses: [permanentStatus3808]);
        var circleArena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var perception = MakePerception(in frame, in circleArena);
        pipe.Sink.BeginFrame(perception.NowSec);

        var obj = builder.Build(in frame, pipe, in perception, false, false, true, default);
        Assert.Equal(PositionalExecutionState.FreeOmniOrBuff, obj.PositionalExecutionState);
        Assert.False(obj.IsCalmPositionalSteer);
        Assert.Equal(TrueNorthDirectiveMode.SuppressDowntimeOrOmni, obj.MeleePositionalFeedback.TrueNorthDirective);

        var decision = new FrameworkActionDecision(new CombatRoutineSettings { AutoTrueNorth = true }, new StubActionApi(2u));
        Assert.Null(decision.SelectTrueNorth(in frame, JobActionPositional.Rear));
        Assert.Null(decision.SelectTrueNorth(in frame, JobActionPositional.Rear, allowEarlyWeave: true, trustPlannerDirective: true));
        Assert.Null(decision.SelectTrueNorth(in frame, JobActionPositional.Rear, emergencyWindow: true));

        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in frame, resolvedGcdActionId: 0, acrForecastPositional: JobActionPositional.Rear));
    }

    /// <summary>
    /// 复现 T1345 F0014 108.8s 7.55y 绕背/提前 2 GCD 走位，并完整覆盖状态机核心不变量：
    /// 3.5y 平静步行上限、2.0y 未来危险步行上限、1.4s 触发提前窗、2-GCD 填充静默、4 人本小怪静默、
    /// 0.5s 避险后稳定期、0.8s 手动移动让权与末段真北兜底、步行赶不上时提前中止让位真北。
    /// </summary>
    [Fact]
    public void T1345_F0014_108s_CalmWalkCap_LeadWindow_DungeonTrash_SettleCooldowns_AndManualDeferral()
    {
        var config = CreateEnabledConfig();
        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();

        using var host = new EncounterHost(config, computeClock: clock);
        var pipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new CoordTestGeometry()), hintsChannel);
        var simWorld = new SimulatedCombatWorld();
        var arbiter = new MovementArbiter(new MockMemApiMovement(simWorld), new MockMemApiNavigation(simWorld));
        var builder = new CombatObjectiveBuilder(config, host, movementArbiter: arbiter, positionalPlanChannel: planChannel);
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);

        // 1. 7.55y 跨 Boss 绕背（玩家在正前方 (0, +4.2)，需背面）：超过 3.5y 平静步行上限 -> 拒绝步行！
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_200, missedPotency: 50, publishedAtMs: 10_000));
        var farDetourFrame = MakeSamFrame(10_000L, new Vector3(0f, 0f, 4.2f), bossFacingRad: 0f, gcdRemainingMs: 1_200L, remainingWeaveCapacity: 1, trueNorthCharges: 0);
        var p1 = MakePerception(in farDetourFrame, in arena);
        pipe.Sink.BeginFrame(p1.NowSec);
        var objFar = builder.Build(in farDetourFrame, pipe, in p1, false, false, true, default);
        Assert.False(objFar.IsCalmPositionalSteer);
        Assert.Equal(PositionalExecutionState.AcceptMiss, objFar.PositionalExecutionState);
        Assert.Equal(PositionalSide.Any, objFar.EffectiveCombatValue.DesiredPositional);

        // 2. 1.4s 触发提前窗：距离 ~1.6y <= 3.5y，但 etaMs=1800 > 1400 -> Idle 等待不提前走，也不误交真北；进入 1300ms 才 CommittedWalk。
        builder.Reset();
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_800, missedPotency: 50, publishedAtMs: 11_000));
        var earlyFrame = MakeSamFrame(11_000L, new Vector3(3.5f, 0f, -2.0f), bossFacingRad: 0f, gcdRemainingMs: 1_800L, remainingWeaveCapacity: 1, trueNorthCharges: 2);
        var p2 = MakePerception(in earlyFrame, in arena);
        pipe.Sink.BeginFrame(p2.NowSec);
        var objEarly = builder.Build(in earlyFrame, pipe, in p2, false, false, true, default);
        Assert.Equal(PositionalExecutionState.Idle, objEarly.PositionalExecutionState);
        Assert.False(objEarly.IsCalmPositionalSteer);
        Assert.NotEqual(TrueNorthDirectiveMode.WeaveNow, objEarly.MeleePositionalFeedback.TrueNorthDirective);
        Assert.NotEqual(TrueNorthDirectiveMode.EarlyWeaveNow, objEarly.MeleePositionalFeedback.TrueNorthDirective);

        var dueFrame = MakeSamFrame(11_500L, new Vector3(3.5f, 0f, -2.0f), bossFacingRad: 0f, gcdRemainingMs: 1_300L, remainingWeaveCapacity: 1, trueNorthCharges: 2);
        var p3 = MakePerception(in dueFrame, in arena);
        pipe.Sink.BeginFrame(p3.NowSec);
        var objDue = builder.Build(in dueFrame, pipe, in p3, false, false, true, default);
        Assert.Equal(PositionalExecutionState.CommittedWalk, objDue.PositionalExecutionState);
        Assert.True(objDue.IsCalmPositionalSteer);

        // 3. 2-GCD-early 填充（刃风 -> 阵风 -> 月光）：绝不提前 2 GCD 预站位！
        builder.Reset();
        ReadOnlySpan<MeleePositionalStep> twoGcdEarly =
        [
            new MeleePositionalStep(400, JobActionPositional.None, 0),
            new MeleePositionalStep(2_550, JobActionPositional.None, 0),
            new MeleePositionalStep(4_700, JobActionPositional.Rear, 50)
        ];
        planChannel.Publish(MeleePositionalPlan.Create(BossId, 12_000, MeleePositionalPlanFlags.None, twoGcdEarly));
        var hakazeFrame = MakeSamFrame(12_000L, new Vector3(3.5f, 0f, -2.0f), bossFacingRad: 0f, gcdRemainingMs: 400L, remainingWeaveCapacity: 1);
        var p4 = MakePerception(in hakazeFrame, in arena);
        pipe.Sink.BeginFrame(p4.NowSec);
        var objHakaze = builder.Build(in hakazeFrame, pipe, in p4, false, false, true, default);
        Assert.Equal(PositionalExecutionState.Idle, objHakaze.PositionalExecutionState);
        Assert.False(objHakaze.IsCalmPositionalSteer);
        Assert.False(objHakaze.MeleePositionalFeedback.IsPrePositioningNextSlot);

        // 4. 4 人本非首领小怪（即使关闭 DutyFlow）：彻底禁用平静帧主动绕身位。
        builder.Reset();
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_200, missedPotency: 50, publishedAtMs: 13_000));
        var trashFrame = MakeSamFrame(13_000L, new Vector3(3.5f, 0f, -2.0f), bossFacingRad: 0f, gcdRemainingMs: 1_200L, remainingWeaveCapacity: 1, isBoss: false, isDungeon: true, inBossBattle: false);
        var pTrash = MakePerception(in trashFrame, in arena);
        pipe.Sink.BeginFrame(pTrash.NowSec);
        var objTrash = builder.Build(in trashFrame, pipe, in pTrash, false, false, true, default);
        Assert.Equal(PositionalExecutionState.DeferToMechanic, objTrash.PositionalExecutionState);
        Assert.False(objTrash.IsCalmPositionalSteer);

        // 5. 状态机直接验证：2.0y 未来危险步行上限、0.5s 避险稳定期、0.8s 手动让权 + 末段真北兜底、步行提前让位真北。
        var fsm = new PositionalExecutionCoordinator();
        var baseFeas = new MeleePositionalFeasibilityResult
        {
            SafeSectorsNowMask = PositionalSectorMask.All,
            SafeSectorsAtNextPosMask = PositionalSectorMask.All,
            SafeSectorsAtHorizonMask = PositionalSectorMask.All,
            StepSafeMask = 1,
            TimeToReachRequiredMs = 450,
            WalkDistanceToRequiredYalms = 2.6f,
            BestSafePositionalPointXZ = new Vector2(2.0f, -3.5f),
            HasBestSafePositionalPoint = true
        };
        var primaryRearPlan = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_200, missedPotency: 50, publishedAtMs: 20_000);
        var baseInput = new PositionalCoordinatorInput
        {
            NowMs = 20_000L,
            TargetObjectId = BossId,
            CanUseTrueNorth = true,
            CanMechanicsSteerPositional = true,
            TargetInAttackRing = true,
            PlayerXZ = new Vector2(3.5f, -2.0f),
            PlayerCurrentSide = JobActionPositional.Flank,
            WeaveWindowMs = 750,
            EstimatedRttMs = 50,
            Plan = primaryRearPlan,
            Feasibility = baseFeas
        };

        // 5a. 存在未来危险时 2.6y > 2.0y 拒绝步行；降到 1.4y <= 2.0y 允许步行。
        var futureFar = fsm.Evaluate(baseInput with { HasFutureHazards = true });
        Assert.False(futureFar.AllowCalmWalk);
        var futureNear = fsm.Evaluate(baseInput with { HasFutureHazards = true, Feasibility = baseFeas with { WalkDistanceToRequiredYalms = 1.4f, TimeToReachRequiredMs = 240 } });
        Assert.True(futureNear.AllowCalmWalk);
        Assert.Equal(PositionalExecutionState.CommittedWalk, futureNear.State);

        // 5b. 0.5s 避险后稳定期：21_000ms 有活跃危险 -> 21_300ms (<500ms) 仍 DeferToMechanic -> 21_550ms (>=500ms) 恢复 CommittedWalk。
        fsm.Reset();
        var hzActive = fsm.Evaluate(baseInput with { NowMs = 21_000L, HasActiveHazardOrHardConstraint = true });
        Assert.Equal(PositionalExecutionState.DeferToMechanic, hzActive.State);
        var hzSettle = fsm.Evaluate(baseInput with { NowMs = 21_300L, HasActiveHazardOrHardConstraint = false });
        Assert.Equal(PositionalExecutionState.DeferToMechanic, hzSettle.State);
        Assert.False(hzSettle.AllowCalmWalk);
        var hzDone = fsm.Evaluate(baseInput with { NowMs = 21_550L, HasActiveHazardOrHardConstraint = false });
        Assert.Equal(PositionalExecutionState.CommittedWalk, hzDone.State);
        Assert.True(hzDone.AllowCalmWalk);

        // 5c. 0.8s 手动移动让权 + 末段真北兜底：22_000ms 手动 -> 22_500ms (<800ms) DeferToUser，1300ms>weaveWindow 暂不真北，700ms<=weaveWindow 末段兜底 WeaveNow！
        fsm.Reset();
        var manActive = fsm.Evaluate(baseInput with { NowMs = 22_000L, IsUserManualOverride = true });
        Assert.Equal(PositionalExecutionState.DeferToUser, manActive.State);
        Assert.True(manActive.DeferToUserManualInput);
        var manSettle = fsm.Evaluate(baseInput with { NowMs = 22_500L, IsUserManualOverride = false });
        Assert.Equal(PositionalExecutionState.DeferToUser, manSettle.State);
        Assert.True(manSettle.DeferToUserManualInput);
        Assert.False(manSettle.AllowCalmWalk);

        var tnDeferEarly = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            NowMs = 22_500L,
            GcdRemainingMs = 1_300,
            WeaveWindowMs = 750,
            EstimatedLatencyMs = 50,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Flank,
            DeferToUserManualInput = true,
            SafeSectorsNowMask = PositionalSectorMask.All,
            SafeSectorsAtNextPosMask = PositionalSectorMask.All,
            TimeToReachRequiredMs = 450,
            Plan = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_300, missedPotency: 50, publishedAtMs: 22_500)
        });
        Assert.Equal(TrueNorthDirectiveMode.None, tnDeferEarly.TrueNorthDirective);

        var tnDeferLate = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            NowMs = 22_500L,
            GcdRemainingMs = 700,
            WeaveWindowMs = 750,
            EstimatedLatencyMs = 50,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Flank,
            DeferToUserManualInput = true,
            SafeSectorsNowMask = PositionalSectorMask.All,
            SafeSectorsAtNextPosMask = PositionalSectorMask.All,
            TimeToReachRequiredMs = 450,
            Plan = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 700, missedPotency: 50, publishedAtMs: 22_500)
        });
        Assert.Equal(TrueNorthDirectiveMode.WeaveNow, tnDeferLate.TrueNorthDirective);

        var manExpired = fsm.Evaluate(baseInput with { NowMs = 22_850L, IsUserManualOverride = false });
        Assert.Equal(PositionalExecutionState.CommittedWalk, manExpired.State);

        // 5d. 步行 -> 真北提前中止：在 CommittedWalk 期间进入 weaveWindow+150ms 且剩余步行时间来不及 -> 中止步行让位真北！
        var earlyAbort = fsm.Evaluate(baseInput with
        {
            NowMs = 23_100L,
            Plan = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 800, missedPotency: 50, publishedAtMs: 23_100),
            Feasibility = baseFeas with { TimeToReachRequiredMs = 650 }
        });
        Assert.False(earlyAbort.AllowCalmWalk);
        Assert.Equal(PositionalExecutionState.CommittedTrueNorth, earlyAbort.State);
    }

    /// <summary>
    /// 复现 T1345 F0014 126.2s 4×天道雪月花同帧强断后秒重交死循环：
    /// 验证 CastSubmissionGate 在 ForceCancelCast / HoldCasts / MaxCastTimeMs=0 时严格拦截读条技能提交，仅放行瞬发动作。
    /// </summary>
    [Fact]
    public void T1345_F0014_126s_ForceCancelCastGateBlocksCastResubmissionWhileAllowingInstants()
    {
        var keyCast = new ActionCatalogKey("sam.tendo_setsugekka");
        var keyInstant = new ActionCatalogKey("sam.hakaze");

        // 同帧 ForceCancelCast=true 即使 HoldCasts=false 也必须拦截 1.3s 读条技能，但不拦截瞬发技能。
        var sameFrameGate = new CastSubmissionGate(holdCasts: false, maxCastTimeMs: null, diagnostics: null, atMs: 126_200L, forceCancelCast: true);
        Assert.True(sameFrameGate.Blocks(ActionKind.Gcd, castTimeMs: 1_300L, keyCast, 36966u));
        Assert.False(sameFrameGate.Blocks(ActionKind.Gcd, castTimeMs: 0L, keyInstant, 7477u));

        // 强断后 250ms 冷却期内（HoldCasts=true, MaxCastTimeMs=0, ForceCancelCast=false）继续拦截重交读条技能，防止 16ms 后立刻重启读条。
        var cooldownGate = new CastSubmissionGate(holdCasts: true, maxCastTimeMs: 0L, diagnostics: null, atMs: 126_216L, forceCancelCast: false);
        Assert.True(cooldownGate.Blocks(ActionKind.Gcd, castTimeMs: 1_300L, keyCast, 36966u));
        Assert.False(cooldownGate.Blocks(ActionKind.Gcd, castTimeMs: 0L, keyInstant, 7477u));

        // 冷却结束后（HoldCasts=false, MaxCastTimeMs=null, ForceCancelCast=false）恢复正常提交。
        var clearGate = new CastSubmissionGate(holdCasts: false, maxCastTimeMs: null, diagnostics: null, atMs: 126_500L, forceCancelCast: false);
        Assert.False(clearGate.Blocks(ActionKind.Gcd, castTimeMs: 1_300L, keyCast, 36966u));
    }

    /// <summary>
    /// 复现 T1345 F0016 11.294s–12.220s 28 帧 L0Analytic ↔ L2AnalyticRefined Aftermath 乒乓：
    /// 5 个 r=6y 圆形 AoE 剩余时间跨过 AftermathMaxWaitSec(2.2s) 边界时，求解器不得在直接安全撤离与等待穿入之间逐帧来回翻跳。
    /// </summary>
    [Fact]
    public void T1345_F0016_11s_AftermathBoundaryNoL0L2PingPong()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(new Vector2(0f, 0f), halfWidthYalms: 18f, halfLengthYalms: 18f));
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 5 个 r=6y 圆形预告 AoE（FFXIV 中 StartSec 为快照判定时刻）：
        // 在 t=10.80s 时 remSec=2.6s > AftermathMaxWaitSec(2.2s)，求解器以 L0Analytic 向安全位撤离；
        // 当 t 跨过 11.20s 进入 remSec<=2.2s 边界时，Aftermath 候选解锁，连续 45 帧不得发生 L0↔L2 乒乓或反复大跳。
        var hazards = new[]
        {
            HazardPrimitive.CreateCircle(new Vector2(0f, 0f), 6.0f, startSec: 13.2f, endSec: 13.4f, id: 45101u),
            HazardPrimitive.CreateCircle(new Vector2(-4.5f, 3.0f), 6.0f, startSec: 13.2f, endSec: 13.4f, id: 45102u),
            HazardPrimitive.CreateCircle(new Vector2(4.5f, 3.0f), 6.0f, startSec: 13.2f, endSec: 13.4f, id: 45103u),
            HazardPrimitive.CreateCircle(new Vector2(-4.5f, -3.5f), 6.0f, startSec: 13.3f, endSec: 13.5f, id: 45104u),
            HazardPrimitive.CreateCircle(new Vector2(4.5f, -3.5f), 6.0f, startSec: 13.3f, endSec: 13.5f, id: 45105u)
        };
        var bossPos = new Vector2(0f, -1.0f);
        var combatValue = CombatValueField.CreateMelee(bossPos, 2.5f, 0f, PositionalSide.Rear) with
        {
            BasePositionalWeight = 0.8f,
            MaxPositionalCostCap = 1.2f
        };

        var pos = new Vector2(0.5f, 3.0f);
        SolveTier prevTier = SolveTier.None;
        Vector2 prevTarget = pos;
        var sawL0Analytic = false;
        var divergentL0L2Flips = 0;
        var largeJumps = 0;
        var jumpLog = new System.Text.StringBuilder();

        for (var i = 0; i < 45; i++)
        {
            var t = 10.80f + i * 0.04f;
            var player = SolverPlayerState.Standing(pos, moveSpeedYalmsPerSec: 6.0f);
            var res = solver.Solve(
                ws, in domain, hazards, HardConstraintBuffer.Empty, in combatValue,
                in player, t, in cfg);
            if (res.Tier == SolveTier.L0Analytic)
                sawL0Analytic = true;

            if (i > 0 && res.NeedsMove)
            {
                var jumpDist = Vector2.Distance(prevTarget, res.TargetPoint);
                var isL0L2Flip = (prevTier == SolveTier.L0Analytic && res.Tier == SolveTier.L2AnalyticRefined)
                    || (prevTier == SolveTier.L2AnalyticRefined && res.Tier == SolveTier.L0Analytic);
                if (isL0L2Flip && jumpDist > 0.5f)
                {
                    divergentL0L2Flips++;
                    jumpLog.Append($"[FLIP f={i} t={t:F2} pos=({pos.X:F2},{pos.Y:F2}) {prevTier}->{res.Tier} wait={res.UsedAftermathCandidate}/{res.HasSippWait} ({prevTarget.X:F2},{prevTarget.Y:F2})->({res.TargetPoint.X:F2},{res.TargetPoint.Y:F2}) d={jumpDist:F2}] ");
                }
                if (jumpDist > 2.5f)
                {
                    largeJumps++;
                    jumpLog.Append($"[JUMP f={i} t={t:F2} pos=({pos.X:F2},{pos.Y:F2}) {prevTier}->{res.Tier} wait={res.UsedAftermathCandidate}/{res.HasSippWait} ({prevTarget.X:F2},{prevTarget.Y:F2})->({res.TargetPoint.X:F2},{res.TargetPoint.Y:F2}) d={jumpDist:F2}] ");
                }
            }

            if (res.NeedsMove)
            {
                var stepTarget = res.NextWaypoint;
                var delta = stepTarget - pos;
                var dist = delta.Length();
                var maxStep = 6.0f * 0.04f;
                if (dist > 1e-4f)
                    pos += delta * (MathF.Min(dist, maxStep) / dist);
                prevTarget = res.TargetPoint;
            }
            prevTier = res.Tier;
        }

        Assert.True(sawL0Analytic, "Test setup should enter L0Analytic before crossing remSec <= 2.2s aftermath boundary.");
        Assert.True(divergentL0L2Flips <= 1, $"Expected <=1 divergent L0<->L2 aftermath flip across 45 frames, got {divergentL0L2Flips}. jumps={jumpLog}");
        Assert.True(largeJumps <= 1, $"Expected <=1 large target jump (>2.5y) across 45 frames, got {largeJumps}. jumps={jumpLog}");
    }

    /// <summary>
    /// 复现 1.4s 触发提前窗外（eta=1600ms）通过 MechanicsCoordinator.OnCombatFrame 发布的 WorldHints：
    /// 当距离在 3.5y 内且将于到期时步行到位（MechanicsWillWalkWhenDue=true）时，
    /// 必须维持 Idle / LastTakeoverActive=false / IsActivelyMovingToPositional=false，同时保留 HoldMechanicsWillArrive，
    /// 防止武士在 1450ms 插槽内误提前消耗真北。
    /// </summary>
    [Fact]
    public void MechanicsWillWalkWhenDue_PreservesHoldDirectiveOverWorldHints()
    {
        var config = CreateEnabledConfig();
        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new CoordTestGeometry()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            actions: new StubActionApi(2u),
            positionalPlanChannel: planChannel);

        var startPos = new Vector3(3.5f, 0f, -2.0f); // 侧面近背拐角，步行距离 < 2y <= 3.5y
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_600, missedPotency: 50, publishedAtMs: 10_000));
        var earlyFrame = MakeSamFrame(10_000L, startPos, bossFacingRad: 0f, gcdRemainingMs: 1_600L, remainingWeaveCapacity: 1);
        coord.OnCombatFrame(in earlyFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.Equal(PositionalExecutionState.Idle, coord.LastPositionalExecutionState);
        Assert.False(coord.LastTakeoverActive);
        var earlyFb = hintsChannel.LatestOutput.WorldHints.MeleePositional;
        Assert.True(earlyFb.IsAvailable);
        Assert.False(earlyFb.IsActivelyMovingToPositional);
        Assert.Equal(TrueNorthDirectiveMode.HoldMechanicsWillArrive, earlyFb.TrueNorthDirective);

        // 进入 1.4s 提前窗（eta=1200ms）：转为 CommittedWalk，开始接管步行并继续保持 HoldMechanicsWillArrive。
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_200, missedPotency: 50, publishedAtMs: 10_400));
        var dueFrame = MakeSamFrame(10_400L, startPos, bossFacingRad: 0f, gcdRemainingMs: 1_200L, remainingWeaveCapacity: 1);
        coord.OnCombatFrame(in dueFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.Equal(PositionalExecutionState.CommittedWalk, coord.LastPositionalExecutionState);
        Assert.True(coord.LastTakeoverActive);
        var dueFb = hintsChannel.LatestOutput.WorldHints.MeleePositional;
        Assert.True(dueFb.IsActivelyMovingToPositional);
        Assert.Equal(TrueNorthDirectiveMode.HoldMechanicsWillArrive, dueFb.TrueNorthDirective);
    }

    /// <summary>
    /// 验证 3° / 4.5° 双滞回角空间收尾带：
    /// 静止位于背面内侧 3.5°（138.5°）时直接判定 AlreadySatisfied 不起步；
    /// 从侧面经 CommittedWalk 步入 3.5° 收尾带时维持 CommittedWalk（绝不提前在 3.01° 停步，也绝不跌入真北），
    /// 直至跨过 4.5°（如 5.0° / 140.0°）才收束为 AlreadySatisfied 并释放控制权。
    /// </summary>
    [Fact]
    public void DualHysteresis_3To4Point5DegFinishBand_StationaryStaysIdle_WalkingFinishesTo4Point5Deg()
    {
        static Vector3 PolarPos(float radius, float degFromPlusZ)
        {
            var rad = degFromPlusZ * (MathF.PI / 180f);
            return new Vector3(radius * MathF.Sin(rad), 0f, radius * MathF.Cos(rad));
        }

        var posFlank = PolarPos(4.0f, 115.0f);   // 明显在侧面，需走入背面
        var pos3p5Deg = PolarPos(4.0f, 138.5f);  // 背面内侧 3.5°：满足 3° 合法带，未满 4.5° 停步带
        var pos5p0Deg = PolarPos(4.0f, 140.0f);  // 背面内侧 5.0°：满足 4.5° 停步带

        var probeField = CombatValueField.CreateMelee(Vector2.Zero, 3.0f, 0f, PositionalSide.Rear);
        Assert.False(probeField.IsWithinLegalPositionalSector(new Vector2(posFlank.X, posFlank.Z)));
        Assert.True(probeField.IsWithinLegalPositionalSector(new Vector2(pos3p5Deg.X, pos3p5Deg.Z)));
        Assert.False(probeField.IsWithinSatisfiedPositionalSector(new Vector2(pos3p5Deg.X, pos3p5Deg.Z)));
        Assert.True(probeField.IsWithinSatisfiedPositionalSector(new Vector2(pos5p0Deg.X, pos5p0Deg.Z)));

        // 1. 直接验证状态机双滞回（含 Feasibility.TimeToReachRequiredMs == 0 时 3°..4.5° 收尾带不跌入真北）。
        var fsm = new PositionalExecutionCoordinator();
        var rearPlan = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_200, missedPotency: 50, publishedAtMs: 10_000);
        var feasOutside = new MeleePositionalFeasibilityResult
        {
            SafeSectorsNowMask = PositionalSectorMask.All,
            SafeSectorsAtNextPosMask = PositionalSectorMask.All,
            SafeSectorsAtHorizonMask = PositionalSectorMask.All,
            StepSafeMask = 1,
            TimeToReachRequiredMs = 280,
            WalkDistanceToRequiredYalms = 1.6f,
            BestSafePositionalPointXZ = new Vector2(pos5p0Deg.X, pos5p0Deg.Z),
            HasBestSafePositionalPoint = true
        };
        var feasAt3p5 = feasOutside with { TimeToReachRequiredMs = 0, WalkDistanceToRequiredYalms = 0f };
        var baseInput = new PositionalCoordinatorInput
        {
            NowMs = 10_000L,
            TargetObjectId = BossId,
            CanUseTrueNorth = true,
            CanMechanicsSteerPositional = true,
            TargetInAttackRing = true,
            PlayerCurrentSide = JobActionPositional.Rear,
            WeaveWindowMs = 750,
            EstimatedRttMs = 50,
            Plan = rearPlan
        };

        // 1a. 静止站在 3.5°：直接 AlreadySatisfied，不起步。
        var statOut = fsm.Evaluate(baseInput with
        {
            PlayerXZ = new Vector2(pos3p5Deg.X, pos3p5Deg.Z),
            IsWithinLegalPrimarySector = true,
            IsWithinSatisfiedPrimarySector = false,
            Feasibility = feasAt3p5
        });
        Assert.Equal(PositionalExecutionState.AlreadySatisfied, statOut.State);
        Assert.False(statOut.AllowCalmWalk);

        // 1b. 从侧面起步 CommittedWalk -> 踏入 3.5° 仍保持 CommittedWalk -> 跨入 5.0° 转为 AlreadySatisfied。
        fsm.Reset();
        var walkStart = fsm.Evaluate(baseInput with
        {
            PlayerXZ = new Vector2(posFlank.X, posFlank.Z),
            PlayerCurrentSide = JobActionPositional.Flank,
            IsWithinLegalPrimarySector = false,
            IsWithinSatisfiedPrimarySector = false,
            Feasibility = feasOutside
        });
        Assert.Equal(PositionalExecutionState.CommittedWalk, walkStart.State);
        Assert.True(walkStart.AllowCalmWalk);

        var walkBand = fsm.Evaluate(baseInput with
        {
            NowMs = 10_200L,
            PlayerXZ = new Vector2(pos3p5Deg.X, pos3p5Deg.Z),
            PlayerCurrentSide = JobActionPositional.Rear,
            IsWithinLegalPrimarySector = true,
            IsWithinSatisfiedPrimarySector = false,
            Feasibility = feasAt3p5
        });
        Assert.Equal(PositionalExecutionState.CommittedWalk, walkBand.State);
        Assert.True(walkBand.AllowCalmWalk);
        Assert.True(walkBand.IsActivelyWalkingToPositional);

        var walkDone = fsm.Evaluate(baseInput with
        {
            NowMs = 10_260L,
            PlayerXZ = new Vector2(pos5p0Deg.X, pos5p0Deg.Z),
            PlayerCurrentSide = JobActionPositional.Rear,
            IsWithinLegalPrimarySector = true,
            IsWithinSatisfiedPrimarySector = true,
            Feasibility = feasAt3p5
        });
        Assert.Equal(PositionalExecutionState.AlreadySatisfied, walkDone.State);
        Assert.False(walkDone.AllowCalmWalk);

        // 2. 端到端 MechanicsCoordinator.OnCombatFrame 校验：确认 Solver + WalkAndFacingArbiter 全链路一致。
        var config = CreateEnabledConfig();
        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new CoordTestGeometry()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            actions: new StubActionApi(2u),
            positionalPlanChannel: planChannel);

        // 2a. 静止站在 3.5°：不接管不移动。
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_200, missedPotency: 50, publishedAtMs: 20_000));
        var fStat = MakeSamFrame(20_000L, pos3p5Deg, bossFacingRad: 0f, gcdRemainingMs: 1_200L, remainingWeaveCapacity: 1);
        coord.OnCombatFrame(in fStat, false, false);
        Assert.Equal(PositionalExecutionState.AlreadySatisfied, coord.LastPositionalExecutionState);
        Assert.False(coord.LastTakeoverActive);
        Assert.False(coord.LatestMicroRequest.IsActive);

        // 2b. 从侧面起步 -> 3.5° 维持步行 -> 5.0° 干净停步。
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_200, missedPotency: 50, publishedAtMs: 21_000));
        var fWalk1 = MakeSamFrame(21_000L, posFlank, bossFacingRad: 0f, gcdRemainingMs: 1_200L, remainingWeaveCapacity: 1);
        coord.OnCombatFrame(in fWalk1, false, false);
        Assert.Equal(PositionalExecutionState.CommittedWalk, coord.LastPositionalExecutionState);
        Assert.True(coord.LastTakeoverActive);
        Assert.True(coord.LatestMicroRequest.IsActive);

        var fWalk2 = MakeSamFrame(21_150L, pos3p5Deg, bossFacingRad: 0f, gcdRemainingMs: 1_050L, remainingWeaveCapacity: 1);
        coord.OnCombatFrame(in fWalk2, false, false);
        Assert.Equal(PositionalExecutionState.CommittedWalk, coord.LastPositionalExecutionState);
        Assert.True(coord.LastTakeoverActive);
        Assert.True(coord.LatestMicroRequest.IsActive);

        var fWalk3 = MakeSamFrame(21_210L, pos5p0Deg, bossFacingRad: 0f, gcdRemainingMs: 990L, remainingWeaveCapacity: 1);
        coord.OnCombatFrame(in fWalk3, false, false);
        Assert.Equal(PositionalExecutionState.AlreadySatisfied, coord.LastPositionalExecutionState);
        Assert.False(coord.LastTakeoverActive);
        Assert.False(coord.LatestMicroRequest.IsActive);
    }

    /// <summary>
    /// 验证活跃随机分支（无即时危险/硬约束）同样将近战身位降格为平手微调（权重 <=0.85、硬帽 <=1.25y、SolverGoal=MeleeTargetRing），
    /// 避免状态机已 DeferToMechanic 但目标与权重仍按平静帧 6.0 / PositionalSector 下发。
    /// </summary>
    [Fact]
    public void ActiveBranchWithoutHazards_DemotesPositionalWeightCapAndGoalToMeleeTargetRing()
    {
        var config = CreateEnabledConfig();
        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();

        using var host = new EncounterHost(config, computeClock: clock);
        var pipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new CoordTestGeometry()), hintsChannel);
        var builder = new CombatObjectiveBuilder(config, host, positionalPlanChannel: planChannel);

        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_100, missedPotency: 50, publishedAtMs: 10_000));
        var frame = MakeSamFrame(10_000L, new Vector3(3.5f, 0f, -2.0f), bossFacingRad: 0f, gcdRemainingMs: 1_100L, remainingWeaveCapacity: 1);
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var perception = MakePerception(in frame, in arena);
        pipe.Sink.BeginFrame(perception.NowSec);
        pipe.Sink.SetBranchState(activeBranchMask: 0b11, hasResolvedBranch: false, resolvedBranchId: 0);
        Assert.Empty(pipe.BaseHazards.ToArray());

        var obj = builder.Build(in frame, pipe, in perception, false, false, true, default);
        Assert.Equal(PositionalExecutionState.DeferToMechanic, obj.PositionalExecutionState);
        Assert.False(obj.IsCalmPositionalSteer);
        Assert.True(obj.EffectiveCombatValue.BasePositionalWeight <= 0.85f);
        Assert.True(obj.EffectiveCombatValue.MaxPositionalCostCap <= 1.25f);
        Assert.Equal(GoalKind.MeleeTargetRing, obj.SolverGoal.Kind);
    }

    /// <summary>
    /// 验证真北锁存跨拍交接、时钟回拨保护与 EDF 留层降级：
    /// 1) Step[0]=None + Step[1]=Rear 触发 EarlyWeaveNow 时锁存侧为 None(0)，下拍 Step[0] 切至 Rear 时不得打破锁存回摆步行；
    /// 2) 时钟回拨早于锁存创建时刻时不得永久滞留旧锁存；
    /// 3) RecordPlannerFeedback 收到 HoldReservedForUpcomingLock 时将 CommittedTrueNorth 降级为 AcceptMiss 并清锁存。
    /// </summary>
    [Fact]
    public void EarlyWeaveStep1TrueNorthLatch_SurvivesStep0Rollover_AndEdfHoldFallsBackToAcceptMiss()
    {
        var fsm = new PositionalExecutionCoordinator();
        var feas = new MeleePositionalFeasibilityResult
        {
            SafeSectorsNowMask = PositionalSectorMask.All,
            SafeSectorsAtNextPosMask = PositionalSectorMask.All,
            SafeSectorsAtHorizonMask = PositionalSectorMask.All,
            StepSafeMask = 0b11,
            TimeToReachRequiredMs = 300,
            WalkDistanceToRequiredYalms = 1.8f,
            BestSafePositionalPointXZ = new Vector2(2.0f, -3.5f),
            HasBestSafePositionalPoint = true
        };

        // 1. Step[0]=None + Step[1]=Rear：收到 EarlyWeaveNow（EffectiveDesiredSide=None, TrueNorthActiveOrCommitted=true）后写入锁存。
        var earlyWeaveFb = new MeleePositionalFeedback
        {
            TargetObjectId = BossId,
            Flags = MeleePositionalFeedbackFlags.IsAvailable | MeleePositionalFeedbackFlags.TrueNorthActiveOrCommitted,
            EffectiveDesiredSide = JobActionPositional.None,
            TrueNorthDirective = TrueNorthDirectiveMode.EarlyWeaveNow
        };
        fsm.RecordPlannerFeedback(in earlyWeaveFb, nowMs: 10_000L);
        Assert.Equal(PositionalExecutionState.CommittedTrueNorth, fsm.State);

        // 下拍 Step[0] 滚动为 Rear（300ms 后仍在 1500ms 锁存期内）：必须维持 CommittedTrueNorth，不得打破锁存起走！
        var rolledPlan = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_200, missedPotency: 50, publishedAtMs: 10_300);
        var rolledInput = new PositionalCoordinatorInput
        {
            NowMs = 10_300L,
            TargetObjectId = BossId,
            CanUseTrueNorth = true,
            CanMechanicsSteerPositional = true,
            TargetInAttackRing = true,
            PlayerXZ = new Vector2(3.5f, -2.0f),
            PlayerCurrentSide = JobActionPositional.Flank,
            WeaveWindowMs = 750,
            EstimatedRttMs = 50,
            Plan = rolledPlan,
            Feasibility = feas
        };
        var heldOut = fsm.Evaluate(in rolledInput);
        Assert.Equal(PositionalExecutionState.CommittedTrueNorth, heldOut.State);
        Assert.False(heldOut.AllowCalmWalk);

        // 2. 时钟回拨早于锁存创建时刻（9900 < 10000）：锁存不生效，允许按正常规则评估。
        var rewindOut = fsm.Evaluate(rolledInput with { NowMs = 9_900L });
        Assert.Equal(PositionalExecutionState.CommittedWalk, rewindOut.State);

        // 3. EDF 保留层数（HoldReservedForUpcomingLock）：将 CommittedTrueNorth 降级为 AcceptMiss 并清空锁存。
        fsm.Reset();
        var unwalkableOut = fsm.Evaluate(rolledInput with
        {
            NowMs = 20_000L,
            Feasibility = feas with { WalkDistanceToRequiredYalms = 6.0f, TimeToReachRequiredMs = 1_000 }
        });
        Assert.Equal(PositionalExecutionState.CommittedTrueNorth, unwalkableOut.State);

        var edfHoldFb = new MeleePositionalFeedback
        {
            TargetObjectId = BossId,
            Flags = MeleePositionalFeedbackFlags.IsAvailable,
            EffectiveDesiredSide = JobActionPositional.Rear,
            TrueNorthDirective = TrueNorthDirectiveMode.HoldReservedForUpcomingLock
        };
        fsm.RecordPlannerFeedback(in edfHoldFb, nowMs: 20_000L);
        Assert.Equal(PositionalExecutionState.AcceptMiss, fsm.State);
    }

    private static Configuration CreateEnabledConfig()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.AutoSprintEnabled = true;
        config.CombatRoutine.AutoTrueNorth = true;
        return config;
    }

    private static PerceptionFrameSnapshot MakePerception(in CombatFrame frame, in ArenaBounds arena)
    {
        var pos = frame.Player.PositionYalms ?? Vector3.Zero;
        return new PerceptionFrameSnapshot
        {
            IsActive = true,
            IsFrameExecutable = true,
            InCombat = true,
            ControlMovement = true,
            HasEncounterEngine = true,
            NowSec = frame.Header.SampledAtMs / 1000f,
            NowMs = frame.Header.SampledAtMs,
            SafetyMarginYalms = 0.25f,
            PlayerPos3D = pos,
            PlayerXZ = new Vector2(pos.X, pos.Z),
            SelfFacingRad = frame.Player.FacingRadians ?? 0f,
            LocalPlayerSlot = 0,
            CurrentStageId = string.Empty,
            Arena = arena,
            Domain = WalkableDomain.FromArena(arena),
            LocalPartyPosition = PartyPosition.D1
        };
    }

    private static CombatFrame MakeSamFrame(
        long atMs,
        Vector3 playerPos,
        float bossFacingRad,
        Vector3? bossPos = null,
        float bossHitbox = 3.0f,
        long gcdRemainingMs = 0L,
        int remainingWeaveCapacity = 0,
        byte trueNorthCharges = 2,
        EntitySnapshot? extraEntity = null,
        bool isBoss = true,
        bool? isDungeon = null,
        bool? inBossBattle = null,
        StatusSnapshot[]? statuses = null)
    {
        var boss = new EntitySnapshot(
            BossId, 1002u, CombatEntityCategory.Hostile, bossPos ?? Vector3.Zero, bossHitbox, bossFacingRad,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = isBoss
        };
        var entities = extraEntity is { } extra ? new[] { boss, extra } : new[] { boss };
        var tnState = new ActionStateSnapshot(
            new ActionCatalogKey("sam.true_north"),
            Availability.Available,
            JobActionPositional.TrueNorthActionId,
            JobActionPositional.TrueNorthActionId,
            IsUnlocked: true,
            IsUsable: trueNorthCharges > 0,
            CooldownDurationMs: JobActionPositional.TrueNorthRechargeMs,
            CooldownRemainingMs: 0L,
            CurrentCharges: trueNorthCharges,
            MaximumCharges: JobActionPositional.TrueNorthMaxCharges,
            NextChargeRemainingMs: 0L,
            CastTimeMs: 0L,
            AnimationLockMs: 600L,
            RecastGroup: null,
            RangeYalms: 0f,
            TargetCompatibility: ActionTargetCompatibility.Self,
            IsOffCooldown: trueNorthCharges > 0,
            IsResourceSufficient: true);
        var window = new ExecutionWindow(
            GcdCycle: 1,
            GcdDurationMs: 2_150L,
            GcdRemainingMs: gcdRemainingMs,
            GcdQueueOpenMs: 500L,
            AnimationLockRemainingMs: 0L,
            EstimatedLatencyMs: 50L,
            SafetyMarginMs: 100L,
            WeaveLockBudgetMs: 600L,
            WeavesThatFit: remainingWeaveCapacity,
            AllowedWeaves: remainingWeaveCapacity,
            ConfirmedWeaveCount: 0,
            SubmittedWeaveReservations: 0,
            SubmittedReservations: 0,
            RemainingWeaveCapacity: remainingWeaveCapacity,
            CanSubmitGcd: gcdRemainingMs <= 500L,
            OgcdQueueOpen: remainingWeaveCapacity > 0,
            CanSubmitOgcd: remainingWeaveCapacity > 0,
            SecondHalfOpen: gcdRemainingMs <= 1_075L,
            ClosedForCycle: false);

        return new CombatFrame
        {
            Header = new CombatFrameHeader(atMs, 1345u, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 1345u,
                DutyState = DutyState.InProgress,
                InCombat = true,
                CombatElapsedMs = Math.Max(0L, atMs - 10_000L),
                IsPvp = false,
                IsDungeon = isDungeon,
                InBossBattle = inBossBattle
            },
            Player = new PlayerSnapshot(
                PlayerId, JobId.Samurai, 100, playerPos, 0f, 100_000u, 100_000u, 10_000u, 10_000u,
                InCombat: true, IsDead: false)
            {
                Role = JobRole.MeleeDps
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = entities,
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
            ActionStates = new[] { tnState },
            ExecutionWindow = window
        };
    }
}
