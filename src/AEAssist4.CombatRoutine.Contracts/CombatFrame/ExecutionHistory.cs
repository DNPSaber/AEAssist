using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;
// ─────────────────────────── 执行历史 ───────────────────────────

/// <summary>执行历史条目的状态机状态。</summary>
public enum ExecutionHistoryState : byte
{
    /// <summary>已提交等待确认。</summary>
    Submitted,
    /// <summary>已确认发生。</summary>
    Confirmed,
    /// <summary>被拒绝。</summary>
    Rejected,
    /// <summary>超时（无法确认发生）。</summary>
    TimedOut,
    /// <summary>被宿主取消。</summary>
    Cancelled
}

/// <summary>历史条目的确认证据来源。</summary>
public enum ExecutionEvidenceKind : byte
{
    /// <summary>宿主接受了请求。</summary>
    RequestAccepted,
    /// <summary>观察到动作战果。</summary>
    ActionEffect,
    /// <summary>观察到咏唱开始。</summary>
    Cast,
    /// <summary>观察到状态变化。</summary>
    Status,
    /// <summary>宿主超时判定。</summary>
    HostTimeout,
    /// <summary>宿主取消。</summary>
    HostCancellation
}

/// <summary>执行历史条目的触发来源分类（避免依赖键名前缀字符串判断手动/热键等来源）。</summary>
public enum ExecutionOrigin : byte
{
    /// <summary>ACR 常规循环/计划/开怪决策。</summary>
    Routine = 0,
    /// <summary>宿主手动热栏按键队列。</summary>
    HostManual = 1,
    /// <summary>宿主自定义热键提交。</summary>
    HostCustomHotkey = 2,
    /// <summary>宿主框架共通技/任务技能/机制任务技能。</summary>
    HostFramework = 3,
    /// <summary>宿主减伤调度（含死刑减伤）。</summary>
    HostMitigation = 4,
    /// <summary>宿主位移/疾跑调度。</summary>
    HostMobility = 5,
    /// <summary>时间轴脚本/指令提交。</summary>
    Timeline = 6
}

/// <summary>单次执行历史条目。</summary>
public readonly record struct ExecutionHistoryEntry(
    // 全局递增序号（用于取最新）。
    long Sequence,
    // 提交尝试 id。
    AttemptId AttemptId,
    // 关联的优先级请求 id；普通提交为 null。
    RequestId? RequestId,
    // 动作声明键。
    ActionCatalogKey ActionKey,
    // 实际使用的动作 id。
    uint ActualId,
    // 执行者 ObjectId。
    ulong ActorObjectId,
    // 目标 ObjectId。
    ulong? TargetObjectId,
    // 目标位置（地面/指定位置的动作用；ObjectId 目标为 null）。
    Vector3? TargetLocationYalms,
    // 条目生成时刻毫秒。
    long OccurredAtMs,
    // 状态机状态。
    ExecutionHistoryState State,
    // 确认证据。
    ExecutionEvidenceKind Evidence)
{
    /// <summary>动作实际生效时刻（战斗毫秒；未知为 <see cref="UnknownEffectiveAtMs"/>），独立于记录生成时刻 <see cref="OccurredAtMs"/>（使用 <c>init</c> 保持主构造签名兼容）。</summary>
    public long EffectiveAtMs { get; init; } = UnknownEffectiveAtMs;

    /// <summary>条目的结构化来源分类；默认 <see cref="ExecutionOrigin.Routine"/>。</summary>
    public ExecutionOrigin Origin { get; init; }

    /// <summary>是否源自手动热栏按键或自定义热键。</summary>
    public bool IsManualOrHotkey => Origin is ExecutionOrigin.HostManual or ExecutionOrigin.HostCustomHotkey;

    /// <summary>生效时刻未知时的哨兵值。</summary>
    public const long UnknownEffectiveAtMs = long.MinValue;
}

/// <summary>执行历史（有界保留，空即没有近期记录）。</summary>
public readonly record struct ExecutionHistory(
    // 历史条目；仅当前 callback 内有效。
    ReadOnlyMemory<ExecutionHistoryEntry> Entries,
    // 截断水位：已被挤出容量的最旧记录的发生时刻；0 表示还没裁剪过。
    // 不是当前最早保留条目的时刻——保留条目都晚于它，只用于判断某段窗口内的记录是否可能已被丢弃。
    long CutoffMs = 0);

/// <summary>仅从指定证据状态查询近期动作；Submitted 不会被当作 Confirmed。</summary>
public readonly record struct RecentActionUse(
    // 最近一条 Submitted 记录；无则为 null。
    ExecutionHistoryEntry? Submitted,
    // 最近一条 Confirmed 记录；无则为 null。
    ExecutionHistoryEntry? Confirmed)
{
    /// <summary>在历史中查找某动作 sinceMs 之后最新的提交/确认记录（按 <see cref="ExecutionHistoryEntry.AttemptId"/> 关联终态，已被拒绝/超时/取消的尝试不视为活跃）。</summary>
    public static RecentActionUse Find(ExecutionHistory history, ActionCatalogKey actionKey, long sinceMs)
    {
        var entries = history.Entries.Span;
        ExecutionHistoryEntry? submitted = null, confirmed = null;
        foreach (ref readonly var entry in entries)
        {
            if (entry.ActionKey != actionKey || entry.OccurredAtMs < sinceMs) continue;
            if (entry.State == ExecutionHistoryState.Submitted)
            {
                if ((submitted is null || entry.Sequence > submitted.Value.Sequence)
                    && !HasLaterFailureForAttempt(entries, entry.AttemptId, entry.ActionKey, entry.Sequence))
                {
                    submitted = entry;
                }
            }
            else if (entry.State == ExecutionHistoryState.Confirmed)
            {
                if ((confirmed is null || entry.Sequence > confirmed.Value.Sequence)
                    && !HasLaterFailureForAttempt(entries, entry.AttemptId, entry.ActionKey, entry.Sequence))
                {
                    confirmed = entry;
                }
            }
        }
        return new(submitted, confirmed);
    }

    internal static bool HasLaterFailureForAttempt(ReadOnlySpan<ExecutionHistoryEntry> entries, AttemptId attemptId, ActionCatalogKey actionKey, long sequence)
    {
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.Sequence > sequence
                && entry.AttemptId == attemptId
                && entry.ActionKey == actionKey
                && entry.State is ExecutionHistoryState.Rejected or ExecutionHistoryState.TimedOut or ExecutionHistoryState.Cancelled)
            {
                return true;
            }
        }
        return false;
    }

    internal static bool HasLaterFailureForAttempt(ReadOnlySpan<ExecutionHistoryEntry> entries, AttemptId attemptId, uint actualActionId, long sequence)
    {
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.Sequence > sequence
                && entry.AttemptId == attemptId
                && entry.ActualId == actualActionId
                && entry.State is ExecutionHistoryState.Rejected or ExecutionHistoryState.TimedOut or ExecutionHistoryState.Cancelled)
            {
                return true;
            }
        }
        return false;
    }
}
