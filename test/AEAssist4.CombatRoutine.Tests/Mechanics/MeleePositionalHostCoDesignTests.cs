using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 近战身位与原生机制避险双向协同、平静帧身位解锁、全局真北规划与旧 1 字节/BMR 兼容回归测试。
/// </summary>
public sealed class MeleePositionalHostCoDesignTests
{
    private const ulong PlayerId = 7001UL;
    private const ulong BossId = 8001UL;
    private const ulong CleaveCasterId = 8002UL;
    private const uint RearCleaveActionId = 99501u;
    private const uint CenterCircle5yActionId = 99502u;
    private const uint Circle4yActionId = 99503u;
    private const uint Circle3yActionId = 99504u;

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class StubDutyContextSource : ICombatPositioningDutyContextSource
    {
        public CombatPositioningDutyContext CurrentDutyContext { get; set; } = CombatPositioningDutyContext.None;
    }

    private sealed class PositionalTestGeometry : IMemApiData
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
            switch (id)
            {
                case RearCleaveActionId:
                    // 覆盖 Boss 背面 (-Z) 的 6y 圆形危险区，保留左右翼与正面完全安全。
                    info = new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0);
                    return true;
                case CenterCircle5yActionId:
                    info = new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0);
                    return true;
                case Circle4yActionId:
                    info = new ActionGeometryInfo(CastType: 2, EffectRange: 4, XAxisModifier: 0);
                    return true;
                case Circle3yActionId:
                    info = new ActionGeometryInfo(CastType: 2, EffectRange: 3, XAxisModifier: 0);
                    return true;
                default:
                    info = default;
                    return false;
            }
        }
    }

    private sealed class StubActionApi(uint tnCharges = 2u, float tnNextChargeMs = 0f) : IMemApiAction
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
        public float GetRemainingGCDMs() => 1500f;
        public float GetCooldownMs(uint spellId) => spellId == JobActionPositional.TrueNorthActionId && tnCharges == 0 ? tnNextChargeMs : 0f;
        public float GetNextChargeMs(uint spellId) => spellId == JobActionPositional.TrueNorthActionId ? tnNextChargeMs : 0f;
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

    [Fact]
    public void CalmFrameSamuraiWithTwoTrueNorthCharges_WalksToRearCorner_HoldsTrueNorth_AndStopsOnceInside()
    {
        var config = CreateEnabledConfig();
        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var actions = new StubActionApi(tnCharges: 2u, tnNextChargeMs: 0f);
        var clock = new ZeroClock();

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new PositionalTestGeometry()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            actions: actions,
            positionalPlanChannel: planChannel);

        // 武士持有满 2 层真北，站在 Boss 左翼 (+X, -Z 交界侧 120°)，下一发月光（背面）距落点 1300ms（<=1.4s 触发窗）。
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(
            BossId,
            JobActionPositional.Rear,
            etaMs: 1_300,
            missedPotency: 50,
            publishedAtMs: 10_000));

        // Boss 面向 +Z (0 rad)，左翼约 (+3.5, -2.0) -> 相对面向约 +120° (侧面)，步行 ~1.6y 即可跨过 ±135° 进入 ±144.7° 背面安全角点。
        var startPos = new Vector3(3.5f, 0f, -2.0f);
        var frame1 = MakeSamFrame(
            atMs: 10_000L,
            playerPos: startPos,
            bossFacingRad: 0f,
            gcdRemainingMs: 1_300L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2);
        coord.OnCombatFrame(in frame1, isCombatPaused: false, isCombatStopped: false);

        // 1. 平静帧身位解锁：主动接管微步移动、改用角度扇区停步（不再强迫 0.08y 追单点）、不触发生存避险/停手、不消耗疾跑、暂缓真北！
        Assert.True(coord.LastTakeoverActive);
        Assert.True(coord.LatestMicroRequest.IsActive);
        Assert.False(coord.LatestMicroRequest.HasActiveHazard);
        Assert.Null(coord.LatestMicroRequest.ArrivalToleranceYalms);
        Assert.Null(coord.LastSprintRequest);

        var targetXZ = new Vector2(coord.LatestMicroRequest.TargetPoint3D.X, coord.LatestMicroRequest.TargetPoint3D.Z);
        Assert.True(coord.LastCombatValueField.IsWithinPositionalSector(targetXZ),
            $"Expected target ({targetXZ.X:F2}, {targetXZ.Y:F2}) inside safe Rear sector (>= 143°).");
        Assert.True(coord.LastCombatValueField.IsWithinAttackRange(targetXZ),
            $"Expected target ({targetXZ.X:F2}, {targetXZ.Y:F2}) inside melee attack range.");

        var fb1 = hintsChannel.LatestOutput.WorldHints.MeleePositional;
        Assert.True(fb1.IsAvailable);
        Assert.True(fb1.IsActivelyMovingToPositional);
        Assert.False(fb1.TrueNorthActiveOrCommitted);
        Assert.Equal(TrueNorthDirectiveMode.HoldMechanicsWillArrive, fb1.TrueNorthDirective);
        Assert.Equal(JobActionPositional.Rear, fb1.EffectiveDesiredSide);
        Assert.False(hintsChannel.LatestOutput.HoldCasts);
        Assert.True(hintsChannel.LatestOutput.WorldHints.IsPositionSafe);

        // 2. 抵达该背面角点后：下一帧立即零接管停步（不再抖动），且依然 0 真北！
        var arrivedFrame = MakeSamFrame(
            atMs: 10_400L,
            playerPos: new Vector3(targetXZ.X, 0f, targetXZ.Y),
            bossFacingRad: 0f,
            gcdRemainingMs: 1_400L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2);
        coord.OnCombatFrame(in arrivedFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.False(coord.LastTakeoverActive);
        var fb2 = hintsChannel.LatestOutput.WorldHints.MeleePositional;
        Assert.True(fb2.IsAvailable);
        Assert.Equal(TrueNorthDirectiveMode.None, fb2.TrueNorthDirective);
        Assert.False(fb2.TrueNorthActiveOrCommitted);

        // 3. Slot[0] 为瞬发无身位填充 GCD（剩余 <=500ms），紧邻 Slot[1] 需背面月光且短距 <=2.2y -> 平静帧提前向背面预站位！
        ReadOnlySpan<MeleePositionalStep> prePosSteps =
        [
            new MeleePositionalStep(450, JobActionPositional.None, 0),
            new MeleePositionalStep(2_600, JobActionPositional.Rear, 50)
        ];
        planChannel.Publish(MeleePositionalPlan.Create(BossId, 11_000, MeleePositionalPlanFlags.None, prePosSteps));
        var fillerFrame = MakeSamFrame(
            atMs: 11_000L,
            playerPos: new Vector3(3.5f, 0f, -2.0f), // 侧面交界附近（距背面 ~1.6y <= 2.2y）
            bossFacingRad: 0f,
            gcdRemainingMs: 450L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2);
        coord.OnCombatFrame(in fillerFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coord.LastTakeoverActive);
        Assert.True(hintsChannel.LatestOutput.WorldHints.MeleePositional.IsPrePositioningNextSlot);
        var preTargetXZ = new Vector2(coord.LatestMicroRequest.TargetPoint3D.X, coord.LatestMicroRequest.TargetPoint3D.Z);
        Assert.True(coord.LastCombatValueField.IsWithinSecondaryPositionalSector(preTargetXZ),
            $"Expected Slot[1] pre-position target ({preTargetXZ.X:F2}, {preTargetXZ.Y:F2}) inside Rear sector.");
    }

    [Theory]
    [InlineData(0f, MathF.PI, false)]
    [InlineData(MathF.PI, 0f, true)]
    [InlineData(MathF.PI, MathF.PI / 2, true)]
    public void CastDirectionCannotOverrideObservedBodyFacing(float body, float direction, bool atRear)
    {
        var config = CreateEnabledConfig();
        var channel = new MeleePositionalPlanChannel();
        var hints = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(config, host, new AutoHazardSensor(new PositionalTestGeometry()),
            dispatcher, hints, new MechanicsUnplannedHitTracker(), actions: new StubActionApi(), positionalPlanChannel: channel);
        channel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear,
            etaMs: 1_300, missedPotency: 50, publishedAtMs: 10_000));

        var frame = MakeSamFrame(10_000, new Vector3(0, 0, 4), body, gcdRemainingMs: 1_300, remainingWeaveCapacity: 1);
        var boss = frame.Entities.Span[0] with
        {
            IsCasting = true,
            CastActionId = 99999,
            CastRemainingMs = 2_000,
            CastRotation = direction
        };
        frame = frame with { Entities = new[] { boss } };
        coord.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        var output = hints.LatestOutput.WorldHints.MeleePositional;
        Assert.True(output.IsAvailable);
        Assert.Equal(body, coord.LastCombatValueField.TargetFacingRad, precision: 4);
        Assert.False(output.IsActivelyMovingToPositional);
        Assert.Equal(!atRear, output.TrueNorthActiveOrCommitted);
    }

    [Theory]
    [InlineData(2_000, 0.17f)]
    [InlineData(500, 0f)]
    public void SustainedBodyTurnDuringCastOnlyProjectsThroughCastCompletion(int remaining, float projected)
    {
        var config = CreateEnabledConfig();
        var channel = new MeleePositionalPlanChannel();
        var hints = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(config, host, new AutoHazardSensor(new PositionalTestGeometry()),
            dispatcher, hints, new MechanicsUnplannedHitTracker(), actions: new StubActionApi(), positionalPlanChannel: channel);
        void Tick(int now, float body)
        {
            channel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear,
                etaMs: 1_300, missedPotency: 50, publishedAtMs: now));
            var frame = MakeSamFrame(now, new Vector3(0, 0, -4), body, gcdRemainingMs: 1_300, remainingWeaveCapacity: 1);
            var boss = frame.Entities.Span[0] with
            {
                IsCasting = true, CastActionId = 99999, CastRemainingMs = remaining + (10_300 - now),
                CastRotation = MathF.PI
            };
            frame = frame with { Entities = new[] { boss } };
            coord.OnCombatFrame(in frame, false, false);
        }

        Tick(10_000, 0f);
        Tick(10_100, 0.17f);
        Assert.Equal(0f, coord.LastCombatValueField.TargetFacingRad, precision: 4);
        Tick(10_300, 0.17f);
        Assert.Equal(projected, coord.LastCombatValueField.TargetFacingRad, precision: 4);
    }

    [Theory]
    [InlineData(0, 20_000, true)]
    [InlineData(4, 20_000, false)]
    [InlineData(0, 2_000, false)]
    [InlineData(4, 20_000, true, -1, -1)]
    [InlineData(4, 20_000, true, 4_200, -1)]
    [InlineData(4, 20_000, false, 4_199, -1)]
    [InlineData(0, 20_000, true, -1, 5_000)]
    [InlineData(0, 20_000, false, -1, 1_500)]
    [InlineData(0, 20_000, false, -1, 0)]
    public void BlockedRearAfterTwoFillersReservesTheLastChargeWithoutAnEarlyWalkOrWeave(
        byte safeMask, int rechargeMs, bool reserve, int requiredMs = 0, int alternateMs = -1)
    {
        ReadOnlySpan<MeleePositionalStep> steps =
        [
            new(400, JobActionPositional.None, 0),
            new(2_550, JobActionPositional.None, 0),
            new(4_700, JobActionPositional.Rear, 50, alternateSide: JobActionPositional.Flank, alternatePenaltyPotency: 0)
        ];
        var input = new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 1,
            NextChargeRemainingMs = rechargeMs,
            HasHorizonFeedback = true,
            RemainingWeaveCapacity = 1,
            StepSafeMask = safeMask,
            HorizonPositionalEtaMs = 4_700,
            EstimatedLatencyMs = 100,
            TimeToReachHorizonRequiredMs = requiredMs,
            TimeToReachHorizonAlternateMs = alternateMs,
            SafeSectorsAtHorizonMask = PositionalSectorMask.Flank | (safeMask != 0 ? PositionalSectorMask.Rear : PositionalSectorMask.None),
            Plan = MeleePositionalPlan.Create(BossId, 10_000, MeleePositionalPlanFlags.None, steps)
        };
        var output = GlobalTrueNorthPlanner.Evaluate(in input);
        Assert.Equal(reserve ? TrueNorthDirectiveMode.HoldReservedForUpcomingLock : TrueNorthDirectiveMode.None, output.TrueNorthDirective);
        Assert.Equal(reserve ? 1 : 0, output.ReservedTrueNorthCharges);
        Assert.False(output.TrueNorthActiveOrCommitted);
        Assert.False(output.IsActivelyMovingToPositional);
    }

    [Fact]
    public void HalfRoomRearHazard_RecommendsFlankReorderWithZeroTrueNorth()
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
            new AutoHazardSensor(new PositionalTestGeometry()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            positionalPlanChannel: planChannel);

        // 主身位背面（月光），零损备选侧面（花车），背面正被 6y AoE 封锁。
        ReadOnlySpan<MeleePositionalStep> reorderSteps =
        [
            new MeleePositionalStep(
                etaMs: 1_000,
                requiredSide: JobActionPositional.Rear,
                missedPotency: 50,
                alternateSide: JobActionPositional.Flank,
                alternatePenaltyPotency: 0)
        ];
        planChannel.Publish(MeleePositionalPlan.Create(BossId, 10_000, MeleePositionalPlanFlags.HasReorderableCombo, reorderSteps));

        var rearHazardCaster = new EntitySnapshot(
            CleaveCasterId, 2001u, CombatEntityCategory.Hostile, new Vector3(0f, 0f, -6.5f), 1.0f, 0f,
            false, true, RearCleaveActionId, 2_500L, true, true, false, true, 100_000u, 100_000u, 0u, 0u, null)
        {
            CastTotalMs = 3_000L
        };

        var frame = MakeSamFrame(
            atMs: 10_000L,
            playerPos: new Vector3(4.0f, 0f, 0.5f), // 已在安全左侧面
            bossFacingRad: 0f,
            gcdRemainingMs: 1_000L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2,
            extraEntity: rearHazardCaster);
        coord.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        var fb = hintsChannel.LatestOutput.WorldHints.MeleePositional;
        Assert.True(fb.IsAvailable);
        Assert.True(fb.CanReorderSafely);
        Assert.Equal(JobActionPositional.Flank, fb.RecommendedSide);
        Assert.Equal(JobActionPositional.Flank, fb.EffectiveDesiredSide);
        Assert.Equal(TrueNorthDirectiveMode.None, fb.TrueNorthDirective);
        Assert.False(fb.TrueNorthActiveOrCommitted);
        Assert.Equal(PositionalSide.Flank, coord.LastCombatValueField.DesiredPositional);
    }

    [Fact]
    public void ForcedFrontStackLockout_EmitsTrueNorthAndKeepsPlayerInsideStackWithoutOscillating()
    {
        var config = CreateEnabledConfig();
        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var perceptionPipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new PositionalTestGeometry()), hintsChannel);
        var builder = new CombatObjectiveBuilder(config, host, positionalPlanChannel: planChannel);
        using var runtime = new TacticalPlannerRuntime(config, host, dispatcher, new MechanicsUnplannedHitTracker());
        var bridge = new TacticalActuationBridge(config, host, hintsChannel);

        // 爆发拥挤窗口 + 需背面身位，但被强分摊圆（SoakDisk）锁定在 Boss 正面 (0, +4.2) 半径 1.8y 内！
        ReadOnlySpan<MeleePositionalStep> lockedSteps =
        [
            new MeleePositionalStep(
                etaMs: 1_400,
                requiredSide: JobActionPositional.Rear,
                missedPotency: 50,
                flags: MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.BurstCritical | MeleePositionalStepFlags.WeaveCongested)
        ];
        planChannel.Publish(MeleePositionalPlan.Create(BossId, 10_000, MeleePositionalPlanFlags.BurstWeaveCongested, lockedSteps));

        var frame = MakeSamFrame(
            atMs: 10_000L,
            playerPos: new Vector3(0f, 0f, 4.2f),
            bossFacingRad: 0f,
            gcdRemainingMs: 1_400L,
            remainingWeaveCapacity: 2,
            trueNorthCharges: 2);
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var perception = MakePerception(in frame, in arena);

        perceptionPipe.Sink.BeginFrame(10.0f);
        perceptionPipe.Sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.SoakDisk,
            TargetXZ = new Vector2(0f, 4.2f),
            RadiusYalms = 1.8f,
            IsMandatory = true,
            StartSec = 10.0f,
            EndSec = 12.0f
        });

        var objective = builder.Build(in frame, perceptionPipe, in perception, isCombatPaused: false, isCombatStopped: false, combatRoutineEnabled: true, default);
        var solveOut = runtime.Solve(in frame, perceptionPipe, in perception, builder, in objective);
        bridge.Execute(in frame, perceptionPipe, in perception, builder, in objective, runtime, in solveOut, controlMove: true, isCombatPaused: false, isCombatStopped: false);

        var fb = hintsChannel.LatestOutput.WorldHints.MeleePositional;
        Assert.True(fb.IsAvailable);
        Assert.Equal(TrueNorthDirectiveMode.EarlyWeaveNow, fb.TrueNorthDirective);
        Assert.True(fb.TrueNorthActiveOrCommitted);
        Assert.Equal(0f, objective.EffectiveCombatValue.ComputeEffectivePositionalWeight());
        // 求解落点必须稳留正面分摊圆内，绝不因背面身位往后拉扯震荡！
        Assert.True(Vector2.Distance(solveOut.Result.TargetPoint, new Vector2(0f, 4.2f)) <= 1.8f,
            $"Expected solver to stay inside front SoakDisk, got {solveOut.Result.TargetPoint}");
    }

    [Fact]
    public void WallBoss_DetectsGeometricallyOmni_SuppressesTrueNorth_AndAvoidsFutileEdgeHugging()
    {
        var config = CreateEnabledConfig();
        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var perceptionPipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new PositionalTestGeometry()), hintsChannel);
        var builder = new CombatObjectiveBuilder(config, host, positionalPlanChannel: planChannel);
        using var runtime = new TacticalPlannerRuntime(config, host, dispatcher, new MechanicsUnplannedHitTracker());
        var bridge = new TacticalActuationBridge(config, host, hintsChannel);

        // 矩形场地 Z ∈ [0, 20]，挂墙 Boss 站在北墙外 Z = -1.5、面向南 (+Z, 0 rad)，背面 (-Z) 完全落在场地外！
        var wallArena = ArenaBounds.CreateRect(new Vector2(0f, 10f), halfWidthYalms: 15f, halfLengthYalms: 10f);
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_500, missedPotency: 50, publishedAtMs: 10_000));

        var frame = MakeSamFrame(
            atMs: 10_000L,
            playerPos: new Vector3(0f, 0f, 3.5f),
            bossFacingRad: 0f,
            bossPos: new Vector3(0f, 0f, -1.5f),
            bossHitbox: 5.0f,
            gcdRemainingMs: 1_500L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2);
        var perception = MakePerception(in frame, in wallArena);
        perceptionPipe.Sink.BeginFrame(10.0f);

        var objective = builder.Build(in frame, perceptionPipe, in perception, isCombatPaused: false, isCombatStopped: false, combatRoutineEnabled: true, default);
        var solveOut = runtime.Solve(in frame, perceptionPipe, in perception, builder, in objective);
        var act = bridge.Execute(in frame, perceptionPipe, in perception, builder, in objective, runtime, in solveOut, controlMove: true, isCombatPaused: false, isCombatStopped: false);

        var fb = hintsChannel.LatestOutput.WorldHints.MeleePositional;
        Assert.True(fb.IsAvailable);
        Assert.True(fb.IsWallOrGeometricallyOmni);
        Assert.Equal(TrueNorthDirectiveMode.SuppressDowntimeOrOmni, fb.TrueNorthDirective);
        Assert.Equal(JobActionPositional.None, fb.EffectiveDesiredSide);
        Assert.False(objective.IsCalmPositionalSteer);
        Assert.False(act.TakeoverActive);
    }

    [Fact]
    public void BossFacingJitterHysteresis_IgnoresSub15DegreeMicroWiggleUnder150Ms()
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
            new AutoHazardSensor(new PositionalTestGeometry()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            positionalPlanChannel: planChannel);

        planChannel.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_800, missedPotency: 50, publishedAtMs: 10_000));

        var frame0 = MakeSamFrame(10_000L, new Vector3(3.5f, 0f, -2.0f), bossFacingRad: 0f, gcdRemainingMs: 1_800L, remainingWeaveCapacity: 1, trueNorthCharges: 2);
        coord.OnCombatFrame(in frame0, false, false);
        Assert.Equal(0f, coord.LastCombatValueField.TargetFacingRad, precision: 4);

        // +10° 微抖动仅持续 80ms (< 150ms)：面向必须保持稳定为 0 rad，不触发目标角点反复横跳。
        var frame1 = MakeSamFrame(10_080L, new Vector3(3.5f, 0f, -2.0f), bossFacingRad: 0.17f, gcdRemainingMs: 1_720L, remainingWeaveCapacity: 1, trueNorthCharges: 2);
        coord.OnCombatFrame(in frame1, false, false);
        Assert.Equal(0f, coord.LastCombatValueField.TargetFacingRad, precision: 4);

        // 持续满 160ms (>= 150ms)：才平滑更新面向。
        var frame2 = MakeSamFrame(10_240L, new Vector3(3.5f, 0f, -2.0f), bossFacingRad: 0.17f, gcdRemainingMs: 1_560L, remainingWeaveCapacity: 1, trueNorthCharges: 2);
        coord.OnCombatFrame(in frame2, false, false);
        Assert.Equal(0.17f, coord.LastCombatValueField.TargetFacingRad, precision: 4);

        // >= 15° 真实 Boss 转向（如 90°）：必须零延迟立刻生效！
        var frame3 = MakeSamFrame(10_260L, new Vector3(3.5f, 0f, -2.0f), bossFacingRad: MathF.PI * 0.5f, gcdRemainingMs: 1_540L, remainingWeaveCapacity: 1, trueNorthCharges: 2);
        coord.OnCombatFrame(in frame3, false, false);
        Assert.Equal(MathF.PI * 0.5f, coord.LastCombatValueField.TargetFacingRad, precision: 4);
    }

    [Fact]
    public void InvincibleTargetIgnoresPendingPlanAndSnapshotUntilDamageResumes()
    {
        var config = CreateEnabledConfig();
        var plans = new MeleePositionalPlanChannel();
        var snapshots = new MeleePositionalSnapshotChannel();
        using var host = new EncounterHost(config, computeClock: new ZeroClock());
        var perception = new EncounterPerceptionPipeline(config, host,
            new AutoHazardSensor(new PositionalTestGeometry()), new MechanicsWorldHintsChannel());
        var builder = new CombatObjectiveBuilder(config, host, snapshots, positionalPlanChannel: plans);
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var position = new Vector3(3.5f, 0f, -2f);
        plans.Publish(MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear,
            etaMs: 1_300, missedPotency: 50, publishedAtMs: 10_000));
        var snapshot = new MeleePositionalSnapshot(MeleePositionalAdvisor.Rear, BossId, 0u, false, true, 10_016);
        snapshots.Publish(in snapshot);

        var frame = MakeSamFrame(10_016, position, 0f, gcdRemainingMs: 1_284, remainingWeaveCapacity: 1);
        var immune = frame with { Entities = new[] { frame.Entities.Span[0] with { IsInvincible = true } } };
        var scene = MakePerception(in immune, in arena);
        perception.Sink.BeginFrame(scene.NowSec);
        var held = builder.Build(in immune, perception, in scene, false, false, true, default);
        Assert.True(held.HasValidTarget);
        Assert.Equal(PositionalSide.Any, held.EffectiveCombatValue.DesiredPositional);
        Assert.False(held.IsCalmPositionalSteer);
        Assert.False(held.MeleePositionalFeedback.IsAvailable);

        var resumed = MakeSamFrame(10_032, position, 0f, gcdRemainingMs: 1_268, remainingWeaveCapacity: 1);
        scene = MakePerception(in resumed, in arena);
        perception.Sink.BeginFrame(scene.NowSec);
        var active = builder.Build(in resumed, perception, in scene, false, false, true, default);
        Assert.Equal(PositionalSide.Rear, active.EffectiveCombatValue.DesiredPositional);
        Assert.True(active.IsCalmPositionalSteer);
    }

    [Fact]
    public void LegacyOneByteAndControlMovementOff_PreserveBmrCompatibility_AndPreConsumerFix()
    {
        var config = CreateEnabledConfig();
        config.Mechanics.ControlMovement = false; // 纯视觉辅助 / BMR 模式
        config.Mechanics.Radar.Enabled = true;

        var legacyChannel = new MeleePositionalSnapshotChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new PositionalTestGeometry()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            positionalChannel: legacyChannel);

        // 模拟旧版/外部 ACR 仅通过 1 字节通道发布侧面身位（不发布 IMeleePositionalPlanChannel）。
        var snap = new MeleePositionalSnapshot(
            DesiredPositional: MeleePositionalAdvisor.Flank,
            TargetObjectId: BossId,
            ResolvedGcdActionId: 0u,
            HasTrueNorth: false,
            IsValid: true,
            SampledAtMs: 10_000L);
        legacyChannel.Publish(in snap);

        var frame = MakeSamFrame(
            atMs: 10_000L,
            playerPos: new Vector3(0f, 0f, 4.0f),
            bossFacingRad: 0f,
            gcdRemainingMs: 1_500L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2);
        coord.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        // 1. ControlMovement == false 时绝不抢占移动，且 WorldHints.MeleePositional.IsAvailable 必须为 false（降级 BMR/旧行为）。
        Assert.False(coord.LastTakeoverActive);
        Assert.False(hintsChannel.IsMechanicsSolverActive);
        Assert.False(hintsChannel.LatestOutput.WorldHints.MeleePositional.IsAvailable);
        // 但内部仍能从旧 1 字节快照适配并识别侧面身位（供雷达/视觉辅助展示）。
        Assert.Equal(JobActionPositional.Flank, coord.LastMeleePositionalFeedback.EffectiveDesiredSide);

        // 2. 验证 pre-consumer 语义：上一轮打出的非身位 GCD（如阵风 Jinpu）在 resolvedGcdActionId: 0 下绝不短路下一发月光（背面）预测！
        var preConsumerFrame = MakeSamFrame(
            atMs: 10_200L,
            playerPos: new Vector3(0f, 0f, 4.0f),
            bossFacingRad: 0f,
            comboLastActionId: SamuraiActions.Jinpu.CanonicalId);
        Assert.Equal(MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Evaluate(in preConsumerFrame, resolvedGcdActionId: 0u));
        Assert.Equal(MeleePositionalAdvisor.None, MeleePositionalAdvisor.Evaluate(in preConsumerFrame, resolvedGcdActionId: SamuraiActions.Jinpu.CanonicalId));
    }

    [Fact]
    public void FrameworkActionDecisionSelectTrueNorth_AllowsEarlyWeaveWhenCongested_AndRespectsDirectives()
    {
        var settings = new CombatRoutineSettings { AutoTrueNorth = true };
        var actions = new StubActionApi(tnCharges: 2u, tnNextChargeMs: 0f);
        var decision = new FrameworkActionDecision(settings, actions);

        var earlyFrame = MakeSamFrame(
            atMs: 10_000L,
            playerPos: new Vector3(0f, 0f, 4.0f), // 正面，不满足背面
            bossFacingRad: 0f,
            gcdRemainingMs: 1_700L, // 早于 950ms 末段插槽窗
            remainingWeaveCapacity: 2,
            trueNorthCharges: 2);

        // 常规模式（allowEarlyWeave: false）：1700ms > 950ms 末段窗 -> 暂不提前交真北。
        var normalChoice = decision.SelectTrueNorth(in earlyFrame, JobActionPositional.Rear, hasSubmittedAction: null, emergencyWindow: false, allowEarlyWeave: false);
        Assert.Null(normalChoice);

        // 规划器发出 EarlyWeaveNow（allowEarlyWeave: true）：有剩余插槽即可首插交真北！
        var earlyChoice = decision.SelectTrueNorth(in earlyFrame, JobActionPositional.Rear, hasSubmittedAction: null, emergencyWindow: false, allowEarlyWeave: true);
        Assert.NotNull(earlyChoice);
        Assert.Equal(JobActionPositional.TrueNorthActionId, earlyChoice.Value.ActionId);

        var immune = earlyFrame with { Entities = new[] { earlyFrame.Entities.Span[0] with { IsInvincible = true } } };
        Assert.Null(decision.SelectTrueNorth(in immune, JobActionPositional.None, allowEarlyWeave: true, trustPlannerDirective: true));
    }

    [Fact]
    public void DutyFlow3DCorridorNonBossHold_DoesNotHijackCalmPositionalSteer_OrClaimActivelyMoving()
    {
        var config = CreateEnabledConfig();
        config.DutyFlow.Enabled = true;

        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();
        var dutyCtxSource = new StubDutyContextSource
        {
            CurrentDutyContext = new CombatPositioningDutyContext(
                IsDutyFlowEnabled: true,
                IsActive: true,
                IsNonBossCombatHold: true,
                IsBossArena: false,
                IsInsideBossArena: false,
                AnchorPosition: Vector3.Zero,
                LeashRadiusYalms: 12f)
        };

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var builder = new CombatObjectiveBuilder(config, host, positionalPlanChannel: planChannel);
        builder.SetDutyContextSourceForTest(dutyCtxSource);

        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new PositionalTestGeometry()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            objectiveBuilder: builder,
            positionalPlanChannel: planChannel);

        // DutyFlow 3D 走廊清怪期（无界场地、非首领、IsNonBossCombatHold=true）：近战在攻击环内正面需背面身位。
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(
            BossId,
            JobActionPositional.Rear,
            etaMs: 1_300,
            missedPotency: 50,
            publishedAtMs: 10_000));
        var corridorFrame = MakeSamFrame(
            atMs: 10_000L,
            playerPos: new Vector3(3.5f, 0f, -2.0f),
            bossFacingRad: 0f,
            gcdRemainingMs: 1_300L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2,
            isBoss: false);

        coord.OnCombatFrame(in corridorFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coord.LastArenaBounds.IsUnbounded);
        Assert.False(coord.IsBossEngaged);
        Assert.False(coord.LastTakeoverActive, "DutyFlow 3D corridor non-boss hold must not hijack movement for calm positional steering.");
        Assert.False(coord.LatestMicroRequest.IsActive);

        var fbCorridor = hintsChannel.LatestOutput.WorldHints.MeleePositional;
        Assert.True(fbCorridor.IsAvailable);
        Assert.False(fbCorridor.IsActivelyMovingToPositional);
        Assert.False(fbCorridor.IsPrePositioningNextSlot);
        Assert.NotEqual(TrueNorthDirectiveMode.HoldMechanicsWillArrive, fbCorridor.TrueNorthDirective);

        // 切出走廊非首领驻守（或进入首领战）：平静帧身位微调与 HoldMechanicsWillArrive 立即恢复！
        dutyCtxSource.CurrentDutyContext = CombatPositioningDutyContext.None;
        var bossFrame = MakeSamFrame(
            atMs: 10_200L,
            playerPos: new Vector3(3.5f, 0f, -2.0f),
            bossFacingRad: 0f,
            gcdRemainingMs: 1_100L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2,
            isBoss: true);

        coord.OnCombatFrame(in bossFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coord.LastTakeoverActive);
        Assert.True(hintsChannel.LatestOutput.WorldHints.MeleePositional.IsActivelyMovingToPositional);
        Assert.Equal(TrueNorthDirectiveMode.HoldMechanicsWillArrive, hintsChannel.LatestOutput.WorldHints.MeleePositional.TrueNorthDirective);
    }

    [Fact]
    public void CalmPositionalSteer_ReportsPositionalSteerReason_AndStaysStableAcrossAsyncFrames()
    {
        var config = CreateEnabledConfig();
        config.Mechanics.AsyncSolverEnabled = true;

        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new PositionalTestGeometry()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            positionalPlanChannel: planChannel);

        planChannel.Publish(MeleePositionalPlan.FromSingleSide(
            BossId,
            JobActionPositional.Rear,
            etaMs: 1_300,
            missedPotency: 50,
            publishedAtMs: 10_000));

        var startPos = new Vector3(3.5f, 0f, -2.0f);
        var f0 = MakeSamFrame(10_000L, startPos, bossFacingRad: 0f, gcdRemainingMs: 1_300L, remainingWeaveCapacity: 1, trueNorthCharges: 2);
        coord.OnCombatFrame(in f0, false, false);

        Assert.True(coord.LastTakeoverActive);
        Assert.Equal(MechanicsTakeoverReason.PositionalSteer, coord.LastTakeoverReason);
        var firstTarget = coord.LatestMicroRequest.TargetPoint3D;

        // 后续 20ms/40ms 帧在异步模式下不得因 CompletedSafe 提前停步或同步/异步目标往返跳变。
        var f1 = MakeSamFrame(10_020L, startPos, bossFacingRad: 0f, gcdRemainingMs: 1_280L, remainingWeaveCapacity: 1, trueNorthCharges: 2);
        coord.OnCombatFrame(in f1, false, false);
        Assert.True(coord.LastTakeoverActive);
        Assert.Equal(MechanicsTakeoverReason.PositionalSteer, coord.LastTakeoverReason);
        Assert.True(Vector3.Distance(firstTarget, coord.LatestMicroRequest.TargetPoint3D) < 0.25f,
            $"Expected stable async calm positional target, got {firstTarget} -> {coord.LatestMicroRequest.TargetPoint3D}");

        var f2 = MakeSamFrame(10_040L, startPos, bossFacingRad: 0f, gcdRemainingMs: 1_260L, remainingWeaveCapacity: 1, trueNorthCharges: 2);
        coord.OnCombatFrame(in f2, false, false);
        Assert.True(coord.LastTakeoverActive);
        Assert.Equal(MechanicsTakeoverReason.PositionalSteer, coord.LastTakeoverReason);
    }

    [Fact]
    public void BossContinuousRelocationAndSpin_PauseCalmPositionalSteer_WhileSingleTurnStillSnaps()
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
            new AutoHazardSensor(new PositionalTestGeometry()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            positionalPlanChannel: planChannel);

        planChannel.Publish(MeleePositionalPlan.FromSingleSide(
            BossId,
            JobActionPositional.Rear,
            etaMs: 1_300,
            missedPotency: 50,
            publishedAtMs: 10_000));

        // Frame 0：Boss 静止在原点，正常触发平静帧身位微调。
        var f0 = MakeSamFrame(10_000L, new Vector3(3.5f, 0f, -2.0f), bossFacingRad: 0f, bossPos: Vector3.Zero, gcdRemainingMs: 1_300L, remainingWeaveCapacity: 1);
        coord.OnCombatFrame(in f0, false, false);
        Assert.True(coord.LastTakeoverActive);
        Assert.Equal(MechanicsTakeoverReason.PositionalSteer, coord.LastTakeoverReason);

        // Frame 1（100ms 后 Boss 位移 0.8y -> 8 y/s > 2.0 y/s）：处于拉怪移动瞬态，必须暂停平静追身位。
        var f1 = MakeSamFrame(10_100L, new Vector3(3.5f, 0f, -1.2f), bossFacingRad: 0f, bossPos: new Vector3(0f, 0f, 0.8f), gcdRemainingMs: 1_200L, remainingWeaveCapacity: 1);
        coord.OnCombatFrame(in f1, false, false);
        Assert.False(coord.LastTakeoverActive);

        // 等待瞬态窗口结束（+350ms）后，连续两次 >= 15° 快速旋转（300ms 内）同样暂停平静追身位。
        var f2 = MakeSamFrame(10_450L, new Vector3(3.5f, 0f, -1.2f), bossFacingRad: 0.5f, bossPos: new Vector3(0f, 0f, 0.8f), gcdRemainingMs: 1_000L, remainingWeaveCapacity: 1);
        coord.OnCombatFrame(in f2, false, false);
        Assert.Equal(0.5f, coord.LastCombatValueField.TargetFacingRad, precision: 4);

        var f3 = MakeSamFrame(10_550L, new Vector3(3.5f, 0f, -1.2f), bossFacingRad: 1.0f, bossPos: new Vector3(0f, 0f, 0.8f), gcdRemainingMs: 900L, remainingWeaveCapacity: 1);
        coord.OnCombatFrame(in f3, false, false);
        Assert.False(coord.LastTakeoverActive);
    }

    [Fact]
    public void WorldHintsAdapter_ExposesGuaranteedSelfDamageTimersAndClampsMaxCastTimeBySafeDwell()
    {
        var result = new SolverResult
        {
            NeedsMove = false,
            PlanNeedsMove = false,
            TimeUntilMandatoryMoveSec = 5.0f,
            Tier = SolveTier.L0Stay
        };
        var ctx = MechanicsSolverHintsContext.Create(sampledAtMs: 10_000L) with
        {
            NextRaidwideInSec = 6.0f,
            NextTankBusterInSec = null,
            NextPersonalDamageInSec = 2.5f,
            ExpectedSafeDwellAtCurrentMs = 1_800
        };

        var output = MechanicsSolverHintsAdapter.Convert(in result, in ctx);
        Assert.Equal(6_000L, output.WorldHints.NextRaidwideInMs);
        Assert.Null(output.WorldHints.NextTankBusterInMs);
        Assert.Equal(2_500L, output.WorldHints.NextPersonalDamageInMs);
        Assert.Equal(2_500L, output.WorldHints.NextGuaranteedSelfDamageInMs);
        Assert.NotNull(output.WorldHints.MaxCastTimeMs);
        Assert.True(output.WorldHints.MaxCastTimeMs!.Value <= 1_800L,
            $"Expected MaxCastTimeMs clamped by ExpectedSafeDwellAtCurrentMs (1800ms), got {output.WorldHints.MaxCastTimeMs}");
    }

    [Fact]
    public void SprintReservationSystem_AppliesSustainAndHysteresisToFiniteTtiUptimeAndBlocksMicroUnavoidableSprint()
    {
        var state = default(SprintSessionState);
        var frame = MakeSamFrame(10_000L, Vector3.Zero, bossFacingRad: 0f, gcdRemainingMs: 1_500L, remainingWeaveCapacity: 1);
        var meleeGoal = GoalSpec.CreateMeleeTargetRing(Vector2.Zero, 1.0f, 5.85f);

        // 1. 有限 TTI 的 UptimeOptimization 需要 250ms 稳定确认，激活后在 [4.5y, 6.0y] 区间滞回保持，低于 4.5y 清除。
        var dist7 = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            UrgencyTier = GuideUrgencyTier.Comfortable,
            EarliestThreatSec = 13.0f,
            SlackToDeadlineSec = 1.5f,
            TimeUntilMandatoryMoveSec = 2.5f,
            RequiredMoveDistanceYalms = 7.0f,
            TargetPoint = new Vector2(7.0f, 0f)
        };
        SprintReservationSystem.Update(
            ref state, in frame, in dist7, in meleeGoal, false, false, false,
            ReadOnlySpan<TrajectorySegment>.Empty, 10.0f, 10_000L, true, false, false, true, true, true,
            false, false, false, false, false, Vector2.Zero, combatRoutine: null);
        Assert.False(state.HasActiveSchedule);

        SprintReservationSystem.Update(
            ref state, in frame, in dist7, in meleeGoal, false, false, false,
            ReadOnlySpan<TrajectorySegment>.Empty, 10.12f, 10_120L, true, false, false, true, true, true,
            false, false, false, false, false, Vector2.Zero, combatRoutine: null);
        Assert.False(state.HasActiveSchedule);

        SprintReservationSystem.Update(
            ref state, in frame, in dist7, in meleeGoal, false, false, false,
            ReadOnlySpan<TrajectorySegment>.Empty, 10.26f, 10_260L, true, false, false, true, true, true,
            false, false, false, false, false, Vector2.Zero, combatRoutine: null);
        Assert.True(state.HasActiveSchedule);
        Assert.Equal(SprintSchedulePriority.UptimeOptimization, state.LastRequest!.Value.Priority);

        var dist5 = dist7 with { RequiredMoveDistanceYalms = 5.0f, TargetPoint = new Vector2(5.0f, 0f) };
        SprintReservationSystem.Update(
            ref state, in frame, in dist5, in meleeGoal, false, false, false,
            ReadOnlySpan<TrajectorySegment>.Empty, 10.29f, 10_290L, true, false, false, true, true, true,
            false, false, false, false, false, Vector2.Zero, combatRoutine: null);
        Assert.True(state.HasActiveSchedule);

        var dist4 = dist7 with { RequiredMoveDistanceYalms = 4.0f, TargetPoint = new Vector2(4.0f, 0f) };
        SprintReservationSystem.Update(
            ref state, in frame, in dist4, in meleeGoal, false, false, false,
            ReadOnlySpan<TrajectorySegment>.Empty, 10.32f, 10_320L, true, false, false, true, true, true,
            false, false, false, false, false, Vector2.Zero, combatRoutine: null);
        Assert.False(state.HasActiveSchedule);

        // 2. Unavoidable 微步（< 2.0y）绝不触发生存或预开疾跑。
        var microUnavoidable = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            WantSprint = true,
            UrgencyTier = GuideUrgencyTier.Unavoidable,
            MustInterruptCast = true,
            EarliestThreatSec = 10.2f,
            SlackToDeadlineSec = -0.2f,
            RequiredMoveDistanceYalms = 1.2f,
            TargetPoint = new Vector2(1.2f, 0f)
        };
        Assert.False(SprintReservationSystem.TryBuildSprintScheduleRequest(
            in frame, in microUnavoidable, in meleeGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: false, hasTimelineOrStrategySprintReserve: false, out _));
    }

    [Fact]
    public void CombatSchedulerTrueNorthGate_NeverBypassesCanReorderSafely_AndSupportsStep1EarlyWeave()
    {
        // 1. 复现 T995 01:50：即使处于紧急真北窗，只要 CanReorderSafely=true 也绝不可插队浪费真北。
        var reorderable = new MeleePositionalFeedback
        {
            Flags = MeleePositionalFeedbackFlags.IsAvailable | MeleePositionalFeedbackFlags.CanReorderSafely,
            EffectiveDesiredSide = JobActionPositional.Flank,
            RecommendedSide = JobActionPositional.Flank,
            TrueNorthDirective = TrueNorthDirectiveMode.None,
            TimeToReachRequiredMs = -1
        };
        Assert.False(CombatScheduler.ShouldAllowAfterRotationTrueNorth(
            in reorderable, normalAllowed: false, emergencyAllowed: true, gcdRemainingMs: 350L, out _, out _, out _));

        // 2. HoldMechanicsWillArrive：步行仍能在 GCD 落点前 150ms 内抵达时，紧急窗不得抢跑；步行确实失败才放行。
        var walkOk = new MeleePositionalFeedback
        {
            Flags = MeleePositionalFeedbackFlags.IsAvailable | MeleePositionalFeedbackFlags.IsActivelyMovingToPositional,
            EffectiveDesiredSide = JobActionPositional.Rear,
            TrueNorthDirective = TrueNorthDirectiveMode.HoldMechanicsWillArrive,
            TimeToReachRequiredMs = 200
        };
        Assert.False(CombatScheduler.ShouldAllowAfterRotationTrueNorth(
            in walkOk, normalAllowed: false, emergencyAllowed: true, gcdRemainingMs: 500L, out _, out _, out _));

        var walkFailed = walkOk with { TimeToReachRequiredMs = 420 };
        Assert.True(CombatScheduler.ShouldAllowAfterRotationTrueNorth(
            in walkFailed, normalAllowed: false, emergencyAllowed: true, gcdRemainingMs: 500L, out _, out var failedTrust, out var failedSide));
        Assert.False(failedTrust);
        Assert.Equal(JobActionPositional.Rear, failedSide);

        // 3. Step[0] 无身位但规划器对 Step[1] 下发 EarlyWeaveNow：常规窗放行并置位 trustPlannerDirective；紧急窗绝不为非身位 Step[0] 卡 GCD。
        var step1Early = new MeleePositionalFeedback
        {
            Flags = MeleePositionalFeedbackFlags.IsAvailable | MeleePositionalFeedbackFlags.TrueNorthActiveOrCommitted,
            EffectiveDesiredSide = JobActionPositional.None,
            HorizonRecommendedSide = JobActionPositional.None,
            TrueNorthDirective = TrueNorthDirectiveMode.EarlyWeaveNow
        };
        Assert.True(CombatScheduler.ShouldAllowAfterRotationTrueNorth(
            in step1Early, normalAllowed: true, emergencyAllowed: false, gcdRemainingMs: 1_500L, out var allowEarly, out var trustEarly, out var earlySide));
        Assert.True(allowEarly);
        Assert.True(trustEarly);
        Assert.Null(earlySide);
        Assert.False(CombatScheduler.ShouldAllowAfterRotationTrueNorth(
            in step1Early, normalAllowed: false, emergencyAllowed: true, gcdRemainingMs: 400L, out _, out _, out _));
    }

    [Fact]
    public void HostEarlyWeaveTrueNorth_EndToEndFromFeasibilityToSelectTrueNorth_WorksOnBlockedStep1AndWhileStandingInRear()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = WalkableDomain.FromArena(arena);

        // Step[0]=非身位（如 DRG 开膛枪 / VPR 钢牙），Step[1]=纯背面且爆发插槽拥挤（HasAlternate=false）。
        // 未来半场刀在 T+2.0s..3.2s 封锁整个背面和侧面（仅正面 Z >= +1.5 安全），玩家当前仍站在背面 (0, -4.2)！
        ReadOnlySpan<HazardPrimitive> future =
        [
            HazardPrimitive.CreateRect(new Vector2(0f, -6.75f), 0f, 8.25f, 15f, 8.25f, startSec: 12.0f, endSec: 13.2f, id: 701u)
        ];
        ReadOnlySpan<MeleePositionalStep> steps =
        [
            new MeleePositionalStep(300, JobActionPositional.None, 0),
            new MeleePositionalStep(
                2_450,
                JobActionPositional.Rear,
                50,
                flags: MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.BurstCritical | MeleePositionalStepFlags.WeaveCongested)
        ];
        var plan = MeleePositionalPlan.Create(BossId, 10_000, MeleePositionalPlanFlags.BurstWeaveCongested, steps);

        var feasibility = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            future,
            HardConstraintBuffer.Empty,
            bossPosXZ: Vector2.Zero,
            bossFacingRad: 0f,
            combinedHitboxYalms: 3.0f,
            meleeReachYalms: 3.0f,
            playerPosXZ: new Vector2(0f, -4.2f), // 当前正处于背面！
            moveSpeedYps: 6.0f,
            nowSec: 10.0f,
            safetyMarginYalms: 0.25f,
            snapshotCushionSec: 0.45f,
            bossIsOmnidirectional: false,
            in plan);

        Assert.Equal(JobActionPositional.None, feasibility.HorizonRecommendedSide);
        Assert.Equal(-1, feasibility.TimeToReachHorizonRequiredMs);

        var feedback = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            NowMs = 10_000L,
            GcdRemainingMs = 1_500,
            WeaveWindowMs = 950,
            EstimatedLatencyMs = 50,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Rear,
            SafeSectorsNowMask = feasibility.SafeSectorsNowMask,
            SafeSectorsAtNextPosMask = feasibility.SafeSectorsAtNextPosMask,
            TimeToReachRequiredMs = feasibility.TimeToReachRequiredMs,
            TimeToReachAlternateMs = feasibility.TimeToReachAlternateMs,
            MechanicsNextLockInMs = feasibility.NextLockInMs,
            MechanicsNextLockDurationMs = feasibility.NextLockDurationMs,
            MechanicsLockReason = feasibility.LockReason,
            MechanicsRecommendedSide = feasibility.RecommendedSide,
            HasHorizonFeedback = true,
            SafeSectorsAtHorizonMask = feasibility.SafeSectorsAtHorizonMask,
            MechanicsHorizonRecommendedSide = feasibility.HorizonRecommendedSide,
            StepSafeMask = feasibility.StepSafeMask,
            HorizonPositionalEtaMs = feasibility.HorizonPositionalEtaMs,
            TimeToReachHorizonRequiredMs = feasibility.TimeToReachHorizonRequiredMs,
            TimeToReachHorizonAlternateMs = feasibility.TimeToReachHorizonAlternateMs,
            Plan = plan,
            TimelineGuidance = TimelinePositionalGuidanceSnapshot.Empty
        });

        Assert.Equal(TrueNorthDirectiveMode.EarlyWeaveNow, feedback.TrueNorthDirective);
        Assert.True(feedback.TrueNorthActiveOrCommitted);
        Assert.Equal(JobActionPositional.None, feedback.EffectiveDesiredSide);
        Assert.Equal(JobActionPositional.None, feedback.HorizonRecommendedSide);

        Assert.True(CombatScheduler.ShouldAllowAfterRotationTrueNorth(
            in feedback, normalAllowed: true, emergencyAllowed: false, gcdRemainingMs: 1_500L,
            out var allowEarlyWeave, out var trustPlannerDirective, out var sideOverride));
        Assert.True(allowEarlyWeave);
        Assert.True(trustPlannerDirective);
        Assert.Null(sideOverride);

        var settings = new CombatRoutineSettings { AutoTrueNorth = true };
        var actions = new StubActionApi(tnCharges: 2u, tnNextChargeMs: 0f);
        var decision = new FrameworkActionDecision(settings, actions);

        // 1. 玩家当前在背面且 desiredPositional=0：宿主必须信任 EarlyWeaveNow 完整闭环交出真北！
        var standingInRearFrame = MakeSamFrame(
            10_000L,
            playerPos: new Vector3(0f, 0f, -4.2f),
            bossFacingRad: 0f,
            gcdRemainingMs: 1_500L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2);
        var choiceAtRear = decision.SelectTrueNorth(
            in standingInRearFrame,
            desiredPositional: JobActionPositional.None,
            hasSubmittedAction: null,
            emergencyWindow: false,
            allowEarlyWeave: allowEarlyWeave,
            trustPlannerDirective: trustPlannerDirective);
        Assert.NotNull(choiceAtRear);
        Assert.Equal(JobActionPositional.TrueNorthActionId, choiceAtRear.Value.ActionId);

        // 2. 玩家因躲机制暂时在 5.5y 趋近距离（hitbox=3.0 -> 中心距 8.5y <= 3.0 + 8.0）：仍允许提前穿插真北；超过 8.0y（如 9.5y）仍受距离保护拦截。
        var approachingFrame = MakeSamFrame(
            10_000L,
            playerPos: new Vector3(0f, 0f, 8.5f),
            bossFacingRad: 0f,
            gcdRemainingMs: 1_500L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2);
        Assert.NotNull(decision.SelectTrueNorth(
            in approachingFrame,
            desiredPositional: JobActionPositional.None,
            allowEarlyWeave: allowEarlyWeave,
            trustPlannerDirective: trustPlannerDirective));

        var tooFarFrame = MakeSamFrame(
            10_000L,
            playerPos: new Vector3(0f, 0f, 12.5f), // hitbox dist = 9.5y > 8.0y
            bossFacingRad: 0f,
            gcdRemainingMs: 1_500L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2);
        Assert.Null(decision.SelectTrueNorth(
            in tooFarFrame,
            desiredPositional: JobActionPositional.None,
            allowEarlyWeave: allowEarlyWeave,
            trustPlannerDirective: trustPlannerDirective));
    }

    [Fact]
    public void ResolveMeleePositionalPlan_ShiftsLeftOnGcdRollover_AndRebasesAgeWithoutStaleLag()
    {
        var planChannel = new MeleePositionalPlanChannel();
        ReadOnlySpan<MeleePositionalStep> steps =
        [
            new MeleePositionalStep(100, JobActionPositional.Rear, 50),
            new MeleePositionalStep(2_250, JobActionPositional.None, 0),
            new MeleePositionalStep(4_400, JobActionPositional.Flank, 50)
        ];
        planChannel.Publish(MeleePositionalPlan.Create(BossId, publishedAtMs: 10_000, MeleePositionalPlanFlags.None, steps));

        // 16ms 后新 GCD 周期已启动（GcdRemainingMs 跳升至 2134ms）：必须立刻左移一步消除 1 帧旧身位滞后。
        var rolledFrame = MakeSamFrame(10_016L, new Vector3(3.5f, 0f, -2.0f), bossFacingRad: 0f, gcdRemainingMs: 2_134L, remainingWeaveCapacity: 2);
        var resolvedRolled = CombatObjectiveBuilder.ResolveMeleePositionalPlan(in rolledFrame, BossId, planChannel, snapshotChannel: null, out _, out _);
        Assert.Equal((byte)2, resolvedRolled.Count);
        Assert.Equal(JobActionPositional.None, resolvedRolled.Primary.RequiredSide);
        Assert.Equal(JobActionPositional.Flank, resolvedRolled.GetStep(1).RequiredSide);
        Assert.True(resolvedRolled.Primary.EtaMs >= 2_134);

        // 未翻周期（30ms 后 GcdRemainingMs=70ms）：仅扣减 ageMs 校准剩余 ETA，不左移步骤。
        var sameCycleFrame = MakeSamFrame(10_030L, new Vector3(3.5f, 0f, -2.0f), bossFacingRad: 0f, gcdRemainingMs: 70L, remainingWeaveCapacity: 0);
        var resolvedSame = CombatObjectiveBuilder.ResolveMeleePositionalPlan(in sameCycleFrame, BossId, planChannel, snapshotChannel: null, out _, out _);
        Assert.Equal((byte)3, resolvedSame.Count);
        Assert.Equal(JobActionPositional.Rear, resolvedSame.Primary.RequiredSide);
        Assert.Equal(70, resolvedSame.Primary.EtaMs);
    }

    [Fact]
    public void BuiltInMechanicsSolver_PopulatesDashSafetyHints_SupportsBlinkAndWallBossClamping()
    {
        var config = CreateEnabledConfig();
        var planChannel = new MeleePositionalPlanChannel();
        var hintsChannel = new MechanicsWorldHintsChannel();
        var clock = new ZeroClock();

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var builder = new CombatObjectiveBuilder(config, host, positionalPlanChannel: planChannel);
        using var runtime = new TacticalPlannerRuntime(config, host, dispatcher, new MechanicsUnplannedHitTracker());
        var bridge = new TacticalActuationBridge(config, host, hintsChannel);
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);

        // 1. 忍者：Boss 中心 (0,0) 被 5y 圆形 AoE 覆盖，玩家在 (0, 8) -> WorldHints.IsDashSafe 必须直接为 false（避免雷兽爪误发后被 dash_blocked）。
        var ninPipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new PositionalTestGeometry()), hintsChannel);
        var ninFrame = MakeSamFrame(
            atMs: 10_000L,
            playerPos: new Vector3(0f, 0f, 8f),
            bossFacingRad: 0f,
            bossPos: Vector3.Zero,
            bossHitbox: 2.0f,
            jobId: JobId.Ninja,
            gcdDurationMs: 2_120L,
            gcdRemainingMs: 500L,
            extraEntity: MakeHazardCaster(8101UL, CenterCircle5yActionId, Vector3.Zero, castRemainingMs: 600L));
        var ninPerception = ninPipe.EnsurePerceivedForFrame(in ninFrame) with { Arena = arena, Domain = WalkableDomain.FromArena(arena) };
        Assert.True(ninPipe.BaseHazards.Length >= 1);
        var ninObj = builder.Build(in ninFrame, ninPipe, in ninPerception, false, false, true, default);
        var ninSolve = runtime.Solve(in ninFrame, ninPipe, in ninPerception, builder, in ninObj);
        bridge.Execute(in ninFrame, ninPipe, in ninPerception, builder, in ninObj, runtime, in ninSolve, controlMove: true, false, false);

        Assert.Equal(false, hintsChannel.LatestOutput.WorldHints.IsDashSafe);
        Assert.False(hintsChannel.IsDashSafe(in ninFrame, new Vector3(0f, 0f, 8f), new Vector3(0f, 0f, 2f), isBlink: false));

        // 2. 忍者缩地 Blink（isBlink: true）：穿越中心 AoE 落到安全点 (0, -10) 必须允许；若落点也在 AoE 内仍必须拒绝。
        Assert.False(hintsChannel.IsDashSafe(in ninFrame, new Vector3(0f, 0f, 8f), new Vector3(0f, 0f, -10f), isBlink: false));
        Assert.True(hintsChannel.IsDashSafe(in ninFrame, new Vector3(0f, 0f, 8f), new Vector3(0f, 0f, -10f), isBlink: true));
        Assert.False(hintsChannel.IsDashSafe(in ninFrame, new Vector3(0f, 0f, 8f), new Vector3(0f, 0f, 2f), isBlink: true));

        // 3. 钐镰客固定位移（地狱入境 +15y）面朝中心 AoE 必须报 IsFixedDashSafe == false；武士后跳（夜天 -10y）背后有 AoE 必须报 IsBackdashSafe == false。
        var rprPipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new PositionalTestGeometry()), hintsChannel);
        var rprFrame = MakeSamFrame(
            atMs: 10_050L,
            playerPos: new Vector3(0f, 0f, 8f),
            bossFacingRad: 0f,
            bossPos: Vector3.Zero,
            bossHitbox: 2.0f,
            jobId: JobId.Reaper,
            gcdDurationMs: 2_500L,
            playerFacingRad: MathF.PI, // 面朝 -Z（穿过中心 AoE）
            extraEntity: MakeHazardCaster(8102UL, CenterCircle5yActionId, Vector3.Zero, castRemainingMs: 600L));
        var rprPerception = rprPipe.EnsurePerceivedForFrame(in rprFrame) with { Arena = arena, Domain = WalkableDomain.FromArena(arena) };
        Assert.True(rprPipe.BaseHazards.Length >= 1);
        var rprObj = builder.Build(in rprFrame, rprPipe, in rprPerception, false, false, true, default);
        var rprSolve = runtime.Solve(in rprFrame, rprPipe, in rprPerception, builder, in rprObj);
        bridge.Execute(in rprFrame, rprPipe, in rprPerception, builder, in rprObj, runtime, in rprSolve, controlMove: true, false, false);
        Assert.Equal(false, hintsChannel.LatestOutput.WorldHints.IsFixedDashSafe);

        var samPipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new PositionalTestGeometry()), hintsChannel);
        // 玩家在 (0,4)，夜天远离 Boss 后跳 10y 落点在 (0,14)，在 (0,14) 放 3y 圆形 AoE -> IsBackdashSafe 必须为 false，但向 Boss 的 IsDashSafe 仍为 true。
        var samBackFrame = MakeSamFrame(
            atMs: 10_100L,
            playerPos: new Vector3(0f, 0f, 4f),
            bossFacingRad: 0f,
            bossPos: Vector3.Zero,
            bossHitbox: 2.0f,
            jobId: JobId.Samurai,
            gcdDurationMs: 2_150L,
            extraEntity: MakeHazardCaster(8103UL, Circle3yActionId, new Vector3(0f, 0f, 14f), castRemainingMs: 600L));
        var samBackPerception = samPipe.EnsurePerceivedForFrame(in samBackFrame) with { Arena = arena, Domain = WalkableDomain.FromArena(arena) };
        Assert.True(samPipe.BaseHazards.Length >= 1);
        var samBackObj = builder.Build(in samBackFrame, samPipe, in samBackPerception, false, false, true, default);
        var samBackSolve = runtime.Solve(in samBackFrame, samPipe, in samBackPerception, builder, in samBackObj);
        bridge.Execute(in samBackFrame, samPipe, in samBackPerception, builder, in samBackObj, runtime, in samBackSolve, controlMove: true, false, false);
        Assert.Equal(false, hintsChannel.LatestOutput.WorldHints.IsBackdashSafe);
        Assert.Equal(true, hintsChannel.LatestOutput.WorldHints.IsDashSafe);

        // 4. 挂墙 Boss（中心在场外 Z=-1.5，目标圈 5.0，玩家立于场内 Z=3.0 位于目标圈内）：无 AoE 时突进落点钳制至场边，IsDashSafe 必须为 true！
        var wallPipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new PositionalTestGeometry()), hintsChannel);
        var wallArena = ArenaBounds.CreateRect(new Vector2(0f, 10f), halfWidthYalms: 15f, halfLengthYalms: 10f);
        var wallFrame = MakeSamFrame(
            atMs: 10_200L,
            playerPos: new Vector3(0f, 0f, 3.0f),
            bossFacingRad: 0f,
            bossPos: new Vector3(0f, 0f, -1.5f),
            bossHitbox: 5.0f,
            jobId: JobId.Dragoon,
            gcdDurationMs: 2_500L);
        var wallPerception = wallPipe.EnsurePerceivedForFrame(in wallFrame) with { Arena = wallArena, Domain = WalkableDomain.FromArena(wallArena) };
        var wallObj = builder.Build(in wallFrame, wallPipe, in wallPerception, false, false, true, default);
        var wallSolve = runtime.Solve(in wallFrame, wallPipe, in wallPerception, builder, in wallObj);
        bridge.Execute(in wallFrame, wallPipe, in wallPerception, builder, in wallObj, runtime, in wallSolve, controlMove: true, false, false);
        Assert.Equal(true, hintsChannel.LatestOutput.WorldHints.IsDashSafe);
        var clampedDest = hintsChannel.ResolveTargetDashDestination(new Vector3(0f, 0f, 3.0f), new Vector3(0f, 0f, -1.5f), 5.0f);
        Assert.True(wallArena.ContainsPlayer(new Vector2(clampedDest.X, clampedDest.Z)),
            $"Wall boss target-dash destination should clamp inside walkable arena, got ({clampedDest.X:F2}, {clampedDest.Z:F2}).");
    }

    [Fact]
    public void MovementCancellingChannels_TenChiJinAndMeditate_PauseCalmSteerAndCombatApproach()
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
            new AutoHazardSensor(new PositionalTestGeometry()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            positionalPlanChannel: planChannel);

        planChannel.Publish(MeleePositionalPlan.FromSingleSide(
            BossId, JobActionPositional.Rear, etaMs: 1_500, missedPotency: 60, publishedAtMs: 10_000));

        // 1. 忍者天地人状态 1186 激活：即使身位未就位且处于攻击环外，严禁平静帧身位微调或战斗贴近走位打断天地人！
        var tcjFrame = MakeSamFrame(
            atMs: 10_000L,
            playerPos: new Vector3(3.5f, 0f, -2.0f),
            bossFacingRad: 0f,
            jobId: JobId.Ninja,
            gcdDurationMs: 2_120L,
            gcdRemainingMs: 1_500L,
            statuses: [new StatusSnapshot(PlayerId, SprintJobGuardrails.NinjaTenChiJinStatusId, PlayerId, 5_000L, 0)]);
        coord.OnCombatFrame(in tcjFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coord.LastChannelFreezeActive);
        Assert.False(coord.LastTakeoverActive);
        Assert.False(coord.LatestMicroRequest.IsActive);

        // 2. 天地人刚提交（7403 写入 ExecutionHistory 200ms 内，状态 1186 尚未回包）：同样冻结非紧急走位！
        var recentTcjHistory = new ExecutionHistory(new ExecutionHistoryEntry[]
        {
            new(
                1, new AttemptId(1, 1), null, new ActionCatalogKey("nin.ten-chi-jin"),
                SprintJobGuardrails.NinjaTenChiJinActionId, PlayerId, null, null,
                10_100L, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
        });
        var tcjPendingFrame = MakeSamFrame(
            atMs: 10_300L,
            playerPos: new Vector3(8.0f, 0f, 0f), // 超出近战环
            bossFacingRad: 0f,
            jobId: JobId.Ninja,
            gcdDurationMs: 2_120L,
            gcdRemainingMs: 1_200L,
            executionHistory: recentTcjHistory);
        coord.OnCombatFrame(in tcjPendingFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coord.LastChannelFreezeActive);
        Assert.False(coord.LastTakeoverActive);

        // 3. 武士默想状态 1231 激活：同样冻结非紧急平静身位与战斗贴近走位！
        var meditateFrame = MakeSamFrame(
            atMs: 10_500L,
            playerPos: new Vector3(3.5f, 0f, -2.0f),
            bossFacingRad: 0f,
            jobId: JobId.Samurai,
            gcdDurationMs: 2_150L,
            gcdRemainingMs: 1_500L,
            statuses: [new StatusSnapshot(PlayerId, SprintJobGuardrails.SamuraiMeditateStatusId, PlayerId, 12_000L, 0)]);
        coord.OnCombatFrame(in meditateFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coord.LastChannelFreezeActive);
        Assert.False(coord.LastTakeoverActive);

        // 4. 忍者天地人期间脚下刷出可躲避的真实危险区（非 Unavoidable，如 L0Analytic 且 slackSec > 0）：
        //    必须打破天地人躲避保命（AllowEmergencyBreak == true 且 MovementArbiter 允许移动）！
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var perceptionPipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new PositionalTestGeometry()), hintsChannel);
        var hazardBuilder = new CombatObjectiveBuilder(config, host, positionalPlanChannel: planChannel);
        using var hazardDispatcher = new MechanicsSolveDispatcher(config, clock);
        using var hazardRuntime = new TacticalPlannerRuntime(config, host, hazardDispatcher, new MechanicsUnplannedHitTracker());
        var hazardBridge = new TacticalActuationBridge(config, host, hintsChannel);

        var tcjDangerFrame = MakeSamFrame(
            atMs: 10_800L,
            playerPos: new Vector3(0f, 0f, 3.0f),
            bossFacingRad: 0f,
            jobId: JobId.Ninja,
            gcdDurationMs: 2_120L,
            gcdRemainingMs: 1_000L,
            statuses: [new StatusSnapshot(PlayerId, SprintJobGuardrails.NinjaTenChiJinStatusId, PlayerId, 5_000L, 0)],
            extraEntity: MakeHazardCaster(8201UL, Circle4yActionId, new Vector3(0f, 0f, 3.0f), castRemainingMs: 2_350L, castTotalMs: 3_000L));
        var tcjDangerPerception = perceptionPipe.EnsurePerceivedForFrame(in tcjDangerFrame) with { Arena = arena, Domain = WalkableDomain.FromArena(arena) };
        Assert.True(perceptionPipe.BaseHazards.Length >= 1);
        var tcjDangerObj = hazardBuilder.Build(in tcjDangerFrame, perceptionPipe, in tcjDangerPerception, false, false, true, default);
        var tcjDangerSolve = hazardRuntime.Solve(in tcjDangerFrame, perceptionPipe, in tcjDangerPerception, hazardBuilder, in tcjDangerObj);
        hazardBridge.Execute(in tcjDangerFrame, perceptionPipe, in tcjDangerPerception, hazardBuilder, in tcjDangerObj, hazardRuntime, in tcjDangerSolve, controlMove: true, false, false);

        Assert.True(tcjDangerObj.IsMovementCancellingChannelActive);
        Assert.NotEqual(SolveTier.Unavoidable, tcjDangerSolve.Result.Tier);
        Assert.Equal(CasterMovementRegime.PlannedInstant, tcjDangerSolve.Result.Regime);
        var tcjDangerMicro = hazardBridge.LatestMicroRequest;
        Assert.True(tcjDangerMicro.IsActive);
        Assert.True(tcjDangerMicro.HasActiveHazard);
        Assert.True(tcjDangerMicro.AllowEmergencyBreak);

        var simWorld = new SimulatedCombatWorld();
        var simMove = new MockMemApiMovement(simWorld);
        var simNav = new MockMemApiNavigation(simWorld);
        var arbiter = new MovementArbiter(simMove, simNav);
        var dodgeDecision = arbiter.Update(
            new Vector3(0f, 0f, 3.0f),
            in tcjDangerMicro,
            CombatPositioningRequest.None,
            MacroMovementRequest.None,
            nowSec: 10.8f,
            isCastingOutsideSlidecast: false,
            isChannelFreezeActive: true);
        Assert.True(dodgeDecision.LocalMovementActive, "Channeling Ninja must break Ten Chi Jin to dodge a real active hazard.");

        // 5. Freezing（持续移动防冻结）在读条或天地人引导期间同样必须允许移动（AllowEmergencyBreak == true）！
        var freezePipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new PositionalTestGeometry()), hintsChannel);
        using var freezeDispatcher = new MechanicsSolveDispatcher(config, clock);
        using var freezeRuntime = new TacticalPlannerRuntime(config, host, freezeDispatcher, new MechanicsUnplannedHitTracker());
        var freezeFrame = MakeSamFrame(
            atMs: 15_000L,
            playerPos: new Vector3(0f, 0f, 3.0f),
            bossFacingRad: 0f,
            jobId: JobId.Ninja,
            gcdDurationMs: 2_120L,
            gcdRemainingMs: 1_000L,
            statuses: [new StatusSnapshot(PlayerId, SprintJobGuardrails.NinjaTenChiJinStatusId, PlayerId, 5_000L, 0)]);
        var freezePerception = freezePipe.EnsurePerceivedForFrame(in freezeFrame) with { Arena = arena, Domain = WalkableDomain.FromArena(arena) };
        freezePipe.Sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.Freezing,
            OriginXZ = Vector2.Zero,
            StartSec = 15.0f,
            EndSec = 17.0f,
            TargetPartyMask = PartyBitMask.All8
        });
        var freezeObj = hazardBuilder.Build(in freezeFrame, freezePipe, in freezePerception, false, false, true, default);
        var freezeSolve = freezeRuntime.Solve(in freezeFrame, freezePipe, in freezePerception, hazardBuilder, in freezeObj);
        Assert.False(freezeSolve.Result.NeedsMove);
        hazardBridge.Execute(in freezeFrame, freezePipe, in freezePerception, hazardBuilder, in freezeObj, freezeRuntime, in freezeSolve, controlMove: true, false, false);
        var freezeMicro = hazardBridge.LatestMicroRequest;
        Assert.True(freezeMicro.IsActive);
        Assert.True(freezeMicro.AllowEmergencyBreak);
        var freezeDecision = arbiter.Update(
            new Vector3(0f, 0f, 3.0f),
            in freezeMicro,
            CombatPositioningRequest.None,
            MacroMovementRequest.None,
            nowSec: 15.0f,
            isCastingOutsideSlidecast: true,
            isChannelFreezeActive: true);
        Assert.True(freezeDecision.LocalMovementActive, "WorldSpecialMode.Freezing must move even while casting or channeling.");
    }

    [Fact]
    public void MeleeHardcast_IaijutsuAndCommunio_ProtectedInMovementArbiterAndDwellClampCoversTcj()
    {
        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation);

        // 1. 非紧急近战微步（IsTurretMode: false, PlannedInstant）：当同帧起读居合术/团契或处于天地人通道锁时，AllowEmergencyBreak 必须为 false 并立即停步！
        var calmOrNonEmergency = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            Regime = CasterMovementRegime.PlannedInstant,
            Tier = SolveTier.L0Analytic,
            NextWaypoint = new Vector2(4f, 0f),
            TargetPoint = new Vector2(4f, 0f)
        };
        var meleeNonEmergency = MicroMovementRequest.FromSolverResult(
            in calmOrNonEmergency, playerY: 0f, hasActiveHazard: false, isTurretMode: false);
        Assert.False(meleeNonEmergency.AllowEmergencyBreak);

        var blocked = arbiter.Update(
            Vector3.Zero, in meleeNonEmergency, MacroMovementRequest.None, nowSec: 1.0f, isCastingOutsideSlidecast: true);
        Assert.False(blocked.LocalMovementActive);
        Assert.False(movement.IsOverrideActive);

        // 2. 致命紧急逃生（EmergencyBreak / MustInterruptCast）：必须打断近战读条/引导保命！
        var lethal = calmOrNonEmergency with
        {
            Regime = CasterMovementRegime.EmergencyBreak,
            MustInterruptCast = true
        };
        var meleeEmergency = MicroMovementRequest.FromSolverResult(
            in lethal, playerY: 0f, hasActiveHazard: true, isTurretMode: false);
        Assert.True(meleeEmergency.AllowEmergencyBreak);

        var escaped = arbiter.Update(
            Vector3.Zero, in meleeEmergency, MacroMovementRequest.None, nowSec: 1.1f, isCastingOutsideSlidecast: true);
        Assert.True(escaped.LocalMovementActive);
        Assert.True(movement.IsOverrideActive);

        // 3. 排队硬读条过渡窗（hasPendingQueuedHardcast == true）：EffectiveCombatValue.IsCasting 必须为 true，防止 Solver 在起条前误移动！
        var config = CreateEnabledConfig();
        using var host = new EncounterHost(config, computeClock: new ZeroClock());
        var hintsChannel = new MechanicsWorldHintsChannel();
        var perceptionPipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new PositionalTestGeometry()), hintsChannel);
        var builder = new CombatObjectiveBuilder(config, host);
        var rprFrame = MakeSamFrame(
            atMs: 10_000L,
            playerPos: new Vector3(3.5f, 0f, -2.0f),
            bossFacingRad: 0f,
            jobId: JobId.Reaper,
            gcdDurationMs: 2_500L,
            gcdRemainingMs: 150L);
        var perception = MakePerception(in rprFrame, ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        perceptionPipe.Sink.BeginFrame(10.0f);
        builder.UpdateSchedulerRuntimeHints(10_000L, hasPendingQueuedHardcast: true, pendingCastTotalMs: 1_300L, pendingCastRemainingMs: 1_450L, hasRecentMobilityAction: false);
        var rprObj = builder.Build(in rprFrame, perceptionPipe, in perception, false, false, true, default);
        Assert.True(rprObj.EffectiveCombatValue.IsCasting);

        // 4. MechanicsSolverHintsAdapter 驻留时间收紧：3800ms 覆盖忍者 3200ms 天地人；-1 且无移动死线时压为 0ms，有显式移动死线（如 3.5s 踩塔）不覆写。
        var stayRes = new SolverResult { NeedsMove = false, PlanNeedsMove = false, TimeUntilMandatoryMoveSec = float.PositiveInfinity, Tier = SolveTier.L0Stay };
        var dwell3800 = MechanicsSolverHintsAdapter.Convert(in stayRes, MechanicsSolverHintsContext.Create(10_000L) with { ExpectedSafeDwellAtCurrentMs = 3_800 });
        Assert.Equal(3_800L, dwell3800.WorldHints.MaxCastTimeMs);

        var unsafeNoDeadline = MechanicsSolverHintsAdapter.Convert(in stayRes, MechanicsSolverHintsContext.Create(10_000L) with { ExpectedSafeDwellAtCurrentMs = -1 });
        Assert.Equal(0L, unsafeNoDeadline.WorldHints.MaxCastTimeMs);

        var futureTower = stayRes with { TimeUntilMandatoryMoveSec = 3.5f };
        var towerDwellNeg = MechanicsSolverHintsAdapter.Convert(in futureTower, MechanicsSolverHintsContext.Create(10_000L) with { ExpectedSafeDwellAtCurrentMs = -1 });
        Assert.Equal(3_500L, towerDwellNeg.WorldHints.MaxCastTimeMs);
    }

    [Fact]
    public void ResolveMeleePositionalPlan_HandlesFast1500msGcdsAndIgnores500msMudraMiniGcd()
    {
        var planChannel = new MeleePositionalPlanChannel();
        ReadOnlySpan<MeleePositionalStep> fastSteps =
        [
            new MeleePositionalStep(480, JobActionPositional.None, 0),
            new MeleePositionalStep(1_980, JobActionPositional.Rear, 60),
            new MeleePositionalStep(3_480, JobActionPositional.Flank, 60)
        ];
        planChannel.Publish(MeleePositionalPlan.Create(BossId, publishedAtMs: 10_000, MeleePositionalPlanFlags.None, fastSteps));

        // 1.5s 疾速 GCD（如忍者忍术 / 钐镰客夜游魂衣 / 蝰蛇祖灵降临）：120ms 后新 1500ms 周期启动（gcdRem=1380）-> 必须准确左移！
        var fastRolled = MakeSamFrame(
            atMs: 10_120L,
            playerPos: new Vector3(3.5f, 0f, -2.0f),
            bossFacingRad: 0f,
            jobId: JobId.Viper,
            gcdDurationMs: 1_500L,
            gcdRemainingMs: 1_380L);
        var resolvedFast = CombatObjectiveBuilder.ResolveMeleePositionalPlan(in fastRolled, BossId, planChannel, snapshotChannel: null, out _, out _);
        Assert.Equal((byte)2, resolvedFast.Count);
        Assert.Equal(JobActionPositional.Rear, resolvedFast.Primary.RequiredSide);

        // 0.5s 忍者结印小 GCD（GcdDurationMs=500, GcdRemainingMs=480）：绝不得误左移主连击身位计划！
        var mudraFrame = MakeSamFrame(
            atMs: 10_020L,
            playerPos: new Vector3(3.5f, 0f, -2.0f),
            bossFacingRad: 0f,
            jobId: JobId.Ninja,
            gcdDurationMs: 500L,
            gcdRemainingMs: 480L);
        var resolvedMudra = CombatObjectiveBuilder.ResolveMeleePositionalPlan(in mudraFrame, BossId, planChannel, snapshotChannel: null, out _, out _);
        Assert.Equal((byte)3, resolvedMudra.Count);
        Assert.Equal(JobActionPositional.None, resolvedMudra.Primary.RequiredSide);
    }

    private static Configuration CreateEnabledConfig()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.AutoApproachTargetInCombat = true;
        config.Mechanics.AutoSprintEnabled = true;
        config.CombatRoutine.AutoTrueNorth = true;
        return config;
    }

    private static EntitySnapshot MakeHazardCaster(
        ulong objectId,
        uint actionId,
        Vector3 centerPos,
        long castRemainingMs = 1_200L,
        long castTotalMs = 2_000L) =>
        new(
            objectId, 2001u, CombatEntityCategory.Hostile, centerPos, 1.0f, 0f,
            false, true, actionId, castRemainingMs, true, true, false, true, 100_000u, 100_000u, 0u, 0u, null)
        {
            CastTotalMs = castTotalMs
        };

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
        uint comboLastActionId = 0u,
        long gcdRemainingMs = 0L,
        int remainingWeaveCapacity = 0,
        byte trueNorthCharges = 2,
        long trueNorthNextChargeMs = 0L,
        EntitySnapshot? extraEntity = null,
        bool isBoss = true,
        JobId jobId = JobId.Samurai,
        long gcdDurationMs = 2_150L,
        float playerFacingRad = 0f,
        StatusSnapshot[]? statuses = null,
        ExecutionHistory? executionHistory = null)
    {
        var boss = new EntitySnapshot(
            BossId, 1002u, CombatEntityCategory.Hostile, bossPos ?? Vector3.Zero, bossHitbox, bossFacingRad,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = isBoss
        };
        var entities = extraEntity is { } extra ? new[] { boss, extra } : new[] { boss };
        var combo = comboLastActionId > 0u ? new ComboSnapshot(comboLastActionId, 15_000L) : (ComboSnapshot?)null;
        var tnState = new ActionStateSnapshot(
            new ActionCatalogKey("sam.true_north"),
            Availability.Available,
            JobActionPositional.TrueNorthActionId,
            JobActionPositional.TrueNorthActionId,
            IsUnlocked: true,
            IsUsable: trueNorthCharges > 0,
            CooldownDurationMs: JobActionPositional.TrueNorthRechargeMs,
            CooldownRemainingMs: trueNorthCharges == 0 ? trueNorthNextChargeMs : 0L,
            CurrentCharges: trueNorthCharges,
            MaximumCharges: JobActionPositional.TrueNorthMaxCharges,
            NextChargeRemainingMs: trueNorthNextChargeMs,
            CastTimeMs: 0L,
            AnimationLockMs: 600L,
            RecastGroup: null,
            RangeYalms: 0f,
            TargetCompatibility: ActionTargetCompatibility.Self,
            IsOffCooldown: trueNorthCharges > 0,
            IsResourceSufficient: true);
        var window = new ExecutionWindow(
            GcdCycle: 1,
            GcdDurationMs: gcdDurationMs,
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
            SecondHalfOpen: gcdRemainingMs <= gcdDurationMs / 2L,
            ClosedForCycle: false);

        return new CombatFrame
        {
            Header = new CombatFrameHeader(atMs, 1200u, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 1200u,
                DutyState = DutyState.InProgress,
                InCombat = true,
                CombatElapsedMs = Math.Max(0L, atMs - 10_000L),
                IsPvp = false
            },
            Player = new PlayerSnapshot(
                PlayerId, jobId, 100, playerPos, playerFacingRad, 100_000u, 100_000u, 10_000u, 10_000u,
                InCombat: true, IsDead: false)
            {
                Role = JobRole.MeleeDps,
                Combo = combo
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = entities,
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
            ExecutionHistory = executionHistory ?? default,
            ActionStates = new[] { tnState },
            ExecutionWindow = window
        };
    }
}
