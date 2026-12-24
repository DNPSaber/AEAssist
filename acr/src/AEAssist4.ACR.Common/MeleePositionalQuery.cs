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
            || target.IsOmnidirectional == true)
        {
            target = default;
            return false;
        }

        return true;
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
            || target.IsOmnidirectional == true)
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
