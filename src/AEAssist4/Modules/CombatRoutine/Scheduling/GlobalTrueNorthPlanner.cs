using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// <see cref="GlobalTrueNorthPlanner"/> 的单帧只读输入快照（栈上值类型，热路径零堆分配）。
/// </summary>
public readonly ref struct GlobalTrueNorthPlannerInput
{
    /// <summary>当前帧目标实体 ObjectId（0 表示无目标）。</summary>
    public ulong TargetObjectId { get; init; }

    /// <summary>目标是否本身为全向无身位。</summary>
    public bool TargetIsOmnidirectional { get; init; }

    /// <summary>机制可行性评估是否判定目标为挂墙或几何全向（背面无可达可行走区）。</summary>
    public bool IsWallOrGeometricallyOmni { get; init; }

    /// <summary>目标是否仅因贴边/贴墙导致背面被堵（非真正场外挂墙全向 Boss，仍允许对背面交真北及正常打侧面）。</summary>
    public bool IsRearWallBlocked { get; init; }

    /// <summary>是否处于玩家手动移动让权期（延后真北至末段穿插窗再兜底）。</summary>
    public bool DeferToUserManualInput { get; init; }

    /// <summary>虽尚未进入 1.4s 步行触发窗，但到点后将由机制步行安全到位（抑制提前误交真北）。</summary>
    public bool MechanicsWillWalkWhenDue { get; init; }

    /// <summary>是否开启自动真北。</summary>
    public bool AutoTrueNorthEnabled { get; init; }

    /// <summary>当前可用真北充能层数（0..2）。</summary>
    public int TrueNorthCharges { get; init; }

    /// <summary>距下一层真北充能完成的剩余毫秒（满层或未知时为 0）。</summary>
    public int NextChargeRemainingMs { get; init; }

    /// <summary>玩家当前是否已持有真北状态（1250）。</summary>
    public bool TrueNorthBuffActive { get; init; }

    /// <summary>是否仍处于真北防抖或同帧已提交窗口内。</summary>
    public bool RecentlyUsedTrueNorth { get; init; }

    /// <summary>当前帧单调时钟（毫秒）。</summary>
    public long NowMs { get; init; }

    /// <summary>当前时间轴阶段已流逝毫秒。</summary>
    public long PhaseElapsedMs { get; init; }

    /// <summary>本场战斗已流逝毫秒。</summary>
    public long CombatElapsedMs { get; init; }

    /// <summary>当前 GCD 剩余毫秒。</summary>
    public int GcdRemainingMs { get; init; }

    /// <summary>动态计算的末段真北插槽窗口（毫秒）。</summary>
    public int WeaveWindowMs { get; init; }

    /// <summary>估计网络延迟（毫秒）。</summary>
    public int EstimatedLatencyMs { get; init; }

    /// <summary>当前 GCD 周期剩余可穿插能力技数量。</summary>
    public int RemainingWeaveCapacity { get; init; }

    /// <summary>距下一次停手窗口开始的毫秒（未知时为 null）。</summary>
    public long? NextDowntimeInMs { get; init; }

    /// <summary>距下一次停手窗口结束的毫秒（未知时为 null）。</summary>
    public long? NextDowntimeEndInMs { get; init; }

    /// <summary>玩家当前所在相对目标扇区（0=无, 1=背, 2=侧, 3=正）。</summary>
    public byte PlayerCurrentSide { get; init; }

    /// <summary>玩家当前是否在滑步窗外硬读条中（例如武士居合术/奥义斩浪）。</summary>
    public bool IsPlayerCastingOutsideSlidecast { get; init; }

    /// <summary>机制避险模块当前是否具备并正在主动朝身位移动。</summary>
    public bool IsActivelyMovingToPositional { get; init; }

    /// <summary>机制避险模块当前是否在无身位填充 GCD 期间向后续身位预站位。</summary>
    public bool IsPrePositioningNextSlot { get; init; }

    /// <summary>当前时刻各身位扇区安全可达掩码。</summary>
    public PositionalSectorMask SafeSectorsNowMask { get; init; }

    /// <summary>下一身位落点时刻各身位扇区安全可达掩码。</summary>
    public PositionalSectorMask SafeSectorsAtNextPosMask { get; init; }

    /// <summary>抵达主身位所需估算毫秒（-1 表示不可达/被封锁，0 表示已到位）。</summary>
    public int TimeToReachRequiredMs { get; init; }

    /// <summary>抵达备选身位所需估算毫秒（-1 表示不可达或无备选）。</summary>
    public int TimeToReachAlternateMs { get; init; }

    /// <summary>机制可行性评估预测的下一次身位锁定剩余毫秒（-1 表示无）。</summary>
    public int MechanicsNextLockInMs { get; init; }

    /// <summary>机制可行性评估预测的下一次身位锁定持续毫秒。</summary>
    public int MechanicsNextLockDurationMs { get; init; }

    /// <summary>机制可行性评估判定的主身位受限原因。</summary>
    public PositionalLockReason MechanicsLockReason { get; init; }

    /// <summary>机制可行性评估建议的优先身位分支（0=无, 1=背, 2=侧）。</summary>
    public byte MechanicsRecommendedSide { get; init; }

    /// <summary>机制可行性评估是否填充了多步前瞻视界字段（为 false 时保持 1 步兼容默认行为）。</summary>
    public bool HasHorizonFeedback { get; init; }

    /// <summary>下一个实际身位落点（<see cref="HorizonPositionalEtaMs"/>）处各身位扇区安全可达掩码。</summary>
    public PositionalSectorMask SafeSectorsAtHorizonMask { get; init; }

    /// <summary>前瞻视界内推荐的后续身位分支（0=无, 1=背, 2=侧）。</summary>
    public byte MechanicsHorizonRecommendedSide { get; init; }

    /// <summary>前瞻身位计划 Steps[0..7] 各自安全可达的 8 位位掩码。</summary>
    public byte StepSafeMask { get; init; }

    /// <summary>下一个实际身位落点预计相对毫秒。</summary>
    public ushort HorizonPositionalEtaMs { get; init; }

    /// <summary>抵达首个前瞻身位步骤主身位所需估算毫秒（-1 表示不可达，0 表示已到位）。</summary>
    public int TimeToReachHorizonRequiredMs { get; init; }

    /// <summary>抵达首个前瞻身位步骤备选身位所需估算毫秒（-1 表示不可达或无备选）。</summary>
    public int TimeToReachHorizonAlternateMs { get; init; }

    /// <summary>ACR 发布的 8 步前瞻身位计划（或由 1 字节事实适配的 1 步计划）。</summary>
    public MeleePositionalPlan Plan { get; init; }

    /// <summary>时间轴真北引导通道的当帧快照。</summary>
    public TimelinePositionalGuidanceSnapshot TimelineGuidance { get; init; }

    /// <summary>当前激活的副本时间轴（可选；用于扫描静态 <c>PositionalLocks</c>、事件锁窗、标签回退与 45s+ 停手转场）。</summary>
    public TimelineSchedule? TimelineSchedule { get; init; }

    /// <summary>当前时间轴阶段 ID（可选）。</summary>
    public string? CurrentPhaseId { get; init; }
}

/// <summary>
/// 宿主全局真北规划器（纯静态、单线程、零堆分配）：
/// 联合机制实时几何可行性、ACR 4 步前瞻身位计划与时间轴 90s 锁窗/停手信息，
/// 执行「优先走位/安全重排 → 2 层 45s EDF 保留与多余层消费 → 10s 多 GCD 打包 → 拥挤爆发提前穿插」决策，
/// 并输出统一 <see cref="MeleePositionalFeedback"/> 供 ACR 与宿主兜底调度器消费。
/// </summary>
public static class GlobalTrueNorthPlanner
{
    /// <summary>EDF 充能保留前瞻视界（毫秒，2 × 45s = 90s）。</summary>
    public const int LookaheadHorizonMs = 90_000;

    /// <summary>触发真北保留视界重置的最小停手转场时长（毫秒，45s 必回满 1 层）。</summary>
    public const int IntermissionResetMs = JobActionPositional.TrueNorthRechargeMs;

    /// <summary>走位防竞态保护缓冲（毫秒）：机制抵达时间须早于落点至少 400ms + RTT 才暂缓真北（含起步转向与位置同步延迟）。</summary>
    public const int WalkArrivalSafetyPadMs = 400;

    /// <summary>进入末段干净穿插窗口后额外保留的防卡 GCD 安全余量（毫秒），防止 HoldMechanicsWillArrive 拖过末段插槽触发紧急卡 GCD 真北。</summary>
    public const int LastWeaveSlotExtraGuardMs = 150;

    /// <summary>10s 真北单层可稳定覆盖的后续身位打包跨度（毫秒）。</summary>
    public const int MultiGcdPackingSpanMs = 9_500;

    /// <summary>距离停手不足该缓冲（毫秒）加落点 ETA 时抑制真北。</summary>
    public const int DowntimeSuppressionPadMs = 500;

    private const int DefaultFallbackLockDurationMs = 6_000;
    private const ushort DefaultFallbackLockPotency = 100;
    private const int MaxCollectedDemands = 24;

    private struct LockDemand
    {
        public int DueInMs;
        public int DurationMs;
        public byte RequiredCharges;
        public ushort PotencyWeight;
        public PositionalLockMode Mode;
        public bool IsExplicitReservation;
    }

    /// <summary>执行单帧全局真北与身位协同评估（严格零堆分配）。</summary>
    public static MeleePositionalFeedback Evaluate(in GlobalTrueNorthPlannerInput input)
    {
        var plan = input.Plan;
        var primary = plan.Primary;
        var baseFlags = MeleePositionalFeedbackFlags.IsAvailable;
        if (input.IsActivelyMovingToPositional)
            baseFlags |= MeleePositionalFeedbackFlags.IsActivelyMovingToPositional;
        if (input.IsPrePositioningNextSlot)
            baseFlags |= MeleePositionalFeedbackFlags.IsPrePositioningNextSlot;

        // 1. 收集 90s 视界内的时间轴与机制锁窗，以及 >=45s 停手转场重置边界。
        var effectiveHorizonMs = ComputeEffectiveHorizonMs(in input);
        Span<LockDemand> demands = stackalloc LockDemand[MaxCollectedDemands];
        var demandCount = CollectLockDemands(
            in input,
            effectiveHorizonMs,
            demands,
            out var timelineWallBoss,
            out var currentTimelineLockMode,
            out var nearestLockInMs,
            out var nearestLockDurationMs);

        if (nearestLockInMs >= 0)
            baseFlags |= MeleePositionalFeedbackFlags.HasUpcomingHardLock;

        var isOmni = input.TargetIsOmnidirectional;
        var isWallOrGeoOmni = isOmni || input.IsWallOrGeometricallyOmni || timelineWallBoss;
        if (isWallOrGeoOmni)
            baseFlags |= MeleePositionalFeedbackFlags.IsWallOrGeometricallyOmni;

        var lockReason = ResolveEffectiveLockReason(
            in input,
            isOmni,
            isWallOrGeoOmni,
            currentTimelineLockMode,
            primary.RequiredSide);

        var primarySide = primary.HasPositional ? primary.RequiredSide : JobActionPositional.None;
        var effectiveDesiredSide = isWallOrGeoOmni ? JobActionPositional.None : primarySide;
        var recommendedSide = JobActionPositional.None;

        // 2. 硬抑制门控：全向、挂墙、时间轴显式抑制或即将停手。
        if (isWallOrGeoOmni
            || input.TimelineGuidance.Policy == TimelineTrueNorthPolicy.Suppress
            || (primary.HasPositional && input.NextDowntimeInMs is >= 0 and var dt && dt < (long)Math.Max(0, primary.EtaMs) + DowntimeSuppressionPadMs))
        {
            return BuildFeedback(
                in input,
                baseFlags,
                lockReason,
                recommendedSide: JobActionPositional.None,
                directive: TrueNorthDirectiveMode.SuppressDowntimeOrOmni,
                reservedCharges: 0,
                effectiveDesiredSide: isWallOrGeoOmni ? JobActionPositional.None : effectiveDesiredSide,
                nearestLockInMs,
                nearestLockDurationMs);
        }

        // 3. 真北 Buff 已激活或刚提交在途防抖窗内：立即标记已覆盖，防止 RTT 期间机制恢复无效绕身位走位。
        if (input.TrueNorthBuffActive || input.RecentlyUsedTrueNorth)
        {
            return BuildFeedback(
                in input,
                baseFlags | MeleePositionalFeedbackFlags.TrueNorthActiveOrCommitted,
                lockReason,
                recommendedSide: JobActionPositional.None,
                horizonRecommendedSide: ResolveHorizonRecommendedSide(in input, JobActionPositional.None),
                directive: TrueNorthDirectiveMode.None,
                reservedCharges: 0,
                effectiveDesiredSide: effectiveDesiredSide,
                nearestLockInMs,
                nearestLockDurationMs);
        }

        var rttMs = Math.Max(0, input.EstimatedLatencyMs);
        var weaveWindow = input.WeaveWindowMs > 0 ? input.WeaveWindowMs : (int)JobActionPositional.DefaultTrueNorthWeaveWindowMs;

        // 4. 当前步无身位要求（或为带读条的 GCD）：发布多步前瞻安全扇区、分支推荐；
        //    若 Step[0] 为非读条瞬发且 Step[1] 处于爆发拥挤且已确认锁定，允许提前 1 拍下发 EarlyWeaveNow。
        if (!primary.HasPositional)
        {
            var horizonRec = ResolveHorizonRecommendedSide(in input, JobActionPositional.None);
            byte step1Reserved = 0;
            var step1EarlyDirective = primary.IsCastGcd
                ? TrueNorthDirectiveMode.None
                : TryEvaluateStep1EarlyWeave(
                    in input,
                    in plan,
                    currentTimelineLockMode,
                    demands[..demandCount],
                    rttMs,
                    out step1Reserved);
            if (step1EarlyDirective == TrueNorthDirectiveMode.None && ReserveSecondGcdLock(in input, in plan, rttMs))
            {
                step1EarlyDirective = TrueNorthDirectiveMode.HoldReservedForUpcomingLock;
                step1Reserved = 1;
            }
            var nonPosFlags = step1EarlyDirective == TrueNorthDirectiveMode.EarlyWeaveNow
                ? (baseFlags | MeleePositionalFeedbackFlags.TrueNorthActiveOrCommitted)
                : baseFlags;
            return BuildFeedback(
                in input,
                nonPosFlags,
                lockReason,
                recommendedSide: JobActionPositional.None,
                horizonRecommendedSide: horizonRec,
                directive: step1EarlyDirective,
                reservedCharges: step1Reserved,
                effectiveDesiredSide: JobActionPositional.None,
                nearestLockInMs,
                nearestLockDurationMs);
        }

        var requiredSide = primary.RequiredSide;
        var requiredBlockedByTimeline = IsSideLockedByMode(currentTimelineLockMode, requiredSide);
        var requiredSafeAtLanding = !requiredBlockedByTimeline
            && (input.SafeSectorsAtNextPosMask == PositionalSectorMask.None
                || input.SafeSectorsAtNextPosMask.ContainsSide(requiredSide));
        var alreadySatisfiedAndSafe = input.PlayerCurrentSide == requiredSide
            && requiredSafeAtLanding
            && input.TimeToReachRequiredMs == 0;
        var primaryEtaMs = Math.Max(0, primary.EtaMs);
        var inLastWeaveWindow = primaryEtaMs <= Math.Max(weaveWindow, 900);
        var effectiveWalkPadMs = WalkArrivalSafetyPadMs + rttMs + (inLastWeaveWindow ? LastWeaveSlotExtraGuardMs : 0);
        var walkWillArriveInTime = requiredSafeAtLanding
            && !input.IsPlayerCastingOutsideSlidecast
            && input.TimeToReachRequiredMs >= 0
            && (input.TimeToReachRequiredMs + effectiveWalkPadMs) < primaryEtaMs;

        // 5. 安全重排优先（零真北消耗）：主身位受阻/走不到，或备选零损更近且安全。
        if (primary.HasAlternate)
        {
            var altSide = primary.AlternateSide;
            var altBlockedByTimeline = IsSideLockedByMode(currentTimelineLockMode, altSide);
            var altSafeAtLanding = !altBlockedByTimeline
                && input.SafeSectorsAtNextPosMask.ContainsSide(altSide);
            var altArrivalBudget = Math.Max(primary.EtaMs, 300);
            var altReachable = altSafeAtLanding
                && (input.PlayerCurrentSide == altSide
                    || (input.TimeToReachAlternateMs >= 0
                        && (input.TimeToReachAlternateMs == 0
                            || (input.TimeToReachAlternateMs + WalkArrivalSafetyPadMs + rttMs) < altArrivalBudget)));

            var requiredRisky = !alreadySatisfiedAndSafe && !walkWillArriveInTime;
            var preferAltForSafety = requiredRisky
                && altReachable
                && primary.AlternatePenaltyPotency < primary.MissedPotency;
            var preferAltZeroLoss = !alreadySatisfiedAndSafe
                && primary.AlternatePenaltyPotency == 0
                && altReachable
                && (input.MechanicsRecommendedSide == altSide
                    || (input.TimeToReachAlternateMs >= 0
                        && (input.TimeToReachRequiredMs < 0 || input.TimeToReachAlternateMs + 150 < input.TimeToReachRequiredMs)));
            // 互补双拍交替身位（如钐镰客无强化 2 层妖异/处刑人、武士明镜、蝰蛇盘蛇）：
            // 若 Step[1] 为对立身位且前瞻 StepSafeMask 明确显示其落点不安全，而当前 Step[0] 零损备选安全可达，
            // 优先在 Step[0] 先打备选侧，将 Step[1] 翻转为安全侧以零真北保住两拍身位。
            var step1ComplementaryBlocked = input.HasHorizonFeedback
                && primary.AlternatePenaltyPotency == 0
                && altReachable
                && plan.TryGetStep(1, out var step1Pair)
                && step1Pair.HasPositional
                && step1Pair.RequiredSide == altSide
                && (input.StepSafeMask & (1 << 1)) == 0
                && !IsSideLockedByMode(currentTimelineLockMode, requiredSide);

            if (preferAltForSafety || preferAltZeroLoss || step1ComplementaryBlocked)
            {
                recommendedSide = altSide;
                effectiveDesiredSide = altSide;
                baseFlags |= MeleePositionalFeedbackFlags.CanReorderSafely;
                return BuildFeedback(
                    in input,
                    baseFlags,
                    lockReason,
                    recommendedSide,
                    directive: TrueNorthDirectiveMode.None,
                    reservedCharges: 0,
                    effectiveDesiredSide,
                    nearestLockInMs,
                    nearestLockDurationMs);
            }
        }

        // 6. 已安全就位：无需真北。
        if (alreadySatisfiedAndSafe)
        {
            return BuildFeedback(
                in input,
                baseFlags,
                PositionalLockReason.None,
                recommendedSide: requiredSide,
                directive: TrueNorthDirectiveMode.None,
                reservedCharges: 0,
                effectiveDesiredSide,
                nearestLockInMs,
                nearestLockDurationMs);
        }

        // 6b. 玩家手动移动让权期：在进入末段穿插窗之前暂不下发真北指令，把走位决定权留给玩家；若末段仍未到位则继续走真北兜底。
        if (input.DeferToUserManualInput && primaryEtaMs > weaveWindow)
        {
            return BuildFeedback(
                in input,
                baseFlags,
                lockReason,
                recommendedSide: requiredSide,
                directive: TrueNorthDirectiveMode.None,
                reservedCharges: 0,
                effectiveDesiredSide,
                nearestLockInMs,
                nearestLockDurationMs);
        }

        // 7. 走位防竞态：机制正在移动（或即将进入 1.4s 触发窗安全步行到位）且来得及在落点前到位 -> 暂缓真北。
        if (walkWillArriveInTime && (input.IsActivelyMovingToPositional || input.MechanicsWillWalkWhenDue))
        {
            return BuildFeedback(
                in input,
                baseFlags,
                lockReason,
                recommendedSide: requiredSide,
                directive: TrueNorthDirectiveMode.HoldMechanicsWillArrive,
                reservedCharges: 0,
                effectiveDesiredSide,
                nearestLockInMs,
                nearestLockDurationMs);
        }

        // 8. 不可避免或高风险身位：执行 2 层 45s EDF 保留校验 + 多余层消费 + 10s 多 GCD 打包 + 爆发拥挤提前穿插。
        var charges = Math.Clamp(input.TrueNorthCharges, 0, JobActionPositional.TrueNorthMaxCharges);
        var nextRecMs = charges >= JobActionPositional.TrueNorthMaxCharges
            ? 0
            : Math.Clamp(input.NextChargeRemainingMs, 0, JobActionPositional.TrueNorthRechargeMs);

        var weaveCongested = primary.IsWeaveCongested || plan.BurstWeaveCongested;
        // 按真北实际预计触发时刻（早插/已进末段窗为 t=0，否则为进入末段插槽窗时）锚定 10s 增益覆盖终点，避免早插虚增覆盖时长。
        var tnActivationDelayMs = weaveCongested || input.GcdRemainingMs <= weaveWindow
            ? 0
            : Math.Max(0, primaryEtaMs - weaveWindow);

        EvaluateEdfFeasibility(
            charges,
            nextRecMs,
            activationDelayMs: tnActivationDelayMs,
            demands[..demandCount],
            out var allFutureFeasible,
            out var jeopardizedPotency,
            out var reservedCharges);

        if (!input.AutoTrueNorthEnabled
            || !primary.AllowsTrueNorth
            || input.RecentlyUsedTrueNorth
            || charges <= 0)
        {
            return BuildFeedback(
                in input,
                baseFlags,
                lockReason,
                recommendedSide: JobActionPositional.None,
                directive: TrueNorthDirectiveMode.None,
                reservedCharges: allFutureFeasible ? (byte)0 : reservedCharges,
                effectiveDesiredSide,
                nearestLockInMs,
                nearestLockDurationMs);
        }

        var potencyNow = ComputePackedPotencyNow(in plan, requiredSide, in input, currentTimelineLockMode, activationDelayMs: tnActivationDelayMs);
        var policy = input.TimelineGuidance.Policy;
        var shouldSpend = policy switch
        {
            TimelineTrueNorthPolicy.Greedy => allFutureFeasible || (potencyNow * 4 >= jeopardizedPotency * 3),
            TimelineTrueNorthPolicy.Conserve => (allFutureFeasible && (charges >= 2 || potencyNow >= DefaultFallbackLockPotency))
                || (!allFutureFeasible && potencyNow > jeopardizedPotency),
            _ => allFutureFeasible || potencyNow >= jeopardizedPotency,
        };

        if (!shouldSpend)
        {
            return BuildFeedback(
                in input,
                baseFlags,
                lockReason,
                recommendedSide: JobActionPositional.None,
                directive: TrueNorthDirectiveMode.HoldReservedForUpcomingLock,
                reservedCharges: Math.Max((byte)1, reservedCharges),
                effectiveDesiredSide,
                nearestLockInMs,
                nearestLockDurationMs);
        }

        var walkPhysicallyUnreachable = !walkWillArriveInTime
            && (input.TimeToReachRequiredMs < 0
                || !requiredSafeAtLanding
                || (input.TimeToReachRequiredMs + WalkArrivalSafetyPadMs + rttMs >= primaryEtaMs));
        var lockIsCertain = requiredBlockedByTimeline
            || walkPhysicallyUnreachable
            || lockReason is PositionalLockReason.ActiveHazard
                or PositionalLockReason.FutureHazard
                or PositionalLockReason.HardConstraintSlot
                or PositionalLockReason.ArenaWall
                or PositionalLockReason.DirectionalParry
                or PositionalLockReason.Gaze
                or PositionalLockReason.Knockback
                or PositionalLockReason.Timeline;
        var directive = lockIsCertain && weaveCongested
            ? TrueNorthDirectiveMode.EarlyWeaveNow
            : TrueNorthDirectiveMode.WeaveNow;

        // 当真北指令已进入当前可穿插窗口（EarlyWeaveNow / 末段插槽窗），或已确认步行在落点前物理不可达且落点前仍具备可穿插时机时，
        // 立即置位 TrueNorthActiveOrCommitted，终止无意义的提前跨 Boss 折返跑，彻底消除走位与真北互博。
        var canWeaveBeforeLanding = input.RemainingWeaveCapacity >= 1 || primaryEtaMs > weaveWindow;
        var readyToCommitNow = directive == TrueNorthDirectiveMode.EarlyWeaveNow
            || (walkPhysicallyUnreachable && canWeaveBeforeLanding)
            || (input.GcdRemainingMs <= weaveWindow && input.RemainingWeaveCapacity >= 1);
        if (readyToCommitNow)
            baseFlags |= MeleePositionalFeedbackFlags.TrueNorthActiveOrCommitted;

        return BuildFeedback(
            in input,
            baseFlags,
            lockReason,
            recommendedSide: JobActionPositional.None,
            horizonRecommendedSide: ResolveHorizonRecommendedSide(in input, JobActionPositional.None),
            directive,
            reservedCharges: 0,
            effectiveDesiredSide,
            nearestLockInMs,
            nearestLockDurationMs);
    }

    // Reserve the final charge through two fillers without starting an early walk or weave.
    private static bool ReserveSecondGcdLock(in GlobalTrueNorthPlannerInput input, in MeleePositionalPlan plan, int rttMs)
    {
        if (!input.HasHorizonFeedback || !input.AutoTrueNorthEnabled || input.TrueNorthCharges != 1
            || !plan.TryGetStep(2, out var step) || !step.HasPositional || !step.AllowsTrueNorth
            || plan.GetStep(1).HasPositional || step.EtaMs <= 0 || step.EtaMs > MultiGcdPackingSpanMs
            || input.NextChargeRemainingMs <= step.EtaMs
            || (input.NextDowntimeInMs is >= 0 and var downtime && downtime < step.EtaMs + DowntimeSuppressionPadMs))
            return false;

        // A safe sector may still require a detour that misses the positional.
        var budget = (long)step.EtaMs - WalkArrivalSafetyPadMs - rttMs;
        if ((input.StepSafeMask & (1 << 2)) != 0 && CanReach(input.TimeToReachHorizonRequiredMs, budget))
            return false;

        return !step.HasAlternate || step.AlternatePenaltyPotency >= step.MissedPotency
            || !input.SafeSectorsAtHorizonMask.ContainsSide(step.AlternateSide)
            || !CanReach(input.TimeToReachHorizonAlternateMs, budget);

        static bool CanReach(int travelMs, long budgetMs) =>
            travelMs == 0 || (travelMs > 0 && travelMs < budgetMs);
    }

    private static TrueNorthDirectiveMode TryEvaluateStep1EarlyWeave(
        in GlobalTrueNorthPlannerInput input,
        in MeleePositionalPlan plan,
        PositionalLockMode? currentTimelineLockMode,
        ReadOnlySpan<LockDemand> sortedDemands,
        int rttMs,
        out byte reservedCharges)
    {
        reservedCharges = 0;
        if (!input.AutoTrueNorthEnabled
            || input.RemainingWeaveCapacity < 1
            || plan.Primary.IsCastGcd
            || !plan.TryGetStep(1, out var step1)
            || !step1.HasPositional
            || !step1.AllowsTrueNorth)
        {
            return TrueNorthDirectiveMode.None;
        }

        var weaveCongested = step1.IsWeaveCongested || plan.BurstWeaveCongested;
        if (!weaveCongested)
            return TrueNorthDirectiveMode.None;

        var step1EtaMs = Math.Max(0, step1.EtaMs);
        if (step1EtaMs > MultiGcdPackingSpanMs - 1_000)
            return TrueNorthDirectiveMode.None;

        var step1Side = step1.RequiredSide;
        var blockedByTimeline = IsSideLockedByMode(currentTimelineLockMode, step1Side);
        var blockedByHorizon = input.HasHorizonFeedback
            && ((input.SafeSectorsAtHorizonMask != PositionalSectorMask.None && !input.SafeSectorsAtHorizonMask.ContainsSide(step1Side))
                || (input.StepSafeMask & (1 << 1)) == 0
                || input.TimeToReachHorizonRequiredMs < 0
                || (input.TimeToReachHorizonRequiredMs > 0 && input.TimeToReachHorizonRequiredMs + WalkArrivalSafetyPadMs + rttMs >= step1EtaMs));
        if (!blockedByTimeline && !blockedByHorizon)
            return TrueNorthDirectiveMode.None;

        if (step1.HasAlternate
            && step1.AlternatePenaltyPotency < step1.MissedPotency
            && !IsSideLockedByMode(currentTimelineLockMode, step1.AlternateSide)
            && input.HasHorizonFeedback
            && input.SafeSectorsAtHorizonMask.ContainsSide(step1.AlternateSide))
        {
            return TrueNorthDirectiveMode.None;
        }

        var charges = Math.Clamp(input.TrueNorthCharges, 0, JobActionPositional.TrueNorthMaxCharges);
        if (charges <= 0)
            return TrueNorthDirectiveMode.None;

        var nextRecMs = charges >= JobActionPositional.TrueNorthMaxCharges
            ? 0
            : Math.Clamp(input.NextChargeRemainingMs, 0, JobActionPositional.TrueNorthRechargeMs);
        EvaluateEdfFeasibility(
            charges,
            nextRecMs,
            activationDelayMs: 0,
            sortedDemands,
            out var allFutureFeasible,
            out var jeopardizedPotency,
            out reservedCharges);

        var potencyNow = ComputePackedPotencyNow(in plan, step1Side, in input, currentTimelineLockMode, startStepIndex: 1, activationDelayMs: 0);
        var shouldSpend = input.TimelineGuidance.Policy switch
        {
            TimelineTrueNorthPolicy.Greedy => allFutureFeasible || (potencyNow * 4 >= jeopardizedPotency * 3),
            TimelineTrueNorthPolicy.Conserve => (allFutureFeasible && (charges >= 2 || potencyNow >= DefaultFallbackLockPotency))
                || (!allFutureFeasible && potencyNow > jeopardizedPotency),
            _ => allFutureFeasible || potencyNow >= jeopardizedPotency,
        };

        if (!shouldSpend)
        {
            reservedCharges = Math.Max((byte)1, reservedCharges);
            return TrueNorthDirectiveMode.HoldReservedForUpcomingLock;
        }

        reservedCharges = 0;
        return TrueNorthDirectiveMode.EarlyWeaveNow;
    }

    private static byte ResolveHorizonRecommendedSide(in GlobalTrueNorthPlannerInput input, byte fallbackSide)
    {
        if (input.HasHorizonFeedback && JobActionPositional.IsPositionalSide(input.MechanicsHorizonRecommendedSide))
            return input.MechanicsHorizonRecommendedSide;
        return fallbackSide;
    }

    private static MeleePositionalFeedback BuildFeedback(
        in GlobalTrueNorthPlannerInput input,
        MeleePositionalFeedbackFlags flags,
        PositionalLockReason lockReason,
        byte recommendedSide,
        TrueNorthDirectiveMode directive,
        byte reservedCharges,
        byte effectiveDesiredSide,
        int nearestLockInMs,
        int nearestLockDurationMs) =>
        BuildFeedback(
            in input,
            flags,
            lockReason,
            recommendedSide,
            ResolveHorizonRecommendedSide(in input, recommendedSide),
            directive,
            reservedCharges,
            effectiveDesiredSide,
            nearestLockInMs,
            nearestLockDurationMs);

    private static MeleePositionalFeedback BuildFeedback(
        in GlobalTrueNorthPlannerInput input,
        MeleePositionalFeedbackFlags flags,
        PositionalLockReason lockReason,
        byte recommendedSide,
        byte horizonRecommendedSide,
        TrueNorthDirectiveMode directive,
        byte reservedCharges,
        byte effectiveDesiredSide,
        int nearestLockInMs,
        int nearestLockDurationMs) => new()
    {
        TargetObjectId = input.TargetObjectId,
        TimeToReachRequiredMs = input.TimeToReachRequiredMs,
        TimeToReachAlternateMs = input.TimeToReachAlternateMs,
        NextPositionalLockInMs = nearestLockInMs,
        NextPositionalLockDurationMs = nearestLockDurationMs,
        Flags = flags,
        SafeSectorsNowMask = input.SafeSectorsNowMask,
        SafeSectorsAtNextPosMask = input.SafeSectorsAtNextPosMask,
        SafeSectorsAtHorizonMask = input.HasHorizonFeedback ? input.SafeSectorsAtHorizonMask : input.SafeSectorsAtNextPosMask,
        LockReason = lockReason,
        RecommendedSide = recommendedSide,
        HorizonRecommendedSide = horizonRecommendedSide,
        StepSafeMask = input.StepSafeMask,
        HorizonPositionalEtaMs = input.HasHorizonFeedback
            ? input.HorizonPositionalEtaMs
            : (ushort)Math.Clamp(Math.Max(0, input.Plan.Primary.EtaMs), 0, ushort.MaxValue),
        TrueNorthDirective = directive,
        ReservedTrueNorthCharges = reservedCharges,
        EffectiveDesiredSide = effectiveDesiredSide,
    };

    private static int ComputeEffectiveHorizonMs(in GlobalTrueNorthPlannerInput input)
    {
        var horizon = LookaheadHorizonMs;
        if (input.NextDowntimeInMs is >= 0 and var dtIn
            && input.NextDowntimeEndInMs is var dtEnd
            && dtEnd.HasValue
            && (dtEnd.Value - dtIn) >= IntermissionResetMs)
        {
            horizon = Math.Min(horizon, (int)Math.Min(int.MaxValue, dtIn));
        }

        var schedule = input.TimelineSchedule;
        if (schedule is null)
            return horizon;

        var segments = schedule.Segments;
        for (var i = 0; i < segments.Count; i++)
        {
            var seg = segments[i];
            if ((seg.Window & (TimelineWindowFlags.Untargetable | TimelineWindowFlags.Invulnerable)) == 0)
                continue;
            var duration = seg.EndMs - seg.StartMs;
            if (duration < IntermissionResetMs)
                continue;
            var startIn = seg.StartMs - input.CombatElapsedMs;
            if (startIn >= 0 && startIn < horizon)
                horizon = (int)startIn;
        }

        var activePhase = FindPhase(schedule.PhaseGraph, input.CurrentPhaseId);
        if (activePhase is not null)
        {
            var windows = activePhase.Windows;
            for (var i = 0; i < windows.Count; i++)
            {
                var w = windows[i];
                if (w.TargetId is not null || (w.Window & (TimelineWindowFlags.Untargetable | TimelineWindowFlags.Invulnerable)) == 0)
                    continue;
                if (w.DurationMs < IntermissionResetMs)
                    continue;
                var startIn = w.OffsetMs - input.PhaseElapsedMs;
                if (startIn >= 0 && startIn < horizon)
                    horizon = (int)startIn;
            }
        }

        return horizon;
    }

    private static int CollectLockDemands(
        in GlobalTrueNorthPlannerInput input,
        int effectiveHorizonMs,
        Span<LockDemand> dest,
        out bool timelineWallBoss,
        out PositionalLockMode? currentTimelineLockMode,
        out int nearestLockInMs,
        out int nearestLockDurationMs)
    {
        var count = 0;
        timelineWallBoss = false;
        currentTimelineLockMode = null;
        nearestLockInMs = -1;
        nearestLockDurationMs = 0;

        var hasActivePhase = !string.IsNullOrEmpty(input.CurrentPhaseId);
        var phaseElapsed = input.PhaseElapsedMs;
        var combatElapsed = input.CombatElapsedMs;

        // A. 机制实时评估上报的后续锁窗。
        if (input.MechanicsNextLockInMs >= 0 && input.MechanicsNextLockDurationMs > 0)
        {
            RecordNearestLock(input.MechanicsNextLockInMs, input.MechanicsNextLockDurationMs, ref nearestLockInMs, ref nearestLockDurationMs);
            if (input.MechanicsNextLockInMs < effectiveHorizonMs)
            {
                TryAddDemand(dest, ref count, new LockDemand
                {
                    DueInMs = input.MechanicsNextLockInMs,
                    DurationMs = input.MechanicsNextLockDurationMs,
                    RequiredCharges = 1,
                    PotencyWeight = DefaultFallbackLockPotency,
                    Mode = PositionalLockMode.AnyLocked,
                    IsExplicitReservation = false,
                });
            }
        }

        // B. 时间轴脚本通道（PlanTrueNorthWindow + ReserveTrueNorth）。
        var guidance = input.TimelineGuidance;
        var lockCount = Math.Min((int)guidance.LockWindowCount, TimelinePositionalGuidanceSnapshot.MaxLockWindows);
        for (var i = 0; i < lockCount; i++)
        {
            var w = guidance.GetLockWindow(i);
            if (!w.IsActive)
                continue;
            var baseClock = w.PhaseBound && hasActivePhase ? phaseElapsed : combatElapsed;
            AddLockWindowDemand(
                w.StartPhaseOffsetMs - baseClock,
                w.DurationMs,
                w.Mode,
                w.RequiredCharges,
                w.PotencyWeight,
                effectiveHorizonMs,
                dest,
                ref count,
                ref currentTimelineLockMode,
                ref nearestLockInMs,
                ref nearestLockDurationMs);
        }

        var resCount = Math.Min((int)guidance.ReservationCount, TimelinePositionalGuidanceSnapshot.MaxReservations);
        for (var i = 0; i < resCount; i++)
        {
            var r = guidance.GetReservation(i);
            if (!r.IsActive)
                continue;
            var baseClock = r.PhaseBound && hasActivePhase ? phaseElapsed : combatElapsed;
            var dueInMs = r.UntilPhaseOffsetMs > 0L
                ? r.UntilPhaseOffsetMs - baseClock
                : 0L;
            if (r.UntilPhaseOffsetMs > 0L && dueInMs <= 0L)
                continue;
            if (dueInMs >= effectiveHorizonMs)
                continue;
            TryAddDemand(dest, ref count, new LockDemand
            {
                DueInMs = (int)Math.Min(int.MaxValue, Math.Max(0L, dueInMs)),
                DurationMs = 0,
                RequiredCharges = Math.Clamp(r.MinCharges, (byte)1, JobActionPositional.TrueNorthMaxCharges),
                PotencyWeight = r.PriorityPotency > 0 ? r.PriorityPotency : DefaultFallbackLockPotency,
                Mode = PositionalLockMode.AnyLocked,
                IsExplicitReservation = true,
            });
            RecordNearestLock((int)Math.Min(int.MaxValue, Math.Max(0L, dueInMs)), DefaultFallbackLockDurationMs, ref nearestLockInMs, ref nearestLockDurationMs);
        }

        // C. 副本时间轴静态 PositionalLocks + 事件级 PositionalLock + 标签回退。
        var schedule = input.TimelineSchedule;
        if (schedule is not null)
        {
            var topLocks = schedule.PositionalLocks;
            for (var i = 0; i < topLocks.Count; i++)
            {
                var l = topLocks[i];
                if (l.PhaseId is not null && !string.Equals(l.PhaseId, input.CurrentPhaseId, StringComparison.Ordinal))
                    continue;
                var baseClock = l.PhaseId is not null ? phaseElapsed : combatElapsed;
                AddLockWindowDemand(
                    l.OffsetMs - baseClock,
                    l.DurationMs,
                    l.Mode,
                    l.RequiredCharges,
                    l.PotencyWeight,
                    effectiveHorizonMs,
                    dest,
                    ref count,
                    ref currentTimelineLockMode,
                    ref nearestLockInMs,
                    ref nearestLockDurationMs);
            }

            ScanEventsForLocks(
                schedule.Events,
                input.CurrentPhaseId,
                phaseElapsed,
                combatElapsed,
                usePhaseClock: false,
                effectiveHorizonMs,
                dest,
                ref count,
                ref timelineWallBoss,
                ref currentTimelineLockMode,
                ref nearestLockInMs,
                ref nearestLockDurationMs);

            var activePhase = FindPhase(schedule.PhaseGraph, input.CurrentPhaseId);
            if (activePhase is not null)
            {
                var phaseLocks = activePhase.PositionalLocks;
                for (var i = 0; i < phaseLocks.Count; i++)
                {
                    var l = phaseLocks[i];
                    AddLockWindowDemand(
                        l.OffsetMs - phaseElapsed,
                        l.DurationMs,
                        l.Mode,
                        l.RequiredCharges,
                        l.PotencyWeight,
                        effectiveHorizonMs,
                        dest,
                        ref count,
                        ref currentTimelineLockMode,
                        ref nearestLockInMs,
                        ref nearestLockDurationMs);
                }

                ScanEventsForLocks(
                    activePhase.Events,
                    input.CurrentPhaseId,
                    phaseElapsed,
                    combatElapsed,
                    usePhaseClock: true,
                    effectiveHorizonMs,
                    dest,
                    ref count,
                    ref timelineWallBoss,
                    ref currentTimelineLockMode,
                    ref nearestLockInMs,
                    ref nearestLockDurationMs);
            }
        }

        // 按 DueInMs 升序插入排序（容量 <= 24，零分配）。
        for (var i = 1; i < count; i++)
        {
            var key = dest[i];
            var j = i - 1;
            while (j >= 0 && dest[j].DueInMs > key.DueInMs)
            {
                dest[j + 1] = dest[j];
                j--;
            }
            dest[j + 1] = key;
        }

        return count;
    }

    private static void ScanEventsForLocks(
        IReadOnlyList<TimelineEncounterEvent> events,
        string? currentPhaseId,
        long phaseElapsed,
        long combatElapsed,
        bool usePhaseClock,
        int effectiveHorizonMs,
        Span<LockDemand> dest,
        ref int count,
        ref bool timelineWallBoss,
        ref PositionalLockMode? currentTimelineLockMode,
        ref int nearestLockInMs,
        ref int nearestLockDurationMs)
    {
        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (!usePhaseClock && ev.PhaseId is not null && !string.Equals(ev.PhaseId, currentPhaseId, StringComparison.Ordinal))
                continue;

            var baseClock = usePhaseClock || ev.PhaseId is not null ? phaseElapsed : combatElapsed;
            if (ev.PositionalLock is { } evLock)
            {
                AddLockWindowDemand(
                    ev.OffsetMs - baseClock,
                    evLock.DurationMs,
                    evLock.Mode,
                    evLock.RequiredCharges,
                    evLock.PotencyWeight,
                    effectiveHorizonMs,
                    dest,
                    ref count,
                    ref currentTimelineLockMode,
                    ref nearestLockInMs,
                    ref nearestLockDurationMs);
                continue;
            }

            var tags = ev.Tags;
            if (tags.Count == 0)
                continue;

            PositionalLockMode? tagMode = null;
            for (var t = 0; t < tags.Count; t++)
            {
                var tag = tags[t];
                if (string.Equals(tag, "wall-boss", StringComparison.OrdinalIgnoreCase))
                {
                    var dur = ev.CastMs > 0 ? ev.CastMs : long.MaxValue;
                    if (ev.OffsetMs <= baseClock && (dur == long.MaxValue || baseClock < ev.OffsetMs + dur))
                        timelineWallBoss = true;
                }
                else if (string.Equals(tag, "front-only", StringComparison.OrdinalIgnoreCase))
                {
                    tagMode = PositionalLockMode.FrontOnly;
                }
                else if (string.Equals(tag, "rear-locked", StringComparison.OrdinalIgnoreCase))
                {
                    tagMode ??= PositionalLockMode.RearLocked;
                }
                else if (string.Equals(tag, "flank-locked", StringComparison.OrdinalIgnoreCase))
                {
                    tagMode ??= PositionalLockMode.FlankLocked;
                }
                else if (string.Equals(tag, "positional-lock", StringComparison.OrdinalIgnoreCase))
                {
                    tagMode ??= PositionalLockMode.AnyLocked;
                }
            }

            if (tagMode is { } resolvedMode)
            {
                var dur = ev.CastMs > 0 ? Math.Max(ev.CastMs, DefaultFallbackLockDurationMs) : DefaultFallbackLockDurationMs;
                AddLockWindowDemand(
                    ev.OffsetMs - baseClock,
                    dur,
                    resolvedMode,
                    requiredCharges: 1,
                    potencyWeight: DefaultFallbackLockPotency,
                    effectiveHorizonMs,
                    dest,
                    ref count,
                    ref currentTimelineLockMode,
                    ref nearestLockInMs,
                    ref nearestLockDurationMs);
            }
        }
    }

    private static void AddLockWindowDemand(
        long startInMs,
        long durationMs,
        PositionalLockMode mode,
        byte requiredCharges,
        ushort potencyWeight,
        int effectiveHorizonMs,
        Span<LockDemand> dest,
        ref int count,
        ref PositionalLockMode? currentTimelineLockMode,
        ref int nearestLockInMs,
        ref int nearestLockDurationMs)
    {
        if (durationMs <= 0L)
            return;

        var endInMs = startInMs + Math.Min(long.MaxValue - Math.Max(0L, startInMs), durationMs);
        if (endInMs <= 0L)
            return;

        if (startInMs <= 0L)
            currentTimelineLockMode = MergeLockModes(currentTimelineLockMode, mode);

        var clampedStart = (int)Math.Min(int.MaxValue, Math.Max(0L, startInMs));
        var remainingDur = (int)Math.Min(int.MaxValue, Math.Max(1L, endInMs - Math.Max(0L, startInMs)));
        RecordNearestLock(clampedStart, remainingDur, ref nearestLockInMs, ref nearestLockDurationMs);

        if (clampedStart >= effectiveHorizonMs)
            return;

        TryAddDemand(dest, ref count, new LockDemand
        {
            DueInMs = clampedStart,
            DurationMs = remainingDur,
            RequiredCharges = Math.Clamp(requiredCharges, (byte)1, JobActionPositional.TrueNorthMaxCharges),
            PotencyWeight = potencyWeight > 0 ? potencyWeight : DefaultFallbackLockPotency,
            Mode = mode,
            IsExplicitReservation = false,
        });
    }

    private static void EvaluateEdfFeasibility(
        int currentCharges,
        int nextChargeRemMs,
        int activationDelayMs,
        ReadOnlySpan<LockDemand> sortedDemands,
        out bool allFutureFeasible,
        out ushort jeopardizedPotency,
        out byte reservedCharges)
    {
        allFutureFeasible = true;
        jeopardizedPotency = 0;
        reservedCharges = 0;

        if (sortedDemands.IsEmpty)
            return;

        if (currentCharges <= 0)
        {
            allFutureFeasible = false;
            reservedCharges = 1;
            jeopardizedPotency = sortedDemands[0].PotencyWeight;
            return;
        }

        // 模拟「按预期触发时刻消耗 1 层真北」后的充能轨迹。
        var simCharges = currentCharges - 1;
        var simNextChargeAtMs = currentCharges >= JobActionPositional.TrueNorthMaxCharges
            ? JobActionPositional.TrueNorthRechargeMs
            : Math.Max(0, nextChargeRemMs);
        var currentBuffCoversUntilMs = Math.Max(0, activationDelayMs) + MultiGcdPackingSpanMs;
        var simClockMs = 0;

        for (var i = 0; i < sortedDemands.Length; i++)
        {
            ref readonly var d = ref sortedDemands[i];
            if (d.IsExplicitReservation)
            {
                // 显式保留约束：在 DueInMs 之前（或当前整个阶段）要求可用层数 >= RequiredCharges。
                var checkCharges = d.DueInMs <= 0
                    ? simCharges
                    : PredictChargesAt(simCharges, simNextChargeAtMs, simClockMs, d.DueInMs);
                if (checkCharges < d.RequiredCharges)
                {
                    allFutureFeasible = false;
                    if (d.PotencyWeight > jeopardizedPotency)
                        jeopardizedPotency = d.PotencyWeight;
                    if (d.RequiredCharges > reservedCharges)
                        reservedCharges = d.RequiredCharges;
                }
                continue;
            }

            // 已被「现在交出的 10s 真北」完整覆盖的当前/紧邻锁窗无需额外消耗后续层数。
            if (d.DueInMs <= currentBuffCoversUntilMs)
                continue;

            AdvanceCharges(ref simCharges, ref simNextChargeAtMs, ref simClockMs, d.DueInMs);
            if (simCharges < d.RequiredCharges)
            {
                var shortfall = (byte)Math.Clamp(d.RequiredCharges - simCharges, 1, JobActionPositional.TrueNorthMaxCharges);
                allFutureFeasible = false;
                if (d.PotencyWeight > jeopardizedPotency)
                    jeopardizedPotency = d.PotencyWeight;
                var totalNeeded = Math.Min(JobActionPositional.TrueNorthMaxCharges, reservedCharges + shortfall);
                if (totalNeeded > reservedCharges)
                    reservedCharges = (byte)totalNeeded;
                simCharges = 0;
            }
            else
            {
                var wasFull = simCharges >= JobActionPositional.TrueNorthMaxCharges;
                simCharges -= d.RequiredCharges;
                if (wasFull && simCharges < JobActionPositional.TrueNorthMaxCharges)
                    simNextChargeAtMs = simClockMs + JobActionPositional.TrueNorthRechargeMs;
            }
        }
    }

    private static int PredictChargesAt(int charges, int nextChargeAtMs, int fromMs, int targetMs)
    {
        var c = charges;
        var nextAt = nextChargeAtMs;
        var clk = fromMs;
        AdvanceCharges(ref c, ref nextAt, ref clk, targetMs);
        return c;
    }

    private static void AdvanceCharges(ref int charges, ref int nextChargeAtMs, ref int clockMs, int targetMs)
    {
        if (targetMs <= clockMs)
            return;

        while (charges < JobActionPositional.TrueNorthMaxCharges && nextChargeAtMs <= targetMs)
        {
            charges++;
            nextChargeAtMs += JobActionPositional.TrueNorthRechargeMs;
        }

        if (charges >= JobActionPositional.TrueNorthMaxCharges)
            nextChargeAtMs = targetMs;

        clockMs = targetMs;
    }

    private static int ComputePackedPotencyNow(
        in MeleePositionalPlan plan,
        byte primarySide,
        in GlobalTrueNorthPlannerInput input,
        PositionalLockMode? currentTimelineLockMode,
        int startStepIndex = 0,
        int activationDelayMs = 0)
    {
        var total = 0;
        var count = Math.Min((int)plan.Count, MeleePositionalPlan.MaxSteps);
        if (count <= startStepIndex)
            return 0;

        var first = plan.GetStep(startStepIndex);
        var packEndMs = Math.Max(0, activationDelayMs) + MultiGcdPackingSpanMs;
        total += first.MissedPotency > 0 ? first.MissedPotency : 50;

        for (var i = startStepIndex + 1; i < count; i++)
        {
            var step = plan.GetStep(i);
            if (!step.HasPositional || !step.AllowsTrueNorth || step.EtaMs > packEndMs)
                continue;

            var sideBlocked = IsSideLockedByMode(currentTimelineLockMode, step.RequiredSide)
                || (input.HasHorizonFeedback && (input.StepSafeMask & (1 << i)) == 0)
                || (input.SafeSectorsAtNextPosMask != PositionalSectorMask.None
                    && !input.SafeSectorsAtNextPosMask.ContainsSide(step.RequiredSide));
            var requiresSwitch = step.RequiredSide != primarySide;
            if (sideBlocked || requiresSwitch)
                total += step.MissedPotency > 0 ? step.MissedPotency : 50;
        }

        return total;
    }

    private static PositionalLockReason ResolveEffectiveLockReason(
        in GlobalTrueNorthPlannerInput input,
        bool isOmni,
        bool isWallOrGeoOmni,
        PositionalLockMode? currentTimelineLockMode,
        byte requiredSide)
    {
        if (isOmni)
            return PositionalLockReason.BossOmnidirectional;
        if (isWallOrGeoOmni)
            return PositionalLockReason.ArenaWall;
        if (input.MechanicsLockReason != PositionalLockReason.None)
            return input.MechanicsLockReason;
        if (IsSideLockedByMode(currentTimelineLockMode, requiredSide))
            return PositionalLockReason.Timeline;
        return PositionalLockReason.None;
    }

    private static bool IsSideLockedByMode(PositionalLockMode? mode, byte side)
    {
        if (mode is not { } m || side is not (JobActionPositional.Rear or JobActionPositional.Flank))
            return false;
        return m switch
        {
            PositionalLockMode.AnyLocked or PositionalLockMode.FrontOnly => true,
            PositionalLockMode.RearLocked => side == JobActionPositional.Rear,
            PositionalLockMode.FlankLocked => side == JobActionPositional.Flank,
            _ => false,
        };
    }

    private static PositionalLockMode MergeLockModes(PositionalLockMode? current, PositionalLockMode incoming)
    {
        if (current is not { } c || c == incoming)
            return incoming;
        if (c is PositionalLockMode.FrontOnly or PositionalLockMode.AnyLocked
            || incoming is PositionalLockMode.FrontOnly or PositionalLockMode.AnyLocked)
        {
            return PositionalLockMode.AnyLocked;
        }
        return PositionalLockMode.AnyLocked;
    }

    private static void RecordNearestLock(int inMs, int durMs, ref int nearestInMs, ref int nearestDurMs)
    {
        if (inMs < 0)
            return;
        if (nearestInMs < 0 || inMs < nearestInMs)
        {
            nearestInMs = inMs;
            nearestDurMs = durMs;
        }
    }

    private static void TryAddDemand(Span<LockDemand> dest, ref int count, in LockDemand demand)
    {
        if (count < dest.Length)
            dest[count++] = demand;
    }

    private static TimelinePhase? FindPhase(TimelinePhaseGraph? graph, string? phaseId)
    {
        if (graph is null || string.IsNullOrEmpty(phaseId))
            return null;
        var phases = graph.Phases;
        for (var i = 0; i < phases.Count; i++)
        {
            if (string.Equals(phases[i].Id, phaseId, StringComparison.Ordinal))
                return phases[i];
        }
        return null;
    }
}
