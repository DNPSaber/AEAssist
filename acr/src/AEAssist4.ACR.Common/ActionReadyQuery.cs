using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>统一的技能就绪、AoE 禁用与替换/升级 ID 校验查询（零堆分配）。</summary>
public static class ActionReadyQuery
{
    /// <summary>开启保留突进后，只有确认还剩至少两层时才能自动消耗一层。</summary>
    public static bool CanSpendTankDashCharge(ICallbackContext? context, byte? charges) =>
        charges is > 1 || !SettingQuery.ReadBoolOrDefault(context, MobilitySettingKeys.ReserveDash, false);

    /// <summary>常规 GCD 回调内，检查该敌对 GCD 对指定（或当前）目标是否因连续本地拒绝而短暂让位。</summary>
    public static bool IsGcdRetryDeferred(
        ICombatFrame frame,
        in ActionCatalogEntry entry,
        ulong? targetObjectId = null)
    {
        if (entry.Kind != ActionKind.Gcd || entry.TargetCompatibility != ActionTargetCompatibility.Hostile)
            return false;

        var targetId = targetObjectId ?? frame.CurrentTarget.ObjectId;
        return targetId is > 0 and var id && frame.IsGcdRetryDeferred(entry.Key, id);
    }

    /// <summary>检查动作就绪、AoE 开关与声明的精确 ID 约束，命中时输出实时动作 ID。</summary>
    public static bool TryReadyResolved(
        ActionStateSnapshot? state,
        in ActionCatalogEntry entry,
        bool aoeDisabled,
        out uint resolvedId)
    {
        if (state is { Availability: Availability.Available, IsUnlocked: true, IsUsable: true, ResolvedId: { } actual }
            && (!entry.RequiresExactActionId || actual == entry.CanonicalId)
            && (!aoeDisabled || !entry.HasOffensiveAoe(actual)))
        {
            resolvedId = actual;
            return true;
        }

        resolvedId = 0;
        return false;
    }

    /// <summary>检查动作就绪、AoE 开关、精确 ID 约束与常规 GCD 连续本地拒绝退避，命中时输出实时动作 ID。</summary>
    public static bool TryReadyResolved(
        ICombatFrame frame,
        ActionStateSnapshot? state,
        in ActionCatalogEntry entry,
        bool aoeDisabled,
        out uint resolvedId,
        ulong? targetObjectId = null,
        bool ignoreGcdRetryDeferral = false)
    {
        if ((!ignoreGcdRetryDeferral && IsGcdRetryDeferred(frame, in entry, targetObjectId))
            || !TryReadyResolved(state, in entry, aoeDisabled, out resolvedId))
        {
            resolvedId = 0;
            return false;
        }

        return true;
    }

    /// <summary>检查动作在当前帧是否就绪、遵守 AoE 开关，且在不要求替换解析时与规范 ID 一致。</summary>
    public static bool IsReady(ICombatFrame frame, in ActionCatalogEntry entry) =>
        TryReadyResolved(frame, FrameQuery.Action(frame, entry.Key), entry, frame.AoeDisabled, out var resolvedId)
        && (entry.RequiresReplacementResolution || resolvedId == entry.CanonicalId);

    /// <summary>
    /// 检查命名命令触发的动作是否已解锁且冷却/资源就绪（允许在 GCD 动画锁或读条期间提前入队，交由宿主 3 秒优先级请求窗口穿插）。
    /// </summary>
    public static bool IsOffCooldownForCommand(ICombatFrame frame, in ActionCatalogEntry entry) =>
        FrameQuery.Action(frame, entry.Key) is
        {
            Availability: Availability.Available,
            IsUnlocked: true,
            ResolvedId: > 0 and var resolvedId
        } state
        && (resolvedId == entry.CanonicalId || entry.RequiresReplacementResolution && !entry.RequiresExactActionId)
        && (!frame.AoeDisabled || !entry.HasOffensiveAoe(resolvedId))
        && (state.IsUsable == true || (state.IsOffCooldown == true && state.IsResourceSufficient != false));

    /// <summary>检查动作是否已解锁且满足可选原生目标准入，命中时输出解析后的实际动作 ID。</summary>
    public static bool TryUnlockedResolved(
        ActionStateSnapshot? state,
        out uint resolvedId,
        ulong? nativeTargetObjectId = null)
    {
        if (state is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: { } actual }
            && AcceptsNativeTarget(state, nativeTargetObjectId))
        {
            resolvedId = actual;
            return true;
        }

        resolvedId = 0;
        return false;
    }

    /// <summary>检查动作在指定截止时间内冷却是否就绪，以及精确 ID、可选资源、AoE 开关与原生目标准入。</summary>
    public static bool TryReadyByResolved(
        ActionStateSnapshot? state,
        in ActionCatalogEntry entry,
        long deadlineMs,
        bool aoeDisabled,
        out uint resolvedId,
        ulong? nativeTargetObjectId = null,
        bool requireResources = true)
    {
        if (state is
            {
                Availability: Availability.Available,
                IsUnlocked: true,
                ResolvedId: { } actual,
                CooldownRemainingMs: >= 0 and { } remaining
            }
            && remaining <= deadlineMs
            && (!requireResources || state.Value.IsResourceSufficient is not false)
            && (!entry.RequiresExactActionId || actual == entry.CanonicalId)
            && (!aoeDisabled || !entry.HasOffensiveAoe(actual))
            && AcceptsNativeTarget(state, nativeTargetObjectId))
        {
            resolvedId = actual;
            return true;
        }

        resolvedId = 0;
        return false;
    }

    /// <summary>检查当前动作快照是否接受指定原生目标（未要求原生目标时恒为 true）。</summary>
    public static bool AcceptsNativeTarget(ActionStateSnapshot? state, ulong? nativeTargetObjectId) =>
        nativeTargetObjectId is null || state?.NativeAcceptedTargetObjectId == nativeTargetObjectId;
}
