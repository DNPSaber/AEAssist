using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.ACR.Common;

/// <summary>近战六职业共用的下一发 GCD 期望身位统一推导与几何身位扇区判定原语（零堆分配）。</summary>
public static class MeleePositionalQuery
{
    /// <inheritdoc cref="JobActionPositional.DefaultTrueNorthWeaveWindowMs"/>
    public const long DefaultTrueNorthWeaveWindowMs = JobActionPositional.DefaultTrueNorthWeaveWindowMs;

    /// <inheritdoc cref="JobActionPositional.DefaultTrueNorthWeaveMarginMs"/>
    public const long DefaultTrueNorthWeaveMarginMs = JobActionPositional.DefaultTrueNorthWeaveMarginMs;

    /// <inheritdoc cref="JobActionPositional.DefaultTrueNorthDebounceMs"/>
    public const long DefaultTrueNorthDebounceMs = JobActionPositional.DefaultTrueNorthDebounceMs;

    /// <inheritdoc cref="JobActionPositional.DefaultTrueNorthMinDowntimeMs"/>
    public const long DefaultTrueNorthMinDowntimeMs = JobActionPositional.DefaultTrueNorthMinDowntimeMs;

    /// <summary>判断目标是否为真全向单位（<c>BNpcBase.IsOmnidirectional</c> 或正持有状态 3808“免除方向要求”）。</summary>
    private static bool IsTargetOmnidirectional(ICombatFrame frame, in EntitySnapshot target) =>
        target.IsOmnidirectional == true
        || (target.ObjectId != 0UL
            && FrameQuery.HasStatus(in frame, target.ObjectId, JobActionPositional.OmnidirectionalStatusId));

    /// <summary>
    /// 校验当前帧是否满足身位预测前提：已进战、非 PvP、玩家存活、未持真北状态、
    /// 存在合法可攻击主目标且目标存活并具有身位方向（非全向单位）。
    /// </summary>
    public static bool CanEvaluate(ICombatFrame frame, uint trueNorthStatusId, out EntitySnapshot target)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Encounter.InCombat != true
            || frame.Encounter.IsPvp == true
            || frame.Player.IsDead == true
            || (trueNorthStatusId != 0
                && StatusQuery.HasActiveStatus(frame, frame.Player.ObjectId, trueNorthStatusId))
            || !TargetQuery.TryAttackTarget(frame, out target, out _)
            || target.IsDead == true
            || IsTargetOmnidirectional(frame, in target))
        {
            target = default;
            return false;
        }

        return true;
    }

    /// <summary>
    /// 校验当前帧是否满足发布多步 <see cref="MeleePositionalPlan"/> 的前提：
    /// 允许真北状态已激活（此时仍发布后续 8 步计划并置 <see cref="MeleePositionalPlanFlags.TrueNorthBuffActive"/>，
    /// 供全局真北规划器与机制协同推演真北 10s 之后的身位）。
    /// </summary>
    public static bool CanEvaluateForPlan(
        ICombatFrame frame,
        out EntitySnapshot target,
        out bool trueNorthBuffActive,
        float? maxRangeYalms = null)
    {
        ArgumentNullException.ThrowIfNull(frame);
        trueNorthBuffActive = false;
        if (frame.Encounter.InCombat != true
            || frame.Encounter.IsPvp == true
            || frame.Player.IsDead == true
            || !TargetQuery.TryAttackTarget(frame, out target, out _, maxRangeYalms)
            || target.IsDead == true
            || IsTargetOmnidirectional(frame, in target))
        {
            target = default;
            return false;
        }

        trueNorthBuffActive = StatusQuery.HasActiveStatus(frame, frame.Player.ObjectId, JobActionPositional.TrueNorthStatusId);
        return true;
    }

    /// <summary>读取当前帧下一发 GCD 剩余毫秒（钳位至非负 32 位整数）。</summary>
    public static int NextGcdEtaMs(ICombatFrame frame) =>
        (int)Math.Clamp(frame.ExecutionWindow.GcdRemainingMs ?? 0L, 0L, 30_000L);

    /// <summary>读取当前帧有效 GCD 周期毫秒（缺失时回退默认值）。</summary>
    public static int EffectiveGcdDurationMs(ICombatFrame frame, int fallbackMs = 2_500) =>
        (int)Math.Clamp(frame.ExecutionWindow.GcdDurationMs is > 0 and { } ms ? ms : fallbackMs, 1_000L, 4_000L);

    /// <summary>
    /// 结合机制/规划器反馈推荐与本地站位，在两个可重排对立身位（<paramref name="preferredSide"/> / <paramref name="alternateSide"/>）间给出安全倾向。
    /// 机制反馈可用且允许安全重排时优先采纳 <see cref="MeleePositionalFeedback.RecommendedSide"/> 与预测安全扇区；
    /// 反馈不可用（如 BMR 或未启用机制模块）时，若玩家当前已站在 <paramref name="alternateSide"/> 则就地选用以减少无效走位。
    /// </summary>
    public static bool TryGetRecommendedSide(
        ICombatFrame frame,
        in EntitySnapshot target,
        byte preferredSide,
        byte alternateSide,
        out byte chosenSide)
    {
        var feedback = frame.WorldHints.MeleePositional;
        if (TryGetRecommendedSide(in feedback, target.ObjectId, preferredSide, alternateSide, out chosenSide))
            return true;

        if (!feedback.IsAvailable && JobActionPositional.IsPositionalSide(preferredSide) && JobActionPositional.IsPositionalSide(alternateSide) && preferredSide != alternateSide)
        {
            var currentSector = EvaluatePlayerSector(frame.Player, in target);
            if (currentSector == alternateSide)
            {
                chosenSide = alternateSide;
                return true;
            }
        }

        chosenSide = JobActionPositional.None;
        return false;
    }

    /// <summary>
    /// 仅依据宿主发布的 <see cref="MeleePositionalFeedback"/> 在首选与备选身位间决策安全重排方向（零堆分配）。
    /// </summary>
    public static bool TryGetRecommendedSide(
        in MeleePositionalFeedback feedback,
        ulong targetObjectId,
        byte preferredSide,
        byte alternateSide,
        out byte chosenSide)
    {
        chosenSide = JobActionPositional.None;
        if (!JobActionPositional.IsPositionalSide(preferredSide)
            || !JobActionPositional.IsPositionalSide(alternateSide)
            || preferredSide == alternateSide
            || !feedback.IsAvailable
            || (feedback.TargetObjectId != 0 && feedback.TargetObjectId != targetObjectId)
            || feedback.IsWallOrGeometricallyOmni)
        {
            return false;
        }

        if (feedback.CanReorderSafely && feedback.RecommendedSide == alternateSide)
        {
            chosenSide = alternateSide;
            return true;
        }

        if (feedback.RecommendedSide == preferredSide)
        {
            chosenSide = preferredSide;
            return true;
        }

        if (feedback.SafeSectorsAtNextPosMask != PositionalSectorMask.None)
        {
            var preferredSafe = feedback.IsSideSafeAtNextPos(preferredSide);
            var alternateSafe = feedback.IsSideSafeAtNextPos(alternateSide);
            if (!preferredSafe && alternateSafe)
            {
                chosenSide = alternateSide;
                return true;
            }

            if (preferredSafe && !alternateSafe)
            {
                chosenSide = preferredSide;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 面向非身位起手分支（如武士刃风→阵风/士风、蝰蛇钢牙→疾速/猛袭牙）的前瞻安全分支推荐（零堆分配）：
    /// 优先采纳宿主 8 步前瞻发布的 <see cref="MeleePositionalFeedback.HorizonRecommendedSide"/> 与 <see cref="MeleePositionalFeedback.SafeSectorsAtHorizonMask"/>，
    /// 未提供视界字段时回退 <see cref="TryGetRecommendedSide(ICombatFrame, in EntitySnapshot, byte, byte, out byte)"/>。
    /// </summary>
    public static bool TryGetHorizonRecommendedSide(
        ICombatFrame frame,
        in EntitySnapshot target,
        byte preferredSide,
        byte alternateSide,
        out byte chosenSide)
    {
        var feedback = frame.WorldHints.MeleePositional;
        if (TryGetHorizonRecommendedSide(in feedback, target.ObjectId, preferredSide, alternateSide, out chosenSide))
            return true;

        return TryGetRecommendedSide(frame, in target, preferredSide, alternateSide, out chosenSide);
    }

    /// <summary>
    /// 仅依据 <see cref="MeleePositionalFeedback"/> 前瞻视界字段（<see cref="MeleePositionalFeedback.HorizonRecommendedSide"/> /
    /// <see cref="MeleePositionalFeedback.SafeSectorsAtHorizonMask"/>）决策分支重排方向；缺失时回退单步推荐。
    /// </summary>
    public static bool TryGetHorizonRecommendedSide(
        in MeleePositionalFeedback feedback,
        ulong targetObjectId,
        byte preferredSide,
        byte alternateSide,
        out byte chosenSide)
    {
        chosenSide = JobActionPositional.None;
        if (!JobActionPositional.IsPositionalSide(preferredSide)
            || !JobActionPositional.IsPositionalSide(alternateSide)
            || preferredSide == alternateSide
            || !feedback.IsAvailable
            || (feedback.TargetObjectId != 0 && feedback.TargetObjectId != targetObjectId)
            || feedback.IsWallOrGeometricallyOmni)
        {
            return false;
        }

        if (feedback.HorizonRecommendedSide == alternateSide)
        {
            chosenSide = alternateSide;
            return true;
        }

        if (feedback.HorizonRecommendedSide == preferredSide)
        {
            chosenSide = preferredSide;
            return true;
        }

        if (feedback.SafeSectorsAtHorizonMask != PositionalSectorMask.None)
        {
            var preferredSafe = feedback.IsSideSafeAtHorizon(preferredSide);
            var alternateSafe = feedback.IsSideSafeAtHorizon(alternateSide);
            if (!preferredSafe && alternateSafe)
            {
                chosenSide = alternateSide;
                return true;
            }

            if (preferredSafe && !alternateSafe)
            {
                chosenSide = preferredSide;
                return true;
            }
        }

        return TryGetRecommendedSide(in feedback, targetObjectId, preferredSide, alternateSide, out chosenSide);
    }

    /// <summary>
    /// 判断自身增益技能“真北”在当前与目标的距离及贴近状态下是否允许穿插：
    /// 近战圈内直接放行；脱离近战但在 8 码内正在走回近战圈、或宿主规划器明确下发 <see cref="TrueNorthDirectiveMode.WeaveNow"/> /
    /// <see cref="TrueNorthDirectiveMode.EarlyWeaveNow"/> 时同样放行，避免躲完月环/钢铁走回途中错失真北窗口。
    /// </summary>
    public static bool CanWeaveSelfBuffTrueNorthInRange(
        bool withinMelee,
        float? distanceYalms,
        bool approachingMeleeSoon,
        in MeleePositionalFeedback feedback,
        ulong targetObjectId,
        float maxApproachRangeYalms = 8.0f)
    {
        if (withinMelee)
            return true;

        if (distanceYalms is not { } dist || !float.IsFinite(dist) || dist > maxApproachRangeYalms)
            return false;

        if (approachingMeleeSoon)
            return true;

        return feedback.IsAvailable
            && (feedback.TargetObjectId == 0 || feedback.TargetObjectId == targetObjectId)
            && feedback.TrueNorthDirective is TrueNorthDirectiveMode.WeaveNow or TrueNorthDirectiveMode.EarlyWeaveNow;
    }

    /// <summary>判断宿主全局真北规划器是否对当前目标下发了爆发期提前穿插指令（<see cref="TrueNorthDirectiveMode.EarlyWeaveNow"/>）。</summary>
    public static bool IsEarlyWeaveTrueNorthRequested(
        ICombatFrame frame,
        in EntitySnapshot target,
        in MeleePositionalFeedback feedback) =>
        frame.AutoTrueNorthEnabled
        && feedback.IsAvailable
        && (feedback.TargetObjectId == 0 || feedback.TargetObjectId == target.ObjectId)
        && feedback.TrueNorthDirective == TrueNorthDirectiveMode.EarlyWeaveNow;

    /// <summary>
    /// 基于完整 8 步 <see cref="MeleePositionalPlan"/> 的统一真北释放裁决（零堆分配）：
    /// 支持在 <see cref="TrueNorthDirectiveMode.EarlyWeaveNow"/> 且 <c>Step[0]</c> 无身位、<c>Step[1]</c> 为允许真北的身位技时提前一拍穿插真北；
    /// 并将 <see cref="MeleePositionalFeedback.CanReorderSafely"/> 严格限定于 <c>Step[0]</c> 具备备选身位分支时，防止后续步可重排误抑制已锁定首拍的真北。
    /// </summary>
    public static bool ShouldWeaveTrueNorth(
        ICombatFrame frame,
        in ActionCatalogEntry trueNorthAction,
        in EntitySnapshot target,
        in MeleePositionalPlan plan,
        in MeleePositionalFeedback feedback,
        long downtimeInMs = long.MaxValue,
        long? lateWeaveWindowMs = null,
        long debounceMs = DefaultTrueNorthDebounceMs)
    {
        if (plan.TrueNorthBuffActive || !plan.HasSteps)
            return false;

        var primary = plan.Primary;
        var feedbackApplies = feedback.IsAvailable
            && (feedback.TargetObjectId == 0 || feedback.TargetObjectId == target.ObjectId);

        if (feedbackApplies && feedback.TrueNorthDirective == TrueNorthDirectiveMode.EarlyWeaveNow)
        {
            var hasEarlyTarget = (primary.HasPositional && primary.AllowsTrueNorth)
                || (!primary.HasPositional
                    && plan.TryGetStep(1, out var nextStep)
                    && nextStep.HasPositional
                    && nextStep.AllowsTrueNorth);
            if (!hasEarlyTarget)
                return false;

            return CanWeaveTrueNorthForDirective(
                frame,
                in trueNorthAction,
                in target,
                in feedback,
                downtimeInMs,
                lateWeaveWindowMs,
                debounceMs);
        }

        if (!primary.HasPositional || !primary.AllowsTrueNorth)
            return false;

        if (feedbackApplies)
        {
            if (feedback.IsWallOrGeometricallyOmni
                || feedback.TrueNorthDirective is TrueNorthDirectiveMode.HoldMechanicsWillArrive
                    or TrueNorthDirectiveMode.HoldReservedForUpcomingLock
                    or TrueNorthDirectiveMode.SuppressDowntimeOrOmni)
            {
                return false;
            }

            if (feedback.TrueNorthDirective == TrueNorthDirectiveMode.WeaveNow)
            {
                return CanWeaveTrueNorth(
                    frame,
                    in trueNorthAction,
                    in target,
                    downtimeInMs,
                    lateWeaveWindowMs,
                    debounceMs);
            }

            if (feedback.CanReorderSafely && primary.HasAlternate)
                return false;

            if (!CanWeaveTrueNorth(frame, in trueNorthAction, in target, downtimeInMs, lateWeaveWindowMs, debounceMs))
                return false;

            var effectiveSide = JobActionPositional.IsPositionalSide(feedback.EffectiveDesiredSide)
                ? feedback.EffectiveDesiredSide
                : primary.RequiredSide;
            return NeedsTrueNorth(frame, in target, effectiveSide);
        }

        var standaloneSide = primary.RequiredSide;
        if (primary.HasAlternate
            && primary.AlternatePenaltyPotency == 0
            && EvaluatePlayerSector(frame.Player, in target) == primary.AlternateSide)
        {
            standaloneSide = primary.AlternateSide;
        }

        return CanWeaveTrueNorth(frame, in trueNorthAction, in target, downtimeInMs, lateWeaveWindowMs, debounceMs)
            && NeedsTrueNorth(frame, in target, standaloneSide);
    }

    /// <summary>
    /// 面向全局真北协同指令的统一真北释放裁决（零堆分配）：
    /// <list type="bullet">
    /// <item>当 <paramref name="feedback"/> 可用且针对当前目标时：
    /// <see cref="TrueNorthDirectiveMode.SuppressDowntimeOrOmni"/> / <see cref="TrueNorthDirectiveMode.HoldMechanicsWillArrive"/> / <see cref="TrueNorthDirectiveMode.HoldReservedForUpcomingLock"/> 严格抑制；
    /// <see cref="TrueNorthDirectiveMode.EarlyWeaveNow"/> 放宽末段窗口要求（有空闲插槽即穿插）；
    /// <see cref="TrueNorthDirectiveMode.WeaveNow"/> 按末段窗口立即释放；
    /// <see cref="TrueNorthDirectiveMode.None"/> 且 <see cref="MeleePositionalFeedback.CanReorderSafely"/> 时跳过真北（改走安全重排零消耗），
    /// 否则以 <see cref="MeleePositionalFeedback.EffectiveDesiredSide"/> 回退常规几何判定。</item>
    /// <item>当 <paramref name="feedback"/> 不可用（未启用机制或使用 BMR）时，完全保持既有 <see cref="CanWeaveTrueNorth"/> + <see cref="NeedsTrueNorth(ICombatFrame, in EntitySnapshot, byte)"/> 行为。</item>
    /// </list>
    /// </summary>
    public static bool ShouldWeaveTrueNorth(
        ICombatFrame frame,
        in ActionCatalogEntry trueNorthAction,
        in EntitySnapshot target,
        byte requiredPositional,
        in MeleePositionalFeedback feedback,
        long downtimeInMs = long.MaxValue,
        long? lateWeaveWindowMs = null,
        long debounceMs = DefaultTrueNorthDebounceMs)
    {
        if (!JobActionPositional.IsPositionalSide(requiredPositional))
            return false;

        if (!CanWeaveTrueNorthForDirective(frame, in trueNorthAction, in target, in feedback, downtimeInMs, lateWeaveWindowMs, debounceMs))
            return false;

        if (feedback.IsAvailable && (feedback.TargetObjectId == 0 || feedback.TargetObjectId == target.ObjectId))
        {
            if (feedback.TrueNorthDirective is TrueNorthDirectiveMode.WeaveNow or TrueNorthDirectiveMode.EarlyWeaveNow)
                return true;

            if (feedback.TrueNorthDirective is TrueNorthDirectiveMode.HoldMechanicsWillArrive
                or TrueNorthDirectiveMode.HoldReservedForUpcomingLock
                or TrueNorthDirectiveMode.SuppressDowntimeOrOmni
                || feedback.CanReorderSafely)
            {
                return false;
            }

            var effectiveSide = JobActionPositional.IsPositionalSide(feedback.EffectiveDesiredSide)
                ? feedback.EffectiveDesiredSide
                : requiredPositional;
            return NeedsTrueNorth(frame, in target, effectiveSide);
        }

        return NeedsTrueNorth(frame, in target, requiredPositional);
    }

    /// <summary>
    /// 协同指令感知的真北预检：与 <see cref="CanWeaveTrueNorth"/> 一致，但在收到抑制/暂缓或安全重排反馈时直接拒绝，
    /// 在收到 <see cref="TrueNorthDirectiveMode.EarlyWeaveNow"/> 指令时允许在任意空闲能力技插槽提前穿插。
    /// </summary>
    public static bool CanWeaveTrueNorthForDirective(
        ICombatFrame frame,
        in ActionCatalogEntry trueNorthAction,
        in EntitySnapshot target,
        in MeleePositionalFeedback feedback,
        long downtimeInMs = long.MaxValue,
        long? lateWeaveWindowMs = null,
        long debounceMs = DefaultTrueNorthDebounceMs)
    {
        var feedbackApplies = feedback.IsAvailable
            && (feedback.TargetObjectId == 0 || feedback.TargetObjectId == target.ObjectId);
        if (feedbackApplies)
        {
            if (feedback.IsWallOrGeometricallyOmni
                || feedback.TrueNorthDirective is TrueNorthDirectiveMode.HoldMechanicsWillArrive
                    or TrueNorthDirectiveMode.HoldReservedForUpcomingLock
                    or TrueNorthDirectiveMode.SuppressDowntimeOrOmni
                || (feedback.TrueNorthDirective == TrueNorthDirectiveMode.None && feedback.CanReorderSafely))
            {
                return false;
            }
        }

        var effectiveLateWeaveWindowMs = feedbackApplies && feedback.TrueNorthDirective == TrueNorthDirectiveMode.EarlyWeaveNow
            ? long.MaxValue
            : lateWeaveWindowMs;

        return CanWeaveTrueNorth(frame, in trueNorthAction, in target, downtimeInMs, effectiveLateWeaveWindowMs, debounceMs);
    }

    /// <summary>
    /// 在通过 <see cref="CanEvaluate"/> 前提后，从前瞻预测出的 GCD 决策解析实际动作 ID，
    /// 返回 <see cref="JobActionPositional.Of(uint)"/> 对应的身位常量或 <see cref="JobActionPositional.None"/>。
    /// </summary>
    public static byte FromPredictedGcd(
        ICombatFrame frame,
        uint trueNorthStatusId,
        in ResolverResult predictedGcd)
    {
        if (!CanEvaluate(frame, trueNorthStatusId, out _)
            || predictedGcd.Outcome != ResolverOutcome.Execute
            || predictedGcd.Intent.Kind != ActionKind.Gcd)
        {
            return JobActionPositional.None;
        }

        return FrameQuery.Action(frame, predictedGcd.Intent.ActionKey)?.ResolvedId is { } resolvedId
            ? JobActionPositional.Of(resolvedId)
            : JobActionPositional.None;
    }

    /// <inheritdoc cref="JobActionPositional.EvaluatePlayerSector"/>
    public static byte EvaluatePlayerSector(in PlayerSnapshot player, in EntitySnapshot target) =>
        JobActionPositional.EvaluatePlayerSector(in player, in target);

    /// <inheritdoc cref="JobActionPositional.NeedsTrueNorth(in PlayerSnapshot, in EntitySnapshot, byte)"/>
    public static bool NeedsTrueNorth(in PlayerSnapshot player, in EntitySnapshot target, byte requiredPositional) =>
        JobActionPositional.NeedsTrueNorth(in player, in target, requiredPositional);

    /// <inheritdoc cref="JobActionPositional.NeedsTrueNorth(in PlayerSnapshot, in EntitySnapshot, byte, in WorldHints, long)"/>
    public static bool NeedsTrueNorth(ICombatFrame frame, in EntitySnapshot target, byte requiredPositional)
    {
        if (IsTargetOmnidirectional(frame, in target))
            return false;

        var worldHints = frame.WorldHints;
        return JobActionPositional.NeedsTrueNorth(
            frame.Player,
            in target,
            requiredPositional,
            in worldHints,
            Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0));
    }

    /// <inheritdoc cref="JobActionPositional.ComputeTrueNorthWeaveWindowMs"/>
    public static long ComputeTrueNorthWeaveWindowMs(
        in ExecutionWindow window,
        long weaveMarginMs = DefaultTrueNorthWeaveMarginMs) =>
        JobActionPositional.ComputeTrueNorthWeaveWindowMs(in window, weaveMarginMs);

    /// <summary>
    /// 快速预检当前帧是否满足宿主自动真北总开关、处于可穿插的末段窗口且技能就绪（零堆分配，不触发 GCD 前瞻）。
    /// </summary>
    public static bool CanWeaveTrueNorth(
        ICombatFrame frame,
        in ActionCatalogEntry trueNorthAction,
        in EntitySnapshot target,
        long downtimeInMs = long.MaxValue,
        long? lateWeaveWindowMs = null,
        long debounceMs = DefaultTrueNorthDebounceMs)
    {
        if (!frame.AutoTrueNorthEnabled
            || frame.Encounter.InCombat != true
            || frame.Encounter.IsPvp == true
            || frame.Player.IsDead == true
            || target.IsDead == true
            || IsTargetOmnidirectional(frame, in target))
        {
            return false;
        }

        var effectiveDowntimeMs = downtimeInMs;
        if (frame.WorldHints.IsAvailable && frame.WorldHints.NextDowntimeInMs is >= 0 and var hintDowntimeMs)
            effectiveDowntimeMs = Math.Min(effectiveDowntimeMs, hintDowntimeMs);

        if (effectiveDowntimeMs < DefaultTrueNorthMinDowntimeMs)
            return false;

        var executionWindow = frame.ExecutionWindow;
        var effectiveWeaveWindowMs = lateWeaveWindowMs ?? ComputeTrueNorthWeaveWindowMs(in executionWindow);
        if (executionWindow.RemainingWeaveCapacity < 1
            || (executionWindow.GcdRemainingMs ?? 0) > effectiveWeaveWindowMs)
        {
            return false;
        }

        if (StatusQuery.HasActiveStatus(frame, frame.Player.ObjectId, JobActionPositional.TrueNorthStatusId)
            || PendingEffectQuery.IsActionOnDebounce(frame, trueNorthAction.Key, debounceMs))
        {
            return false;
        }

        return ActionReadyQuery.IsReady(frame, in trueNorthAction);
    }
}
