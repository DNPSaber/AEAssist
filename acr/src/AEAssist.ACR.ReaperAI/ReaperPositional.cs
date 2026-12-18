using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist.ACR.ReaperAI;

/// <summary>钐镰客零分配几何身位与末段插槽精准真北判定原语。</summary>
internal static class ReaperPositional
{
    private const float QuarterPi = MathF.PI * 0.25f;
    private const float ThreeQuarterPi = MathF.PI * 0.75f;

    /// <summary>自动真北默认末段插槽窗口（毫秒）：留给玩家在 GCD 前半段自然走位，末段仍站错身位再开启真北。</summary>
    internal const long DefaultTrueNorthWeaveWindowMs = 950;

    /// <summary>自动真北默认防抖窗口（毫秒）：防止高延迟下服务端状态未落地前连交第二层充能。</summary>
    internal const long DefaultTrueNorthDebounceMs = 1_500;

    /// <summary>距离停手低于该阈值（毫秒）时不开启自动真北，避免浪费充能。</summary>
    internal const long DefaultTrueNorthMinDowntimeMs = 1_500;

    /// <summary>
    /// 计算玩家相对目标面向所在的 FF14 身位扇区：
    /// 正面 <c>[0°, 45°]</c> → <see cref="JobActionPositional.Front"/>，
    /// 背面 <c>[135°, 180°]</c> → <see cref="JobActionPositional.Rear"/>，
    /// 侧面 <c>(45°, 135°)</c> → <see cref="JobActionPositional.Flank"/>；
    /// 坐标或面向不可用、与圆心重合或含非有限值时返回 <see cref="JobActionPositional.None"/>。
    /// </summary>
    public static byte EvaluatePlayerSector(in PlayerSnapshot player, in EntitySnapshot target)
    {
        if (player.PositionYalms is not { } playerPos
            || target.PositionYalms is not { } targetPos
            || target.FacingRadians is not { } targetFacing
            || !Geometry.TryBearing(targetPos, playerPos, out var bearingFromTarget)
            || !Geometry.TryShortestTurn(targetFacing, bearingFromTarget, out var delta))
        {
            return JobActionPositional.None;
        }

        var absDelta = MathF.Abs(delta);
        if (absDelta >= ThreeQuarterPi)
            return JobActionPositional.Rear;
        if (absDelta <= QuarterPi)
            return JobActionPositional.Front;
        return JobActionPositional.Flank;
    }

    /// <summary>
    /// 判断玩家当前几何站位是否未满足下一发战技所需身位；
    /// 对全向目标、无身位技能或几何不可用场景保守返回 <c>false</c>。
    /// </summary>
    public static bool NeedsTrueNorth(in PlayerSnapshot player, in EntitySnapshot target, byte requiredPositional)
    {
        if (requiredPositional is not (JobActionPositional.Rear or JobActionPositional.Flank)
            || target.IsOmnidirectional == true)
        {
            return false;
        }

        var currentSector = EvaluatePlayerSector(in player, in target);
        return currentSector != JobActionPositional.None && currentSector != requiredPositional;
    }

    /// <summary>
    /// 快速预检当前帧是否处于可穿插自动真北的末段窗口且技能就绪（零堆分配，不触发 GCD 前瞻）。
    /// </summary>
    public static bool CanWeaveTrueNorth(
        ICombatFrame frame,
        in ActionCatalogEntry trueNorthAction,
        in EntitySnapshot target,
        long downtimeInMs = long.MaxValue,
        long lateWeaveWindowMs = DefaultTrueNorthWeaveWindowMs,
        long debounceMs = DefaultTrueNorthDebounceMs)
    {
        if (frame.Encounter.InCombat != true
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

        if (frame.ExecutionWindow.RemainingWeaveCapacity < 1
            || (frame.ExecutionWindow.GcdRemainingMs ?? 0) > lateWeaveWindowMs)
        {
            return false;
        }

        if (FrameQuery.Status(frame, frame.Player.ObjectId, JobActionPositional.TrueNorthStatusId) is { RemainingMs: null or > 0 }
            || PendingEffectQuery.IsActionOnDebounce(frame, trueNorthAction.Key, debounceMs))
        {
            return false;
        }

        return ActionReadyQuery.IsReady(frame, in trueNorthAction);
    }
}
