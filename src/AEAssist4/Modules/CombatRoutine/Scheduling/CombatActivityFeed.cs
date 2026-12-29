namespace AEAssist4.CombatRoutine;

/// <summary>
/// 固定容量的实时决策活动跟踪器：区分离散事件槽与持续态槽，读取快照全程零堆分配。
/// </summary>
internal sealed class CombatActivityFeed
{
    public const int DiscreteCapacity = 8;
    public const int ContinuousCapacity = 7;
    public const long DefaultHoldMs = 3_800;
    public const long SameEventThrottleMs = 600;
    public const long ContinuousGraceMs = 350;
    private const long UrgentOverrideQuietMs = 1_200;

    private readonly CombatActivityEntry[] _discrete = new CombatActivityEntry[DiscreteCapacity];
    private readonly CombatActivityEntry[] _continuous = new CombatActivityEntry[ContinuousCapacity];
    private int _writeIndex;
    private long _nextSequence;

    public void Record(
        CombatActivitySource source,
        CombatActivityTone tone,
        CombatActivityKind kind,
        string? detail,
        long nowMs,
        long holdMs = DefaultHoldMs,
        long? countdownUntilMs = null)
    {
        if (kind == CombatActivityKind.None)
            return;

        var expiresAtMs = nowMs + Math.Max(200L, holdMs);
        for (var i = 0; i < DiscreteCapacity; i++)
        {
            ref var slot = ref _discrete[i];
            if (slot.Kind != kind || slot.ExpiresAtMs <= nowMs)
                continue;
            if (!string.Equals(slot.Detail, detail, StringComparison.Ordinal))
                continue;
            if (nowMs - slot.CreatedAtMs < SameEventThrottleMs)
            {
                slot = slot with
                {
                    ExpiresAtMs = Math.Max(slot.ExpiresAtMs, expiresAtMs),
                    CountdownUntilMs = countdownUntilMs ?? slot.CountdownUntilMs,
                };
                return;
            }
        }

        _discrete[_writeIndex] = new CombatActivityEntry(
            ++_nextSequence,
            source,
            tone,
            kind,
            detail,
            nowMs,
            expiresAtMs,
            countdownUntilMs,
            Continuous: false);
        _writeIndex = (_writeIndex + 1) % DiscreteCapacity;
    }

    public void SetContinuous(
        int slotIndex,
        bool active,
        CombatActivitySource source,
        CombatActivityTone tone,
        CombatActivityKind kind,
        string? detail,
        long nowMs,
        long? countdownUntilMs = null)
    {
        if ((uint)slotIndex >= ContinuousCapacity)
            return;

        ref var slot = ref _continuous[slotIndex];
        if (!active)
        {
            if (slot.Kind != CombatActivityKind.None)
                slot = default;
            return;
        }

        var expiresAtMs = nowMs + ContinuousGraceMs;
        if (slot.Kind == kind
            && slot.ExpiresAtMs > nowMs
            && string.Equals(slot.Detail, detail, StringComparison.Ordinal))
        {
            slot = slot with
            {
                Source = source,
                Tone = tone,
                ExpiresAtMs = expiresAtMs,
                CountdownUntilMs = countdownUntilMs,
            };
            return;
        }

        slot = new CombatActivityEntry(
            ++_nextSequence,
            source,
            tone,
            kind,
            detail,
            nowMs,
            expiresAtMs,
            countdownUntilMs,
            Continuous: true);
    }

    public CombatActivitySnapshot ReadSnapshot(long nowMs)
    {
        var activeCount = 0;
        CombatActivityEntry latest = default;
        CombatActivityEntry latestDiscrete = default;
        CombatActivityEntry urgentContinuous = default;

        for (var i = 0; i < DiscreteCapacity; i++)
        {
            var entry = _discrete[i];
            if (entry.Kind == CombatActivityKind.None || entry.ExpiresAtMs <= nowMs)
                continue;
            activeCount++;
            if (entry.Sequence > latest.Sequence)
                latest = entry;
            if (entry.Sequence > latestDiscrete.Sequence)
                latestDiscrete = entry;
        }

        for (var i = 0; i < ContinuousCapacity; i++)
        {
            var entry = _continuous[i];
            if (entry.Kind == CombatActivityKind.None || entry.ExpiresAtMs <= nowMs)
                continue;
            activeCount++;
            if (entry.Sequence > latest.Sequence)
                latest = entry;
            if (IsUrgentStopKind(entry.Kind) && entry.Sequence > urgentContinuous.Sequence)
                urgentContinuous = entry;
        }

        if (activeCount == 0)
            return new CombatActivitySnapshot(HasActive: false, Primary: default, ActiveCount: 0, NowMs: nowMs);

        var primary = latest;
        if (urgentContinuous.Kind != CombatActivityKind.None
            && (latestDiscrete.Kind == CombatActivityKind.None
                || nowMs - latestDiscrete.CreatedAtMs >= UrgentOverrideQuietMs))
        {
            primary = urgentContinuous;
        }

        return new CombatActivitySnapshot(HasActive: true, Primary: primary, ActiveCount: activeCount, NowMs: nowMs);
    }

    public void Clear()
    {
        Array.Clear(_discrete);
        Array.Clear(_continuous);
        _writeIndex = 0;
    }

    private static bool IsUrgentStopKind(CombatActivityKind kind) =>
        kind is CombatActivityKind.HostNoCastingHold
            or CombatActivityKind.HostRaiseInvulnHold
            or CombatActivityKind.HostMechanicSuppressActions
            or CombatActivityKind.HostExternalNoCasting;
}
