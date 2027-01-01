using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Mechanics;

/// <summary>
/// 近战身位与机制避险协同状态机状态：
/// 将「安全避险 > 保持输出 > 身位步行 / 真北 / 放弃」分层为单一权威决策，消除求解器、移动仲裁与真北调度三方竞态。
/// </summary>
public enum PositionalExecutionState : byte
{
    /// <summary>无身位需求、未进入触发窗口或暂不执行微步。</summary>
    Idle = 0,
    /// <summary>目标为真正全向/挂墙或玩家已持有真北增益，完全免除身位走位与真北消耗。</summary>
    FreeOmniOrBuff = 1,
    /// <summary>玩家已处于合法且安全的身位扇区内（入场 3° / 保持 4.5° 滞回），保持静止输出。</summary>
    AlreadySatisfied = 2,
    /// <summary>当前步骤通过安全零损/低损备选身位重排满足，无需绕行或消耗真北。</summary>
    Reordered = 3,
    /// <summary>已承诺在平静帧短距步行进入安全身位扇区（受距离上限、1.4s 触发提前量与状态机滞回约束）。</summary>
    CommittedWalk = 4,
    /// <summary>已承诺交真北覆盖（在途/防抖/提前中止步行让位真北），停止一切绕身位走位。</summary>
    CommittedTrueNorth = 5,
    /// <summary>存在活跃机制危险、硬约束、读条/引导、Boss 瞬态位移、避险后 0.5s 稳定期或 4 人本小怪清场期，身位完全让位。</summary>
    DeferToMechanic = 6,
    /// <summary>玩家手动移动覆盖中或手动释放后 0.8s 稳定期内，完全让权给玩家并延后真北至末段插槽兜底。</summary>
    DeferToUser = 7,
    /// <summary>身位不可达或超步行上限且无法消耗真北，接受单发身位损失以保 GCD 不断。</summary>
    AcceptMiss = 8
}

/// <summary><see cref="PositionalExecutionCoordinator"/> 的单帧只读输入快照（栈上值类型，零堆分配）。</summary>
public readonly struct PositionalCoordinatorInput
{
    /// <summary>当前帧单调时钟（毫秒）。</summary>
    public long NowMs { get; init; }
    /// <summary>当前目标实体 ID。</summary>
    public ulong TargetObjectId { get; init; }
    /// <summary>目标是否为真正全向或场外挂墙 Boss（已合并 Status 3808，不含场内贴墙普通 Boss）。</summary>
    public bool IsTrulyOmnidirectional { get; init; }
    /// <summary>玩家是否已持有真北 Buff。</summary>
    public bool TrueNorthBuffActive { get; init; }
    /// <summary>近期是否已提交真北或在防抖窗口内。</summary>
    public bool RecentlyUsedTrueNorth { get; init; }
    /// <summary>是否开启自动真北且仍有可用层数。</summary>
    public bool CanUseTrueNorth { get; init; }
    /// <summary>玩家当前是否正在手动移动覆盖。</summary>
    public bool IsUserManualOverride { get; init; }
    /// <summary>是否存在活跃危险区、硬约束或未解除的机制上下文。</summary>
    public bool HasActiveHazardOrHardConstraint { get; init; }
    /// <summary>是否存在未来即将激活的预告危险区。</summary>
    public bool HasFutureHazards { get; init; }
    /// <summary>是否存在未免疫击退预定位或强制目标。</summary>
    public bool HasUnexemptKnockbackOrMandatoryGoal { get; init; }
    /// <summary>当前是否处于滑步窗外读条中。</summary>
    public bool IsCastingOutsideSlidecast { get; init; }
    /// <summary>当前是否处于任意读条中（含滑步末窗）。</summary>
    public bool IsCasting { get; init; }
    /// <summary>当前是否处于移动即打断的引导/定身态（如天地人/默想）。</summary>
    public bool IsMovementCancellingChannelActive { get; init; }
    /// <summary>是否存在静止、热病、凝视锁向或 PreferStay 门控。</summary>
    public bool MovementOrFacingLocked { get; init; }
    /// <summary>机制模块是否具备基本控制权（Enabled &amp;&amp; ControlMovement &amp;&amp; 未暂停/停机 &amp;&amp; 允许平面控制）。</summary>
    public bool CanMechanicsSteerPositional { get; init; }
    /// <summary>目标是否处于近战攻击环内。</summary>
    public bool TargetInAttackRing { get; init; }
    /// <summary>目标是否处于 4 人本非首领小怪清场期（禁用平静帧主动绕身位）。</summary>
    public bool IsNonBossDungeonTrash { get; init; }
    /// <summary>Boss 当前是否处于拉怪移动或连续甩头瞬态。</summary>
    public bool BossMotionTransient { get; init; }
    /// <summary>当前是否触发了定向格挡强制绕背。</summary>
    public bool DirectionalParryActive { get; init; }
    /// <summary>玩家当前位置（XZ 平面）。</summary>
    public Vector2 PlayerXZ { get; init; }
    /// <summary>玩家当前是否已位于主身位 3° 合法扇区内。</summary>
    public bool IsWithinLegalPrimarySector { get; init; }
    /// <summary>玩家当前是否已位于主身位 4.5° 到达保持扇区内。</summary>
    public bool IsWithinSatisfiedPrimarySector { get; init; }
    /// <summary>玩家当前所在相对目标扇区（0=无, 1=背, 2=侧, 3=正）。</summary>
    public byte PlayerCurrentSide { get; init; }
    /// <summary>当前末段穿插窗口（毫秒）。</summary>
    public int WeaveWindowMs { get; init; }
    /// <summary>估计网络延迟（毫秒）。</summary>
    public int EstimatedRttMs { get; init; }
    /// <summary>当帧多步身位计划。</summary>
    public MeleePositionalPlan Plan { get; init; }
    /// <summary>当帧几何可行性评估结果。</summary>
    public MeleePositionalFeasibilityResult Feasibility { get; init; }
}

/// <summary><see cref="PositionalExecutionCoordinator"/> 的单帧决策输出（栈上值类型，零堆分配）。</summary>
public readonly struct PositionalCoordinatorOutput
{
    /// <summary>当前帧状态机终态。</summary>
    public PositionalExecutionState State { get; init; }
    /// <summary>是否允许在平静帧激活 <c>PositionalSteer</c> 步行微调。</summary>
    public bool AllowCalmWalk { get; init; }
    /// <summary>是否确实正在执行身位步行承诺（供 <see cref="GlobalTrueNorthPlanner"/> 与世界提示广播）。</summary>
    public bool IsActivelyWalkingToPositional { get; init; }
    /// <summary>当前尚未到 1.4s 触发窗口、但到点后将由机制短距步行到位（抑制提前误交真北）。</summary>
    public bool MechanicsWillWalkWhenDue { get; init; }
    /// <summary>是否在无身位瞬发填充 GCD 末期向 Step[1] 预站位。</summary>
    public bool IsPrePositioningNextSlot { get; init; }
    /// <summary>是否处于玩家手动移动让权期（供真北规划器延后至末段插槽兜底）。</summary>
    public bool DeferToUserManualInput { get; init; }
    /// <summary>无身位填充预站位时生效的次级目标身位（其它情况恒为 <see cref="PositionalSide.Any"/>）。</summary>
    public PositionalSide EffectiveSecondarySide { get; init; }
    /// <summary>次级目标身位权重。</summary>
    public float EffectiveSecondaryWeight { get; init; }
    /// <summary>已锁定的平静帧身位步行锚点（XZ 平面）。</summary>
    public Vector2 CommittedWalkTargetXZ { get; init; }
    /// <summary>是否存在有效锁定步行锚点。</summary>
    public bool HasCommittedWalkTarget { get; init; }
}

/// <summary>
/// 近战身位执行协调状态机（单线程、热路径零堆分配）：
/// 统一裁决平静帧身位步行触发/保持/中止、4 人本小怪静默、避险后 0.5s 稳定期、
/// 手动移动 0.8s 让权期与真北承诺锁存，确保身位追逐永不压过机制安全或与真北互博。
/// </summary>
public sealed class PositionalExecutionCoordinator
{
    /// <summary>无未来威胁时的平静帧身位步行上限（yalms）。</summary>
    public const float CalmWalkMaxDistanceYalms = 3.5f;
    /// <summary>存在未来预告威胁时的平静帧身位步行上限（yalms）。</summary>
    public const float FutureHazardWalkMaxDistanceYalms = 2.0f;
    /// <summary>已进入步行承诺后的距离上限滞回余量（yalms），防止边界抖动打断步行。</summary>
    public const float CommittedWalkDistanceHysteresisYalms = 0.35f;
    /// <summary>主身位触发平静帧步行的最大提前窗口（毫秒）。</summary>
    public const int WalkTriggerLeadMs = 1_400;
    /// <summary>Maximum remaining filler time before pre-positioning.</summary>
    public const int InstantFillerStep0MaxEtaMs = 500;
    /// <summary>Maximum pre-position movement in yalms.</summary>
    public const float InstantFillerMaxWalkYalms = 2.2f;
    /// <summary>活跃威胁结束后的身位步行静默稳定期（毫秒）。</summary>
    public const long PostHazardSettleMs = 500L;
    /// <summary>玩家手动移动结束后的让权稳定期（毫秒）。</summary>
    public const long PostManualSettleMs = 800L;
    /// <summary>真北提交/规划承诺后的防回摆锁存时长（毫秒）。</summary>
    public const long TrueNorthCommitLatchMs = 1_500L;
    /// <summary>步行提前中止让位真北的末段穿插提前量（毫秒）。</summary>
    public const int EarlyAbortWeaveBufferMs = 150;
    /// <summary>启动平静帧身位步行所需的最小到达裕量（毫秒）。</summary>
    public const int WalkReachMarginMs = 350;
    /// <summary>步行中判定赶不上落点、需中止步行交真北的保护裕量（毫秒）。</summary>
    public const int WalkEarlyAbortMarginMs = 150;
    /// <summary>无身位瞬发填充预站位次级权重。</summary>
    public const float SecondaryPrePositionWeight = 2.6f;

    private PositionalExecutionState _state;
    private long _lastActiveHazardMs = long.MinValue;
    private long _lastManualOverrideMs = long.MinValue;
    private long _trueNorthCommittedUntilMs = long.MinValue;
    private ulong _trueNorthCommittedTargetId;
    private byte _trueNorthCommittedSide;
    private ulong _committedTargetId;
    private byte _committedSide;
    private Vector2 _committedWalkTargetXZ;
    private bool _hasCommittedWalk;
    private long _walkStartMs = long.MinValue;

    /// <summary>最近一帧状态机状态。</summary>
    public PositionalExecutionState State => _state;

    /// <summary>清空全部跨帧记忆（切区/团灭/脱战/停用时调用）。</summary>
    public void Reset()
    {
        _state = PositionalExecutionState.Idle;
        _lastActiveHazardMs = long.MinValue;
        _lastManualOverrideMs = long.MinValue;
        _trueNorthCommittedUntilMs = long.MinValue;
        _trueNorthCommittedTargetId = 0UL;
        _trueNorthCommittedSide = JobActionPositional.None;
        ClearWalkCommitment();
    }

    /// <summary>基于当帧几何可行性与上下文执行单帧状态迁移（零堆分配）。</summary>
    public PositionalCoordinatorOutput Evaluate(in PositionalCoordinatorInput input)
    {
        if (input.HasActiveHazardOrHardConstraint || input.HasUnexemptKnockbackOrMandatoryGoal)
            _lastActiveHazardMs = input.NowMs;
        if (input.IsUserManualOverride)
            _lastManualOverrideMs = input.NowMs;

        if (_committedTargetId != 0UL && input.TargetObjectId != _committedTargetId)
            ClearWalkCommitment();
        if (_trueNorthCommittedTargetId != 0UL
            && input.TargetObjectId != _trueNorthCommittedTargetId
            && !input.TrueNorthBuffActive
            && !input.RecentlyUsedTrueNorth)
        {
            ClearTrueNorthLatch();
        }

        var inPostHazardSettle = _lastActiveHazardMs != long.MinValue
            && input.NowMs >= _lastActiveHazardMs
            && (input.NowMs - _lastActiveHazardMs) < PostHazardSettleMs;
        var inPostManualSettle = _lastManualOverrideMs != long.MinValue
            && input.NowMs >= _lastManualOverrideMs
            && (input.NowMs - _lastManualOverrideMs) < PostManualSettleMs;

        // 1. 真全向/挂墙或真北 Buff 激活：彻底免除身位走位与真北消耗。
        if (!input.DirectionalParryActive && (input.IsTrulyOmnidirectional || input.TrueNorthBuffActive))
        {
            ClearWalkCommitment();
            _state = PositionalExecutionState.FreeOmniOrBuff;
            return new PositionalCoordinatorOutput { State = _state };
        }

        // 2. 玩家手动移动覆盖及释放后 0.8s 稳定期：完全让权给玩家，延后真北至末段穿插窗兜底。
        if (input.IsUserManualOverride || inPostManualSettle)
        {
            ClearWalkCommitment();
            _state = PositionalExecutionState.DeferToUser;
            return new PositionalCoordinatorOutput
            {
                State = _state,
                DeferToUserManualInput = true
            };
        }

        var primary = input.Plan.Primary;

        // 3. 机制、读条、引导定身、4 人本小怪、Boss 瞬态位移/甩头、避险后 0.5s 稳定期：身位全面让位。
        if (input.HasActiveHazardOrHardConstraint
            || input.HasUnexemptKnockbackOrMandatoryGoal
            || input.IsCastingOutsideSlidecast
            || input.IsMovementCancellingChannelActive
            || primary.IsCastGcd
            || input.MovementOrFacingLocked
            || !input.CanMechanicsSteerPositional
            || !input.TargetInAttackRing
            || inPostHazardSettle
            || input.IsNonBossDungeonTrash
            || input.BossMotionTransient)
        {
            ClearWalkCommitment();
            _state = PositionalExecutionState.DeferToMechanic;
            return new PositionalCoordinatorOutput { State = _state };
        }

        // 4. 真北在途或已锁存承诺：立即中止并禁止步行追身位。
        //    当 Step[0] 为无身位且 Step[1] 触发 EarlyWeaveNow 时，锁存侧为 None(0)，下拍主步骤进入身位时仍需保持该锁存。
        var activeTnLatch = input.RecentlyUsedTrueNorth
            || (input.CanUseTrueNorth
                && _trueNorthCommittedUntilMs != long.MinValue
                && input.NowMs >= _trueNorthCommittedUntilMs - TrueNorthCommitLatchMs
                && input.NowMs < _trueNorthCommittedUntilMs
                && _trueNorthCommittedTargetId == input.TargetObjectId
                && (!primary.HasPositional
                    || _trueNorthCommittedSide == JobActionPositional.None
                    || _trueNorthCommittedSide == primary.RequiredSide));
        if (!input.CanUseTrueNorth && !input.RecentlyUsedTrueNorth)
            ClearTrueNorthLatch();
        if (activeTnLatch)
        {
            ClearWalkCommitment();
            _state = PositionalExecutionState.CommittedTrueNorth;
            return new PositionalCoordinatorOutput { State = _state };
        }

        // 5. 当前主步骤存在身位要求（Step[0].HasPositional）。
        if (primary.HasPositional)
        {
            var requiredSide = primary.RequiredSide;
            var etaMs = Math.Max(0, primary.EtaMs);
            var wasWalkingSameStep = _hasCommittedWalk
                && _committedTargetId == input.TargetObjectId
                && _committedSide == requiredSide;
            var requiredSafeAtLanding = input.Feasibility.SafeSectorsAtNextPosMask == PositionalSectorMask.None
                || input.Feasibility.SafeSectorsAtNextPosMask.ContainsSide(requiredSide);

            // 5a. 双滞回角空间到位判定：
            //     - 静止起算用 3° 合法扇区（避免站在 3.5° 时无谓起步）；
            //     - 已在 CommittedWalk 步行中用 4.5° 满意停步带（避免在 3.01° 临界边沿停步抖动）。
            var satisfiedNow = requiredSafeAtLanding
                && (wasWalkingSameStep
                    ? input.IsWithinSatisfiedPrimarySector
                    : (input.Feasibility.TimeToReachRequiredMs == 0 || input.IsWithinLegalPrimarySector));
            if (satisfiedNow)
            {
                ClearWalkCommitment();
                _state = PositionalExecutionState.AlreadySatisfied;
                return new PositionalCoordinatorOutput { State = _state };
            }

            // 5a-finish. CommittedWalk 刚跨入 3° 合法扇区但尚未跨过 4.5° 停步线（3°..4.5° 收尾带）：
            //            此时 Feasibility.TimeToReachRequiredMs 已归零，必须沿既有步行承诺完成最后微步，绝不跌入 5d 误判为真北。
            if (wasWalkingSameStep && requiredSafeAtLanding && input.IsWithinLegalPrimarySector)
            {
                _state = PositionalExecutionState.CommittedWalk;
                return new PositionalCoordinatorOutput
                {
                    State = _state,
                    AllowCalmWalk = true,
                    IsActivelyWalkingToPositional = true,
                    CommittedWalkTargetXZ = _committedWalkTargetXZ,
                    HasCommittedWalkTarget = _hasCommittedWalk
                };
            }

            // 5b. 零损/低损安全重排：若备选身位已被推荐且当前已就位，无需步行也无需真北。
            if (primary.HasAlternate
                && input.Feasibility.RecommendedSide == primary.AlternateSide
                && primary.AlternatePenaltyPotency < primary.MissedPotency
                && input.Feasibility.SafeSectorsAtNextPosMask.ContainsSide(primary.AlternateSide)
                && (input.PlayerCurrentSide == primary.AlternateSide || input.Feasibility.TimeToReachAlternateMs == 0))
            {
                ClearWalkCommitment();
                _state = PositionalExecutionState.Reordered;
                return new PositionalCoordinatorOutput { State = _state };
            }

            // 5c. 步行 -> 真北提前让权：已进末段穿插前 EarlyAbortWeaveBufferMs 仍无法安全到位时，提前停步让规划器干净穿插真北。
            var timeToReqMs = input.Feasibility.TimeToReachRequiredMs;
            if (wasWalkingSameStep
                && etaMs <= input.WeaveWindowMs + EarlyAbortWeaveBufferMs
                && (timeToReqMs < 0
                    || !requiredSafeAtLanding
                    || (timeToReqMs + WalkEarlyAbortMarginMs + input.EstimatedRttMs) >= etaMs))
            {
                ClearWalkCommitment();
                _state = input.CanUseTrueNorth
                    ? PositionalExecutionState.CommittedTrueNorth
                    : PositionalExecutionState.AcceptMiss;
                return new PositionalCoordinatorOutput { State = _state };
            }

            // 5d. 平静帧短距步行准入校验（3.5y 无未来危险 / 2.0y 存在未来危险；1.4s 触发提前窗；到达裕量 350ms + RTT）。
            var maxWalkCap = input.HasFutureHazards ? FutureHazardWalkMaxDistanceYalms : CalmWalkMaxDistanceYalms;
            var effectiveWalkCap = wasWalkingSameStep ? maxWalkCap + CommittedWalkDistanceHysteresisYalms : maxWalkCap;
            var walkDist = input.Feasibility.WalkDistanceToRequiredYalms;
            var withinDistanceCap = walkDist > 0f && walkDist <= effectiveWalkCap;
            var reachableInTime = requiredSafeAtLanding
                && timeToReqMs > 0
                && (timeToReqMs + WalkReachMarginMs + input.EstimatedRttMs) < etaMs;
            var withinLeadWindow = wasWalkingSameStep || etaMs <= WalkTriggerLeadMs;

            if (withinDistanceCap && reachableInTime)
            {
                if (!withinLeadWindow)
                {
                    ClearWalkCommitment();
                    _state = PositionalExecutionState.Idle;
                    return new PositionalCoordinatorOutput
                    {
                        State = _state,
                        MechanicsWillWalkWhenDue = true
                    };
                }

                CommitWalkTarget(
                    input.TargetObjectId,
                    requiredSide,
                    input.Feasibility.HasBestSafePositionalPoint ? input.Feasibility.BestSafePositionalPointXZ : input.PlayerXZ,
                    input.Feasibility.HasBestSafePositionalPoint,
                    input.NowMs,
                    wasWalkingSameStep);
                _state = PositionalExecutionState.CommittedWalk;
                return new PositionalCoordinatorOutput
                {
                    State = _state,
                    AllowCalmWalk = true,
                    IsActivelyWalkingToPositional = true,
                    CommittedWalkTargetXZ = _committedWalkTargetXZ,
                    HasCommittedWalkTarget = _hasCommittedWalk
                };
            }

            ClearWalkCommitment();
            _state = input.CanUseTrueNorth
                ? PositionalExecutionState.CommittedTrueNorth
                : PositionalExecutionState.AcceptMiss;
            return new PositionalCoordinatorOutput { State = _state };
        }

        // Forecast two GCDs, but only walk during the last instant filler.
        if (!input.IsCasting
            && !input.HasFutureHazards
            && !primary.HasCastBeforeGcd
            && primary.EtaMs <= InstantFillerStep0MaxEtaMs
            && input.Feasibility.HorizonNextPosStepIndex == 1
            && input.Plan.TryGetStep(1, out var upcoming)
            && upcoming.HasPositional
            && !upcoming.HasCastBeforeGcd
            && !upcoming.IsCastGcd
            && input.Feasibility.TimeToReachHorizonRequiredMs > 0
            && input.Feasibility.TimeToReachHorizonRequiredMs + WalkReachMarginMs + input.EstimatedRttMs < upcoming.EtaMs)
        {
            var desiredSecByte = input.Feasibility.HorizonRecommendedSide is JobActionPositional.Rear or JobActionPositional.Flank
                ? input.Feasibility.HorizonRecommendedSide
                : upcoming.RequiredSide;
            var secSide = CombatValueField.PositionalSideFromByte(desiredSecByte);
            var hWalkDist = input.Feasibility.WalkDistanceToHorizonRequiredYalms;
            var wasPrePosWalk = _hasCommittedWalk
                && _committedTargetId == input.TargetObjectId
                && _committedSide == desiredSecByte;
            var prePosCap = wasPrePosWalk ? InstantFillerMaxWalkYalms + CommittedWalkDistanceHysteresisYalms : InstantFillerMaxWalkYalms;

            if (secSide != PositionalSide.Any
                && hWalkDist > 0f
                && hWalkDist <= prePosCap
                && input.Feasibility.SafeSectorsAtHorizonMask.ContainsSide(desiredSecByte))
            {
                CommitWalkTarget(
                    input.TargetObjectId,
                    desiredSecByte,
                    input.Feasibility.HasBestSafePositionalPoint ? input.Feasibility.BestSafePositionalPointXZ : input.PlayerXZ,
                    input.Feasibility.HasBestSafePositionalPoint,
                    input.NowMs,
                    wasPrePosWalk);
                _state = PositionalExecutionState.CommittedWalk;
                return new PositionalCoordinatorOutput
                {
                    State = _state,
                    AllowCalmWalk = true,
                    IsActivelyWalkingToPositional = true,
                    IsPrePositioningNextSlot = true,
                    EffectiveSecondarySide = secSide,
                    EffectiveSecondaryWeight = SecondaryPrePositionWeight,
                    CommittedWalkTargetXZ = _committedWalkTargetXZ,
                    HasCommittedWalkTarget = _hasCommittedWalk
                };
            }
        }

        ClearWalkCommitment();
        _state = PositionalExecutionState.Idle;
        return new PositionalCoordinatorOutput { State = _state };
    }

    /// <summary>同步当帧全局真北规划结果：一旦真北被激活或承诺，锁存 <see cref="TrueNorthCommitLatchMs"/> 防止后续帧回摆抢走位；若 EDF 决定留层则回落为 AcceptMiss。</summary>
    public void RecordPlannerFeedback(in MeleePositionalFeedback feedback, long nowMs)
    {
        if (!feedback.IsAvailable)
            return;

        if (feedback.TrueNorthDirective == TrueNorthDirectiveMode.HoldReservedForUpcomingLock
            && _state == PositionalExecutionState.CommittedTrueNorth)
        {
            ClearTrueNorthLatch();
            _state = PositionalExecutionState.AcceptMiss;
            return;
        }

        if (!feedback.TrueNorthActiveOrCommitted)
            return;

        ClearWalkCommitment();
        _trueNorthCommittedUntilMs = Math.Max(_trueNorthCommittedUntilMs, nowMs + TrueNorthCommitLatchMs);
        _trueNorthCommittedTargetId = feedback.TargetObjectId;
        _trueNorthCommittedSide = feedback.EffectiveDesiredSide;
        if (_state is not (PositionalExecutionState.DeferToMechanic or PositionalExecutionState.DeferToUser or PositionalExecutionState.FreeOmniOrBuff))
            _state = PositionalExecutionState.CommittedTrueNorth;
    }

    private void CommitWalkTarget(ulong targetId, byte side, Vector2 candidateXZ, bool hasCandidate, long nowMs, bool keepExistingIfClose)
    {
        _committedTargetId = targetId;
        _committedSide = side;
        if (!keepExistingIfClose || !_hasCommittedWalk)
        {
            _walkStartMs = nowMs;
            if (hasCandidate)
            {
                _committedWalkTargetXZ = candidateXZ;
                _hasCommittedWalk = true;
            }
            return;
        }

        if (hasCandidate && Vector2.Distance(_committedWalkTargetXZ, candidateXZ) > 0.35f)
            _committedWalkTargetXZ = candidateXZ;
    }

    private void ClearWalkCommitment()
    {
        _committedTargetId = 0UL;
        _committedSide = JobActionPositional.None;
        _committedWalkTargetXZ = Vector2.Zero;
        _hasCommittedWalk = false;
        _walkStartMs = long.MinValue;
    }

    private void ClearTrueNorthLatch()
    {
        _trueNorthCommittedUntilMs = long.MinValue;
        _trueNorthCommittedTargetId = 0UL;
        _trueNorthCommittedSide = JobActionPositional.None;
    }
}
