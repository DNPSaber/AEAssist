using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>GCD 求值模态：区分实际提交与不同约束级别的前瞻预测。</summary>
public enum GcdEvalMode : byte
{
    /// <summary>实际执行模态：受当前提交窗口与读条条件约束。</summary>
    Execute = 0,
    /// <summary>受限前瞻模态：保留正常资源与移动/咏唱约束，仅放宽提交窗口。</summary>
    ForecastConstrained = 1,
    /// <summary>无损瞬发前瞻模态：假设当前无损且允许瞬发窗口评估。</summary>
    ForecastLosslessInstant = 2,
    /// <summary>无约束前瞻模态：忽略读条/窗口限制用于身位等纯意图预测。</summary>
    ForecastUnconstrained = 3,
}

/// <summary>GCD 多模态前瞻求值委托；支持 <c>ref struct</c> 状态传参以实现零堆分配。</summary>
public delegate ResolverResult GcdForecastEvaluator<TState>(
    ICombatFrame frame,
    GcdEvalMode mode,
    ulong extraFlags,
    in TState state,
    out string? matchedRuleId)
    where TState : allows ref struct;

/// <summary>
/// 单帧 GCD 多模态前瞻缓存：使用内联固定 4 槽位值类型存储，按帧头身份、动作状态切片、目标键、
/// 求值模态与附加标志隔离缓存，保证同帧多模态复用零堆分配且互不踩踏。
/// </summary>
public struct GcdForecastMemo
{
    private const int SlotCount = 4;

    private struct Slot
    {
        public long SampledAtMs;
        public ulong RuntimeSessionId;
        public long SamplerGeneration;
        public ReadOnlyMemory<ActionStateSnapshot> ActionStates;
        public ulong TargetKey;
        public ulong ExtraFlags;
        public GcdEvalMode Mode;
        public bool HasValue;
        public ResolverResult Result;
        public string? RuleId;
    }

    [InlineArray(SlotCount)]
    private struct SlotBuffer
    {
        private Slot _first;
    }

    private SlotBuffer _slots;
    private int _evictCursor;

    /// <summary>清空全部内联缓存槽位并释放对帧切片与规则标识的引用。</summary>
    public void Reset()
    {
        for (var i = 0; i < SlotCount; i++)
            _slots[i] = default;

        _evictCursor = 0;
    }

    /// <summary>尝试命中当前帧的缓存结果；命中时输出缓存决策与规则标识。</summary>
    public bool TryGet(
        ICombatFrame frame,
        ulong targetKey,
        GcdEvalMode mode,
        ulong extraFlags,
        out ResolverResult result,
        out string? matchedRuleId)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return TryGet(frame.Header, frame.ActionStates, targetKey, mode, extraFlags, out result, out matchedRuleId);
    }

    /// <summary>尝试命中指定帧头与动作状态切片的缓存结果；命中时输出缓存决策与规则标识。</summary>
    public bool TryGet(
        in CombatFrameHeader header,
        ReadOnlyMemory<ActionStateSnapshot> actionStates,
        ulong targetKey,
        GcdEvalMode mode,
        ulong extraFlags,
        out ResolverResult result,
        out string? matchedRuleId)
    {
        for (var i = 0; i < SlotCount; i++)
        {
            ref readonly var slot = ref _slots[i];
            if (MatchesKey(in slot, in header, actionStates, targetKey, mode, extraFlags))
            {
                result = slot.Result;
                matchedRuleId = slot.RuleId;
                return true;
            }
        }

        result = ResolverResult.NoDecision;
        matchedRuleId = null;
        return false;
    }

    /// <summary>将决策结果与规则标识写入当前帧对应槽位（优先复用空闲或跨帧过期槽位）。</summary>
    public ResolverResult Store(
        ICombatFrame frame,
        ulong targetKey,
        GcdEvalMode mode,
        ulong extraFlags,
        in ResolverResult result,
        string? matchedRuleId)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return Store(frame.Header, frame.ActionStates, targetKey, mode, extraFlags, in result, matchedRuleId);
    }

    /// <summary>将决策结果与规则标识写入指定帧头与动作状态切片对应槽位。</summary>
    public ResolverResult Store(
        in CombatFrameHeader header,
        ReadOnlyMemory<ActionStateSnapshot> actionStates,
        ulong targetKey,
        GcdEvalMode mode,
        ulong extraFlags,
        in ResolverResult result,
        string? matchedRuleId)
    {
        var targetSlot = -1;
        var freeOrStaleSlot = -1;
        var sameModeSlot = -1;

        for (var i = 0; i < SlotCount; i++)
        {
            ref readonly var slot = ref _slots[i];
            if (MatchesKey(in slot, in header, actionStates, targetKey, mode, extraFlags))
            {
                targetSlot = i;
                break;
            }

            if (freeOrStaleSlot < 0 && !MatchesFrame(in slot, in header, actionStates))
                freeOrStaleSlot = i;
            else if (sameModeSlot < 0 && slot.Mode == mode)
                sameModeSlot = i;
        }

        if (targetSlot < 0)
        {
            if (freeOrStaleSlot >= 0)
            {
                targetSlot = freeOrStaleSlot;
            }
            else if (sameModeSlot >= 0)
            {
                // 同帧四槽均满时优先轮换淘汰同 mode 槽位，避免跨 mode 相互踩踏。
                for (var offset = 0; offset < SlotCount; offset++)
                {
                    var candidate = (_evictCursor + offset) & (SlotCount - 1);
                    if (_slots[candidate].Mode == mode)
                    {
                        targetSlot = candidate;
                        _evictCursor = (candidate + 1) & (SlotCount - 1);
                        break;
                    }
                }
            }
            else
            {
                targetSlot = _evictCursor;
                _evictCursor = (_evictCursor + 1) & (SlotCount - 1);
            }
        }

        ref var dest = ref _slots[targetSlot];
        dest.SampledAtMs = header.SampledAtMs;
        dest.RuntimeSessionId = header.RuntimeSessionId;
        dest.SamplerGeneration = header.SamplerGeneration;
        dest.ActionStates = actionStates;
        dest.TargetKey = targetKey;
        dest.Mode = mode;
        dest.ExtraFlags = extraFlags;
        dest.Result = result;
        dest.RuleId = matchedRuleId;
        dest.HasValue = true;
        return result;
    }

    /// <summary>按给定模态与键读取单帧缓存；未命中时调用 <paramref name="evaluator"/> 求值并落入缓存。</summary>
    public ResolverResult GetOrEvaluate<TState>(
        ICombatFrame frame,
        ulong targetKey,
        GcdEvalMode mode,
        ulong extraFlags,
        in TState state,
        GcdForecastEvaluator<TState> evaluator,
        out string? matchedRuleId)
        where TState : allows ref struct
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(evaluator);

        var header = frame.Header;
        var actionStates = frame.ActionStates;
        if (TryGet(in header, actionStates, targetKey, mode, extraFlags, out var cached, out matchedRuleId))
            return cached;

        var evaluated = evaluator(frame, mode, extraFlags, in state, out matchedRuleId);
        return Store(in header, actionStates, targetKey, mode, extraFlags, in evaluated, matchedRuleId);
    }

    private static bool MatchesFrame(
        in Slot slot,
        in CombatFrameHeader header,
        ReadOnlyMemory<ActionStateSnapshot> actionStates) =>
        slot.HasValue
        && slot.SampledAtMs == header.SampledAtMs
        && slot.RuntimeSessionId == header.RuntimeSessionId
        && slot.SamplerGeneration == header.SamplerGeneration
        && slot.ActionStates.Equals(actionStates);

    private static bool MatchesKey(
        in Slot slot,
        in CombatFrameHeader header,
        ReadOnlyMemory<ActionStateSnapshot> actionStates,
        ulong targetKey,
        GcdEvalMode mode,
        ulong extraFlags) =>
        MatchesFrame(in slot, in header, actionStates)
        && slot.TargetKey == targetKey
        && slot.Mode == mode
        && slot.ExtraFlags == extraFlags;
}
