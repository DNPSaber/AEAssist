using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// v3 纯前瞻“下一发读条”只读预告通道（单线程、零堆分配叶节点；非受理承诺、非已停稳证明）。
/// 调度器发布/撤销，P11 MovementService 与 P5 StopFlush/CombatObjectiveBuilder 只读消费。
/// </summary>
[Service(typeof(IOutlookCastPreviewChannel))]
public sealed class OutlookCastPreviewChannel : IOutlookCastPreviewChannel
{
    private OutlookCastPreview _latest;
    private long _generation;
    private bool _active;

    /// <inheritdoc />
    public void Publish(in OutlookCastPreview preview, long nowMs)
    {
        // 只接受结构完整、起手在视界内且尚未过期的预告；任何非法输入整份丢弃，绝不截断伪造。
        if (preview.CastTimeMs <= 0
            || preview.HorizonMs is <= 0 or > OutlookPlan.MaxHorizonMs
            || preview.StartOffsetMs < 0
            || preview.StartOffsetMs > preview.HorizonMs
            || preview.TargetObjectId == 0UL
            || preview.ExpiresAtMs <= preview.SampledAtMs
            || nowMs > preview.ExpiresAtMs
            || nowMs < preview.SampledAtMs)
        {
            Clear();
            return;
        }

        _generation++;
        _latest = preview with { Generation = _generation };
        _active = true;
    }

    /// <inheritdoc />
    public bool TryGetLatest(long nowMs, out OutlookCastPreview preview)
    {
        if (!_active || nowMs < _latest.SampledAtMs || nowMs > _latest.ExpiresAtMs)
        {
            if (_active)
                Clear();
            preview = default;
            return false;
        }

        preview = _latest;
        return true;
    }

    /// <inheritdoc />
    public void Clear()
    {
        _latest = default;
        _active = false;
        _generation++;
    }
}
