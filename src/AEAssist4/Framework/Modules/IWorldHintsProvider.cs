using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.Framework.Modules;

/// <summary>读取单帧世界机制提示时的提前量与过滤配置。</summary>
public readonly record struct WorldHintsReadOptions(
    long RaidwideLeadMs = 5_000,
    long TankBusterLeadMs = 5_000,
    long KnockbackLeadMs = 3_000,
    IReadOnlySet<uint>? SkipDashSafetyActionIds = null);

/// <summary>
/// 单帧世界机制提示输出（同时承载发往 ACR 的 <see cref="WorldHints"/> 与驱动宿主 <c>ExecutionHostState</c> 的控制信号）。
/// 零堆分配值类型，保持 <c>AEAssist4.CombatRoutine.Contracts</c> v2 ABI 零破坏。
/// </summary>
public readonly record struct WorldHintsFrameOutput(
    WorldHints WorldHints = default,
    bool HoldCasts = false,
    bool ForceCancelCast = false,
    bool SuppressActions = false,
    bool SuppressTargetFacingActions = false,
    long? MaxCastTimeMs = null,
    long? RaidwideAtMs = null,
    long? TankBusterAtMs = null,
    long? KnockbackAtMs = null,
    ulong ShouldCleanseMask = 0,
    ulong TankBusterPlayersMask = 0,
    long? ForbiddenDirectionsNextInMs = null,
    bool HasActiveModule = false,
    bool IsExclusive = false,
    FacingConstraintSnapshot? FacingGate = null)
{
    internal bool IsTerrainOnlyCastLimit { get; init; }

    private bool IsEmpty =>
        !WorldHints.IsAvailable && !HasActiveModule && !HoldCasts
        && !ForceCancelCast && !SuppressActions && !SuppressTargetFacingActions
        && !MaxCastTimeMs.HasValue && !WorldHints.MaxStationaryMs.HasValue && !RaidwideAtMs.HasValue
        && !TankBusterAtMs.HasValue && !KnockbackAtMs.HasValue
        && !ForbiddenDirectionsNextInMs.HasValue
        && ShouldCleanseMask == 0 && TankBusterPlayersMask == 0;

    /// <summary>
    /// 合并高优先级提供方（<paramref name="primary"/>）与次级提供方（<paramref name="secondary"/>）的帧输出。
    /// 若 <paramref name="primary"/> 声明 <see cref="IsExclusive"/>，则独占写入权并忽略 <paramref name="secondary"/>（防止双重门控叠加）。
    /// </summary>
    public static WorldHintsFrameOutput Merge(in WorldHintsFrameOutput primary, in WorldHintsFrameOutput secondary)
    {
        if (primary.IsExclusive)
            return primary;
        if (primary.IsEmpty)
            return secondary;
        if (secondary.IsEmpty)
            return primary;

        var pHints = primary.WorldHints;
        var sHints = secondary.WorldHints;
        var mergedMaxCast = MinNullable(
            MinNullable(primary.MaxCastTimeMs, secondary.MaxCastTimeMs),
            MinNullable(pHints.MaxCastTimeMs, sHints.MaxCastTimeMs));

        var mergedWorldHints = new WorldHints
        {
            IsAvailable = pHints.IsAvailable || sHints.IsAvailable,
            MaxCastTimeMs = mergedMaxCast,
            MaxStationaryMs = MinNullable(pHints.MaxStationaryMs, sHints.MaxStationaryMs),
            NextDowntimeInMs = MinNullable(pHints.NextDowntimeInMs, sHints.NextDowntimeInMs),
            NextDowntimeEndInMs = MinNullable(pHints.NextDowntimeEndInMs, sHints.NextDowntimeEndInMs),
            NextVulnerableInMs = MinNullable(pHints.NextVulnerableInMs, sHints.NextVulnerableInMs),
            NextVulnerableEndInMs = MinNullable(pHints.NextVulnerableEndInMs, sHints.NextVulnerableEndInMs),
            ImminentSpecialMode = pHints.ImminentSpecialMode != WorldSpecialMode.None
                ? pHints.ImminentSpecialMode
                : sHints.ImminentSpecialMode,
            ForbiddenDirectionsActive = pHints.ForbiddenDirectionsActive || sHints.ForbiddenDirectionsActive,
            ShouldCleansePlayers = pHints.ShouldCleansePlayers || sHints.ShouldCleansePlayers,
            IsPositionSafe = CombineSafety(pHints.IsPositionSafe, sHints.IsPositionSafe),
            IsDashSafe = CombineSafety(pHints.IsDashSafe, sHints.IsDashSafe),
            IsFixedDashSafe = CombineSafety(pHints.IsFixedDashSafe, sHints.IsFixedDashSafe),
            IsBackdashSafe = CombineSafety(pHints.IsBackdashSafe, sHints.IsBackdashSafe)
        };

        return new WorldHintsFrameOutput(
            WorldHints: mergedWorldHints,
            HoldCasts: primary.HoldCasts || secondary.HoldCasts,
            ForceCancelCast: primary.ForceCancelCast || secondary.ForceCancelCast,
            SuppressActions: primary.SuppressActions || secondary.SuppressActions,
            SuppressTargetFacingActions: primary.SuppressTargetFacingActions || secondary.SuppressTargetFacingActions,
            MaxCastTimeMs: mergedMaxCast,
            RaidwideAtMs: MinNullable(primary.RaidwideAtMs, secondary.RaidwideAtMs),
            TankBusterAtMs: MinNullable(primary.TankBusterAtMs, secondary.TankBusterAtMs),
            KnockbackAtMs: MinNullable(primary.KnockbackAtMs, secondary.KnockbackAtMs),
            ShouldCleanseMask: primary.ShouldCleanseMask | secondary.ShouldCleanseMask,
            TankBusterPlayersMask: primary.TankBusterPlayersMask | secondary.TankBusterPlayersMask,
            ForbiddenDirectionsNextInMs: MinNullable(primary.ForbiddenDirectionsNextInMs, secondary.ForbiddenDirectionsNextInMs),
            HasActiveModule: primary.HasActiveModule || secondary.HasActiveModule,
            IsExclusive: false,
            FacingGate: primary.FacingGate ?? secondary.FacingGate);
    }

    private static long? MinNullable(long? left, long? right) => (left, right) switch
    {
        (null, _) => right,
        (_, null) => left,
        ({ } a, { } b) => Math.Min(a, b)
    };

    private static bool? CombineSafety(bool? left, bool? right) => (left, right) switch
    {
        (false, _) or (_, false) => false,
        (true, _) or (_, true) => true,
        _ => null
    };
}

/// <summary>
/// 帧内只读世界机制提示提供方接口（供 <c>CombatRoutineService</c> 在采样后、调度决策前同帧消费，不依赖暂停门控）。
/// 典型实现为内置机制求解器（<c>CompositeWorldHintsProvider</c>）。
/// </summary>
public interface IWorldHintsProvider
{
    /// <summary>提供方优先级（数值越大越优先；高优先级且声明独占时屏蔽低优先级来源）。</summary>
    int Priority => 0;

    /// <summary>判断该提供方是否应对当前帧生效。</summary>
    bool IsActiveFor(in CombatFrame frame);

    /// <summary>仅在框架线程调用。基于当帧快照同帧计算 <see cref="WorldHints"/> 与宿主执行约束；不得持留帧缓冲。</summary>
    WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options);

    /// <summary>按需校验目标落点是否安全；未判定或允许时返回 true。</summary>
    bool IsPositionSafe(in CombatFrame frame, Vector3 destination) => true;

    /// <summary>按需校验从起点到终点的突进轨迹是否安全；未判定或允许时返回 true。</summary>
    bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to) => true;

    /// <summary>切图、停机或禁用时重置内部缓存。</summary>
    void Reset() { }
}
