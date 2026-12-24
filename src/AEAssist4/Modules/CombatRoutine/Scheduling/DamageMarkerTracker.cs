using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.CombatRoutine;

// 把有界的原生特效观察变成当前副本可用的减伤事实。
internal sealed class DamageMarkerTracker(IMemApiDamageVfx source, Func<string, DamageMarkerKind> classify)
{
    // 名单只提供路径前缀。给没有读条的标记短暂反应时间，并让调度器在第一个可用窗口尝试减伤。
    internal const long EstimatedLeadMs = 3_000;
    private const long SameWaveToleranceMs = 400;
    private const int MaxTankBusterMarkers = 32;
    private readonly List<MitigationRequest> _tankBusters = new(8);
    private readonly List<SpreadRecipient> _spreadWave = new(8);
    private (ulong Runtime, uint Territory, ulong Player, JobId? Job)? _scope;
    public MitigationRequest? Party { get; private set; }
    public ReadOnlySpan<MitigationRequest> TankBusters => CollectionsMarshal.AsSpan(_tankBusters);

    public void Observe(in CombatFrame frame, bool active)
    {
        if (!active || !IncomingDamageMitigation.CanObserve(frame)
            || frame.Player is not { ObjectId: > 0, IsDead: false })
        {
            Reset();
            return;
        }

        var scope = (frame.Header.RuntimeSessionId, frame.Header.TerritoryId, frame.Player.ObjectId, frame.Player.JobId);
        if (_scope != scope)
        {
            Reset();
            _scope = scope;
            source.SetCaptureActive(true);
        }

        var now = frame.Header.SampledAtMs;
        if (Party is { } party && (party.ImpactAtMs <= now || !IsPartyRecipient(frame, party.MarkerTargetObjectId)
                && !IsHostileRecipient(frame, party.MarkerTargetObjectId)))
            Party = null;
        for (var i = _tankBusters.Count - 1; i >= 0; i--)
        {
            var marker = _tankBusters[i];
            if (marker.ImpactAtMs <= now || !IsPartyRecipient(frame, marker.TargetObjectId))
                _tankBusters.RemoveAt(i);
        }
        for (var i = _spreadWave.Count - 1; i >= 0; i--)
        {
            var spread = _spreadWave[i];
            if (spread.ImpactAtMs <= now || !IsPartyRecipient(frame, spread.TargetObjectId))
                _spreadWave.RemoveAt(i);
        }
        if (Party is { MarkerKind: DamageMarkerKind.Spread } existingSpread
            && !IsHostileRecipient(frame, existingSpread.MarkerTargetObjectId)
            && !QualifiesAsPartySpreadWave(in frame))
        {
            Party = null;
        }

        while (source.TryRead(out var observation))
        {
            if (observation.ObservedAtMs > now || now - observation.ObservedAtMs >= EstimatedLeadMs)
                continue;
            var kind = classify(observation.Path);
            if (kind == DamageMarkerKind.None)
                continue;

            var target = observation.TargetObjectId;
            var request = new MitigationRequest(0, 0, observation.ObservedAtMs + EstimatedLeadMs)
            {
                MarkerKind = kind,
                MarkerTargetObjectId = target
            };
            if (kind == DamageMarkerKind.TankBuster)
            {
                if (IsPartyRecipient(frame, target))
                    HandleTankBusterMarker(in frame, request with { TargetObjectId = target }, target);
            }
            else if (kind == DamageMarkerKind.Spread)
            {
                if (IsHostileRecipient(frame, target))
                    Party = MergeWave(Party, request);
                else if (IsPartyRecipient(frame, target) && !HasConfirmedTankBusterOnTarget(target, request.ImpactAtMs))
                    ObservePartySpread(in frame, request, target);
            }
            else if (IsHostileRecipient(frame, target)
                || IsPartyRecipient(frame, target) && !HasConfirmedTankBusterOnTarget(target, request.ImpactAtMs))
            {
                Party = MergeWave(Party, request);
            }
        }
    }

    public void Reset()
    {
        if (_scope.HasValue)
            source.SetCaptureActive(false);
        _scope = null;
        Party = null;
        _tankBusters.Clear();
        _spreadWave.Clear();
    }

    private void HandleTankBusterMarker(in CombatFrame frame, MitigationRequest request, ulong target)
    {
        ObserveTankBuster(request);
        for (var i = _spreadWave.Count - 1; i >= 0; i--)
        {
            var entry = _spreadWave[i];
            if (entry.TargetObjectId == target && Math.Abs(entry.ImpactAtMs - request.ImpactAtMs) <= SameWaveToleranceMs)
                _spreadWave.RemoveAt(i);
        }

        if (Party is { } existingParty
            && existingParty.MarkerTargetObjectId == target
            && Math.Abs(request.ImpactAtMs - existingParty.ImpactAtMs) <= SameWaveToleranceMs)
        {
            Party = QualifiesAsPartySpreadWave(in frame)
                ? BuildPartySpreadRequest(in frame)
                : null;
        }
    }

    private void ObserveTankBuster(MitigationRequest request)
    {
        for (var i = 0; i < _tankBusters.Count; i++)
        {
            if (_tankBusters[i].TargetObjectId != request.TargetObjectId)
                continue;
            _tankBusters[i] = MergeTankBusterWave(_tankBusters[i], request);
            return;
        }
        if (_tankBusters.Count >= MaxTankBusterMarkers)
        {
            var earliestIndex = 0;
            for (var i = 1; i < _tankBusters.Count; i++)
            {
                if (_tankBusters[i].ImpactAtMs < _tankBusters[earliestIndex].ImpactAtMs)
                    earliestIndex = i;
            }
            _tankBusters.RemoveAt(earliestIndex);
        }
        _tankBusters.Add(request);
    }

    private bool HasConfirmedTankBusterOnTarget(ulong target, long impactAtMs)
    {
        for (var i = 0; i < _tankBusters.Count; i++)
        {
            var entry = _tankBusters[i];
            if (entry.TargetObjectId == target
                && entry.MarkerKind == DamageMarkerKind.TankBuster
                && Math.Abs(entry.ImpactAtMs - impactAtMs) <= SameWaveToleranceMs)
            {
                return true;
            }
        }
        return false;
    }

    private void ObservePartySpread(in CombatFrame frame, MitigationRequest request, ulong target)
    {
        if (_spreadWave.Count > 0 && Math.Abs(request.ImpactAtMs - _spreadWave[0].ImpactAtMs) > SameWaveToleranceMs)
            _spreadWave.Clear();

        var isTank = IncomingDamageMitigation.IsPartyTank(frame, target);
        var updated = false;
        for (var i = 0; i < _spreadWave.Count; i++)
        {
            if (_spreadWave[i].TargetObjectId != target)
                continue;
            var existing = _spreadWave[i];
            _spreadWave[i] = existing with
            {
                IsTank = isTank,
                ImpactAtMs = Math.Min(existing.ImpactAtMs, request.ImpactAtMs)
            };
            updated = true;
            break;
        }
        if (!updated)
            _spreadWave.Add(new(target, isTank, request.ImpactAtMs));

        var nonTanks = 0;
        for (var i = 0; i < _spreadWave.Count; i++)
        {
            if (!_spreadWave[i].IsTank)
                nonTanks++;
        }

        var waveImpactAtMs = _spreadWave[0].ImpactAtMs;
        if (nonTanks == 0)
        {
            ObserveTankBuster(request with { TargetObjectId = target });
            return;
        }

        if (HasOtherLivingPartyMember(in frame) && _spreadWave.Count < 2)
            return;

        for (var i = _tankBusters.Count - 1; i >= 0; i--)
        {
            var entry = _tankBusters[i];
            if (entry.MarkerKind == DamageMarkerKind.Spread
                && Math.Abs(entry.ImpactAtMs - waveImpactAtMs) <= SameWaveToleranceMs)
            {
                _tankBusters.RemoveAt(i);
            }
        }

        var waveRequest = BuildPartySpreadRequest(in frame);
        if (Party is { } current && Math.Abs(waveImpactAtMs - current.ImpactAtMs) <= SameWaveToleranceMs)
        {
            if (current.MarkerKind is DamageMarkerKind.Stack or DamageMarkerKind.MultiHitStack)
                return;
            Party = waveRequest with { ImpactAtMs = Math.Min(current.ImpactAtMs, waveImpactAtMs) };
        }
        else
        {
            Party = waveRequest;
        }
    }

    private MitigationRequest BuildPartySpreadRequest(in CombatFrame frame)
    {
        var includesSelf = false;
        var selfId = frame.Player.ObjectId;
        for (var i = 0; i < _spreadWave.Count; i++)
        {
            if (_spreadWave[i].TargetObjectId == selfId)
            {
                includesSelf = true;
                break;
            }
        }

        return new MitigationRequest(0, 0, _spreadWave[0].ImpactAtMs)
        {
            MarkerKind = DamageMarkerKind.Spread,
            MarkerTargetObjectId = includesSelf ? selfId : _spreadWave[0].TargetObjectId
        };
    }

    private bool QualifiesAsPartySpreadWave(in CombatFrame frame)
    {
        if (_spreadWave.Count == 0)
            return false;
        var nonTanks = 0;
        for (var i = 0; i < _spreadWave.Count; i++)
        {
            if (!_spreadWave[i].IsTank)
                nonTanks++;
        }
        return nonTanks > 0 && (!HasOtherLivingPartyMember(in frame) || _spreadWave.Count >= 2);
    }

    private static bool HasOtherLivingPartyMember(in CombatFrame frame)
    {
        var selfId = frame.Player.ObjectId;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId != 0 && member.ObjectId != selfId && member.IsDead != true)
                return true;
        }
        return false;
    }

    private static MitigationRequest MergeTankBusterWave(MitigationRequest previous, MitigationRequest next)
    {
        if (Math.Abs(next.ImpactAtMs - previous.ImpactAtMs) > SameWaveToleranceMs)
            return next;
        return next.MarkerKind == DamageMarkerKind.TankBuster && previous.MarkerKind != DamageMarkerKind.TankBuster
            ? previous with { MarkerKind = DamageMarkerKind.TankBuster }
            : previous;
    }

    private static MitigationRequest MergeWave(MitigationRequest? current, MitigationRequest next)
    {
        if (current is not { } previous || next.ImpactAtMs - previous.ImpactAtMs > SameWaveToleranceMs)
            return next;
        // 同一波分散可能给多个队友挂标记。连续分摊比同批的普通标记更具体。
        return next.MarkerKind == DamageMarkerKind.MultiHitStack && previous.MarkerKind != DamageMarkerKind.MultiHitStack
            ? next with { ImpactAtMs = previous.ImpactAtMs }
            : previous;
    }

    private readonly record struct SpreadRecipient(ulong TargetObjectId, bool IsTank, long ImpactAtMs);

    internal static bool IsPartyRecipient(in CombatFrame frame, ulong target)
    {
        if (target == 0)
            return false;
        if (target == frame.Player.ObjectId)
            return true;
        foreach (ref readonly var member in frame.Party.Span)
            if (member.ObjectId == target && member.IsDead == false)
                return true;
        return false;
    }

    private static bool IsHostileRecipient(in CombatFrame frame, ulong target) =>
        TargetSelection.TryFindEntity(frame, target, out var entity)
        && entity is { Category: CombatEntityCategory.Hostile, IsHostile: true, IsDead: false };
}
