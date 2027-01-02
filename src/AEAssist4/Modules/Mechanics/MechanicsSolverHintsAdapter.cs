using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Modules;

namespace AEAssist4.Mechanics;

/// <summary>Per-frame auxiliary context for converting <see cref="SolverResult"/> into <see cref="WorldHintsFrameOutput"/>.</summary>
public readonly struct MechanicsSolverHintsContext
{
    /// <summary>Initializes default hint context values.</summary>
    public MechanicsSolverHintsContext() { }

    /// <summary>Monotonic frame timestamp in milliseconds.</summary>
    public long SampledAtMs { get; init; }

    /// <summary>Whether movement control is currently guiding the player toward safety.</summary>
    public bool IsMovingToSafety { get; init; }

    /// <summary>Seconds until the next knockback impact (null if none imminent).</summary>
    public float? NextKnockbackInSec { get; init; }

    /// <summary>Knockback warning lead time in milliseconds.</summary>
    public long KnockbackLeadMs { get; init; }

    /// <summary>Seconds until the next raidwide impact (null if none imminent).</summary>
    public float? NextRaidwideInSec { get; init; }

    /// <summary>Raidwide warning lead time in milliseconds.</summary>
    public long RaidwideLeadMs { get; init; }

    /// <summary>Seconds until the next tank buster impact (null if none imminent).</summary>
    public float? NextTankBusterInSec { get; init; }

    /// <summary>Tank buster warning lead time in milliseconds.</summary>
    public long TankBusterLeadMs { get; init; }

    /// <summary>距离下次必然命中本地玩家的个人/分摊/点名伤害判定的剩余秒数（无提示时为 null）。</summary>
    public float? NextPersonalDamageInSec { get; init; }

    /// <summary>Bitmask of party slots requiring Esuna/cleanse.</summary>
    public byte ShouldCleanseMask { get; init; }

    /// <summary>Bitmask of party slots targeted by an imminent tank buster.</summary>
    public byte TankBusterPlayersMask { get; init; }

    /// <summary>距离定向格挡/反击护盾结束或判定的剩余秒数（无提示时为 null）。</summary>
    public float? NextDirectionalParryInSec { get; init; }

    /// <summary>距离下次坦克换仇提示的剩余秒数（无提示时为 null）。</summary>
    public float? NextTankSwapInSec { get; init; }

    /// <summary>距离下次打断提示的剩余秒数（无提示时为 null）。</summary>
    public float? NextInterruptInSec { get; init; }

    /// <summary>距离下次敌方驱散提示的剩余秒数（无提示时为 null）。</summary>
    public float? NextDispelInSec { get; init; }

    /// <summary>距离下次抬血检定提示的剩余秒数（无提示时为 null）。</summary>
    public float? NextHealCheckInSec { get; init; }

    /// <summary>距离下次通用减伤窗口提示的剩余秒数（无提示时为 null）。</summary>
    public float? NextMitigationInSec { get; init; }

    /// <summary>需要重点抬血/满血解死宣的小队成员槽位位掩码。</summary>
    public byte HealCheckPlayersMask { get; init; }

    /// <summary>定向格挡激活时玩家当前是否位于目标正面招架弧段内。</summary>
    public bool IsPlayerInDirectionalParryArc { get; init; }

    /// <summary>机制避险求解器与宿主防击退之间的协同规划模式。</summary>
    public AntiKnockbackPlanMode AntiKnockbackPlan { get; init; }

    /// <summary>机制规划器产出的防击退施放时间窗（默认值表示未激活，回退至宿主默认窗）。</summary>
    public AntiKnockbackWindow AntiKnockbackWindow { get; init; }

    /// <summary>求解器轨迹段所处的逻辑时刻（秒）；未设置时由 <see cref="SampledAtMs"/> 折算。</summary>
    public float? SolvedNowSec { get; init; }

    /// <summary>Optional override for current position safety.</summary>
    public bool? CurrentPositionSafeOverride { get; init; }

    /// <summary>Optional dash safety result.</summary>
    public bool? IsDashSafe { get; init; }

    /// <summary>Optional fixed-distance dash safety result.</summary>
    public bool? IsFixedDashSafe { get; init; }

    /// <summary>Optional backdash safety result.</summary>
    public bool? IsBackdashSafe { get; init; }

    /// <summary>Whether to suppress all actions (pyretic/freezing).</summary>
    public bool SuppressActions { get; init; }

    /// <summary>Whether to suppress actions that force facing the target (gaze).</summary>
    public bool SuppressTargetFacingActions { get; init; }

    /// <summary>本帧有效方向约束快照（多眼/反向/薄冰/强制移动/显式锁向/格挡/全局禁向）；无来源时为 null。</summary>
    public FacingConstraintSnapshot? FacingGate { get; init; }

    /// <summary>Imminent special mode (pyretic, no-movement, freezing).</summary>
    public WorldSpecialMode ImminentSpecialMode { get; init; }

    /// <summary>Whether forbidden facing directions (gaze) are active.</summary>
    public bool ForbiddenDirectionsActive { get; init; }

    /// <summary>Whether an encounter module or declarative engine is active.</summary>
    public bool HasActiveModule { get; init; }

    /// <summary>Whether turret cast-gated regime logic is active.</summary>
    public bool IsTurretMode { get; init; }

    /// <summary>Effective player move speed in yalms/s for duration estimation.</summary>
    public float EffectiveMoveSpeedYalmsPerSec { get; init; }

    /// <summary>Recommended Aetherial Manipulation ally ObjectId (0 if none).</summary>
    public ulong RecommendedTeleportAllyObjectId { get; init; }

    /// <summary>Net distance saved by teleporting relative to walking.</summary>
    public float TeleportGainYalms { get; init; }

    /// <summary>Whether the recommended teleport target landing is safe.</summary>
    public bool IsTeleportLandingSafe { get; init; }

    internal bool IsAutoStackApproach { get; init; }

    /// <summary>Whether an active player station anchor center is known.</summary>
    public bool HasActiveStationAnchor { get; init; }

    /// <summary>Active player station anchor center (X, Z).</summary>
    public Vector2 ActiveStationCenterXZ { get; init; }

    /// <summary>Effective station anchor solve radius (yalms).</summary>
    public float ActiveStationRadiusYalms { get; init; }

    /// <summary>Whether the station anchor center is currently safe.</summary>
    public bool IsStationAnchorCenterSafe { get; init; }

    /// <summary>Whether returning to the station anchor center is safe.</summary>
    public bool IsStationReturnPathSafe { get; init; }

    /// <summary>Continuous milliseconds spent displaced outside the station anchor disk.</summary>
    public int StationDisplacedDurationMs { get; init; }

    /// <summary>当前脚下站位未来安全停留时长（毫秒；0 表示未计算，-1 表示当前已不安全）。</summary>
    public int ExpectedSafeDwellAtCurrentMs { get; init; }

    internal bool IsCurrentDwellLimitedByUnknownFloor { get; init; }

    /// <summary>目标点（活跃黑魔纹圆心或求解目标点）未来安全停留时长（毫秒；0 表示未计算，-1 表示当前已不安全）。</summary>
    public int ExpectedSafeDwellAtTargetMs { get; init; }

    /// <summary>Whether an external stochastic guidance prior (e.g. timeline channel) is supplied.</summary>
    public bool HasStochasticPrior { get; init; }

    /// <summary>External prior probability of mandatory movement in the upcoming window.</summary>
    public float StochasticMoveProb { get; init; }

    /// <summary>External prior P95 forced displacement distance (yalms).</summary>
    public float StochasticMoveDistanceP95Yalms { get; init; }

    /// <summary>External prior CVaR-20% instant GCD demand.</summary>
    public float StochasticMoveDemandCvarGcds { get; init; }

    /// <summary>External prior 20s station anchor dwell probability.</summary>
    public float StochasticStationDwellProb { get; init; }

    /// <summary>External prior mean instant GCD demand.</summary>
    public float ExpectedInstantDemandMeanGcds { get; init; }

    /// <summary>
    /// External prior 共同可证视界（毫秒；0 表示未知/未声明，不得当作零覆盖或无限覆盖）。
    /// 与求解器分支视界同时存在时按共同覆盖取较早者；任一方未知则合并结果为 0。
    /// </summary>
    public int StochasticWindowHorizonMs { get; init; }

    /// <summary>Milliseconds until the next untargetable/downtime window (-1 if unknown/none).</summary>
    public int NextUntargetableInMs { get; init; } = -1;

    /// <summary>Estimated duration of the next untargetable/downtime window in milliseconds.</summary>
    public int NextUntargetableDurationMs { get; init; }

    /// <summary>Forward horizon covered by <see cref="MovementPlanIntent"/> in milliseconds.</summary>
    public int MovementPlanHorizonMs { get; init; } = 15_000;

    /// <summary>Current and lookahead targetability flags for <see cref="MovementPlanIntent"/>.</summary>
    public TargetabilityFlags TargetabilityFlags { get; init; }

    /// <summary>Whether movement is driven solely by add range rather than a lethal mechanic.</summary>
    public bool IsMoveToAddOnly { get; init; }

    /// <summary>本帧近战身位可行性与全局真北规划器输出的统一反馈（默认 IsAvailable=false 安全降级）。</summary>
    public MeleePositionalFeedback MeleePositional { get; init; }

    /// <summary>Creates a context with default lead windows.</summary>
    public static MechanicsSolverHintsContext Create(long sampledAtMs, bool isMovingToSafety = false) => new()
    {
        SampledAtMs = sampledAtMs,
        IsMovingToSafety = isMovingToSafety,
        KnockbackLeadMs = 3_000,
        RaidwideLeadMs = 5_000,
        TankBusterLeadMs = 5_000,
        HasActiveModule = true,
        NextUntargetableInMs = -1,
        MovementPlanHorizonMs = 15_000
    };
}

/// <summary>
/// Pure zero-allocation adapter converting <see cref="SolverResult"/> and combat hint metadata into
/// <see cref="WorldHintsFrameOutput"/> (including raidwide, tank buster, cleanse, and tank-buster masks).
/// </summary>
public static class MechanicsSolverHintsAdapter
{
    private const float MaxDerivedCastHorizonSec = 60f;
    private const float ImmediateMoveHoldThresholdSec = 0.05f;
    private const long DefaultAntiKnockbackFallbackWindowMs = 1_500;

    /// <summary>Converts solver output and context into an exclusive <see cref="WorldHintsFrameOutput"/>.</summary>
    public static WorldHintsFrameOutput Convert(in SolverResult result, in MechanicsSolverHintsContext context)
        => Convert(in result, in context, ReadOnlySpan<TrajectorySegment>.Empty);

    /// <summary>将求解器结果、辅助上下文与多段轨迹一并转换为独占的 <see cref="WorldHintsFrameOutput"/>（零堆分配）。</summary>
    public static WorldHintsFrameOutput Convert(
        in SolverResult result,
        in MechanicsSolverHintsContext context,
        ReadOnlySpan<TrajectorySegment> trajectorySegments)
    {
        var knockbackLeadMs = context.KnockbackLeadMs > 0 ? context.KnockbackLeadMs : 3_000L;
        if (context.AntiKnockbackWindow.IsActive && context.AntiKnockbackWindow.MaxLeadMs > knockbackLeadMs)
            knockbackLeadMs = context.AntiKnockbackWindow.MaxLeadMs;
        var raidwideLeadMs = context.RaidwideLeadMs > 0 ? context.RaidwideLeadMs : 5_000L;
        var tankBusterLeadMs = context.TankBusterLeadMs > 0 ? context.TankBusterLeadMs : 5_000L;

        long? maxCastTimeMs;
        if (result.MustInterruptCast)
        {
            maxCastTimeMs = 0L;
        }
        else if (float.IsFinite(result.TimeUntilMandatoryMoveSec) && result.TimeUntilMandatoryMoveSec <= MaxDerivedCastHorizonSec)
        {
            maxCastTimeMs = result.TimeUntilMandatoryMoveSec <= 0f
                ? 0L
                : (long)MathF.Floor(result.TimeUntilMandatoryMoveSec * 1000f);
        }
        else
        {
            maxCastTimeMs = null;
        }

        // 若脚下站位已不安全且无显式移动死线，或将在 4.0s 内被当前/前瞻危险覆盖（例如 L0Stay 尚无需移动但短时后必移），
        // 收紧 MaxCastTimeMs 以防近战短读条（居合术/奥义斩浪/团契 1.3s）与忍者天地人（3.2s 定身）刚起手即被强制打断。
        var terrainOnlyCastLimit = false;
        if (!result.MustInterruptCast)
        {
            if (context.ExpectedSafeDwellAtCurrentMs < 0 && !maxCastTimeMs.HasValue)
            {
                maxCastTimeMs = 0L;
                terrainOnlyCastLimit = context.IsCurrentDwellLimitedByUnknownFloor
                    && !result.NeedsMove && !result.PlanNeedsMove && !context.IsMovingToSafety
                    && float.IsPositiveInfinity(result.TimeUntilMandatoryMoveSec)
                    && float.IsPositiveInfinity(result.EarliestThreatSec);
            }
            else if (context.ExpectedSafeDwellAtCurrentMs is > 0 and <= 4_000)
                maxCastTimeMs = MinNullable(maxCastTimeMs, context.ExpectedSafeDwellAtCurrentMs);
        }

        var freezingMode = context.ImminentSpecialMode == WorldSpecialMode.Freezing;
        var forceCancelCast = result.MustInterruptCast;
        var immediateMoveRequired = result.NeedsMove
            && float.IsFinite(result.TimeUntilMandatoryMoveSec)
            && result.TimeUntilMandatoryMoveSec <= ImmediateMoveHoldThresholdSec;
        var subDeadbandStationary = !context.IsMovingToSafety
            && !result.MovePermittedNow
            && result.RequiredMoveDistanceYalms <= 0.35f;
        var holdCasts = freezingMode
            || (context.IsTurretMode
                ? ((result.Regime == CasterMovementRegime.PlannedInstant && !subDeadbandStationary)
                    || result.Regime == CasterMovementRegime.EmergencyBreak
                    || forceCancelCast)
                : (context.IsMovingToSafety || forceCancelCast || immediateMoveRequired));

        if (freezingMode)
        {
            // 冻结/保持移动仅阻止硬读条与定身引导，绝不触发全面停手（SuppressActions）。
            maxCastTimeMs = 0L;
            terrainOnlyCastLimit = false;
        }

        // 同源当前运动约束：纯驻留、安全停留、逃生与旧保守上限统一由 MotionConstraintBudget 计算；
        // 求解器净 slack 已是扣除行程/必等/退出余量的结果，直接作为净余量输入，绝不重复扣除；
        // 若由静态 SafeDwellHereMs 主导（无净截止或比净截止更紧），则扣除估算撤离行程耗时。
        var netDeadlineMs = ResolveMotionConstraintDeadlineMs(in result, in context);
        var adjustedSafeDwellMs = AdjustSafeDwellForEvacuationTravel(context.ExpectedSafeDwellAtCurrentMs, in result, in context, netDeadlineMs);
        if (!result.MustInterruptCast)
        {
            if (adjustedSafeDwellMs < 0 && context.ExpectedSafeDwellAtCurrentMs > 0)
                maxCastTimeMs = 0L;
            else if (adjustedSafeDwellMs is > 0 and <= 4_000)
                maxCastTimeMs = MinNullable(maxCastTimeMs, adjustedSafeDwellMs);
        }

        var constraintContext = new MotionConstraintContext
        {
            SampledAtMs = context.SampledAtMs,
            DeadlineAtMs = netDeadlineMs,
            DeadlineIsNetSlack = netDeadlineMs.HasValue,
            SafeDwellHereMs = adjustedSafeDwellMs,
            TriggeredEscape = result.MustInterruptCast || result.Regime == CasterMovementRegime.EmergencyBreak,
            NoSolution = result.Tier == SolveTier.Unavoidable,
            Unreachable = result.Tier == SolveTier.Unavoidable,
            IsIndefiniteSoftPreference = !float.IsFinite(result.TimeUntilMandatoryMoveSec),
            ActionLocked = context.SuppressActions,
            HoldCasts = holdCasts,
            LegacyMaxCastTimeMs = maxCastTimeMs
        };
        var motionConstraints = MotionConstraintBudget.Compute(in constraintContext);
        var maxStationaryMs = motionConstraints.MaxStationaryMs;

        long? knockbackAtMs = null;
        if (context.AntiKnockbackPlan != AntiKnockbackPlanMode.PlanBIntentionalPosition)
        {
            knockbackAtMs = ComputeImpactAtMs(context.SampledAtMs, context.NextKnockbackInSec, knockbackLeadMs, forceInclude: result.WantAntiKnockback);
            if (knockbackAtMs is null && result.WantAntiKnockback)
                knockbackAtMs = context.SampledAtMs + Math.Min(knockbackLeadMs, DefaultAntiKnockbackFallbackWindowMs);
        }

        var raidwideAtMs = ComputeImpactAtMs(context.SampledAtMs, context.NextRaidwideInSec, raidwideLeadMs, forceInclude: false);
        var mitigationAtMs = ComputeImpactAtMs(context.SampledAtMs, context.NextMitigationInSec, raidwideLeadMs, forceInclude: false);
        raidwideAtMs = MinNullable(raidwideAtMs, mitigationAtMs);
        var tankBusterAtMs = ComputeImpactAtMs(context.SampledAtMs, context.NextTankBusterInSec, tankBusterLeadMs, forceInclude: false);

        var nextDirectionalParryInMs = ToRelativeMs(context.NextDirectionalParryInSec);
        var nextTankSwapInMs = ToRelativeMs(context.NextTankSwapInSec);
        var nextInterruptInMs = ToRelativeMs(context.NextInterruptInSec);
        var nextDispelInMs = ToRelativeMs(context.NextDispelInSec);
        var nextHealCheckInMs = ToRelativeMs(context.NextHealCheckInSec);
        var nextMitigationInMs = ToRelativeMs(context.NextMitigationInSec);
        var nextRaidwideInMs = ToRelativeMs(context.NextRaidwideInSec);
        var nextTankBusterInMs = ToRelativeMs(context.NextTankBusterInSec);
        var nextPersonalDamageInMs = ToRelativeMs(context.NextPersonalDamageInSec);
        var directionalParryActive = nextDirectionalParryInMs is >= 0;

        var isPositionSafe = context.CurrentPositionSafeOverride
            ?? ((context.IsMoveToAddOnly || !result.NeedsMove) && result.Tier != SolveTier.Unavoidable);
        var noMoveMode = context.ImminentSpecialMode == WorldSpecialMode.NoMovement;
        var suppressActions = context.SuppressActions
            || context.ImminentSpecialMode == WorldSpecialMode.Pyretic;
        var suppressTargetFacingActions = context.SuppressTargetFacingActions
            || (directionalParryActive && context.IsPlayerInDirectionalParryArc);

        var speed = context.EffectiveMoveSpeedYalmsPerSec > 0.1f ? context.EffectiveMoveSpeedYalmsPerSec : 6.0f;
        var mandatoryMoveMs = float.IsFinite(result.TimeUntilMandatoryMoveSec) && result.TimeUntilMandatoryMoveSec >= 0f
            ? (int)Math.Min(int.MaxValue, MathF.Floor(result.TimeUntilMandatoryMoveSec * 1000f))
            : -1;
        var moveDurationMs = result.RequiredMoveDistanceYalms > 0f
            ? (int)Math.Min(int.MaxValue, MathF.Ceiling((result.RequiredMoveDistanceYalms / speed) * 1000f))
            : 0;
        var mobilityFlags = CasterMobilityFlags.IsAvailable;
        if (context.HasActiveStationAnchor)
        {
            mobilityFlags |= CasterMobilityFlags.HasActiveStationAnchor;
            if (result.StayedInStationAnchor)
                mobilityFlags |= CasterMobilityFlags.CanStayInStationAnchor;
            if (context.IsStationAnchorCenterSafe)
                mobilityFlags |= CasterMobilityFlags.IsStationAnchorCenterSafe;
            if (context.IsStationReturnPathSafe)
                mobilityFlags |= CasterMobilityFlags.IsStationReturnPathSafe;
        }
        if (context.RecommendedTeleportAllyObjectId != 0UL && context.IsTeleportLandingSafe)
            mobilityFlags |= CasterMobilityFlags.IsTeleportLandingSafe;

        var hasStochastic = result.HasStochasticPrior || context.HasStochasticPrior;
        var stochMoveProb = 0f;
        var stochDistP95 = 0f;
        var stochCvarGcds = 0f;
        var stochDwellProb = 0f;
        var stochMeanGcds = 0f;
        var stochHorizonMs = 0;
        if (hasStochastic)
        {
            mobilityFlags |= CasterMobilityFlags.HasStochasticPrior;
            if (result.HasStochasticPrior && context.HasStochasticPrior)
            {
                // Merge live S2 branch prior with soft guidance conservatively (worst-case risk envelope).
                stochMoveProb = MathF.Max(result.StochasticMoveProb, context.StochasticMoveProb);
                stochDistP95 = MathF.Max(result.StochasticMoveDistanceP95Yalms, context.StochasticMoveDistanceP95Yalms);
                stochCvarGcds = MathF.Max(result.StochasticMoveDemandCvarGcds, context.StochasticMoveDemandCvarGcds);
                stochDwellProb = MathF.Min(result.StochasticStationDwellProb, context.StochasticStationDwellProb);
                stochMeanGcds = MathF.Max(result.ExpectedInstantDemandMeanGcds, context.ExpectedInstantDemandMeanGcds);
                // 共同覆盖取交集：只有双方都声明了真实窗口才取较早者；任一方未知（0/负）则结果未知。
                stochHorizonMs = result.StochasticWindowHorizonMs > 0 && context.StochasticWindowHorizonMs > 0
                    ? Math.Min(result.StochasticWindowHorizonMs, context.StochasticWindowHorizonMs)
                    : 0;
            }
            else if (result.HasStochasticPrior)
            {
                stochMoveProb = result.StochasticMoveProb;
                stochDistP95 = result.StochasticMoveDistanceP95Yalms;
                stochCvarGcds = result.StochasticMoveDemandCvarGcds;
                stochDwellProb = result.StochasticStationDwellProb;
                stochMeanGcds = result.ExpectedInstantDemandMeanGcds;
                stochHorizonMs = result.StochasticWindowHorizonMs > 0 ? result.StochasticWindowHorizonMs : 0;
            }
            else
            {
                stochMoveProb = context.StochasticMoveProb;
                stochDistP95 = context.StochasticMoveDistanceP95Yalms;
                stochCvarGcds = context.StochasticMoveDemandCvarGcds;
                stochDwellProb = context.StochasticStationDwellProb;
                stochMeanGcds = context.ExpectedInstantDemandMeanGcds;
                stochHorizonMs = context.StochasticWindowHorizonMs > 0 ? context.StochasticWindowHorizonMs : 0;
            }
        }

        if (context.IsMoveToAddOnly)
            mobilityFlags |= CasterMobilityFlags.IsMoveToAddOnly;

        var casterMobility = new CasterMobilityHints
        {
            RecommendedTeleportAllyObjectId = context.RecommendedTeleportAllyObjectId,
            ActiveStationCenterX = context.HasActiveStationAnchor ? context.ActiveStationCenterXZ.X : 0f,
            ActiveStationCenterZ = context.HasActiveStationAnchor ? context.ActiveStationCenterXZ.Y : 0f,
            ActiveStationRadiusYalms = context.HasActiveStationAnchor
                ? (context.ActiveStationRadiusYalms > 0f ? context.ActiveStationRadiusYalms : 2.85f)
                : 0f,
            PreferredSlidecastDirX = result.PreferredSlidecastDir.X,
            PreferredSlidecastDirZ = result.PreferredSlidecastDir.Y,
            RequiredMoveDistanceYalms = result.RequiredMoveDistanceYalms,
            TeleportGainYalms = context.TeleportGainYalms,
            StochasticMoveProb = stochMoveProb,
            StochasticMoveDemandCvarGcds = stochCvarGcds,
            StochasticStationDwellProb = stochDwellProb,
            ExpectedInstantDemandMeanGcds = stochMeanGcds,
            StochasticMoveDistanceP95Yalms = stochDistP95,
            StochasticWindowHorizonMs = stochHorizonMs,
            TimeUntilMandatoryMoveMs = mandatoryMoveMs,
            RequiredMoveDurationMs = moveDurationMs,
            ExpectedSafeDwellAtCurrentMs = context.ExpectedSafeDwellAtCurrentMs,
            ExpectedSafeDwellAtTargetMs = context.ExpectedSafeDwellAtTargetMs,
            UpcomingMoveDeadlineMs = mandatoryMoveMs,
            StationDisplacedDurationMs = context.HasActiveStationAnchor ? Math.Max(0, context.StationDisplacedDurationMs) : 0,
            Regime = result.Regime,
            Flags = mobilityFlags,
            SlidecastStepsPlanned = result.SlidecastStepsPlanned
        };

        var movementPlan = BuildMovementPlan(
            in result,
            in context,
            trajectorySegments,
            speed,
            mandatoryMoveMs,
            moveDurationMs,
            hasStochastic,
            stochMoveProb,
            out var movementDirections);

        var worldHints = new WorldHints
        {
            IsAvailable = true,
            MaxCastTimeMs = maxCastTimeMs,
            MaxStationaryMs = maxStationaryMs,
            NextDowntimeInMs = context.NextUntargetableInMs >= 0 ? context.NextUntargetableInMs : null,
            NextDowntimeEndInMs = context.NextUntargetableInMs >= 0 && context.NextUntargetableDurationMs > 0
                ? (long)context.NextUntargetableInMs + context.NextUntargetableDurationMs
                : null,
            NextDirectionalParryInMs = nextDirectionalParryInMs,
            NextTankSwapInMs = nextTankSwapInMs,
            NextInterruptInMs = nextInterruptInMs,
            NextDispelInMs = nextDispelInMs,
            NextHealCheckInMs = nextHealCheckInMs,
            NextMitigationInMs = nextMitigationInMs,
            NextRaidwideInMs = nextRaidwideInMs,
            NextTankBusterInMs = nextTankBusterInMs,
            NextPersonalDamageInMs = nextPersonalDamageInMs,
            HealCheckPlayersMask = context.HealCheckPlayersMask,
            ImminentSpecialMode = context.ImminentSpecialMode,
            ForbiddenDirectionsActive = context.ForbiddenDirectionsActive,
            ShouldCleansePlayers = context.ShouldCleanseMask != 0,
            IsPositionSafe = isPositionSafe,
            IsDashSafe = noMoveMode ? false : context.IsDashSafe,
            IsFixedDashSafe = noMoveMode ? false : context.IsFixedDashSafe,
            IsBackdashSafe = noMoveMode ? false : context.IsBackdashSafe,
            CasterMobility = casterMobility,
            MeleePositional = context.MeleePositional,
            MovementPlan = movementPlan,
            MovementDirections = movementDirections,
            AntiKnockbackPlan = context.AntiKnockbackPlan,
            AntiKnockbackWindow = context.AntiKnockbackWindow
        };

        return new WorldHintsFrameOutput(
            WorldHints: worldHints,
            HoldCasts: holdCasts,
            ForceCancelCast: forceCancelCast,
            SuppressActions: suppressActions,
            SuppressTargetFacingActions: suppressTargetFacingActions,
            MaxCastTimeMs: maxCastTimeMs,
            RaidwideAtMs: raidwideAtMs,
            TankBusterAtMs: tankBusterAtMs,
            KnockbackAtMs: knockbackAtMs,
            ShouldCleanseMask: context.ShouldCleanseMask,
            TankBusterPlayersMask: context.TankBusterPlayersMask,
            HasActiveModule: context.HasActiveModule,
            IsExclusive: true,
            FacingGate: context.FacingGate)
        {
            IsTerrainOnlyCastLimit = terrainOnlyCastLimit
        };
    }

    private static MovementPlanIntent BuildMovementPlan(
        in SolverResult result,
        in MechanicsSolverHintsContext context,
        ReadOnlySpan<TrajectorySegment> trajectorySegments,
        float speed,
        int mandatoryMoveMs,
        int moveDurationMs,
        bool hasStochastic,
        float stochMoveProb,
        out MovementSegmentDirections directions)
    {
        const float MinWaveDistanceYalms = 0.05f;
        const float WaveSplitWaitSec = 0.75f;

        var horizonMs = context.MovementPlanHorizonMs > 0 ? context.MovementPlanHorizonMs : 15_000;
        var nextUntargInMs = context.NextUntargetableInMs >= 0 ? context.NextUntargetableInMs : -1;
        var nextUntargDurMs = Math.Max(0, context.NextUntargetableDurationMs);

        var targetFlags = context.TargetabilityFlags;
        if (nextUntargInMs >= 0 && nextUntargInMs <= horizonMs)
            targetFlags |= TargetabilityFlags.UntargetableSoon;

        var intentFlags = MovementIntentFlags.IsAvailable;
        if (hasStochastic)
            intentFlags |= MovementIntentFlags.HasStochasticBranches;
        if (context.IsAutoStackApproach)
            intentFlags |= MovementIntentFlags.IsAutoStackApproach;

        Span<MovementSegment> segments = stackalloc MovementSegment[MovementPlanIntent.MaxSegments];
        Span<float> dirRadians = stackalloc float[MovementPlanIntent.MaxSegments];
        byte dirValidMask = 0;
        var segCount = 0;

        var nowSec = context.SolvedNowSec is { } explicitNow && float.IsFinite(explicitNow)
            ? explicitNow
            : context.SampledAtMs / 1000f;

        if (!trajectorySegments.IsEmpty)
        {
            var prevEndSec = nowSec;
            WaveAccumulator wave = default;

            for (var i = 0; i < trajectorySegments.Length && segCount < MovementPlanIntent.MaxSegments; i++)
            {
                ref readonly var ts = ref trajectorySegments[i];
                var isFuture = (ts.Flags & TrajectorySegmentFlags.IsFutureLookahead) != 0 || ts.StageIndex > 0;
                var segEndSec = MathF.Max(
                    float.IsFinite(ts.ArriveAtSec) ? ts.ArriveAtSec : prevEndSec,
                    float.IsFinite(ts.DepartAtSec) ? ts.DepartAtSec : prevEndSec);

                if (ts.MoveMode is TrajectoryMoveMode.Wait or TrajectoryMoveMode.Stop)
                {
                    var waitStart = float.IsFinite(ts.ArriveAtSec) ? MathF.Max(prevEndSec, ts.ArriveAtSec) : prevEndSec;
                    var waitDur = MathF.Max(0f, segEndSec - waitStart);
                    if (wave.Active && waitDur >= WaveSplitWaitSec)
                    {
                        FlushWave(
                            ref wave,
                            in result,
                            in context,
                            nowSec,
                            speed,
                            horizonMs,
                            mandatoryMoveMs,
                            nextUntargInMs,
                            nextUntargDurMs,
                            hasStochastic,
                            stochMoveProb,
                            segments,
                            dirRadians,
                            ref dirValidMask,
                            ref segCount);
                    }
                    prevEndSec = MathF.Max(prevEndSec, segEndSec);
                    continue;
                }

                var segDist = Vector2.Distance(ts.StartXZ, ts.EndXZ);
                if (segDist < MinWaveDistanceYalms && !ts.IsTransitionAction)
                {
                    prevEndSec = MathF.Max(prevEndSec, segEndSec);
                    continue;
                }

                var segContinuous = ts.MoveMode is TrajectoryMoveMode.Knockback or TrajectoryMoveMode.ForcedMarch
                    || ts.RequiresSprint;
                if (wave.Active && (ts.StageIndex != wave.Stage || isFuture != wave.IsFuture || ts.MoveMode == TrajectoryMoveMode.Knockback))
                {
                    FlushWave(
                        ref wave,
                        in result,
                        in context,
                        nowSec,
                        speed,
                        horizonMs,
                        mandatoryMoveMs,
                        nextUntargInMs,
                        nextUntargDurMs,
                        hasStochastic,
                        stochMoveProb,
                        segments,
                        dirRadians,
                        ref dirValidMask,
                        ref segCount);
                }

                if (segCount >= MovementPlanIntent.MaxSegments)
                    break;

                var estMoveDur = segDist / speed;
                var impliedStart = float.IsFinite(ts.ArriveAtSec) && ts.ArriveAtSec > nowSec
                    ? ts.ArriveAtSec - estMoveDur
                    : prevEndSec;
                var segStartSec = MathF.Max(nowSec, MathF.Max(prevEndSec, impliedStart));
                var segArriveSec = float.IsFinite(ts.ArriveAtSec) ? MathF.Max(segStartSec, ts.ArriveAtSec) : segStartSec + estMoveDur;
                var segDeadline = float.IsFinite(ts.DeadlineSec) && ts.DeadlineSec > 0f
                    ? ts.DeadlineSec
                    : float.PositiveInfinity;
                var segSlack = float.IsFinite(ts.SlackSec) ? ts.SlackSec : float.PositiveInfinity;

                if (!wave.Active)
                {
                    wave = new WaveAccumulator
                    {
                        Active = true,
                        Stage = ts.StageIndex,
                        IsFuture = isFuture,
                        RequiresSprint = ts.RequiresSprint,
                        Continuous = segContinuous,
                        StartXZ = ts.StartXZ,
                        EndXZ = ts.EndXZ,
                        FallbackDir = ts.EndXZ - ts.StartXZ,
                        Distance = segDist,
                        StartSec = segStartSec,
                        ArriveSec = segArriveSec,
                        DeadlineSec = segDeadline,
                        MinSlackSec = segSlack
                    };
                }
                else
                {
                    wave.EndXZ = ts.EndXZ;
                    if (wave.FallbackDir.LengthSquared() <= 1e-4f)
                        wave.FallbackDir = ts.EndXZ - ts.StartXZ;
                    wave.Distance += segDist;
                    wave.ArriveSec = MathF.Max(wave.ArriveSec, segArriveSec);
                    wave.RequiresSprint |= ts.RequiresSprint;
                    wave.Continuous |= segContinuous;
                    if (segDeadline < wave.DeadlineSec)
                        wave.DeadlineSec = segDeadline;
                    if (segSlack < wave.MinSlackSec)
                        wave.MinSlackSec = segSlack;
                }

                prevEndSec = MathF.Max(prevEndSec, segEndSec);
            }

            FlushWave(
                ref wave,
                in result,
                in context,
                nowSec,
                speed,
                horizonMs,
                mandatoryMoveMs,
                nextUntargInMs,
                nextUntargDurMs,
                hasStochastic,
                stochMoveProb,
                segments,
                dirRadians,
                ref dirValidMask,
                ref segCount);
        }

        if (segCount == 0 && (result.PlanNeedsMove || result.NeedsMove) && result.RequiredMoveDistanceYalms > 0f)
        {
            var startEarliestMs = 0;
            var deadlineMs = mandatoryMoveMs >= 0 ? Math.Max(mandatoryMoveMs, moveDurationMs) : moveDurationMs;
            var maxSingleStopMs = result.Regime == CasterMovementRegime.EmergencyBreak
                ? 0
                : (mandatoryMoveMs >= 0 ? Math.Max(0, mandatoryMoveMs) : horizonMs);
            var segFlags = MovementSegmentFlags.None;
            if (result.Regime == CasterMovementRegime.EmergencyBreak)
                segFlags |= MovementSegmentFlags.ContinuousRequired;
            if (context.IsMoveToAddOnly)
                segFlags |= MovementSegmentFlags.IsAddRangeOnly;
            if (hasStochastic && !result.NeedsMove)
                segFlags |= MovementSegmentFlags.IsStochastic;
            if (result.WantSprint)
                segFlags |= MovementSegmentFlags.RequiresSprint;
            if (OverlapsUntargetableWindow(startEarliestMs, deadlineMs, nextUntargInMs, nextUntargDurMs))
                segFlags |= MovementSegmentFlags.OverlapsUntargetable;

            if (result.PreferredSlidecastDir.LengthSquared() > 1e-4f)
            {
                dirRadians[0] = MathF.Atan2(result.PreferredSlidecastDir.X, result.PreferredSlidecastDir.Y);
                dirValidMask |= 1;
            }

            segments[segCount++] = new MovementSegment
            {
                StartEarliestMs = startEarliestMs,
                DeadlineMs = deadlineMs,
                DistanceYalms = result.RequiredMoveDistanceYalms,
                MaxSingleStopMs = maxSingleStopMs,
                Probability = hasStochastic && !result.NeedsMove ? Math.Clamp(stochMoveProb, 0f, 1f) : 1.0f,
                BranchMask = 0,
                Flags = segFlags,
            };
        }

        directions = MovementSegmentDirections.Create(dirRadians[..segCount], dirValidMask);
        return MovementPlanIntent.Create(
            nextUntargInMs,
            nextUntargDurMs,
            horizonMs,
            targetFlags,
            intentFlags,
            segments[..segCount]);
    }

    private struct WaveAccumulator
    {
        public bool Active;
        public byte Stage;
        public bool IsFuture;
        public bool RequiresSprint;
        public bool Continuous;
        public Vector2 StartXZ;
        public Vector2 EndXZ;
        public Vector2 FallbackDir;
        public float Distance;
        public float StartSec;
        public float ArriveSec;
        public float DeadlineSec;
        public float MinSlackSec;
    }

    private static void FlushWave(
        ref WaveAccumulator wave,
        in SolverResult result,
        in MechanicsSolverHintsContext context,
        float nowSec,
        float speed,
        int horizonMs,
        int mandatoryMoveMs,
        int nextUntargInMs,
        int nextUntargDurMs,
        bool hasStochastic,
        float stochMoveProb,
        Span<MovementSegment> segments,
        Span<float> dirRadians,
        ref byte dirValidMask,
        ref int segCount)
    {
        const float MinWaveDistanceYalms = 0.05f;
        if (!wave.Active || segCount >= MovementPlanIntent.MaxSegments || wave.Distance < MinWaveDistanceYalms)
        {
            wave.Active = false;
            return;
        }

        var startEarliestMs = (int)Math.Clamp(MathF.Floor(MathF.Max(0f, wave.StartSec - nowSec) * 1000f), 0f, int.MaxValue);
        if (startEarliestMs > horizonMs)
        {
            wave.Active = false;
            return;
        }

        var waveMoveDurMs = (int)Math.Min(int.MaxValue, MathF.Ceiling((wave.Distance / speed) * 1000f));
        int deadlineMs;
        if (float.IsFinite(wave.DeadlineSec) && wave.DeadlineSec > 0f)
        {
            var rawDeadlineMs = (int)Math.Clamp(MathF.Ceiling(MathF.Max(0f, wave.DeadlineSec - nowSec) * 1000f), 0f, int.MaxValue);
            deadlineMs = Math.Max(startEarliestMs, rawDeadlineMs);
        }
        else if (!wave.IsFuture && wave.Stage == 0 && mandatoryMoveMs >= 0)
        {
            deadlineMs = Math.Max(mandatoryMoveMs, startEarliestMs + waveMoveDurMs);
        }
        else
        {
            var arriveRelMs = (int)Math.Clamp(MathF.Ceiling(MathF.Max(0f, wave.ArriveSec - nowSec) * 1000f), 0f, int.MaxValue);
            deadlineMs = Math.Max(startEarliestMs + waveMoveDurMs, arriveRelMs);
        }

        int maxSingleStopMs;
        if (!wave.IsFuture && wave.Stage == 0)
        {
            if (result.Regime == CasterMovementRegime.EmergencyBreak || wave.Continuous)
                maxSingleStopMs = 0;
            else if (mandatoryMoveMs >= 0)
                maxSingleStopMs = Math.Max(0, mandatoryMoveMs);
            else if (float.IsFinite(wave.MinSlackSec) && wave.MinSlackSec >= 0f)
                maxSingleStopMs = Math.Max(0, (int)MathF.Floor(wave.MinSlackSec * 1000f));
            else
                maxSingleStopMs = Math.Max(0, deadlineMs - startEarliestMs - waveMoveDurMs);
        }
        else
        {
            if (wave.Continuous)
                maxSingleStopMs = 0;
            else if (float.IsFinite(wave.MinSlackSec) && wave.MinSlackSec >= 0f)
                maxSingleStopMs = Math.Clamp((int)MathF.Floor(wave.MinSlackSec * 1000f), 0, Math.Max(0, deadlineMs - startEarliestMs));
            else
                maxSingleStopMs = Math.Max(0, deadlineMs - startEarliestMs - waveMoveDurMs);
        }

        var segFlags = MovementSegmentFlags.None;
        if ((!wave.IsFuture && wave.Stage == 0 && result.Regime == CasterMovementRegime.EmergencyBreak)
            || wave.Continuous
            || maxSingleStopMs == 0)
        {
            segFlags |= MovementSegmentFlags.ContinuousRequired;
        }
        if (!wave.IsFuture && wave.Stage == 0 && context.IsMoveToAddOnly)
            segFlags |= MovementSegmentFlags.IsAddRangeOnly;
        if (!wave.IsFuture && wave.Stage == 0 && hasStochastic && !result.NeedsMove)
            segFlags |= MovementSegmentFlags.IsStochastic;
        if (wave.IsFuture || wave.Stage > 0)
            segFlags |= MovementSegmentFlags.IsFutureLookahead;
        if (wave.RequiresSprint)
            segFlags |= MovementSegmentFlags.RequiresSprint;
        if (OverlapsUntargetableWindow(startEarliestMs, deadlineMs, nextUntargInMs, nextUntargDurMs))
            segFlags |= MovementSegmentFlags.OverlapsUntargetable;

        var netDelta = wave.EndXZ - wave.StartXZ;
        var dirVec = netDelta.LengthSquared() > 1e-4f ? netDelta : wave.FallbackDir;
        if (dirVec.LengthSquared() > 1e-4f)
        {
            dirRadians[segCount] = MathF.Atan2(dirVec.X, dirVec.Y);
            dirValidMask |= (byte)(1 << segCount);
        }

        segments[segCount++] = new MovementSegment
        {
            StartEarliestMs = startEarliestMs,
            DeadlineMs = deadlineMs,
            DistanceYalms = wave.Distance,
            MaxSingleStopMs = maxSingleStopMs,
            Probability = !wave.IsFuture && wave.Stage == 0 && hasStochastic && !result.NeedsMove
                ? Math.Clamp(stochMoveProb, 0f, 1f)
                : 1.0f,
            BranchMask = 0,
            Flags = segFlags,
        };
        wave.Active = false;
    }

    internal static bool OverlapsUntargetableWindow(int segStartMs, int segDeadlineMs, int untargStartMs, int untargDurationMs)
    {
        if (untargStartMs < 0)
            return false;

        var segEndMs = Math.Max(segStartMs, segDeadlineMs);
        if (untargDurationMs <= 0)
            return segEndMs > untargStartMs;

        var untargEndMs = (long)untargStartMs + untargDurationMs;
        return segStartMs < untargEndMs && segEndMs > untargStartMs;
    }

    private static long? ToRelativeMs(float? remainingSec)
    {
        if (remainingSec is not { } sec || !float.IsFinite(sec) || sec < 0f)
            return null;

        return (long)MathF.Floor(sec * 1000f);
    }

    // 静态安全停留时间未扣除撤离行程耗时：当无净截止时刻或静态停留比净截止更紧且存在明确撤离距离时，
    // 减去估算撤离耗时（不足时返回 -1 表示已不安全，绝不返回 0 以免被当成未知）。
    private static int AdjustSafeDwellForEvacuationTravel(
        int safeDwellMs,
        in SolverResult result,
        in MechanicsSolverHintsContext context,
        long? netDeadlineMs)
    {
        if (safeDwellMs <= 0 || (!result.NeedsMove && !result.PlanNeedsMove))
            return safeDwellMs;

        var dwellIsBinding = !netDeadlineMs.HasValue
            || safeDwellMs < (netDeadlineMs.Value - context.SampledAtMs);
        if (!dwellIsBinding)
            return safeDwellMs;

        var evacDist = MathF.Max(
            float.IsFinite(result.PathLengthYalms) ? MathF.Max(0f, result.PathLengthYalms) : 0f,
            float.IsFinite(result.RequiredMoveDistanceYalms) ? MathF.Max(0f, result.RequiredMoveDistanceYalms) : 0f);
        if (evacDist <= 0f)
            return safeDwellMs;

        var speed = float.IsFinite(context.EffectiveMoveSpeedYalmsPerSec) && context.EffectiveMoveSpeedYalmsPerSec > 0.1f
            ? context.EffectiveMoveSpeedYalmsPerSec
            : 6.0f;
        var evacTravelMs = (long)MathF.Ceiling((evacDist / speed) * 1000f);
        if (evacTravelMs >= safeDwellMs)
            return -1;

        return (int)(safeDwellMs - evacTravelMs);
    }

    // 求解器净 slack 已扣除行程、必等与退出余量；优先把净余量折算为绝对时刻并标记 DeadlineIsNetSlack，
    // 避免适配层再扣一次路径/退出预算。缺少 net slack 时退回旧 TimeUntilMandatoryMoveSec 保守时刻。
    private static long? ResolveMotionConstraintDeadlineMs(in SolverResult result, in MechanicsSolverHintsContext context)
    {
        if (!float.IsFinite(result.TimeUntilMandatoryMoveSec))
            return null;

        if (float.IsFinite(result.SlackToDeadlineSec))
            return context.SampledAtMs + (long)MathF.Floor(result.SlackToDeadlineSec * 1000f);

        var relativeMs = result.TimeUntilMandatoryMoveSec <= 0f
            ? 0L
            : (long)MathF.Floor(result.TimeUntilMandatoryMoveSec * 1000f);
        return context.SampledAtMs + relativeMs;
    }

    private static long? MinNullable(long? left, long? right) => (left, right) switch
    {
        (null, _) => right,
        (_, null) => left,
        ({ } a, { } b) => Math.Min(a, b)
    };

    private static long? ComputeImpactAtMs(long sampledAtMs, float? remainingSec, long leadMs, bool forceInclude)
    {
        if (remainingSec is not { } sec || !float.IsFinite(sec) || sec < 0f)
            return null;

        var remainingMs = (long)MathF.Floor(sec * 1000f);
        if (!forceInclude && remainingMs > leadMs)
            return null;

        return sampledAtMs + remainingMs;
    }
}
