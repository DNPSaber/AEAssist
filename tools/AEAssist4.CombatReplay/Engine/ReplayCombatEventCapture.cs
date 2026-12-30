using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>
/// 离线回放专用事件采集注入器：
/// 通过 <see cref="CoreEntry"/> DI 覆写替换 <see cref="IMemApiCombatEventCapture"/>，
/// 将每帧 Boss 事件（Cast/ActionEffect/Headmarker/Tether/NpcYell）同步投递至单一宿主 DI 管线，
/// 确保 ACR、Timeline 与 Mechanics 三引擎共享完全一致的同一帧事件流。
/// </summary>
internal sealed class ReplayCombatEventCapture : IMemApiCombatEventCapture
{
    private readonly Queue<CombatEvent> _pending = new(64);
    private readonly Queue<ExtendedCombatEvent> _extendedPending = new(32);
    private ulong _captureSequence;
    private long _lastPendingObservedAtMs;
    private bool _started;

    public bool IsActionEffectHookActive => _started;

    public void Start() => _started = true;

    public void Stop()
    {
        _started = false;
        _pending.Clear();
        _extendedPending.Clear();
    }

    public void EnqueueFrameEvents(IReadOnlyList<CombatEvent> events)
    {
        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            // The publisher sorts by time first. Only pending events can overtake each other.
            _lastPendingObservedAtMs = _pending.Count == 0
                ? ev.ObservedAtMs
                : Math.Max(_lastPendingObservedAtMs, ev.ObservedAtMs);
            _pending.Enqueue(ev with { ObservedAtMs = _lastPendingObservedAtMs, SourceSequence = ++_captureSequence });
        }
    }

    /// <summary>向扩展原生事件队列追加本帧扩展事件（如 DirectorUpdate / TargetVfx / SystemLogMessage）。</summary>
    public void EnqueueExtendedEvents(ReadOnlySpan<ExtendedCombatEvent> events)
    {
        for (var i = 0; i < events.Length; i++)
            _extendedPending.Enqueue(events[i]);
    }

    public int CopyPendingEvents(Span<CombatEvent> destination, out bool overflowed)
    {
        overflowed = _pending.Count > destination.Length;
        var count = 0;
        foreach (var ev in _pending)
        {
            if (count >= destination.Length)
                break;
            destination[count++] = ev;
        }

        return count;
    }

    public void AdvancePublished(int count)
    {
        for (var i = 0; i < count && _pending.Count > 0; i++)
            _pending.Dequeue();
    }

    /// <inheritdoc />
    public int DrainExtendedEvents(Span<ExtendedCombatEvent> destination)
    {
        var count = 0;
        while (count < destination.Length && _extendedPending.Count > 0)
            destination[count++] = _extendedPending.Dequeue();
        return count;
    }
}
