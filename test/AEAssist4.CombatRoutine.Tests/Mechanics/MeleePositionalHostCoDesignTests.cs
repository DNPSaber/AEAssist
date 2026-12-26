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
            if (id == RearCleaveActionId)
            {
                // 覆盖 Boss 背面 (-Z) 的 6y 圆形危险区，保留左右翼与正面完全安全。
                info = new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0);
                return true;
            }
            info = default;
            return false;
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

        // 武士持有满 2 层真北，站在 Boss 左翼 (+X, -Z 交界侧 120°)，下一发月光（背面）距落点 1800ms。
        planChannel.Publish(MeleePositionalPlan.FromSingleSide(
            BossId,
            JobActionPositional.Rear,
            etaMs: 1_800,
            missedPotency: 50,
            publishedAtMs: 10_000));

        // Boss 面向 +Z (0 rad)，左翼约 (+3.5, -2.0) -> 相对面向约 +120° (侧面)，步行 ~1.6y 即可跨过 ±135° 进入 ±144.7° 背面安全角点。
        var startPos = new Vector3(3.5f, 0f, -2.0f);
        var frame1 = MakeSamFrame(
            atMs: 10_000L,
            playerPos: startPos,
            bossFacingRad: 0f,
            gcdRemainingMs: 1_800L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2);
        coord.OnCombatFrame(in frame1, isCombatPaused: false, isCombatStopped: false);

        // 1. 平静帧身位解锁：必须主动接管微步移动、收紧到达死区至 0.08y、不触发生存避险/停手、不消耗疾跑、暂缓真北！
        Assert.True(coord.LastTakeoverActive);
        Assert.True(coord.LatestMicroRequest.IsActive);
        Assert.False(coord.LatestMicroRequest.HasActiveHazard);
        Assert.Equal(0.08f, coord.LatestMicroRequest.ArrivalToleranceYalms);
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

        // 3. Slot[0] 为无身位填充 GCD（如阵风），但 Slot[1] 在 1.6×GCD 内需背面月光 -> 平静帧提前向背面预站位！
        ReadOnlySpan<MeleePositionalStep> prePosSteps =
        [
            new MeleePositionalStep(800, JobActionPositional.None, 0),
            new MeleePositionalStep(2_950, JobActionPositional.Rear, 50)
        ];
        planChannel.Publish(MeleePositionalPlan.Create(BossId, 11_000, MeleePositionalPlanFlags.None, prePosSteps));
        var fillerFrame = MakeSamFrame(
            atMs: 11_000L,
            playerPos: new Vector3(4.0f, 0f, 0f), // 侧面
            bossFacingRad: 0f,
            gcdRemainingMs: 800L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2);
        coord.OnCombatFrame(in fillerFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coord.LastTakeoverActive);
        Assert.True(hintsChannel.LatestOutput.WorldHints.MeleePositional.IsPrePositioningNextSlot);
        var preTargetXZ = new Vector2(coord.LatestMicroRequest.TargetPoint3D.X, coord.LatestMicroRequest.TargetPoint3D.Z);
        Assert.True(coord.LastCombatValueField.IsWithinSecondaryPositionalSector(preTargetXZ),
            $"Expected Slot[1] pre-position target ({preTargetXZ.X:F2}, {preTargetXZ.Y:F2}) inside Rear sector.");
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
            etaMs: 1_800,
            missedPotency: 50,
            publishedAtMs: 10_000));
        var corridorFrame = MakeSamFrame(
            atMs: 10_000L,
            playerPos: new Vector3(3.5f, 0f, -2.0f),
            bossFacingRad: 0f,
            gcdRemainingMs: 1_800L,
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
            gcdRemainingMs: 1_800L,
            remainingWeaveCapacity: 1,
            trueNorthCharges: 2,
            isBoss: true);

        coord.OnCombatFrame(in bossFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coord.LastTakeoverActive);
        Assert.True(hintsChannel.LatestOutput.WorldHints.MeleePositional.IsActivelyMovingToPositional);
        Assert.Equal(TrueNorthDirectiveMode.HoldMechanicsWillArrive, hintsChannel.LatestOutput.WorldHints.MeleePositional.TrueNorthDirective);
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
        bool isBoss = true)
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
                PlayerId, JobId.Samurai, 100, playerPos, 0f, 100_000u, 100_000u, 10_000u, 10_000u,
                InCombat: true, IsDead: false)
            {
                Role = JobRole.MeleeDps,
                Combo = combo
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = entities,
            ActionStates = new[] { tnState },
            ExecutionWindow = window
        };
    }
}
