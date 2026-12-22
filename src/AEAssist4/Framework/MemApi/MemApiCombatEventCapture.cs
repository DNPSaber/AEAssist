using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using Dalamud.Game;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace AEAssist4.Framework.MemApi;

/// <summary>宿主原生战斗事件采集适配器（挂载游戏底层回调并写入固定容量环形缓冲）。</summary>
[Service(typeof(IMemApiCombatEventCapture))]
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "Hooks run on the game thread, which is the framework thread; the ring buffer is single-thread bounded.")]
internal sealed unsafe class MemApiCombatEventCapture(
    IGameInteropProvider interop,
    IObjectTable objectTable,
    IClock clock,
    IMemApiEnemyActionEffects? enemyActionEffects = null)
    : IMemApiCombatEventCapture, IActionEffectTargetSource, IDisposable
{
    internal const int RingCapacity = 512;
    internal const ushort CaptureSourceOrdinal = 2;

    private const ulong InvalidObjectId = 0xE000_0000;
    private const int MaxActionEffectTargets = 32;
    private const int MaxTimelineSyncSlots = 10;
    private const byte DamageEffect = 3;
    private const byte BlockedDamageEffect = 5;
    private const byte ParriedDamageEffect = 6;
    private const byte LargeDamageFlag = 0x40;
    private const byte EffectAtSourceFlag = 0x80;

    private const string ActorControlSignature = "E8 ?? ?? ?? ?? 0F B7 0B 83 E9 64";
    private const string PlayActionTimelineSyncSignature =
        "48 8B D1 48 8D 0D ?? ?? ?? ?? E9 ?? ?? ?? ?? CC CC CC CC CC CC CC CC CC CC CC CC CC CC CC CC CC 40 53 56";
    private const string NpcYellSignature =
        "48 83 EC 68 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 44 24 ?? 0F 10 41 10";
    private const string MapEffectSignature =
        "48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 48 83 EC 20 8B FA 41 0F B7 E8";
    private const string MultiMapEffectSignature = "40 55 41 57 48 83 EC ?? 48 83 B9";

    private readonly CombatEvent[] _ring = new CombatEvent[RingCapacity];
    private readonly ulong[] _effectTargets = new ulong[RingCapacity * MaxActionEffectTargets];
    private readonly EffectTargetEntry[] _effectTargetEntries = new EffectTargetEntry[RingCapacity];

    private readonly record struct EffectTargetEntry(
        ulong Sequence, ulong Actor, uint Action, long ObservedAtMs, int Count, ulong RawAnimationTargetId);
    private int _head;
    private int _count;
    private ulong _nextSequence = 1;
    private bool _overflowed;
    private bool _started;
    private bool _actionEffectHookActive;
    private uint _warnedFlags;

    private Hook<ProcessPacketActorControlDelegate>? _actorControlHook;
    private Hook<ProcessPlayActionTimelineSyncDelegate>? _timelineSyncHook;
    private Hook<ProcessPacketNpcYellDelegate>? _npcYellHook;
    private Hook<ProcessMapEffectDelegate>? _mapEffectHook;
    private Hook<ProcessMultiMapEffectDelegate>? _multiMapEffectHook4;
    private Hook<ProcessMultiMapEffectDelegate>? _multiMapEffectHook8;
    private Hook<ProcessMultiMapEffectDelegate>? _multiMapEffectHook12;
    private Hook<EventFramework.Delegates.SetDirectorData>? _setDirectorDataHook;

    private delegate void ProcessPacketActorControlDelegate(
        uint actorId, uint category, uint p1, uint p2, uint p3, uint p4, uint p5, uint p6, uint p7, uint p8,
        ulong targetId, byte replaying);

    private delegate void ProcessPlayActionTimelineSyncDelegate(nint packet);

    private delegate void ProcessPacketNpcYellDelegate(nint packet);

    private delegate void ProcessMapEffectDelegate(void* self, uint index, ushort s1, ushort s2);

    private delegate void ProcessMultiMapEffectDelegate(void* self, void* data);

    [StructLayout(LayoutKind.Explicit, Size = 0x64)]
    internal struct PlayActionTimelineSyncPacket
    {
        [FieldOffset(0x00)] public fixed ulong ObjectIds[MaxTimelineSyncSlots];
        [FieldOffset(0x50)] public fixed ushort ActionTimelines[MaxTimelineSyncSlots];
    }

    public bool IsActionEffectHookActive => _started && _actionEffectHookActive;

    public void Start()
    {
        if (_started)
            return;
        _started = true;

        TryInstallActionEffectObserver();
        TryInstallHook(ref _actorControlHook, ActorControlSignature, OnActorControl, WarnFlag.ActorControl, "ActorControl");
        TryInstallHook(ref _timelineSyncHook, PlayActionTimelineSyncSignature, OnPlayActionTimelineSync,
            WarnFlag.TimelineSync, "PlayActionTimelineSync");
        TryInstallHook(ref _npcYellHook, NpcYellSignature, OnNpcYell, WarnFlag.NpcYell, "NpcYell");
        TryInstallHook(ref _mapEffectHook, MapEffectSignature, OnMapEffect, WarnFlag.MapEffect, "MapEffect");
        if (_mapEffectHook is not null)
            TryInstallMultiMapEffects();
        TryInstallSetDirectorData();
    }

    public void Stop()
    {
        _started = false;
        _actionEffectHookActive = false;
        if (enemyActionEffects is MemApiEnemyActionEffects shared)
            shared.RegisterEventObserver(null);

        DisposeHook(ref _actorControlHook);
        DisposeHook(ref _timelineSyncHook);
        DisposeHook(ref _npcYellHook);
        DisposeHook(ref _mapEffectHook);
        DisposeHook(ref _multiMapEffectHook4);
        DisposeHook(ref _multiMapEffectHook8);
        DisposeHook(ref _multiMapEffectHook12);
        DisposeHook(ref _setDirectorDataHook);

        _head = 0;
        _count = 0;
        _overflowed = false;
        Array.Clear(_effectTargetEntries);
    }

    public ReadOnlySpan<ulong> GetActionEffectTargets(in CombatEvent effect, out ulong animationTargetId)
    {
        animationTargetId = 0;
        if (effect.Kind != CombatEventKind.ActionEffect || effect.SourceOrdinal != CaptureSourceOrdinal
            || effect.SourceSequence == 0 || effect.SourceSequence >= _nextSequence
            || _nextSequence - effect.SourceSequence > RingCapacity)
            return [];

        var slot = (int)(effect.SourceSequence % RingCapacity);
        var entry = _effectTargetEntries[slot];
        if (entry.Sequence != effect.SourceSequence || entry.Actor != effect.ActorObjectId
            || entry.Action != effect.ActionId || entry.ObservedAtMs != effect.ObservedAtMs
            || effect.TargetObjectId != _effectTargets[slot * MaxActionEffectTargets])
            return [];

        var targets = _effectTargets.AsSpan(slot * MaxActionEffectTargets, entry.Count);
        var sanitized = SanitizeObjectId(entry.RawAnimationTargetId);
        if (sanitized != 0 && targets.Contains(sanitized))
            animationTargetId = sanitized;
        return targets;
    }

    private void RememberActionEffectTargets(ulong sequence, ulong actor, uint action, long observedAtMs, ReadOnlySpan<ulong> targets, ulong rawAnimationTargetId)
    {
        var slot = (int)(sequence % RingCapacity);
        targets.CopyTo(_effectTargets.AsSpan(slot * MaxActionEffectTargets, targets.Length));
        _effectTargetEntries[slot] = new(sequence, actor, action, observedAtMs, targets.Length, rawAnimationTargetId);
    }

    public int CopyPendingEvents(Span<CombatEvent> destination, out bool overflowed)
    {
        overflowed = _overflowed;
        var toCopy = Math.Min(_count, destination.Length);
        for (var i = 0; i < toCopy; i++)
            destination[i] = _ring[(_head + i) % RingCapacity];
        return toCopy;
    }

    public void AdvancePublished(int count)
    {
        if (count <= 0 || _count == 0)
            return;

        var advance = Math.Min(count, _count);
        _head = (_head + advance) % RingCapacity;
        _count -= advance;
        // 溢出状态已在本次 CopyPendingEvents 随帧上报，发布即确认并清除，避免后续分批读取持续掩盖 DestinationTruncated。
        _overflowed = false;
    }

    public void Dispose() => Stop();

    internal void Enqueue(CombatEventKind kind, ulong actorObjectId, uint actionId, long observedAtMs,
        ulong? targetObjectId = null, uint auxiliaryValue = 0,
        Vector3? effectPositionYalms = null, bool targetsLocalPlayer = false)
    {
        var ev = new CombatEvent(
            kind,
            actorObjectId,
            actionId,
            observedAtMs,
            CaptureSourceOrdinal,
            _nextSequence++,
            targetObjectId,
            ErrorCode.None,
            auxiliaryValue)
        {
            EffectPositionYalms = effectPositionYalms,
            TargetsLocalPlayer = targetsLocalPlayer,
        };

        if (_count == RingCapacity)
        {
            _ring[_head] = ev;
            _head = (_head + 1) % RingCapacity;
            _overflowed = true;
            return;
        }

        _ring[(_head + _count) % RingCapacity] = ev;
        _count++;
    }

    /// <summary>
    /// 当前无生产 Hook 调用（仅保留给离线测试与未来 EventVfx 原生挂钩接入）。
    /// </summary>
    internal void EnqueueEventVfx(ulong targetObjectId, uint vfxId, long observedAtMs,
        ulong? sourceObjectId = null, uint auxiliaryValue = 0)
    {
        if (TryDecodeEventVfx(targetObjectId, vfxId, sourceObjectId, out var actorId, out var actionId, out var resolvedTarget))
            Enqueue(CombatEventKind.EventVfx, actorId, actionId, observedAtMs, resolvedTarget, auxiliaryValue);
    }

    internal void EnqueueLegacyMapEffect(byte sequence, byte param, ReadOnlySpan<byte> data, long observedAtMs,
        ulong actorObjectId = 0)
    {
        if (TryDecodeLegacyMapEffect(sequence, param, data, out var actionId, out var auxiliaryValue))
            Enqueue(CombatEventKind.LegacyMapEffect, actorObjectId, actionId, observedAtMs, targetObjectId: null, auxiliaryValue);
    }

    internal static bool TryDecodeEventVfx(
        ulong targetObjectId,
        uint vfxId,
        ulong? sourceObjectId,
        out ulong actorObjectId,
        out uint actionId,
        out ulong? resolvedTargetObjectId)
    {
        actorObjectId = 0;
        actionId = 0;
        resolvedTargetObjectId = null;

        if (vfxId == 0)
            return false;

        var sanitizedTarget = SanitizeObjectId(targetObjectId);
        var sanitizedSource = sourceObjectId is { } src ? SanitizeObjectId(src) : 0UL;
        actorObjectId = sanitizedSource != 0 ? sanitizedSource : sanitizedTarget;
        resolvedTargetObjectId = sanitizedTarget != 0 ? sanitizedTarget : null;
        actionId = vfxId;
        return true;
    }

    internal static bool TryDecodeLegacyMapEffect(
        byte sequence,
        byte param,
        ReadOnlySpan<byte> data,
        out uint actionId,
        out uint auxiliaryValue)
    {
        actionId = 0;
        auxiliaryValue = 0;
        if (sequence == 0 && param == 0 && data.IsEmpty)
            return false;

        actionId = (uint)sequence | ((uint)param << 8);
        var packed = 0u;
        var count = Math.Min(4, data.Length);
        for (var i = 0; i < count; i++)
            packed |= (uint)data[i] << (i * 8);
        auxiliaryValue = packed;
        return true;
    }

    internal static ulong SanitizeObjectId(ulong id) => id == InvalidObjectId ? 0 : id;

    internal static bool TryDecodeActionEffect(
        uint source,
        ActionEffectHandler.Header* header,
        GameObjectId* targets,
        out uint actionId,
        out ulong? firstTargetObjectId)
        => TryDecodeActionEffect(
            source,
            position: null,
            header,
            targets,
            localPlayerObjectId: 0,
            out actionId,
            out firstTargetObjectId,
            out _,
            out _);

    internal static bool TryDecodeActionEffect(
        uint source,
        Vector3* position,
        ActionEffectHandler.Header* header,
        GameObjectId* targets,
        ulong localPlayerObjectId,
        out uint actionId,
        out ulong? firstTargetObjectId,
        out Vector3? effectPositionYalms,
        out bool targetsLocalPlayer,
        (MemApiCombatEventCapture Owner, long AtMs)? publication = null)
    {
        actionId = 0;
        firstTargetObjectId = null;
        effectPositionYalms = null;
        targetsLocalPlayer = false;

        if (source == 0)
            return false;

        Span<ActionEffectHandler.Header> headerCopy = stackalloc ActionEffectHandler.Header[1];
        if (!NativeCaptureMemory.TryCopy(header, headerCopy)
            || headerCopy[0] is not { ActionType: (byte)ActionType.Action, ActionId: > 0, NumTargets: <= MaxActionEffectTargets } action)
            return false;

        actionId = action.ActionId;
        if (position != null)
        {
            Span<Vector3> positionCopy = stackalloc Vector3[1];
            if (NativeCaptureMemory.TryCopy(position, positionCopy))
            {
                var p = positionCopy[0];
                if (float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z))
                    effectPositionYalms = p;
            }
        }

        if (action.NumTargets == 0)
            return true;

        Span<ulong> targetIds = stackalloc ulong[action.NumTargets];
        if (!NativeCaptureMemory.TryCopy((ulong*)targets, targetIds))
            return false;

        var validCount = 0;
        for (var i = 0; i < targetIds.Length; i++)
        {
            var sanitized = SanitizeObjectId(targetIds[i]);
            if (sanitized == 0)
                continue;

            firstTargetObjectId ??= sanitized;
            if (localPlayerObjectId != 0 && sanitized == localPlayerObjectId)
                targetsLocalPlayer = true;
            if (source == localPlayerObjectId)
                targetIds[validCount++] = sanitized;
        }

        var animationTargetId = action.AnimationTargetId.Id;
        if (validCount > 1 && publication is { } captured)
            captured.Owner.RememberActionEffectTargets(captured.Owner._nextSequence, source, actionId, captured.AtMs, targetIds[..validCount], animationTargetId);

#if DEBUG
        if (publication is { } diagnostic && source == localPlayerObjectId && CombatLog.IsActive && CoreLogger.IsDebugEnabled
            && (validCount > 1 || actionId is 24397 or 24392 or 24384 or 36972 or 24395 or 24396 or 24399 or 24400 or 36969))
        {
            var animationTargetPosition = targetIds[..validCount].IndexOf(animationTargetId) + 1;
            CoreLogger.Debug($"AOEPROBE effect action={actionId} actor={source} seq={diagnostic.Owner._nextSequence} at={diagnostic.AtMs} animationTargetId={animationTargetId} animationTargetPosition={animationTargetPosition} first={firstTargetObjectId} hits={string.Join(",", targetIds[..validCount].ToArray())}");
        }
#endif
        return true;
    }

    internal static bool TryDecodeActorControl(
        uint actorId,
        uint category,
        uint p1,
        uint p2,
        uint p3,
        out CombatEventKind kind,
        out uint actionId,
        out ulong? targetObjectId,
        out uint auxiliaryValue)
        => TryDecodeActorControl(actorId, category, p1, p2, p3, out _, out kind, out actionId, out targetObjectId, out auxiliaryValue);

    internal static bool TryDecodeActorControl(
        uint actorId,
        uint category,
        uint p1,
        uint p2,
        uint p3,
        out ulong resolvedActorId,
        out CombatEventKind kind,
        out uint actionId,
        out ulong? targetObjectId,
        out uint auxiliaryValue)
    {
        resolvedActorId = actorId;
        targetObjectId = null;
        auxiliaryValue = 0;

        switch (category)
        {
            case 15:
                kind = CombatEventKind.CastCancelled;
                actionId = p3;
                return true;
            case 34:
                kind = CombatEventKind.Headmarker;
                actionId = p1;
                var iconTarget = SanitizeObjectId(p2);
                targetObjectId = iconTarget != 0 ? iconTarget : (actorId != 0 ? actorId : null);
                return true;
            case 35:
                kind = CombatEventKind.Tether;
                actionId = p2;
                var tetherTarget = SanitizeObjectId(p3);
                targetObjectId = tetherTarget != 0 ? tetherTarget : null;
                return true;
            case 47:
                kind = CombatEventKind.TetherBroken;
                actionId = p2;
                return true;
            case 109:
                kind = CombatEventKind.DirectorUpdate;
                // ActorControl category 109 中 p1 才是真实的 DirectorId，actorId 往往是本地玩家占位。
                resolvedActorId = p1 != 0 ? p1 : actorId;
                actionId = p2;
                auxiliaryValue = p3;
                return true;
            case 407:
                kind = CombatEventKind.PlayActionTimeline;
                actionId = (ushort)p1;
                return true;
            case 409:
                kind = CombatEventKind.EventObjectState;
                actionId = (ushort)p1;
                return true;
            case 410:
                kind = CombatEventKind.EventObjectAnimation;
                actionId = ((p1 & 0xFFFFu) << 16) | (p2 & 0xFFFFu);
                return true;
            default:
                kind = default;
                actionId = 0;
                return false;
        }
    }

    internal static int TryDecodePlayActionTimelineSync(nint packet, Span<(ulong ActorId, ushort TimelineId)> destination)
    {
        if (packet == 0 || destination.IsEmpty)
            return 0;

        Span<PlayActionTimelineSyncPacket> copy = stackalloc PlayActionTimelineSyncPacket[1];
        if (!NativeCaptureMemory.TryCopy((PlayActionTimelineSyncPacket*)packet, copy))
            return 0;

        var count = 0;
        ref var pkt = ref copy[0];
        for (var i = 0; i < MaxTimelineSyncSlots && count < destination.Length; i++)
        {
            var rawId = pkt.ObjectIds[i];
            if (rawId == InvalidObjectId)
                break;

            var actorId = SanitizeObjectId(rawId);
            var timelineId = pkt.ActionTimelines[i];
            if (actorId != 0 && timelineId != 0)
                destination[count++] = (actorId, timelineId);
        }

        return count;
    }

    internal static bool TryDecodeNpcYell(nint packet, out ulong sourceId, out ushort message)
    {
        sourceId = 0;
        message = 0;
        if (packet == 0)
            return false;

        Span<byte> bytes = stackalloc byte[0x10];
        if (!NativeCaptureMemory.TryCopy((byte*)packet, bytes))
            return false;

        sourceId = SanitizeObjectId(BinaryPrimitives.ReadUInt64LittleEndian(bytes));
        message = BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x0C..]);
        return message != 0;
    }

    internal static void DecodeMapEffect(uint index, ushort s1, ushort s2, out uint actionId, out uint auxiliaryValue)
    {
        actionId = s1 | ((uint)s2 << 16);
        auxiliaryValue = (byte)index;
    }

    internal static int TryDecodeMultiMapEffect(void* data, int maxEntries, Span<(byte Index, uint State)> destination)
    {
        if (data == null || maxEntries is <= 0 or > 16 || destination.IsEmpty)
            return 0;

        var byteCount = 4 + maxEntries * 5;
        Span<byte> buffer = stackalloc byte[byteCount];
        if (!NativeCaptureMemory.TryCopy((byte*)data, buffer))
            return 0;

        var entryCount = buffer[0];
        if (entryCount > maxEntries)
            return 0;

        var written = 0;
        var indexBase = 4 + maxEntries * 4;
        for (var i = 0; i < entryCount && written < destination.Length; i++)
        {
            var state = BinaryPrimitives.ReadUInt32LittleEndian(buffer[(4 + i * 4)..]);
            var index = buffer[indexBase + i];
            destination[written++] = (index, state);
        }

        return written;
    }

    internal static uint TryDecodeActionEffectDamage(
        ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects,
        GameObjectId* targets,
        ulong localPlayerObjectId,
        ulong? firstTargetObjectId)
    {
        if (header == null || effects == null || targets == null)
            return 0;

        Span<ActionEffectHandler.Header> headerCopy = stackalloc ActionEffectHandler.Header[1];
        if (!NativeCaptureMemory.TryCopy(header, headerCopy)
            || headerCopy[0] is not { NumTargets: > 0 and <= MaxActionEffectTargets } action)
            return 0;

        Span<ActionEffectHandler.TargetEffects> effectCopy = stackalloc ActionEffectHandler.TargetEffects[action.NumTargets];
        Span<ulong> targetIds = stackalloc ulong[action.NumTargets];
        if (!NativeCaptureMemory.TryCopy(effects, effectCopy) || !NativeCaptureMemory.TryCopy((ulong*)targets, targetIds))
            return 0;

        var preferLocalPlayer = false;
        if (localPlayerObjectId != 0)
        {
            for (var i = 0; i < targetIds.Length; i++)
            {
                if (SanitizeObjectId(targetIds[i]) == localPlayerObjectId)
                {
                    preferLocalPlayer = true;
                    break;
                }
            }
        }

        var matchTargetId = preferLocalPlayer ? localPlayerObjectId : (firstTargetObjectId ?? 0UL);
        if (matchTargetId == 0)
            return 0;

        uint totalDamage = 0;
        for (var i = 0; i < targetIds.Length; i++)
        {
            if (SanitizeObjectId(targetIds[i]) != matchTargetId)
                continue;

            foreach (ref readonly var effect in effectCopy[i].Effects)
            {
                if ((effect.Param4 & EffectAtSourceFlag) != 0
                    || effect.Type is not (DamageEffect or BlockedDamageEffect or ParriedDamageEffect))
                    continue;

                uint amount = (effect.Param4 & LargeDamageFlag) != 0
                    ? ((uint)effect.Param3 << 16) | effect.Value
                    : effect.Value;
                totalDamage = uint.MaxValue - totalDamage < amount ? uint.MaxValue : totalDamage + amount;
            }
        }

        return totalDamage;
    }

    internal void OnActionEffect(uint source, Character* caster, Vector3* position,
        ActionEffectHandler.Header* header, ActionEffectHandler.TargetEffects* effects, GameObjectId* targets)
    {
        if (!_started)
            return;

        var nowMs = clock.ElapsedMs;
        var localPlayerId = SanitizeObjectId(objectTable.LocalPlayer?.EntityId ?? 0UL);
        if (TryDecodeActionEffect(
                source,
                position,
                header,
                targets,
                localPlayerId,
                out var actionId,
                out var firstTarget,
                out var effectPosition,
                out var targetsLocalPlayer,
                (this, nowMs)))
        {
            var damage = firstTarget is not null && effects != null
                ? TryDecodeActionEffectDamage(header, effects, targets, localPlayerId, firstTarget)
                : 0u;
            Enqueue(
                CombatEventKind.ActionEffect,
                source,
                actionId,
                nowMs,
                firstTarget,
                auxiliaryValue: damage,
                effectPositionYalms: effectPosition,
                targetsLocalPlayer: targetsLocalPlayer);
        }
    }

    private void OnActorControl(
        uint actorId, uint category, uint p1, uint p2, uint p3, uint p4, uint p5, uint p6, uint p7, uint p8,
        ulong targetId, byte replaying)
    {
        var hook = Volatile.Read(ref _actorControlHook);
        if (hook is null)
            return;
        var original = hook.Original;
        try
        {
            if (_started && TryDecodeActorControl(actorId, category, p1, p2, p3, out var resolvedActorId,
                    out var kind, out var actionId, out var resolvedTarget, out var aux))
                Enqueue(kind, resolvedActorId, actionId, clock.ElapsedMs, resolvedTarget, aux);
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.ActorControlRuntime, "ActorControl runtime capture failed", exception);
        }
        finally
        {
            original(actorId, category, p1, p2, p3, p4, p5, p6, p7, p8, targetId, replaying);
        }
    }

    private void OnPlayActionTimelineSync(nint packet)
    {
        var hook = Volatile.Read(ref _timelineSyncHook);
        if (hook is null)
            return;
        var original = hook.Original;
        try
        {
            if (_started)
            {
                Span<(ulong ActorId, ushort TimelineId)> entries = stackalloc (ulong, ushort)[MaxTimelineSyncSlots];
                var count = TryDecodePlayActionTimelineSync(packet, entries);
                if (count > 0)
                {
                    var nowMs = clock.ElapsedMs;
                    for (var i = 0; i < count; i++)
                        Enqueue(CombatEventKind.PlayActionTimeline, entries[i].ActorId, entries[i].TimelineId, nowMs);
                }
            }
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.TimelineSyncRuntime, "PlayActionTimelineSync runtime capture failed", exception);
        }
        finally
        {
            original(packet);
        }
    }

    private void OnNpcYell(nint packet)
    {
        var hook = Volatile.Read(ref _npcYellHook);
        if (hook is null)
            return;
        var original = hook.Original;
        try
        {
            if (_started && TryDecodeNpcYell(packet, out var sourceId, out var message))
                Enqueue(CombatEventKind.NpcYell, sourceId, message, clock.ElapsedMs);
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.NpcYellRuntime, "NpcYell runtime capture failed", exception);
        }
        finally
        {
            original(packet);
        }
    }

    private void OnMapEffect(void* self, uint index, ushort s1, ushort s2)
    {
        var hook = Volatile.Read(ref _mapEffectHook);
        if (hook is null)
            return;
        var original = hook.Original;
        try
        {
            if (_started)
            {
                DecodeMapEffect(index, s1, s2, out var actionId, out var aux);
                Enqueue(CombatEventKind.MapEffect, 0, actionId, clock.ElapsedMs, auxiliaryValue: aux);
            }
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.MapEffectRuntime, "MapEffect runtime capture failed", exception);
        }
        finally
        {
            original(self, index, s1, s2);
        }
    }

    private void OnMultiMapEffect4(void* self, void* data) => HandleMultiMapEffect(ref _multiMapEffectHook4, self, data, 4);
    private void OnMultiMapEffect8(void* self, void* data) => HandleMultiMapEffect(ref _multiMapEffectHook8, self, data, 8);
    private void OnMultiMapEffect12(void* self, void* data) => HandleMultiMapEffect(ref _multiMapEffectHook12, self, data, 12);

    private void HandleMultiMapEffect(ref Hook<ProcessMultiMapEffectDelegate>? hookField, void* self, void* data, int maxEntries)
    {
        var hook = Volatile.Read(ref hookField);
        if (hook is null)
            return;
        var original = hook.Original;
        try
        {
            if (_started)
            {
                Span<(byte Index, uint State)> entries = stackalloc (byte, uint)[maxEntries];
                var count = TryDecodeMultiMapEffect(data, maxEntries, entries);
                if (count > 0)
                {
                    var nowMs = clock.ElapsedMs;
                    for (var i = 0; i < count; i++)
                        Enqueue(CombatEventKind.MapEffect, 0, entries[i].State, nowMs, auxiliaryValue: entries[i].Index);
                }
            }
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.MultiMapEffectRuntime, "MultiMapEffect runtime capture failed", exception);
        }
        finally
        {
            original(self, data);
        }
    }

    private void OnSetDirectorData(EventFramework* self, EventId eventId, byte sequence, byte unknown, byte* unionDataBuffer, ulong length)
    {
        var hook = Volatile.Read(ref _setDirectorDataHook);
        if (hook is null)
            return;
        var original = hook.Original;
        try
        {
            if (_started)
            {
                var nowMs = clock.ElapsedMs;
                uint param1 = 0;
                Span<byte> payloadBuffer = stackalloc byte[4];
                var copiedLength = 0;
                if (unionDataBuffer != null && length > 0)
                {
                    var toCopy = (int)Math.Min(length, 4UL);
                    if (NativeCaptureMemory.TryCopy(unionDataBuffer, payloadBuffer[..toCopy]))
                    {
                        copiedLength = toCopy;
                        if (toCopy >= 4)
                            param1 = BinaryPrimitives.ReadUInt32LittleEndian(payloadBuffer);
                    }
                }

                var actionId = sequence != 0 ? (uint)sequence : eventId.Id;
                if (actionId != 0)
                    Enqueue(CombatEventKind.DirectorUpdate, eventId.Id, actionId, nowMs, auxiliaryValue: param1);
                if (copiedLength > 0)
                    EnqueueLegacyMapEffect(sequence, unknown, payloadBuffer[..copiedLength], nowMs, actorObjectId: eventId.Id);
            }
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.SetDirectorDataRuntime, "SetDirectorData runtime capture failed", exception);
        }
        finally
        {
            original(self, eventId, sequence, unknown, unionDataBuffer, length);
        }
    }

    private void TryInstallActionEffectObserver()
    {
        if (enemyActionEffects is not MemApiEnemyActionEffects shared)
        {
            _actionEffectHookActive = false;
            return;
        }

        try
        {
            var error = shared.RegisterEventObserver(OnActionEffect);
            _actionEffectHookActive = error is null && shared.IsHookActive;
            if (error is not null)
                WarnOnce(WarnFlag.ActionEffect, $"Combat event capture ActionEffect hook unavailable: {error}");
        }
        catch (Exception exception)
        {
            _actionEffectHookActive = false;
            WarnOnce(WarnFlag.ActionEffect, "Combat event capture ActionEffect hook unavailable", exception);
        }
    }

    private void TryInstallHook<T>(ref Hook<T>? field, string signature, T detour, WarnFlag flag, string label) where T : Delegate
    {
        if (field is not null)
            return;

        try
        {
            var hook = interop.HookFromSignature(signature, detour);
            if (!NativeCaptureMemory.IsExecutable(hook.Address))
            {
                hook.Dispose();
                throw new InvalidOperationException("Hook target address is not executable.");
            }
            Volatile.Write(ref field, hook);
            hook.Enable();
        }
        catch (Exception exception)
        {
            DisposeHook(ref field);
            WarnOnce(flag, $"Combat event capture {label} hook unavailable", exception);
        }
    }

    private void TryInstallMultiMapEffects()
    {
        if (_multiMapEffectHook4 is not null)
            return;

        try
        {
            using var scanner = new SigScanner(doCopy: false, cacheFile: null);
            var matches = scanner.ScanAllText(MultiMapEffectSignature).ToArray();
            if (matches.Length != 3
                || !NativeCaptureMemory.IsExecutable(matches[0])
                || !NativeCaptureMemory.IsExecutable(matches[1])
                || !NativeCaptureMemory.IsExecutable(matches[2]))
                return;

            var h4 = interop.HookFromAddress<ProcessMultiMapEffectDelegate>(matches[0], OnMultiMapEffect4);
            Volatile.Write(ref _multiMapEffectHook4, h4);
            var h8 = interop.HookFromAddress<ProcessMultiMapEffectDelegate>(matches[1], OnMultiMapEffect8);
            Volatile.Write(ref _multiMapEffectHook8, h8);
            var h12 = interop.HookFromAddress<ProcessMultiMapEffectDelegate>(matches[2], OnMultiMapEffect12);
            Volatile.Write(ref _multiMapEffectHook12, h12);
            h4.Enable();
            h8.Enable();
            h12.Enable();
        }
        catch (Exception exception)
        {
            DisposeHook(ref _multiMapEffectHook4);
            DisposeHook(ref _multiMapEffectHook8);
            DisposeHook(ref _multiMapEffectHook12);
            WarnOnce(WarnFlag.MultiMapEffect, "Combat event capture MultiMapEffect hook unavailable", exception);
        }
    }

    private void TryInstallSetDirectorData()
    {
        if (_setDirectorDataHook is not null)
            return;

        try
        {
            var address = (nint)EventFramework.Addresses.SetDirectorData.Value;
            if (address == 0 || !NativeCaptureMemory.IsExecutable(address))
                return;

            var hook = interop.HookFromAddress<EventFramework.Delegates.SetDirectorData>(address, OnSetDirectorData);
            Volatile.Write(ref _setDirectorDataHook, hook);
            hook.Enable();
        }
        catch (Exception exception)
        {
            DisposeHook(ref _setDirectorDataHook);
            WarnOnce(WarnFlag.SetDirectorData, "Combat event capture SetDirectorData hook unavailable", exception);
        }
    }

    private static void DisposeHook<T>(ref Hook<T>? field) where T : Delegate
    {
        var hook = Volatile.Read(ref field);
        if (hook is null)
            return;

        hook.Dispose();
        Volatile.Write(ref field, null);
    }

    private void WarnOnce(WarnFlag flag, string message, Exception? exception = null)
    {
        var bit = 1u << (int)flag;
        if ((_warnedFlags & bit) != 0)
            return;
        _warnedFlags |= bit;
        CoreLogger.Warning(exception is null ? message : $"{message}: {exception.Message}");
    }

    private enum WarnFlag
    {
        ActionEffect = 0,
        ActorControl = 1,
        ActorControlRuntime = 2,
        TimelineSync = 3,
        TimelineSyncRuntime = 4,
        NpcYell = 5,
        NpcYellRuntime = 6,
        MapEffect = 7,
        MapEffectRuntime = 8,
        MultiMapEffect = 9,
        MultiMapEffectRuntime = 10,
        SetDirectorData = 11,
        SetDirectorDataRuntime = 12,
    }
}
