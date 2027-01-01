using System.Numerics;
using System.Runtime.InteropServices;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>Queues captured events in server order and delivers those due this tick.</summary>
public sealed partial class TriEngineReplayRunner
{
    private sealed partial class ReplaySession
    {
        private readonly Dictionary<(ulong Target, uint StatusId), (ulong Source, uint StatusId, long ExpireAtMs, byte Stacks, ushort ExtraParam)> _activeStatuses = new();
        private readonly HashSet<(ulong Target, uint StatusId)> _activeRaidBuffKeys = new();

        private readonly Dictionary<ulong, List<ActiveCastEntry>> _activeCasts = new();
        private readonly Dictionary<long, long> _dynamicSpawnedAt = new();
        private readonly Dictionary<long, long> _dynamicDespawnedAt = new();
        private readonly Dictionary<(ulong SourceObjId, uint ActionId), List<CompletedCastSnapshot>> _completedCastSnapshots = new();
        private readonly Dictionary<ulong, Vector2> _lastKnownActorPosXZ = new(64);
        private readonly Dictionary<ulong, float> _lastKnownActorFacing = new(64);

        private uint _nextCastSeq;
        private readonly List<(long DeliverAtMs, ulong Sequence, CombatEvent Event)> _downlinkQueue = new(32);
        private readonly List<(long DeliverAtMs, ulong Sequence, ExtendedCombatEvent Event)> _extendedDownlinkQueue = new(16);

        private int _eventCursor;

        private readonly List<ReplayTimelineEvent> _frameActionEffects = new(8);

        private readonly List<CombatEvent> _frameEventsBuf = new(16);
        private readonly List<ExtendedCombatEvent> _frameExtendedBuf = new(16);

        private void ReadEvents(ref Frame frame)
        {
            // (a) 收集外生事件并应用下行延迟 + 确定性抖动（落实 DownlinkLatencyMs 与 ServerTickJitterMaxMs）。
            _frameActionEffects.Clear();

            while (_eventCursor < _timeline.Events.Count && _timeline.Events[_eventCursor].AtMs <= frame.ElapsedMs)
            {
                var te = _timeline.Events[_eventCursor++];
                var srcObjId = ResolveObjectId(te.SourceActorId, _actorById, _selfObjectId);
                var tgtObjId = te.TargetActorId.HasValue
                    ? ResolveObjectId(te.TargetActorId.Value, _actorById, _selfObjectId)
                    : (ulong?)null;
                var deliverAtMs = _quantizer.ComputeDownlinkArrivalMs(_simNowMs, te.ActionId, (int)te.Sequence);
                var seq = (ulong)te.Sequence;

                switch (te.Kind)
                {
                    case ReplayTimelineEventKind.CastStarted:
                        if (!IsExcludedNonHostileSource(te.SourceActorId, te.SourceDataId, _actorById))
                        {
                            var dur = te.CastDurationMs ?? 3_000L;
                            Vector2? castLocXZ = te.X.HasValue && te.Z.HasValue ? new Vector2(te.X.Value, te.Z.Value) : null;
                            var entry = new ActiveCastEntry(te.ActionId, te.AtMs, te.AtMs + dur, dur, castLocXZ, te.FacingRad, tgtObjId, ++_nextCastSeq);
                            if (!_activeCasts.TryGetValue(srcObjId, out var castList))
                            {
                                castList = new List<ActiveCastEntry>(2);
                                _activeCasts[srcObjId] = castList;
                            }
                            var insertAt = castList.Count;
                            while (insertAt > 0 && castList[insertAt - 1].EndAtMs > entry.EndAtMs)
                                insertAt--;
                            castList.Insert(insertAt, entry);
                            _bossTrackBars.Add(new GanttBarItem(te.AtMs, te.AtMs + dur, te.Label ?? $"Cast {te.ActionId}", te.ActionId, "boss-cast"));
                            _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.CastStarted, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId)
                            {
                                EffectPositionYalms = castLocXZ is { } cl ? new Vector3(cl.X, 0f, cl.Y) : null,
                                TargetsLocalPlayer = tgtObjId == _selfObjectId,
                            }));
                        }
                        break;

                    case ReplayTimelineEventKind.ActionEffect:
                        if (!IsExcludedNonHostileSource(te.SourceActorId, te.SourceDataId, _actorById))
                        {
                            var isDup = false;
                            for (var di = 0; di < _frameActionEffects.Count; di++)
                            {
                                var prev = _frameActionEffects[di];
                                if (prev.AtMs == te.AtMs && prev.SourceActorId == te.SourceActorId && prev.ActionId == te.ActionId)
                                {
                                    isDup = true;
                                    break;
                                }
                            }
                            if (!isDup)
                            {
                                if (_activeCasts.TryGetValue(srcObjId, out var castList))
                                {
                                    // 仅移除接近完成且已走完大部分读条时间的同名读条，防止延迟到达的上一波 ActionEffect 误杀下一波重叠读条。
                                    var removeIdx = -1;
                                    var bestEndDiff = long.MaxValue;
                                    for (var ci = 0; ci < castList.Count; ci++)
                                    {
                                        var entry = castList[ci];
                                        if (entry.ActionId != te.ActionId)
                                            continue;
                                        var minCompleteAt = entry.StartAtMs + Math.Max(200L, (long)(entry.TotalMs * 0.55));
                                        if (frame.ElapsedMs < entry.EndAtMs - 600L || frame.ElapsedMs < minCompleteAt)
                                            continue;
                                        var endDiff = Math.Abs(frame.ElapsedMs - entry.EndAtMs);
                                        if (endDiff < bestEndDiff)
                                        {
                                            bestEndDiff = endDiff;
                                            removeIdx = ci;
                                        }
                                    }
                                    if (removeIdx >= 0)
                                    {
                                        var removed = castList[removeIdx];
                                        RecordCompletedCastSnapshot(
                                            _completedCastSnapshots,
                                            srcObjId,
                                            CaptureCompletedCastSnapshot(
                                                srcObjId,
                                                in removed,
                                                te,
                                                _actorById,
                                                _lastKnownActorPosXZ,
                                                _lastKnownActorFacing,
                                                frame.ElapsedMs),
                                            frame.ElapsedMs);
                                        castList.RemoveAt(removeIdx);
                                        if (castList.Count == 0)
                                            _activeCasts.Remove(srcObjId);
                                    }
                                }
                                _frameActionEffects.Add(te);
                            }
                            Vector3? effectPos = te.X.HasValue && te.Z.HasValue ? new Vector3(te.X.Value, 0f, te.Z.Value) : null;
                            _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.ActionEffect, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)
                            {
                                EffectPositionYalms = effectPos,
                                TargetsLocalPlayer = tgtObjId == _selfObjectId,
                            }));
                        }
                        break;

                    case ReplayTimelineEventKind.CastFinished:
                        if (!IsExcludedNonHostileSource(te.SourceActorId, te.SourceDataId, _actorById))
                        {
                            if (_activeCasts.TryGetValue(srcObjId, out var castList))
                            {
                                for (var ci = 0; ci < castList.Count; ci++)
                                {
                                    if (te.ActionId == 0u || castList[ci].ActionId == te.ActionId)
                                    {
                                        var removed = castList[ci];
                                        RecordCompletedCastSnapshot(
                                            _completedCastSnapshots,
                                            srcObjId,
                                            CaptureCompletedCastSnapshot(
                                                srcObjId,
                                                in removed,
                                                te,
                                                _actorById,
                                                _lastKnownActorPosXZ,
                                                _lastKnownActorFacing,
                                                frame.ElapsedMs),
                                            frame.ElapsedMs);
                                        castList.RemoveAt(ci);
                                        break;
                                    }
                                }
                                if (castList.Count == 0)
                                    _activeCasts.Remove(srcObjId);
                            }
                            Vector3? finishPos = te.X.HasValue && te.Z.HasValue ? new Vector3(te.X.Value, 0f, te.Z.Value) : null;
                            _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.CastFinished, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)
                            {
                                EffectPositionYalms = finishPos,
                                TargetsLocalPlayer = tgtObjId == _selfObjectId,
                            }));
                        }
                        break;

                    case ReplayTimelineEventKind.CastCancelled:
                        if (!IsExcludedNonHostileSource(te.SourceActorId, te.SourceDataId, _actorById))
                        {
                            if (_activeCasts.TryGetValue(srcObjId, out var castList))
                            {
                                for (var ci = castList.Count - 1; ci >= 0; ci--)
                                {
                                    if (te.ActionId == 0u || castList[ci].ActionId == te.ActionId)
                                    {
                                        castList.RemoveAt(ci);
                                        break;
                                    }
                                }
                                if (castList.Count == 0)
                                    _activeCasts.Remove(srcObjId);
                            }
                            _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.CastCancelled, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                        }
                        break;

                    case ReplayTimelineEventKind.StatusApplied:
                        var stTarget = tgtObjId ?? srcObjId;
                        var stDur = te.DurationMs ?? 15_000L;
                        var stStacks = (byte)Math.Clamp(te.AuxValue, 1u, 255u);
                        _activeStatuses[(stTarget, te.ActionId)] = (srcObjId, te.ActionId, te.AtMs + stDur, stStacks, te.ExtraParam);
                        _world.ApplyNpcStatus(stTarget, te.ActionId, srcObjId, stDur, stStacks, extraParam: te.ExtraParam);
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.StatusApplied, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, stTarget, AuxiliaryValue: te.AuxValue)));
                        break;

                    case ReplayTimelineEventKind.StatusRemoved:
                        var rmTarget = tgtObjId ?? srcObjId;
                        _activeStatuses.Remove((rmTarget, te.ActionId));
                        _world.RemoveNpcStatus(rmTarget, te.ActionId);
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.StatusRemoved, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, rmTarget)));
                        break;

                    case ReplayTimelineEventKind.Headmarker:
                        // An unresolved explicit target must never become the substituted player.
                        var markerTargetId = te.TargetActorId is null or 0 ? te.SourceActorId : te.TargetActorId.Value;
                        if (te.ActionId == 0 || !_actorById.TryGetValue(markerTargetId, out var markerTarget)
                            || markerTarget.ObjectId == 0 || !markerTarget.IsPresentAt(te.AtMs))
                            break;
                        var markerSourceId = _actorById.TryGetValue(te.SourceActorId, out var markerSource)
                            && markerSource.ObjectId != 0 && markerSource.IsPresentAt(te.AtMs)
                            ? markerSource.ObjectId : markerTarget.ObjectId;
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(
                            CombatEventKind.Headmarker, markerSourceId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, markerTarget.ObjectId, AuxiliaryValue: te.AuxValue)));
                        break;

                    case ReplayTimelineEventKind.Tether:
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.Tether, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                        break;

                    case ReplayTimelineEventKind.TetherBroken:
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.TetherBroken, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                        break;

                    case ReplayTimelineEventKind.NpcYell:
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.NpcYell, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                        break;

                    case ReplayTimelineEventKind.PlayActionTimeline:
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.PlayActionTimeline, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                        break;

                    case ReplayTimelineEventKind.EventObjectState:
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.EventObjectState, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                        break;

                    case ReplayTimelineEventKind.EventObjectAnimation:
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.EventObjectAnimation, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, tgtObjId, AuxiliaryValue: te.AuxValue)));
                        break;

                    case ReplayTimelineEventKind.EventVfx:
                        var vfxTarget = tgtObjId ?? srcObjId;
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.EventVfx, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, vfxTarget, AuxiliaryValue: te.AuxValue)));
                        _extendedDownlinkQueue.Add((deliverAtMs, seq, new ExtendedCombatEvent(
                            ExtendedCombatEventKind.TargetVfx,
                            srcObjId,
                            te.ActionId,
                            _simNowMs,
                            TargetObjectId: vfxTarget,
                            Param1: te.AuxValue)));
                        break;

                    case ReplayTimelineEventKind.DirectorUpdate:
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(CombatEventKind.DirectorUpdate, srcObjId, te.ActionId, _simNowMs, ReplayCaptureSourceOrdinal, seq, AuxiliaryValue: te.AuxValue)));
                        _extendedDownlinkQueue.Add((deliverAtMs, seq, new ExtendedCombatEvent(
                            ExtendedCombatEventKind.DirectorUpdate,
                            srcObjId,
                            te.ActionId,
                            _simNowMs,
                            Param1: te.AuxValue)));
                        break;

                    case ReplayTimelineEventKind.MapEffect:
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(
                            CombatEventKind.MapEffect,
                            srcObjId,
                            te.MapEffectState != 0u ? te.MapEffectState : te.ActionId,
                            _simNowMs,
                            ReplayCaptureSourceOrdinal,
                            seq,
                            AuxiliaryValue: te.MapEffectIndex)));
                        break;

                    case ReplayTimelineEventKind.LegacyMapEffect:
                        _downlinkQueue.Add((deliverAtMs, seq, new CombatEvent(
                            CombatEventKind.LegacyMapEffect,
                            srcObjId,
                            te.MapEffectState != 0u ? te.MapEffectState : te.ActionId,
                            _simNowMs,
                            ReplayCaptureSourceOrdinal,
                            seq,
                            AuxiliaryValue: te.MapEffectIndex != 0 ? te.MapEffectIndex : te.AuxValue)));
                        break;

                    case ReplayTimelineEventKind.EventObjSpawn:
                        _dynamicSpawnedAt[te.SourceActorId] = te.AtMs;
                        break;

                    case ReplayTimelineEventKind.EventObjDespawn:
                        _dynamicDespawnedAt[te.SourceActorId] = te.AtMs;
                        break;

                    case ReplayTimelineEventKind.WeatherChanged:
                        _world.SetEncounter(_world.Encounter with { WeatherId = (byte)Math.Clamp(te.AuxValue, 1u, 255u) });
                        break;
                }
            }
        }

        private void DeliverEvents()
        {
            // Deliver only events that have reached the client, in source order within the frame.
            _frameEventsBuf.Clear();
            var writeIdx = 0;
            for (var q = 0; q < _downlinkQueue.Count; q++)
            {
                var item = _downlinkQueue[q];
                if (item.DeliverAtMs <= _simNowMs)
                    _frameEventsBuf.Add(item.Event);
                else
                    _downlinkQueue[writeIdx++] = item;
            }
            if (writeIdx < _downlinkQueue.Count)
                _downlinkQueue.RemoveRange(writeIdx, _downlinkQueue.Count - writeIdx);
            if (_frameEventsBuf.Count > 1)
                _frameEventsBuf.Sort(static (a, b) => a.SourceSequence.CompareTo(b.SourceSequence));

            if (_frameEventsBuf.Count > 0)
                _eventCapture.EnqueueFrameEvents(_frameEventsBuf);

            _frameExtendedBuf.Clear();
            var extWriteIdx = 0;
            for (var q = 0; q < _extendedDownlinkQueue.Count; q++)
            {
                var item = _extendedDownlinkQueue[q];
                if (item.DeliverAtMs <= _simNowMs)
                    _frameExtendedBuf.Add(item.Event);
                else
                    _extendedDownlinkQueue[extWriteIdx++] = item;
            }
            if (extWriteIdx < _extendedDownlinkQueue.Count)
                _extendedDownlinkQueue.RemoveRange(extWriteIdx, _extendedDownlinkQueue.Count - extWriteIdx);
            if (_frameExtendedBuf.Count > 0)
                _eventCapture.EnqueueExtendedEvents(CollectionsMarshal.AsSpan(_frameExtendedBuf));
        }
    }

    private static Vector2 ResolveEventPosition(ReplayTimelineEvent ev, Dictionary<long, ReplayActorTrack> actorById, long elapsedMs)
    {
        if (ev.X.HasValue && ev.Z.HasValue)
            return new Vector2(ev.X.Value, ev.Z.Value);
        if (actorById.TryGetValue(ev.SourceActorId, out var src))
        {
            SparseTrajectoryReconstructor.SamplePoseClamped(src, elapsedMs, out var pos, out _, out _, out _, out _);
            return pos;
        }
        return Vector2.Zero;
    }

    private static float ResolveEventFacing(ReplayTimelineEvent ev, Dictionary<long, ReplayActorTrack> actorById, long elapsedMs)
    {
        if (ev.FacingRad.HasValue)
            return ev.FacingRad.Value;
        if (actorById.TryGetValue(ev.SourceActorId, out var src))
        {
            SparseTrajectoryReconstructor.SamplePoseClamped(src, elapsedMs, out _, out var facing, out _, out _, out _);
            return facing;
        }
        return 0f;
    }

    private static void PruneExpired(
        Dictionary<ulong, List<ActiveCastEntry>> casts,
        Dictionary<(ulong Target, uint StatusId), (ulong Source, uint StatusId, long ExpireAtMs, byte Stacks, ushort ExtraParam)> statuses,
        long elapsedMs,
        SimulatedCombatWorld world,
        Dictionary<(ulong SourceObjId, uint ActionId), List<CompletedCastSnapshot>> completedCasts,
        Dictionary<ulong, Vector2> lastKnownActorPosXZ,
        Dictionary<ulong, float> lastKnownActorFacing)
    {
        List<ulong>? expiredCasts = null;
        foreach (var kv in casts)
        {
            var list = kv.Value;
            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].EndAtMs <= elapsedMs)
                {
                    var expired = list[i];
                    var srcPos = lastKnownActorPosXZ.TryGetValue(kv.Key, out var lp) ? lp : (expired.LocationXZ ?? Vector2.Zero);
                    var srcFacing = expired.RotationRad ?? (lastKnownActorFacing.TryGetValue(kv.Key, out var lf) ? lf : 0f);
                    RecordCompletedCastSnapshot(
                        completedCasts,
                        kv.Key,
                        new CompletedCastSnapshot(
                            expired.ActionId,
                            srcPos,
                            expired.LocationXZ,
                            srcFacing,
                            expired.TargetObjectId,
                            expired.EndAtMs),
                        elapsedMs);
                    list.RemoveAt(i);
                }
            }
            if (list.Count == 0)
                (expiredCasts ??= []).Add(kv.Key);
        }

        if (expiredCasts is not null)
        {
            foreach (var k in expiredCasts)
                casts.Remove(k);
        }

        const long CompletedCastRetentionMs = 2_000L;
        var minKeepSnapMs = elapsedMs - CompletedCastRetentionMs;
        List<(ulong SourceObjId, uint ActionId)>? expiredSnapKeys = null;
        foreach (var kv in completedCasts)
        {
            var snaps = kv.Value;
            for (var i = snaps.Count - 1; i >= 0; i--)
            {
                if (snaps[i].EndAtMs < minKeepSnapMs)
                    snaps.RemoveAt(i);
            }
            if (snaps.Count == 0)
                (expiredSnapKeys ??= []).Add(kv.Key);
        }

        if (expiredSnapKeys is not null)
        {
            foreach (var k in expiredSnapKeys)
                completedCasts.Remove(k);
        }

        List<(ulong Target, uint StatusId)>? expiredStatuses = null;
        foreach (var kv in statuses)
        {
            if (kv.Value.ExpireAtMs <= elapsedMs)
                (expiredStatuses ??= []).Add(kv.Key);
        }

        if (expiredStatuses is not null)
        {
            foreach (var k in expiredStatuses)
            {
                statuses.Remove(k);
                world.RemoveNpcStatus(k.Target, k.StatusId);
            }
        }
    }

    private static bool IsExcludedNonHostileSource(long sourceActorId, uint sourceDataId, Dictionary<long, ReplayActorTrack> actorById) =>
        actorById.TryGetValue(sourceActorId, out var src)
            ? src.Kind == ReplayEntityKind.Player
            : sourceDataId == 0u;

    private static ulong ResolveObjectId(long actorId, Dictionary<long, ReplayActorTrack> actorById, ulong fallbackSelfId) =>
        actorById.TryGetValue(actorId, out var track) ? track.ObjectId : fallbackSelfId;

    private readonly record struct ActiveCastEntry(
        uint ActionId,
        long StartAtMs,
        long EndAtMs,
        long TotalMs,
        Vector2? LocationXZ,
        float? RotationRad,
        ulong? TargetObjectId,
        uint CastSeq);

    private readonly record struct CompletedCastSnapshot(
        uint ActionId,
        Vector2 SourcePosXZ,
        Vector2? CastLocationXZ,
        float FacingRad,
        ulong? TargetObjId,
        long EndAtMs);
}
