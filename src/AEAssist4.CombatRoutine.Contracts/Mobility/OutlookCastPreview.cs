namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// v3 纯前瞻的只读“下一发读条”预告值（加法契约）：描述一个候选/纯计划中的下一发硬读条，
/// 供 P11 运动与下次 P5 StopFlush 预判刹停。它不是受理承诺、不证明人物已停稳、不建立排队冻结，
/// 也不得驱动 P11 读条冻结或写入 <see cref="CasterMoveCommitment"/>。所有时刻均为宿主帧时间轴毫秒。
/// </summary>
public readonly record struct OutlookCastPreview
{
    /// <summary>通道代次；由 <see cref="IOutlookCastPreviewChannel"/> 在发布时递增赋值，0 表示无效。</summary>
    public long Generation { get; init; }

    /// <summary>预告采样时刻（宿主帧单调毫秒）。</summary>
    public long SampledAtMs { get; init; }

    /// <summary>预告失效时刻（宿主帧单调毫秒）；等于 <see cref="SampledAtMs"/> + <see cref="HorizonMs"/>。</summary>
    public long ExpiresAtMs { get; init; }

    /// <summary>预告所匹配的当前目标 ObjectId；换目标必须撤销。</summary>
    public ulong TargetObjectId { get; init; }

    /// <summary>下一发读条的动作声明键。</summary>
    public ActionCatalogKey ActionKey { get; init; }

    /// <summary>下一发读条的预计读条时长毫秒（必须 &gt; 0）。</summary>
    public int CastTimeMs { get; init; }

    /// <summary>相对采样时刻的预计起手偏移毫秒（0..HorizonMs）。</summary>
    public int StartOffsetMs { get; init; }

    /// <summary>预计位置锁/定身时长毫秒；预告携带但不据此建立任何冻结。</summary>
    public int PositionLockMs { get; init; }

    /// <summary>纯前瞻计划的有效视界毫秒（0..<see cref="OutlookPlan.MaxHorizonMs"/>）。</summary>
    public int HorizonMs { get; init; }

    /// <summary>建议的读条前刹停缓冲毫秒；仅在移动确实发生时作为 StopFlush 余量。</summary>
    public int StopFlushMarginMs { get; init; }

    /// <summary>是否为结构完整的有效预告（代次/有效期/目标/读条与起手在视界内均成立）。</summary>
    public bool IsValid =>
        Generation > 0
        && CastTimeMs > 0
        && HorizonMs is > 0 and <= OutlookPlan.MaxHorizonMs
        && StartOffsetMs >= 0
        && StartOffsetMs <= HorizonMs
        && TargetObjectId != 0
        && ExpiresAtMs > SampledAtMs;

    /// <summary>预计起手绝对时刻（宿主帧毫秒）；仅 <see cref="IsValid"/> 时有意义。</summary>
    public long CastStartAtMs => SampledAtMs + StartOffsetMs;

    /// <summary>预计读条结束绝对时刻（宿主帧毫秒）；仅 <see cref="IsValid"/> 时有意义。</summary>
    public long CastEndAtMs => SampledAtMs + StartOffsetMs + CastTimeMs;
}

/// <summary>
/// 宿主侧只读“下一发读条”预告通道（单线程、零堆分配叶节点）。发布者仅宿主调度器；
/// P11 运动与 P5 StopFlush 只读取并按有效期/代次/采样时刻消费，旧 v1/v2 包不会产生预告。
/// </summary>
public interface IOutlookCastPreviewChannel
{
    /// <summary>发布一条预告；结构非法或已过期时清空当前预告。有效预告由通道写入递增代次。</summary>
    void Publish(in OutlookCastPreview preview, long nowMs);

    /// <summary>读取未过期的最新预告；无预告、已过期或时钟回退时返回 false 并清除。</summary>
    bool TryGetLatest(long nowMs, out OutlookCastPreview preview);

    /// <summary>清除当前预告并推进代次（暂停/停止/手操/换目标/切阶段/Outlook 异常/换代时调用）。</summary>
    void Clear();
}
