using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist.ACR.ReaperAI;

/// <summary>钐镰客零分配几何身位与末段插槽精准真北判定原语。</summary>
internal static class ReaperPositional
{
    /// <summary>自动真北默认末段插槽窗口（毫秒）：留给玩家在 GCD 前半段自然走位，末段仍站错身位再开启真北。</summary>
    internal const long DefaultTrueNorthWeaveWindowMs = MeleePositionalQuery.DefaultTrueNorthWeaveWindowMs;

    /// <summary>自动真北默认防抖窗口（毫秒）：防止高延迟下服务端状态未落地前连交第二层充能。</summary>
    internal const long DefaultTrueNorthDebounceMs = MeleePositionalQuery.DefaultTrueNorthDebounceMs;

    /// <summary>距离停手低于该阈值（毫秒）时不开启自动真北，避免浪费充能。</summary>
    internal const long DefaultTrueNorthMinDowntimeMs = MeleePositionalQuery.DefaultTrueNorthMinDowntimeMs;

    /// <inheritdoc cref="MeleePositionalQuery.EvaluatePlayerSector"/>
    public static byte EvaluatePlayerSector(in PlayerSnapshot player, in EntitySnapshot target) =>
        MeleePositionalQuery.EvaluatePlayerSector(in player, in target);

    /// <inheritdoc cref="MeleePositionalQuery.NeedsTrueNorth(in PlayerSnapshot, in EntitySnapshot, byte)"/>
    public static bool NeedsTrueNorth(in PlayerSnapshot player, in EntitySnapshot target, byte requiredPositional) =>
        MeleePositionalQuery.NeedsTrueNorth(in player, in target, requiredPositional);

    /// <inheritdoc cref="MeleePositionalQuery.NeedsTrueNorth(ICombatFrame, in EntitySnapshot, byte)"/>
    public static bool NeedsTrueNorth(ICombatFrame frame, in EntitySnapshot target, byte requiredPositional) =>
        MeleePositionalQuery.NeedsTrueNorth(frame, in target, requiredPositional);

    /// <inheritdoc cref="MeleePositionalQuery.CanWeaveTrueNorth"/>
    public static bool CanWeaveTrueNorth(
        ICombatFrame frame,
        in ActionCatalogEntry trueNorthAction,
        in EntitySnapshot target,
        long downtimeInMs = long.MaxValue,
        long? lateWeaveWindowMs = null,
        long debounceMs = DefaultTrueNorthDebounceMs) =>
        MeleePositionalQuery.CanWeaveTrueNorth(frame, in trueNorthAction, in target, downtimeInMs, lateWeaveWindowMs, debounceMs);

    /// <inheritdoc cref="MeleePositionalQuery.ShouldWeaveTrueNorth(ICombatFrame, in ActionCatalogEntry, in EntitySnapshot, byte, in MeleePositionalFeedback, long, long?, long)"/>
    public static bool ShouldWeaveTrueNorth(
        ICombatFrame frame,
        in ActionCatalogEntry trueNorthAction,
        in EntitySnapshot target,
        byte requiredPositional,
        in MeleePositionalFeedback feedback,
        long downtimeInMs = long.MaxValue,
        long? lateWeaveWindowMs = null,
        long debounceMs = DefaultTrueNorthDebounceMs) =>
        MeleePositionalQuery.ShouldWeaveTrueNorth(
            frame, in trueNorthAction, in target, requiredPositional, in feedback, downtimeInMs, lateWeaveWindowMs, debounceMs);

    /// <inheritdoc cref="MeleePositionalQuery.ShouldWeaveTrueNorth(ICombatFrame, in ActionCatalogEntry, in EntitySnapshot, in MeleePositionalPlan, in MeleePositionalFeedback, long, long?, long)"/>
    public static bool ShouldWeaveTrueNorth(
        ICombatFrame frame,
        in ActionCatalogEntry trueNorthAction,
        in EntitySnapshot target,
        in MeleePositionalPlan plan,
        in MeleePositionalFeedback feedback,
        long downtimeInMs = long.MaxValue,
        long? lateWeaveWindowMs = null,
        long debounceMs = DefaultTrueNorthDebounceMs) =>
        MeleePositionalQuery.ShouldWeaveTrueNorth(
            frame, in trueNorthAction, in target, in plan, in feedback, downtimeInMs, lateWeaveWindowMs, debounceMs);
}
