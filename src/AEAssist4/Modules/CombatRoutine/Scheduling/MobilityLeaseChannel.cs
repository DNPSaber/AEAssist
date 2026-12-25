using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// ACR 与职业时间轴之间的零分配位移租约仲裁叶节点通道（单线程、无构造依赖，避免宿主 DI 循环依赖）。
/// </summary>
[Service(typeof(IMobilityLeaseChannel))]
public sealed class MobilityLeaseChannel : IMobilityLeaseChannel, IMobilityLeaseSink
{
    private MobilityLease _acrGrant;
    private bool _hasAcrGrant;
    private MobilityLease _acrRevoke;
    private bool _hasAcrRevoke;

    private MobilityLease _timelineGrant;
    private bool _hasTimelineGrant;
    private bool _timelineGrantPhaseBound;

    private MobilityLease _timelineRevoke;
    private bool _hasTimelineRevoke;
    private bool _timelineRevokePhaseBound;

    /// <inheritdoc />
    void IMobilityLeaseSink.PublishMobilityLease(in MobilityLease lease) =>
        PublishAcrLease(in lease, lease.IssuedAtMs);

    /// <inheritdoc />
    void IMobilityLeaseSink.ClearMobilityLease() => ClearAcrLease();

    /// <inheritdoc />
    public void PublishAcrLease(in MobilityLease lease, long nowMs)
    {
        if (lease.Flags == MobilityLeaseFlags.None)
        {
            ClearAcrLease();
            return;
        }

        var normalized = NormalizeIssuedAt(in lease, nowMs);
        if (nowMs > 0 && normalized.IsExpiredAt(nowMs))
            return;

        if (normalized.IsRevoked)
        {
            PruneSlot(ref _acrRevoke, ref _hasAcrRevoke, nowMs);
            if (_hasAcrRevoke && ShouldKeepExisting(in _acrRevoke, in normalized))
                return;

            _acrRevoke = normalized;
            _hasAcrRevoke = true;
            return;
        }

        if (normalized.IsActive)
        {
            PruneSlot(ref _acrGrant, ref _hasAcrGrant, nowMs);
            if (_hasAcrGrant && ShouldKeepExisting(in _acrGrant, in normalized))
                return;

            _acrGrant = normalized;
            _hasAcrGrant = true;
        }
    }

    /// <inheritdoc />
    public void ClearAcrLease()
    {
        _acrGrant = default;
        _hasAcrGrant = false;
        _acrRevoke = default;
        _hasAcrRevoke = false;
    }

    /// <inheritdoc />
    public void PublishTimelineLease(in MobilityLease lease, long nowMs, bool phaseBound)
    {
        if (lease.Flags == MobilityLeaseFlags.None)
        {
            ClearTimelineAll();
            return;
        }

        var normalized = NormalizeIssuedAt(in lease, nowMs);
        if (nowMs > 0 && normalized.IsExpiredAt(nowMs))
            return;

        if (normalized.IsRevoked)
        {
            PruneTimelineSlot(ref _timelineRevoke, ref _hasTimelineRevoke, ref _timelineRevokePhaseBound, nowMs);
            if (_hasTimelineRevoke && ShouldKeepExisting(in _timelineRevoke, in normalized))
                return;

            _timelineRevoke = normalized;
            _hasTimelineRevoke = true;
            _timelineRevokePhaseBound = phaseBound;
            return;
        }

        if (normalized.IsActive)
        {
            PruneTimelineSlot(ref _timelineGrant, ref _hasTimelineGrant, ref _timelineGrantPhaseBound, nowMs);
            if (_hasTimelineGrant && ShouldKeepExisting(in _timelineGrant, in normalized))
                return;

            _timelineGrant = normalized;
            _hasTimelineGrant = true;
            _timelineGrantPhaseBound = phaseBound;
        }
    }

    /// <inheritdoc />
    public void ClearTimelinePhaseBound()
    {
        if (_timelineGrantPhaseBound)
        {
            _timelineGrant = default;
            _hasTimelineGrant = false;
            _timelineGrantPhaseBound = false;
        }
        if (_timelineRevokePhaseBound)
        {
            _timelineRevoke = default;
            _hasTimelineRevoke = false;
            _timelineRevokePhaseBound = false;
        }
    }

    /// <inheritdoc />
    public void ClearTimelineAll()
    {
        _timelineGrant = default;
        _hasTimelineGrant = false;
        _timelineGrantPhaseBound = false;
        _timelineRevoke = default;
        _hasTimelineRevoke = false;
        _timelineRevokePhaseBound = false;
    }

    /// <inheritdoc />
    public void ClearAll()
    {
        ClearAcrLease();
        ClearTimelineAll();
    }

    /// <inheritdoc />
    public MobilityLease ResolveEffectiveLease(long nowMs)
    {
        PruneSlot(ref _acrGrant, ref _hasAcrGrant, nowMs);
        PruneSlot(ref _acrRevoke, ref _hasAcrRevoke, nowMs);
        PruneTimelineSlot(ref _timelineGrant, ref _hasTimelineGrant, ref _timelineGrantPhaseBound, nowMs);
        PruneTimelineSlot(ref _timelineRevoke, ref _hasTimelineRevoke, ref _timelineRevokePhaseBound, nowMs);

        var acrGrantAllowed = _hasAcrGrant && !IsRevokedBy(in _acrGrant, _hasAcrRevoke, in _acrRevoke, _hasTimelineRevoke, in _timelineRevoke);
        var timelineGrantAllowed = _hasTimelineGrant && !IsRevokedBy(in _timelineGrant, _hasAcrRevoke, in _acrRevoke, _hasTimelineRevoke, in _timelineRevoke);

        if (acrGrantAllowed && timelineGrantAllowed)
            return _acrGrant.Priority > _timelineGrant.Priority ? _acrGrant : _timelineGrant;
        if (timelineGrantAllowed)
            return _timelineGrant;
        if (acrGrantAllowed)
            return _acrGrant;

        // 无未被撤销的有效授权时，返回优先级最高的有效撤销（同优先级时间轴优先）。
        if (_hasAcrRevoke && _hasTimelineRevoke)
            return _acrRevoke.Priority > _timelineRevoke.Priority ? _acrRevoke : _timelineRevoke;
        if (_hasTimelineRevoke)
            return _timelineRevoke;
        if (_hasAcrRevoke)
            return _acrRevoke;

        return default;
    }

    private static bool IsRevokedBy(
        in MobilityLease grant,
        bool hasAcrRevoke,
        in MobilityLease acrRevoke,
        bool hasTimelineRevoke,
        in MobilityLease timelineRevoke) =>
        (hasAcrRevoke && ActionsOverlap(grant.ActionId, acrRevoke.ActionId))
        || (hasTimelineRevoke && ActionsOverlap(grant.ActionId, timelineRevoke.ActionId));

    private static MobilityLease NormalizeIssuedAt(in MobilityLease lease, long nowMs) =>
        lease.IssuedAtMs > 0 || nowMs <= 0
            ? lease
            : lease with { IssuedAtMs = nowMs };

    private static bool ActionsOverlap(uint a, uint b) => a == 0u || b == 0u || a == b;

    private static bool ShouldKeepExisting(in MobilityLease existing, in MobilityLease incoming) =>
        ActionsOverlap(existing.ActionId, incoming.ActionId)
        && existing.Priority > incoming.Priority;

    private static void PruneSlot(ref MobilityLease slot, ref bool hasSlot, long nowMs)
    {
        if (hasSlot && (slot.IsExpiredAt(nowMs) || (!slot.IsActive && !slot.IsRevoked)))
        {
            slot = default;
            hasSlot = false;
        }
    }

    private static void PruneTimelineSlot(ref MobilityLease slot, ref bool hasSlot, ref bool phaseBound, long nowMs)
    {
        if (hasSlot && (slot.IsExpiredAt(nowMs) || (!slot.IsActive && !slot.IsRevoked)))
        {
            slot = default;
            hasSlot = false;
            phaseBound = false;
        }
    }
}
