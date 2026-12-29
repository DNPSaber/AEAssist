using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi.NetworkCapture;
using AEAssist4.Framework.Services;
using Dalamud.Game;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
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
    IMemApiEnemyActionEffects? enemyActionEffects = null,
    IFramework? framework = null,
    Configuration? configuration = null,
    ISigScanner? sigScanner = null,
    IMemApiData? data = null)
    : IMemApiCombatEventCapture, IActionEffectTargetSource, IDisposable
{
    internal const int RingCapacity = 512;
    internal const int ExtendedRingCapacity = 256;
    internal const ushort CaptureSourceOrdinal = 2;
    internal const int MaxRsvCacheEntries = 512;
    private const int MaxRsvKeyBytes = 48;
    private const int MaxRsvValueBytes = 4096;
    private const int MaxEffectResultEntries = 16;
    private const int MaxEffectResultBasicEntries = 64;
    private const int MaxMultiMapEffectEntries = 12;
    private const uint ActionLoSBlockedCode = 562u;

    private const ulong InvalidObjectId = 0xE000_0000;
    private const int MaxActionEffectTargets = 32;
    private const int MaxTimelineSyncSlots = 10;
    private const int ActorCastCacheCapacity = 128;
    private const float ActorCastCoordScale = (float)(2000.0 / 65535.0);
    private const float ActorCastAngleScale = (float)(2.0 * Math.PI / 65535.0);
    private const byte DamageEffect = 3;
    private const byte BlockedDamageEffect = 5;
    private const byte ParriedDamageEffect = 6;
    private const byte LargeDamageFlag = 0x40;
    private const byte EffectAtSourceFlag = 0x80;

    private const string ActorCastSignature = "40 53 57 48 81 EC ?? ?? ?? ?? 48 8B FA 8B D1";
    private const string ActorControlSignature = "E8 ?? ?? ?? ?? 0F B7 0B 83 E9 64";
    private const string PlayActionTimelineSyncSignature =
        "48 8B D1 48 8D 0D ?? ?? ?? ?? E9 ?? ?? ?? ?? CC CC CC CC CC CC CC CC CC CC CC CC CC CC CC CC CC 40 53 56";
    private const string NpcYellSignature =
        "48 83 EC 68 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 44 24 ?? 0F 10 41 10";
    private const string MapEffectSignature =
        "48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 48 83 EC 20 8B FA 41 0F B7 E8";
    private const string MultiMapEffectSignature = "40 55 41 57 48 83 EC ?? 48 83 B9";
    private const string SystemLogMessageSignature = "E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 0F B6 47 28";
    private const string EffectResultSignature = "48 8B C4 44 88 40 18 89 48 08";
    private const string EffectResultBasicSignature = "40 53 41 54 41 55 48 83 EC 40 83 3D ?? ?? ?? ?? ??";
    private const string RsvDataSignature = "44 8B 09 4C 8D 41 34";
    private const string FateInfoSignature = "E8 ?? ?? ?? ?? E9 ?? ?? ?? ?? 0F B7 4F 10 48 8D 57 12 41 B8";

    private readonly CombatEvent[] _ring = new CombatEvent[RingCapacity];
    private readonly ExtendedCombatEvent[] _extendedRing = new ExtendedCombatEvent[ExtendedRingCapacity];
    private readonly BoundedRsvCache _rsvCache = new(MaxRsvCacheEntries);
    private int _extHead;
    private int _extCount;
    private ActionLoSFailure? _lastLoSFailure;
    private ReadOnlyPacketInterceptor? _packetInterceptor;
    private readonly ulong[] _effectTargets = new ulong[RingCapacity * MaxActionEffectTargets];
    private readonly EffectTargetEntry[] _effectTargetEntries = new EffectTargetEntry[RingCapacity];
    private readonly ActorCastCacheEntry[] _lastCasts = new ActorCastCacheEntry[ActorCastCacheCapacity];
    private int _lastCastCount;

    private struct ActorCastCacheEntry
    {
        public ulong ActorId;
        public uint ActionId;
        public ushort SpellId;
        public Vector3 Location;
        public float RotationRad;
        public bool HasLocation;
        public long ObservedAtMs;
    }

    private readonly record struct EffectTargetEntry(
        ulong Sequence, ulong Actor, uint Action, long ObservedAtMs, int Count, ulong RawAnimationTargetId);
    private int _head;
    private int _count;
    private ulong _nextSequence = 1;
    private bool _overflowed;
    private volatile bool _started;
    private volatile bool _actionEffectHookActive;
    private uint _warnedFlags;

    private Hook<ProcessPacketActorCastDelegate>? _actorCastHook;
    private Hook<ProcessPacketActorControlDelegate>? _actorControlHook;
    private Hook<ProcessPlayActionTimelineSyncDelegate>? _timelineSyncHook;
    private Hook<ProcessPacketNpcYellDelegate>? _npcYellHook;
    private Hook<ProcessMapEffectDelegate>? _mapEffectHook;
    private Hook<ProcessMultiMapEffectDelegate>? _mapEffect4Hook;
    private Hook<ProcessMultiMapEffectDelegate>? _mapEffect8Hook;
    private Hook<ProcessMultiMapEffectDelegate>? _mapEffect12Hook;
    private Hook<ProcessSystemLogMessageDelegate>? _systemLogMessageHook;
    private Hook<ProcessPacketEffectResultDelegate>? _effectResultHook;
    private Hook<ProcessPacketEffectResultDelegate>? _effectResultBasicHook;
    private Hook<ProcessPacketRsvDataDelegate>? _rsvDataHook;
    private Hook<ProcessPacketFateInfoDelegate>? _fateInfoHook;
    private Hook<ActionManager.Delegates.GetActionInRangeOrLoS>? _getActionInRangeOrLoSHook;
    private Hook<EventFramework.Delegates.SetDirectorData>? _setDirectorDataHook;

    private delegate void ProcessPacketActorCastDelegate(uint casterId, nint packet);

    private delegate void ProcessPacketActorControlDelegate(
        uint actorId, uint category, uint p1, uint p2, uint p3, uint p4, uint p5, uint p6, uint p7, uint p8,
        ulong targetId, byte replaying);

    private delegate void ProcessPlayActionTimelineSyncDelegate(nint packet);

    private delegate void ProcessPacketNpcYellDelegate(nint packet);

    private delegate void ProcessMapEffectDelegate(void* self, uint index, ushort s1, ushort s2);

    private delegate void ProcessMultiMapEffectDelegate(ContentDirector* director, byte* packet);

    private delegate void* ProcessSystemLogMessageDelegate(uint entityId, uint messageId, int* args, byte argCount);

    private delegate void ProcessPacketEffectResultDelegate(uint targetId, byte* packet, byte replaying);

    private delegate void ProcessPacketRsvDataDelegate(byte* packet);

    private delegate void* ProcessPacketFateInfoDelegate(ulong fateId, long startTimestamp, ulong durationSecs);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct EffectResultEntryHeader
    {
        public uint RelatedActionSequence;
        public uint ActorId;
        public uint CurHp;
        public uint MaxHp;
        public ushort CurMp;
        public byte RelatedTargetIndex;
        public byte ClassId;
        public byte ShieldValue;
        public byte EffectCount;
        public ushort Padding;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct EffectResultBasicEntry
    {
        public uint RelatedActionSequence;
        public uint ActorId;
        public uint CurHp;
        public byte RelatedTargetIndex;
        public byte UnknownD;
        public ushort UnknownE;
    }

    private const int EffectResultEntryStride = 0x58;

    private sealed class BoundedRsvCache(int capacity) : IMemApiRsvCache
    {
        private readonly Dictionary<string, string> _map = new(StringComparer.Ordinal);
        private readonly Queue<string> _order = new();

        public int Count => _map.Count;

        public bool TryGetValue(string key, out string value) => _map.TryGetValue(key, out value!);

        public void Set(string key, string value)
        {
            if (string.IsNullOrEmpty(key))
                return;

            if (_map.ContainsKey(key))
            {
                _map[key] = value;
                return;
            }

            while (_order.Count >= capacity)
            {
                var oldest = _order.Dequeue();
                _map.Remove(oldest);
            }

            _map[key] = value;
            _order.Enqueue(key);
        }

        public void Clear()
        {
            _map.Clear();
            _order.Clear();
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 0x20)]
    internal struct ActorCastPacket
    {
        [FieldOffset(0x00)] public ushort SpellId;
        [FieldOffset(0x02)] public byte ActionType;
        [FieldOffset(0x03)] public byte BaseCastTime100ms;
        [FieldOffset(0x04)] public uint ActionId;
        [FieldOffset(0x08)] public float CastTime;
        [FieldOffset(0x0C)] public uint TargetId;
        [FieldOffset(0x10)] public ushort Rotation;
        [FieldOffset(0x12)] public byte Interruptible;
        [FieldOffset(0x18)] public ushort PosX;
        [FieldOffset(0x1A)] public ushort PosY;
        [FieldOffset(0x1C)] public ushort PosZ;
    }

    [StructLayout(LayoutKind.Explicit, Size = 0x64)]
    internal struct PlayActionTimelineSyncPacket
    {
        [FieldOffset(0x00)] public fixed ulong ObjectIds[MaxTimelineSyncSlots];
        [FieldOffset(0x50)] public fixed ushort ActionTimelines[MaxTimelineSyncSlots];
    }

    public bool IsActionEffectHookActive => _started && _actionEffectHookActive;

    public ActionLoSFailure? LastLoSFailure => _lastLoSFailure;

    public IMemApiRsvCache RsvCache => _rsvCache;

    public void Start()
    {
        if (framework is not null && !framework.IsInFrameworkUpdateThread)
            return;
        if (_started)
            return;
        _started = true;

        TryInstallActionEffectObserver();
        TryInstallHook(ref _actorCastHook, ActorCastSignature, OnActorCast, WarnFlag.ActorCast, "ActorCast");
        TryInstallHook(ref _actorControlHook, ActorControlSignature, OnActorControl, WarnFlag.ActorControl, "ActorControl");
        TryInstallHook(ref _timelineSyncHook, PlayActionTimelineSyncSignature, OnPlayActionTimelineSync,
            WarnFlag.TimelineSync, "PlayActionTimelineSync");
        TryInstallHook(ref _npcYellHook, NpcYellSignature, OnNpcYell, WarnFlag.NpcYell, "NpcYell");
        TryInstallHook(ref _mapEffectHook, MapEffectSignature, OnMapEffect, WarnFlag.MapEffect, "MapEffect");
        if (_mapEffectHook is not null)
            TryInstallMultiMapEffects();
        TryInstallRelativeCallHook(ref _systemLogMessageHook, SystemLogMessageSignature, OnSystemLogMessage,
            WarnFlag.SystemLogMessage, "SystemLogMessage");
        TryInstallHook(ref _effectResultHook, EffectResultSignature, OnEffectResult,
            WarnFlag.EffectResult, "EffectResult");
        TryInstallHook(ref _effectResultBasicHook, EffectResultBasicSignature, OnEffectResultBasic,
            WarnFlag.EffectResultBasic, "EffectResultBasic");
        TryInstallHook(ref _rsvDataHook, RsvDataSignature, OnRsvData, WarnFlag.RsvData, "RsvData");
        TryInstallRelativeCallHook(ref _fateInfoHook, FateInfoSignature, OnFateInfo, WarnFlag.FateInfo, "FateInfo");
        TryInstallGetActionInRangeOrLoS();
        TryInstallSetDirectorData();

        if (configuration?.EnableReadOnlyPacketCapture == true)
            SetReadOnlyPacketCaptureEnabled(true);
    }

    public void Stop()
    {
        _started = false;
        _actionEffectHookActive = false;
        if (enemyActionEffects is MemApiEnemyActionEffects shared)
            shared.RegisterEventObserver(null);

        DisposeHook(ref _actorCastHook);
        DisposeHook(ref _actorControlHook);
        DisposeHook(ref _timelineSyncHook);
        DisposeHook(ref _npcYellHook);
        DisposeHook(ref _mapEffectHook);
        DisposeHook(ref _mapEffect4Hook);
        DisposeHook(ref _mapEffect8Hook);
        DisposeHook(ref _mapEffect12Hook);
        DisposeHook(ref _systemLogMessageHook);
        DisposeHook(ref _effectResultHook);
        DisposeHook(ref _effectResultBasicHook);
        DisposeHook(ref _rsvDataHook);
        DisposeHook(ref _fateInfoHook);
        DisposeHook(ref _getActionInRangeOrLoSHook);
        DisposeHook(ref _setDirectorDataHook);
        Interlocked.Exchange(ref _packetInterceptor, null)?.Dispose();

        _head = 0;
        _count = 0;
        _overflowed = false;
        _extHead = 0;
        _extCount = 0;
        _lastLoSFailure = null;
        _rsvCache.Clear();
        Array.Clear(_effectTargetEntries);
        ClearLastCasts();
    }

    public void SetReadOnlyPacketCaptureEnabled(bool enabled)
    {
        if (!enabled)
        {
            _packetInterceptor?.SetEnabled(false);
            return;
        }

        _packetInterceptor ??= new ReadOnlyPacketInterceptor(interop, sigScanner);
        _packetInterceptor.SetEnabled(true);
    }

    public int DrainExtendedEvents(Span<ExtendedCombatEvent> destination)
    {
        var toCopy = Math.Min(_extCount, destination.Length);
        for (var i = 0; i < toCopy; i++)
            destination[i] = _extendedRing[(_extHead + i) % ExtendedRingCapacity];

        _extHead = (_extHead + toCopy) % ExtendedRingCapacity;
        _extCount -= toCopy;
        return toCopy;
    }

    internal void EnqueueExtended(
        ExtendedCombatEventKind kind,
        ulong actorObjectId,
        uint actionId,
        long observedAtMs,
        ulong targetObjectId = 0,
        uint p1 = 0,
        uint p2 = 0,
        uint p3 = 0,
        uint p4 = 0,
        uint p5 = 0,
        uint p6 = 0)
    {
        var ev = new ExtendedCombatEvent(kind, actorObjectId, actionId, observedAtMs, targetObjectId, p1, p2, p3, p4, p5, p6);
        if (_extCount == ExtendedRingCapacity)
        {
            _extendedRing[_extHead] = ev;
            _extHead = (_extHead + 1) % ExtendedRingCapacity;
            return;
        }

        _extendedRing[(_extHead + _extCount) % ExtendedRingCapacity] = ev;
        _extCount++;
    }

    internal static bool TryDecodeActorCast(
        nint packet,
        out uint actionId,
        out ushort spellId,
        out Vector3 location,
        out bool hasLocation,
        out float rotationRad)
    {
        actionId = 0;
        spellId = 0;
        location = default;
        hasLocation = false;
        rotationRad = 0f;
        if (packet == 0)
            return false;

        Span<ActorCastPacket> copy = stackalloc ActorCastPacket[1];
        if (!NativeCaptureMemory.TryCopy((ActorCastPacket*)packet, copy))
            return false;

        ref readonly var pkt = ref copy[0];
        actionId = pkt.ActionId;
        spellId = pkt.ActionType == (byte)ActionType.Action ? pkt.SpellId : (ushort)0;
        if (actionId == 0 && spellId != 0)
            actionId = spellId;

        rotationRad = (pkt.Rotation * ActorCastAngleScale) - MathF.PI;
        if (!float.IsFinite(rotationRad))
            rotationRad = 0f;

        if (pkt.PosX != 0 || pkt.PosY != 0 || pkt.PosZ != 0)
        {
            var decoded = new Vector3(
                (pkt.PosX * ActorCastCoordScale) - 1000f,
                (pkt.PosY * ActorCastCoordScale) - 1000f,
                (pkt.PosZ * ActorCastCoordScale) - 1000f);
            if (float.IsFinite(decoded.X) && float.IsFinite(decoded.Y) && float.IsFinite(decoded.Z))
            {
                location = decoded;
                hasLocation = true;
            }
        }

        return true;
    }

    internal void RememberActorCast(
        ulong actorObjectId,
        uint actionId,
        Vector3 location,
        bool hasLocation,
        float rotationRad,
        long observedAtMs,
        ushort spellId = 0)
    {
        var sanitized = SanitizeObjectId(actorObjectId);
        if (sanitized == 0 || (actionId == 0 && spellId == 0))
            return;

        for (var i = 0; i < _lastCastCount; i++)
        {
            if (_lastCasts[i].ActorId == sanitized)
            {
                _lastCasts[i] = new ActorCastCacheEntry
                {
                    ActorId = sanitized,
                    ActionId = actionId,
                    SpellId = spellId,
                    Location = location,
                    RotationRad = rotationRad,
                    HasLocation = hasLocation,
                    ObservedAtMs = observedAtMs
                };
                return;
            }
        }

        var slot = _lastCastCount;
        if (slot < ActorCastCacheCapacity)
        {
            _lastCastCount++;
        }
        else
        {
            slot = 0;
            var oldestMs = _lastCasts[0].ObservedAtMs;
            for (var i = 1; i < ActorCastCacheCapacity; i++)
            {
                if (_lastCasts[i].ObservedAtMs < oldestMs)
                {
                    oldestMs = _lastCasts[i].ObservedAtMs;
                    slot = i;
                }
            }
        }

        _lastCasts[slot] = new ActorCastCacheEntry
        {
            ActorId = sanitized,
            ActionId = actionId,
            SpellId = spellId,
            Location = location,
            RotationRad = rotationRad,
            HasLocation = hasLocation,
            ObservedAtMs = observedAtMs
        };
    }

    private static bool MatchesCachedAction(in ActorCastCacheEntry entry, uint expectedActionId)
    {
        if (expectedActionId == 0)
            return false;
        return entry.ActionId == expectedActionId
            || (entry.SpellId != 0 && entry.SpellId == expectedActionId);
    }

    internal bool TryGetLastCastLocation(ulong actorObjectId, uint expectedActionId, out Vector3 location)
    {
        var sanitized = SanitizeObjectId(actorObjectId);
        if (sanitized != 0 && expectedActionId != 0)
        {
            for (var i = 0; i < _lastCastCount; i++)
            {
                if (_lastCasts[i].ActorId == sanitized)
                {
                    if (_lastCasts[i].HasLocation && MatchesCachedAction(in _lastCasts[i], expectedActionId))
                    {
                        location = _lastCasts[i].Location;
                        return true;
                    }
                    break;
                }
            }
        }

        location = default;
        return false;
    }

    internal bool TryGetLastCastRotation(ulong actorObjectId, uint expectedActionId, out float rotationRad)
    {
        var sanitized = SanitizeObjectId(actorObjectId);
        if (sanitized != 0 && expectedActionId != 0)
        {
            for (var i = 0; i < _lastCastCount; i++)
            {
                if (_lastCasts[i].ActorId == sanitized)
                {
                    if (MatchesCachedAction(in _lastCasts[i], expectedActionId))
                    {
                        rotationRad = _lastCasts[i].RotationRad;
                        return float.IsFinite(rotationRad);
                    }
                    break;
                }
            }
        }

        rotationRad = 0f;
        return false;
    }

    internal void RemoveLastCast(ulong actorObjectId)
    {
        var sanitized = SanitizeObjectId(actorObjectId);
        if (sanitized == 0 || _lastCastCount == 0)
            return;

        for (var i = 0; i < _lastCastCount; i++)
        {
            if (_lastCasts[i].ActorId == sanitized)
            {
                _lastCastCount--;
                if (i < _lastCastCount)
                    _lastCasts[i] = _lastCasts[_lastCastCount];
                _lastCasts[_lastCastCount] = default;
                return;
            }
        }
    }

    internal void ClearLastCasts()
    {
        if (_lastCastCount > 0)
            Array.Clear(_lastCasts, 0, _lastCastCount);
        _lastCastCount = 0;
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

    internal void EnqueueLegacyMapEffect(byte sequence, byte param, ReadOnlySpan<byte> data, long observedAtMs,
        ulong actorObjectId = 0)
    {
        if (TryDecodeLegacyMapEffect(sequence, param, data, out var actionId, out var auxiliaryValue))
            Enqueue(CombatEventKind.LegacyMapEffect, actorObjectId, actionId, observedAtMs, targetObjectId: null, auxiliaryValue);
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

    internal static bool ShouldKeepActionEffectPosition(Vector3 position, bool? isTargetArea, bool hasResolvedTarget)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
            return false;
        if (isTargetArea is { } targetArea)
            return targetArea;
        // 离线或无表数据时：保留非零坐标；若为目标指向型技能且坐标为未填充全零 (0,0,0) 则视为无地面落点。
        return position != Vector3.Zero || !hasResolvedTarget;
    }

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
        (MemApiCombatEventCapture Owner, long AtMs)? publication = null,
        IMemApiData? actionData = null)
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
        var hasRawPosition = false;
        var rawPosition = Vector3.Zero;
        if (position != null)
        {
            Span<Vector3> positionCopy = stackalloc Vector3[1];
            if (NativeCaptureMemory.TryCopy(position, positionCopy))
            {
                rawPosition = positionCopy[0];
                hasRawPosition = true;
            }
        }

        if (action.NumTargets > 0)
        {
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
        }

        if (hasRawPosition)
        {
            bool? isTargetArea = actionData is not null && actionData.TryGetActionGeometry(actionId, out var geom)
                ? geom.TargetArea
                : null;
            if (ShouldKeepActionEffectPosition(rawPosition, isTargetArea, firstTargetObjectId.HasValue))
                effectPositionYalms = rawPosition;
        }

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
            case 413:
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

    internal static int TryDecodeSplitMultiMapEffect(
        byte* data,
        int maxEntries,
        byte offLow,
        byte offIndex,
        Span<(byte Index, uint State)> destination)
    {
        if (data == null || maxEntries is <= 0 or > MaxMultiMapEffectEntries || destination.IsEmpty)
            return 0;

        var totalBytes = offIndex + maxEntries;
        if (totalBytes > 128)
            return 0;

        Span<byte> buffer = stackalloc byte[totalBytes];
        if (!NativeCaptureMemory.TryCopy(data, buffer))
            return 0;

        var entryCount = buffer[0];
        if (entryCount > maxEntries)
            return 0;

        var written = 0;
        for (var i = 0; i < entryCount && written < destination.Length; i++)
        {
            var high = BinaryPrimitives.ReadUInt16LittleEndian(buffer[(2 + i * 2)..]);
            var low = BinaryPrimitives.ReadUInt16LittleEndian(buffer[(offLow + i * 2)..]);
            var index = buffer[offIndex + i];
            destination[written++] = (index, low | ((uint)high << 16));
        }

        return written;
    }

    /// <summary>
    /// 检查多槽位 MapEffect 处理函数的机器码指令位移，严格区分 4/8/12 槽偏移对（禁止仅凭 .text 地址顺序盲绑）。
    /// </summary>
    internal static bool TryClassifyMultiMapEffectHandler(
        ReadOnlySpan<byte> code,
        out int slotCapacity,
        out byte offLow,
        out byte offIndex)
    {
        slotCapacity = 0;
        offLow = 0;
        offIndex = 0;
        if (code.Length < 16)
            return false;

        var saw10 = false;
        var saw18 = false;
        var saw26 = false;
        var saw34 = false;
        var saw50 = false;

        var startOffset = 0;
        if (code[0] == 0xE9)
            startOffset = 5;
        else if (code[0] == 0xFF && code[1] == 0x25)
            startOffset = 14;

        // 扫描常见的 x64 disp8 内存寻址指令：movzx word/byte、mov byte、lea（显式排除栈帧 [rsp+disp8]）。
        for (var i = startOffset; i < code.Length - 2; i++)
        {
            byte modrm;
            int dispOffset;

            if (code[i] == 0x0F && (code[i + 1] == 0xB7 || code[i + 1] == 0xB6))
            {
                if (i + 3 >= code.Length)
                    break;
                modrm = code[i + 2];
                dispOffset = i + 3;
            }
            else if (code[i] is 0x8A or 0x8D)
            {
                modrm = code[i + 1];
                dispOffset = i + 2;
            }
            else
            {
                continue;
            }

            // 仅接受 ModRM mod=01（disp8）。
            if ((modrm & 0xC0) != 0x40)
                continue;

            var rm = modrm & 0x07;
            if (rm == 4)
            {
                if (dispOffset + 1 >= code.Length)
                    break;
                var sib = code[dispOffset];
                // 跳过无索引的栈槽访问 [rsp+disp8]（sib == 0x24），避免帧布局偏移造成误判。
                if (sib == 0x24)
                    continue;
                dispOffset++;
            }

            var disp = code[dispOffset];
            switch (disp)
            {
                case 10: saw10 = true; break;
                case 18: saw18 = true; break;
                case 26: saw26 = true; break;
                case 34: saw34 = true; break;
                case 50: saw50 = true; break;
            }
        }

        var match4 = saw10 && saw18 && !saw26 && !saw34 && !saw50;
        var match8 = saw18 && saw34 && !saw10 && !saw26 && !saw50;
        var match12 = saw26 && saw50 && !saw10 && !saw18 && !saw34;

        var matches = (match4 ? 1 : 0) + (match8 ? 1 : 0) + (match12 ? 1 : 0);
        if (matches != 1)
            return false;

        if (match4)
        {
            slotCapacity = 4;
            offLow = 10;
            offIndex = 18;
            return true;
        }

        if (match8)
        {
            slotCapacity = 8;
            offLow = 18;
            offIndex = 34;
            return true;
        }

        slotCapacity = 12;
        offLow = 26;
        offIndex = 50;
        return true;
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

        Span<ulong> targetIds = stackalloc ulong[action.NumTargets];
        if (!NativeCaptureMemory.TryCopy((ulong*)targets, targetIds))
            return 0;

        return TryDecodeActionEffectDamageFromCopied(effects, targetIds, localPlayerObjectId, firstTargetObjectId);
    }

    private static uint TryDecodeActionEffectDamageFromCopied(
        ActionEffectHandler.TargetEffects* effects,
        ReadOnlySpan<ulong> targetIds,
        ulong localPlayerObjectId,
        ulong? firstTargetObjectId)
    {
        if (effects == null || targetIds.IsEmpty || targetIds.Length > MaxActionEffectTargets)
            return 0;

        Span<ActionEffectHandler.TargetEffects> effectCopy = stackalloc ActionEffectHandler.TargetEffects[targetIds.Length];
        if (!NativeCaptureMemory.TryCopy(effects, effectCopy))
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
        if (!_started || (framework is not null && !framework.IsInFrameworkUpdateThread))
            return;

        if (source == 0 || header == null)
            return;

        Span<ActionEffectHandler.Header> headerCopy = stackalloc ActionEffectHandler.Header[1];
        if (!NativeCaptureMemory.TryCopy(header, headerCopy)
            || headerCopy[0] is not { ActionType: (byte)ActionType.Action, ActionId: > 0, NumTargets: <= MaxActionEffectTargets } action)
            return;

        var nowMs = clock.ElapsedMs;
        var localPlayerId = SanitizeObjectId(objectTable.LocalPlayer?.EntityId ?? 0UL);
        var hasRawPosition = false;
        var rawPosition = Vector3.Zero;
        if (position != null)
        {
            Span<Vector3> positionCopy = stackalloc Vector3[1];
            if (NativeCaptureMemory.TryCopy(position, positionCopy))
            {
                rawPosition = positionCopy[0];
                hasRawPosition = true;
            }
        }

        ulong? firstTarget = null;
        var targetsLocalPlayer = false;
        uint damage = 0u;
        if (action.NumTargets > 0)
        {
            Span<ulong> rawTargetIds = stackalloc ulong[action.NumTargets];
            if (!NativeCaptureMemory.TryCopy((ulong*)targets, rawTargetIds))
                return;

            Span<ulong> localHits = stackalloc ulong[action.NumTargets];
            var validCount = 0;
            for (var i = 0; i < rawTargetIds.Length; i++)
            {
                var sanitized = SanitizeObjectId(rawTargetIds[i]);
                if (sanitized == 0)
                    continue;

                firstTarget ??= sanitized;
                if (localPlayerId != 0 && sanitized == localPlayerId)
                    targetsLocalPlayer = true;
                if (source == localPlayerId)
                    localHits[validCount++] = sanitized;
            }

            var animationTargetId = action.AnimationTargetId.Id;
            if (validCount > 1)
                RememberActionEffectTargets(_nextSequence, source, action.ActionId, nowMs, localHits[..validCount], animationTargetId);

#if DEBUG
            if (source == localPlayerId && CombatLog.IsActive && CoreLogger.IsDebugEnabled
                && (validCount > 1 || action.ActionId is 24397 or 24392 or 24384 or 36972 or 24395 or 24396 or 24399 or 24400 or 36969))
            {
                var animationTargetPosition = localHits[..validCount].IndexOf(animationTargetId) + 1;
                CoreLogger.Debug($"AOEPROBE effect action={action.ActionId} actor={source} seq={_nextSequence} at={nowMs} animationTargetId={animationTargetId} animationTargetPosition={animationTargetPosition} first={firstTarget} hits={string.Join(",", localHits[..validCount].ToArray())}");
            }
#endif
            if (firstTarget is not null && effects != null)
                damage = TryDecodeActionEffectDamageFromCopied(effects, rawTargetIds, localPlayerId, firstTarget);
        }

        Vector3? effectPosition = null;
        if (hasRawPosition)
        {
            bool? isTargetArea = data is not null && data.TryGetActionGeometry(action.ActionId, out var geom)
                ? geom.TargetArea
                : null;
            if (ShouldKeepActionEffectPosition(rawPosition, isTargetArea, firstTarget.HasValue))
                effectPosition = rawPosition;
        }

        Enqueue(
            CombatEventKind.ActionEffect,
            source,
            action.ActionId,
            nowMs,
            firstTarget,
            auxiliaryValue: damage,
            effectPositionYalms: effectPosition,
            targetsLocalPlayer: targetsLocalPlayer);
    }

    private void OnActorCast(uint casterId, nint packet)
    {
        var hook = Volatile.Read(ref _actorCastHook);
        if (hook is null)
            return;
        var original = hook.Original;
        try
        {
            if (_started && (framework is null || framework.IsInFrameworkUpdateThread)
                && TryDecodeActorCast(packet, out var actionId, out var spellId, out var loc, out var hasLoc, out var rotRad))
                RememberActorCast(casterId, actionId, loc, hasLoc, rotRad, clock.ElapsedMs, spellId);
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.ActorCastRuntime, "ActorCast runtime capture failed", exception);
        }
        finally
        {
            original(casterId, packet);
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
            if (_started && (framework is null || framework.IsInFrameworkUpdateThread))
            {
                var nowMs = clock.ElapsedMs;
                if (TryDecodeActorControl(actorId, category, p1, p2, p3, out var resolvedActorId,
                        out var kind, out var actionId, out var resolvedTarget, out var aux))
                    Enqueue(kind, resolvedActorId, actionId, nowMs, resolvedTarget, aux);

                switch (category)
                {
                    case 109:
                        // 保留完整 p1..p6 导演更新参数供机制/流程消费者使用。
                        EnqueueExtended(
                            ExtendedCombatEventKind.DirectorUpdate,
                            p1 != 0 ? p1 : actorId,
                            p2,
                            nowMs,
                            SanitizeObjectId(targetId),
                            p1, p2, p3, p4, p5, p6);
                        break;
                    case 184:
                        EnqueueExtended(
                            ExtendedCombatEventKind.TargetVfx,
                            SanitizeObjectId(actorId),
                            p1,
                            nowMs,
                            SanitizeObjectId(targetId),
                            p1, p2);
                        break;
                    case 700:
                        EnqueueExtended(
                            ExtendedCombatEventKind.ActionRejected,
                            SanitizeObjectId(actorId),
                            p3,
                            nowMs,
                            SanitizeObjectId(targetId),
                            p1, p2, p4, p5, p6);
                        break;
                }
            }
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
            if (_started && (framework is null || framework.IsInFrameworkUpdateThread))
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
            if (_started && (framework is null || framework.IsInFrameworkUpdateThread)
                && TryDecodeNpcYell(packet, out var sourceId, out var message))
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
            if (_started && (framework is null || framework.IsInFrameworkUpdateThread))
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

    private void OnSetDirectorData(EventFramework* self, EventId eventId, byte sequence, byte unknown, byte* unionDataBuffer, ulong length)
    {
        var hook = Volatile.Read(ref _setDirectorDataHook);
        if (hook is null)
            return;
        var original = hook.Original;
        try
        {
            if (_started && (framework is null || framework.IsInFrameworkUpdateThread))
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

    private void OnMultiMapEffect4(ContentDirector* director, byte* packet) =>
        OnMultiMapEffectCore(Volatile.Read(ref _mapEffect4Hook), 4, 10, 18, director, packet);

    private void OnMultiMapEffect8(ContentDirector* director, byte* packet) =>
        OnMultiMapEffectCore(Volatile.Read(ref _mapEffect8Hook), 8, 18, 34, director, packet);

    private void OnMultiMapEffect12(ContentDirector* director, byte* packet) =>
        OnMultiMapEffectCore(Volatile.Read(ref _mapEffect12Hook), 12, 26, 50, director, packet);

    private void OnMultiMapEffectCore(
        Hook<ProcessMultiMapEffectDelegate>? hook,
        int slotCapacity,
        byte offLow,
        byte offIndex,
        ContentDirector* director,
        byte* packet)
    {
        if (hook is null)
            return;
        var original = hook.Original;
        try
        {
            if (_started && (framework is null || framework.IsInFrameworkUpdateThread))
            {
                Span<(byte Index, uint State)> entries = stackalloc (byte, uint)[MaxMultiMapEffectEntries];
                var count = TryDecodeSplitMultiMapEffect(packet, slotCapacity, offLow, offIndex, entries[..slotCapacity]);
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
            original(director, packet);
        }
    }

    private void* OnSystemLogMessage(uint entityId, uint messageId, int* args, byte argCount)
    {
        var hook = Volatile.Read(ref _systemLogMessageHook);
        if (hook is null)
            return null;
        var result = hook.Original(entityId, messageId, args, argCount);
        try
        {
            if (_started && (framework is null || framework.IsInFrameworkUpdateThread))
            {
                Span<int> copied = stackalloc int[6];
                var toCopy = Math.Min((int)argCount, 6);
                if (toCopy > 0 && args != null && !NativeCaptureMemory.TryCopy(args, copied[..toCopy]))
                    toCopy = 0;

                EnqueueExtended(
                    ExtendedCombatEventKind.SystemLogMessage,
                    SanitizeObjectId(entityId),
                    messageId,
                    clock.ElapsedMs,
                    argCount,
                    (uint)copied[0],
                    (uint)copied[1],
                    (uint)copied[2],
                    (uint)copied[3],
                    (uint)copied[4],
                    (uint)copied[5]);
            }
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.SystemLogMessageRuntime, "SystemLogMessage runtime capture failed", exception);
        }
        return result;
    }

    private void OnEffectResult(uint targetId, byte* packet, byte replaying)
    {
        var hook = Volatile.Read(ref _effectResultHook);
        if (hook is null)
            return;
        var original = hook.Original;
        try
        {
            if (_started && packet != null && (framework is null || framework.IsInFrameworkUpdateThread))
            {
                byte count = 0;
                if (NativeCaptureMemory.TryCopy(packet, new Span<byte>(ref count)) && count > 0)
                {
                    var bounded = Math.Min((int)count, MaxEffectResultEntries);
                    var nowMs = clock.ElapsedMs;
                    var sanitizedTarget = SanitizeObjectId(targetId);
                    Span<EffectResultEntryHeader> entry = stackalloc EffectResultEntryHeader[1];
                    for (var i = 0; i < bounded; i++)
                    {
                        var entryPtr = (EffectResultEntryHeader*)(packet + 4 + i * EffectResultEntryStride);
                        if (!NativeCaptureMemory.TryCopy(entryPtr, entry))
                            break;

                        ref readonly var e = ref entry[0];
                        EnqueueExtended(
                            ExtendedCombatEventKind.EffectResult,
                            SanitizeObjectId(e.ActorId),
                            e.RelatedActionSequence,
                            nowMs,
                            sanitizedTarget,
                            e.RelatedTargetIndex,
                            e.CurHp,
                            e.MaxHp,
                            e.CurMp);
                    }
                }
            }
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.EffectResultRuntime, "EffectResult runtime capture failed", exception);
        }
        finally
        {
            original(targetId, packet, replaying);
        }
    }

    private void OnEffectResultBasic(uint targetId, byte* packet, byte replaying)
    {
        var hook = Volatile.Read(ref _effectResultBasicHook);
        if (hook is null)
            return;
        var original = hook.Original;
        try
        {
            if (_started && packet != null && (framework is null || framework.IsInFrameworkUpdateThread))
            {
                byte count = 0;
                if (NativeCaptureMemory.TryCopy(packet, new Span<byte>(ref count)) && count > 0)
                {
                    var bounded = Math.Min((int)count, MaxEffectResultBasicEntries);
                    var nowMs = clock.ElapsedMs;
                    var sanitizedTarget = SanitizeObjectId(targetId);
                    Span<EffectResultBasicEntry> entries = stackalloc EffectResultBasicEntry[bounded];
                    if (NativeCaptureMemory.TryCopy((EffectResultBasicEntry*)(packet + 4), entries))
                    {
                        for (var i = 0; i < bounded; i++)
                        {
                            ref readonly var e = ref entries[i];
                            EnqueueExtended(
                                ExtendedCombatEventKind.EffectResult,
                                SanitizeObjectId(e.ActorId),
                                e.RelatedActionSequence,
                                nowMs,
                                sanitizedTarget,
                                e.RelatedTargetIndex,
                                e.CurHp);
                        }
                    }
                }
            }
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.EffectResultBasicRuntime, "EffectResultBasic runtime capture failed", exception);
        }
        finally
        {
            original(targetId, packet, replaying);
        }
    }

    private void OnRsvData(byte* packet)
    {
        var hook = Volatile.Read(ref _rsvDataHook);
        if (hook is null)
            return;
        var original = hook.Original;
        original(packet);
        try
        {
            if (_started && packet != null && (framework is null || framework.IsInFrameworkUpdateThread))
            {
                var valueLen = 0;
                if (!NativeCaptureMemory.TryCopy((int*)packet, new Span<int>(ref valueLen))
                    || valueLen is <= 0 or > MaxRsvValueBytes)
                    return;

                Span<byte> keyBytes = stackalloc byte[MaxRsvKeyBytes];
                if (!NativeCaptureMemory.TryCopy(packet + 4, keyBytes))
                    return;

                var nullIdx = keyBytes.IndexOf((byte)0);
                var keySpan = nullIdx >= 0 ? keyBytes[..nullIdx] : keyBytes;
                if (keySpan.IsEmpty)
                    return;

                var valueBytes = new byte[valueLen];
                if (!NativeCaptureMemory.TryCopy(packet + 0x34, valueBytes))
                    return;

                var key = Encoding.UTF8.GetString(keySpan);
                var value = Encoding.UTF8.GetString(valueBytes);
                _rsvCache.Set(key, value);
                EnqueueExtended(
                    ExtendedCombatEventKind.RsvData,
                    0,
                    (uint)valueLen,
                    clock.ElapsedMs,
                    p1: (uint)keySpan.Length,
                    p2: (uint)valueLen);
            }
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.RsvDataRuntime, "RsvData runtime capture failed", exception);
        }
    }

    private void* OnFateInfo(ulong fateId, long startTimestamp, ulong durationSecs)
    {
        var hook = Volatile.Read(ref _fateInfoHook);
        if (hook is null)
            return null;
        var result = hook.Original(fateId, startTimestamp, durationSecs);
        try
        {
            if (_started && (framework is null || framework.IsInFrameworkUpdateThread))
            {
                var ts = (ulong)startTimestamp;
                EnqueueExtended(
                    ExtendedCombatEventKind.FateInfo,
                    0,
                    (uint)fateId,
                    clock.ElapsedMs,
                    p1: (uint)(ts & 0xFFFF_FFFFUL),
                    p2: (uint)(ts >> 32),
                    p3: (uint)durationSecs);
            }
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.FateInfoRuntime, "FateInfo runtime capture failed", exception);
        }
        return result;
    }

    private uint OnGetActionInRangeOrLoS(uint actionId, GameObject* sourceObject, GameObject* targetObject)
    {
        var hook = Volatile.Read(ref _getActionInRangeOrLoSHook);
        if (hook is null)
            return 0;

        var result = hook.Original(actionId, sourceObject, targetObject);
        try
        {
            if (_started
                && result == ActionLoSBlockedCode
                && sourceObject != null
                && targetObject != null
                && (framework is null || framework.IsInFrameworkUpdateThread))
            {
                var localId = SanitizeObjectId(objectTable.LocalPlayer?.EntityId ?? 0UL);
                if (localId != 0 && sourceObject->EntityId == localId)
                {
                    var nowMs = clock.ElapsedMs;
                    var sanitizedTarget = SanitizeObjectId(targetObject->EntityId);
                    _lastLoSFailure = new ActionLoSFailure(actionId, sanitizedTarget, nowMs);
                    EnqueueExtended(
                        ExtendedCombatEventKind.ActionRejected,
                        localId,
                        actionId,
                        nowMs,
                        sanitizedTarget,
                        ActionLoSBlockedCode);
                }
            }
        }
        catch (Exception exception)
        {
            WarnOnce(WarnFlag.LoSRuntime, "GetActionInRangeOrLoS runtime capture failed", exception);
        }
        return result;
    }

    private void TryInstallRelativeCallHook<T>(ref Hook<T>? field, string signature, T detour, WarnFlag flag, string label) where T : Delegate
    {
        if (field is not null || !OperatingSystem.IsWindows())
            return;

        try
        {
            var scanner = sigScanner ?? new SigScanner();
            if (!scanner.TryScanText(signature, out var callSite) || callSite == 0)
                throw new InvalidOperationException("Relative call signature not found.");

            Span<byte> instr = stackalloc byte[5];
            if (!NativeCaptureMemory.TryCopy((byte*)callSite, instr) || instr[0] != 0xE8)
                throw new InvalidOperationException("Matched site is not a rel32 CALL instruction.");

            var rel32 = BinaryPrimitives.ReadInt32LittleEndian(instr[1..]);
            var target = callSite + 5 + rel32;
            if (!NativeCaptureMemory.IsExecutable(target))
                throw new InvalidOperationException("Resolved CALL target address is not executable.");

            var hook = interop.HookFromAddress(target, detour);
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
        if (_mapEffect4Hook is not null || _mapEffect8Hook is not null || _mapEffect12Hook is not null)
            return;

        if (!OperatingSystem.IsWindows())
            return;

        try
        {
            var scanner = sigScanner ?? new SigScanner();
            var addresses = scanner.ScanAllText(MultiMapEffectSignature);
            if (addresses.Length != 3)
            {
                WarnOnce(
                    WarnFlag.MultiMapEffect,
                    $"Combat event capture MultiMapEffect fail-closed: expected 3 handlers, got {addresses.Length}.");
                return;
            }

            nint addr4 = 0, addr8 = 0, addr12 = 0;
            var seenMask = 0;
            Span<byte> code = stackalloc byte[256];
            var moduleBase = scanner.IsCopy && scanner.Module is { } mod ? mod.BaseAddress : 0;
            var moduleSize = scanner.IsCopy && scanner.Module is { } modSize ? modSize.ModuleMemorySize : 0;
            var searchBase = scanner.IsCopy ? scanner.SearchBase : 0;
            for (var i = 0; i < addresses.Length; i++)
            {
                var addr = addresses[i];
                var readAddr = addr;
                if (moduleBase != 0 && searchBase != 0 && addr >= moduleBase)
                {
                    var relOffset = addr - moduleBase;
                    if (relOffset >= 0 && relOffset + code.Length <= moduleSize)
                        readAddr = searchBase + relOffset;
                }

                if (!NativeCaptureMemory.IsExecutable(addr)
                    || (!NativeCaptureMemory.TryCopy((byte*)readAddr, code) && (readAddr == addr || !NativeCaptureMemory.TryCopy((byte*)addr, code))))
                {
                    WarnOnce(WarnFlag.MultiMapEffect, "Combat event capture MultiMapEffect fail-closed: unreadable handler.");
                    return;
                }

                if (!TryClassifyMultiMapEffectHandler(code, out var capacity, out _, out _))
                {
                    WarnOnce(
                        WarnFlag.MultiMapEffect,
                        $"Combat event capture MultiMapEffect fail-closed: ambiguous handler at 0x{addr:X}.");
                    return;
                }

                var bit = capacity switch { 4 => 1, 8 => 2, 12 => 4, _ => 0 };
                if (bit == 0 || (seenMask & bit) != 0)
                {
                    WarnOnce(WarnFlag.MultiMapEffect, "Combat event capture MultiMapEffect fail-closed: duplicate slot capacity.");
                    return;
                }

                seenMask |= bit;
                switch (capacity)
                {
                    case 4: addr4 = addr; break;
                    case 8: addr8 = addr; break;
                    case 12: addr12 = addr; break;
                }
            }

            if (seenMask != 0b111 || addr4 == 0 || addr8 == 0 || addr12 == 0)
            {
                WarnOnce(WarnFlag.MultiMapEffect, "Combat event capture MultiMapEffect fail-closed: incomplete slot coverage.");
                return;
            }

            var h4 = interop.HookFromAddress<ProcessMultiMapEffectDelegate>(addr4, OnMultiMapEffect4);
            var h8 = interop.HookFromAddress<ProcessMultiMapEffectDelegate>(addr8, OnMultiMapEffect8);
            var h12 = interop.HookFromAddress<ProcessMultiMapEffectDelegate>(addr12, OnMultiMapEffect12);
            Volatile.Write(ref _mapEffect4Hook, h4);
            Volatile.Write(ref _mapEffect8Hook, h8);
            Volatile.Write(ref _mapEffect12Hook, h12);
            h4.Enable();
            h8.Enable();
            h12.Enable();
        }
        catch (Exception exception)
        {
            DisposeHook(ref _mapEffect4Hook);
            DisposeHook(ref _mapEffect8Hook);
            DisposeHook(ref _mapEffect12Hook);
            WarnOnce(WarnFlag.MultiMapEffect, "Combat event capture MultiMapEffect hooks unavailable", exception);
        }
    }

    private void TryInstallGetActionInRangeOrLoS()
    {
        if (_getActionInRangeOrLoSHook is not null)
            return;

        try
        {
            var address = (nint)ActionManager.MemberFunctionPointers.GetActionInRangeOrLoS;
            if (address == 0 || !NativeCaptureMemory.IsExecutable(address))
                return;

            var hook = interop.HookFromAddress<ActionManager.Delegates.GetActionInRangeOrLoS>(address, OnGetActionInRangeOrLoS);
            Volatile.Write(ref _getActionInRangeOrLoSHook, hook);
            hook.Enable();
        }
        catch (Exception exception)
        {
            DisposeHook(ref _getActionInRangeOrLoSHook);
            WarnOnce(WarnFlag.LoS, "Combat event capture GetActionInRangeOrLoS hook unavailable", exception);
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
        var hook = Interlocked.Exchange(ref field, null);
        if (hook is null)
            return;

        hook.Dispose();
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
        ActorCast = 13,
        ActorCastRuntime = 14,
        SystemLogMessage = 15,
        SystemLogMessageRuntime = 16,
        EffectResult = 17,
        EffectResultRuntime = 18,
        EffectResultBasic = 19,
        EffectResultBasicRuntime = 20,
        RsvData = 21,
        RsvDataRuntime = 22,
        FateInfo = 23,
        FateInfoRuntime = 24,
        LoS = 25,
        LoSRuntime = 26,
    }
}
