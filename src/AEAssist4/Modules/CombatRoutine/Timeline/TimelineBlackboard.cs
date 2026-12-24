using System.Globalization;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// <see cref="TimelineInterpreter"/> 专属的单局跨阶段黑板定长零分配实现：
/// 跨越同一 Pull 全部阶段持久保留，仅随 <see cref="TimelineInterpreter.RunGeneration"/> 变更调用 <see cref="Reset"/> 原子清空；
/// 稳态读取与无变更写入零堆分配，实际变更边沿直接写入结构化战斗日志（<c>enc.bb.write</c> / <c>enc.bb.reset</c>）。
/// </summary>
public sealed class TimelineBlackboard : ITimelineBlackboard
{
    private const float TwoPi = MathF.PI * 2f;
    private static readonly Vector2 TrueNorthXZ = new(0f, -1f);

    private readonly TimelineSpatialMarker[] _spatials = new TimelineSpatialMarker[TimelineBlackboardLimits.MaxSpatialMarkers];
    private int _spatialCount;
    private int _nextSpawnOrder;

    private readonly byte[] _laneSeqBuffer = new byte[TimelineBlackboardLimits.MaxSequenceLanes * TimelineBlackboardLimits.MaxSequenceLength];
    private readonly int[] _laneSeqLengths = new int[TimelineBlackboardLimits.MaxSequenceLanes];

    private readonly ulong[] _namedSeqKeys = new ulong[TimelineBlackboardLimits.MaxNamedSequences];
    private readonly string[] _namedSeqNames = new string[TimelineBlackboardLimits.MaxNamedSequences];
    private readonly byte[] _namedSeqBuffer = new byte[TimelineBlackboardLimits.MaxNamedSequences * TimelineBlackboardLimits.MaxSequenceLength];
    private readonly int[] _namedSeqLengths = new int[TimelineBlackboardLimits.MaxNamedSequences];
    private int _namedSeqCount;

    private readonly ulong[] _varKeys = new ulong[TimelineBlackboardLimits.MaxKeySlots];
    private readonly string[] _varValues = new string[TimelineBlackboardLimits.MaxKeySlots];
    private int _varCount;

    private readonly ulong[] _flagKeys = new ulong[TimelineBlackboardLimits.MaxKeySlots];
    private readonly bool[] _flagValues = new bool[TimelineBlackboardLimits.MaxKeySlots];
    private int _flagCount;

    private readonly ulong[] _intKeys = new ulong[TimelineBlackboardLimits.MaxKeySlots];
    private readonly long[] _intValues = new long[TimelineBlackboardLimits.MaxKeySlots];
    private int _intCount;

    private readonly ulong[] _floatKeys = new ulong[TimelineBlackboardLimits.MaxKeySlots];
    private readonly float[] _floatValues = new float[TimelineBlackboardLimits.MaxKeySlots];
    private int _floatCount;

    private readonly ulong[] _vecKeys = new ulong[TimelineBlackboardLimits.MaxKeySlots];
    private readonly Vector2[] _vecValues = new Vector2[TimelineBlackboardLimits.MaxKeySlots];
    private int _vecCount;

    private readonly ulong[] _entityKeys = new ulong[TimelineBlackboardLimits.MaxKeySlots];
    private readonly ulong[] _entityValues = new ulong[TimelineBlackboardLimits.MaxKeySlots];
    private int _entityCount;

    private readonly ulong[] _maskKeys = new ulong[TimelineBlackboardLimits.MaxKeySlots];
    private readonly TimelinePartyBitMask[] _maskValues = new TimelinePartyBitMask[TimelineBlackboardLimits.MaxKeySlots];
    private int _maskCount;

    private Action<TimelineBlackboardChangeEvent>? _onChange;
    private long _runGeneration;

    /// <summary>构造时间轴单局黑板实例，可选附加变更边沿观察者回调。</summary>
    public TimelineBlackboard(Action<TimelineBlackboardChangeEvent>? onChange = null)
    {
        _onChange = onChange;
    }

    /// <inheritdoc />
    public long RunGeneration => _runGeneration;

    /// <summary>替换或清除可选变更边沿观察者回调。</summary>
    public void SetChangeObserver(Action<TimelineBlackboardChangeEvent>? onChange) => _onChange = onChange;

    /// <summary>计算字符串的确定性 64 位 FNV-1a 哈希（零堆分配）。</summary>
    public static ulong Fnv1a64(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return 0UL;
        return Fnv1a64(text.AsSpan());
    }

    /// <summary>计算字符切片的确定性 64 位 FNV-1a 哈希（零堆分配）。</summary>
    public static ulong Fnv1a64(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
            return 0UL;

        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        var hash = offsetBasis;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            hash ^= (byte)(c & 0xFF);
            hash *= prime;
            hash ^= (byte)(c >> 8);
            hash *= prime;
        }
        return hash == 0UL ? 1UL : hash;
    }

    /// <summary>切换至新 Run 代次并原子清空全部持久化状态（零堆分配）。</summary>
    internal void Reset(long runGeneration)
    {
        _runGeneration = runGeneration;

        Array.Clear(_spatials, 0, _spatialCount);
        _spatialCount = 0;
        _nextSpawnOrder = 0;

        Array.Clear(_laneSeqBuffer, 0, _laneSeqBuffer.Length);
        Array.Clear(_laneSeqLengths, 0, _laneSeqLengths.Length);

        Array.Clear(_namedSeqKeys, 0, _namedSeqCount);
        Array.Clear(_namedSeqNames, 0, _namedSeqCount);
        Array.Clear(_namedSeqBuffer, 0, _namedSeqCount * TimelineBlackboardLimits.MaxSequenceLength);
        Array.Clear(_namedSeqLengths, 0, _namedSeqCount);
        _namedSeqCount = 0;

        Array.Clear(_varKeys, 0, _varCount);
        Array.Clear(_varValues, 0, _varCount);
        _varCount = 0;

        Array.Clear(_flagKeys, 0, _flagCount);
        Array.Clear(_flagValues, 0, _flagCount);
        _flagCount = 0;

        Array.Clear(_intKeys, 0, _intCount);
        Array.Clear(_intValues, 0, _intCount);
        _intCount = 0;

        Array.Clear(_floatKeys, 0, _floatCount);
        Array.Clear(_floatValues, 0, _floatCount);
        _floatCount = 0;

        Array.Clear(_vecKeys, 0, _vecCount);
        Array.Clear(_vecValues, 0, _vecCount);
        _vecCount = 0;

        Array.Clear(_entityKeys, 0, _entityCount);
        Array.Clear(_entityValues, 0, _entityCount);
        _entityCount = 0;

        Array.Clear(_maskKeys, 0, _maskCount);
        Array.Clear(_maskValues, 0, _maskCount);
        _maskCount = 0;

        if (_onChange is not null || CombatLog.IsActive)
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Reset,
                Source = "host",
                Key = string.Empty,
                SequenceLane = -1,
                Removed = true,
            });
        }
    }

    // ─────────────────────────── Variables / Flags ───────────────────────────

    /// <inheritdoc />
    public bool TryGetVariable(string name, out string value)
    {
        if (TryGetSlot(_varKeys, _varValues, _varCount, Fnv1a64(name), out var found))
        {
            value = found;
            return true;
        }
        value = string.Empty;
        return false;
    }

    /// <inheritdoc />
    public string GetVariable(string name, string defaultValue = "") =>
        TryGetVariable(name, out var value) ? value : defaultValue;

    /// <inheritdoc />
    public bool SetVariable(string name, string value, string? source = null)
    {
        var keyHash = Fnv1a64(name);
        if (keyHash == 0UL)
            return false;

        var safeVal = value ?? string.Empty;
        for (var i = 0; i < _varCount; i++)
        {
            if (_varKeys[i] == keyHash)
            {
                if (string.Equals(_varValues[i], safeVal, StringComparison.Ordinal))
                    return true;
                _varValues[i] = safeVal;
                if (_onChange is not null || CombatLog.IsActive)
                {
                    Notify(new TimelineBlackboardChangeEvent
                    {
                        RunGeneration = _runGeneration,
                        Kind = TimelineBlackboardChangeKind.Variable,
                        Source = source ?? string.Empty,
                        KeyHash = keyHash,
                        Key = name ?? string.Empty,
                        StringValue = safeVal,
                        SequenceLane = -1,
                    });
                }
                return true;
            }
        }

        if (_varCount >= _varKeys.Length)
            return false;

        _varKeys[_varCount] = keyHash;
        _varValues[_varCount] = safeVal;
        _varCount++;
        if (_onChange is not null || CombatLog.IsActive)
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Variable,
                Source = source ?? string.Empty,
                KeyHash = keyHash,
                Key = name ?? string.Empty,
                StringValue = safeVal,
                SequenceLane = -1,
            });
        }
        return true;
    }

    /// <inheritdoc />
    public bool TryGetFlag(string name, out bool value) =>
        TryGetSlot(_flagKeys, _flagValues, _flagCount, Fnv1a64(name), out value);

    /// <inheritdoc />
    public bool GetFlag(string name, bool defaultValue = false) =>
        TryGetFlag(name, out var value) ? value : defaultValue;

    /// <inheritdoc />
    public bool SetFlag(string name, bool value, string? source = null)
    {
        var keyHash = Fnv1a64(name);
        if (!UpsertSlot(_flagKeys, _flagValues, ref _flagCount, keyHash, value, out var changed))
            return false;
        if (changed && (_onChange is not null || CombatLog.IsActive))
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Flag,
                Source = source ?? string.Empty,
                KeyHash = keyHash,
                Key = name ?? string.Empty,
                BoolValue = value,
                SequenceLane = -1,
            });
        }
        return true;
    }

    // ─────────────────────────── Int / Float / Vec2 / EntityId / Mask ───────────────────────────

    /// <inheritdoc />
    public bool TryGetInt(ulong keyHash, out long value) =>
        TryGetSlot(_intKeys, _intValues, _intCount, keyHash, out value);

    /// <inheritdoc />
    public bool TryGetInt(string key, out long value) => TryGetInt(Fnv1a64(key), out value);

    /// <inheritdoc />
    public long GetInt(ulong keyHash, long defaultValue = 0L) =>
        TryGetInt(keyHash, out var value) ? value : defaultValue;

    /// <inheritdoc />
    public long GetInt(string key, long defaultValue = 0L) => GetInt(Fnv1a64(key), defaultValue);

    /// <inheritdoc />
    public bool SetInt(ulong keyHash, long value, string? source = null) =>
        SetIntCore(keyHash, string.Empty, value, source);

    /// <inheritdoc />
    public bool SetInt(string key, long value, string? source = null) =>
        SetIntCore(Fnv1a64(key), key ?? string.Empty, value, source);

    private bool SetIntCore(ulong keyHash, string key, long value, string? source)
    {
        if (!UpsertSlot(_intKeys, _intValues, ref _intCount, keyHash, value, out var changed))
            return false;
        if (changed && (_onChange is not null || CombatLog.IsActive))
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Int,
                Source = source ?? string.Empty,
                KeyHash = keyHash,
                Key = key,
                IntValue = value,
                SequenceLane = -1,
            });
        }
        return true;
    }

    /// <inheritdoc />
    public bool TryGetFloat(ulong keyHash, out float value) =>
        TryGetSlot(_floatKeys, _floatValues, _floatCount, keyHash, out value);

    /// <inheritdoc />
    public bool TryGetFloat(string key, out float value) => TryGetFloat(Fnv1a64(key), out value);

    /// <inheritdoc />
    public float GetFloat(ulong keyHash, float defaultValue = 0f) =>
        TryGetFloat(keyHash, out var value) ? value : defaultValue;

    /// <inheritdoc />
    public float GetFloat(string key, float defaultValue = 0f) => GetFloat(Fnv1a64(key), defaultValue);

    /// <inheritdoc />
    public bool SetFloat(ulong keyHash, float value, string? source = null) =>
        SetFloatCore(keyHash, string.Empty, value, source);

    /// <inheritdoc />
    public bool SetFloat(string key, float value, string? source = null) =>
        SetFloatCore(Fnv1a64(key), key ?? string.Empty, value, source);

    private bool SetFloatCore(ulong keyHash, string key, float value, string? source)
    {
        if (!UpsertFloatSlot(keyHash, value, out var changed))
            return false;
        if (changed && (_onChange is not null || CombatLog.IsActive))
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Float,
                Source = source ?? string.Empty,
                KeyHash = keyHash,
                Key = key,
                FloatValue = value,
                SequenceLane = -1,
            });
        }
        return true;
    }

    /// <inheritdoc />
    public bool TryGetVec2(ulong keyHash, out Vector2 value) =>
        TryGetSlot(_vecKeys, _vecValues, _vecCount, keyHash, out value);

    /// <inheritdoc />
    public bool TryGetVec2(string key, out Vector2 value) => TryGetVec2(Fnv1a64(key), out value);

    /// <inheritdoc />
    public Vector2 GetVec2(ulong keyHash, Vector2 defaultValue = default) =>
        TryGetVec2(keyHash, out var value) ? value : defaultValue;

    /// <inheritdoc />
    public Vector2 GetVec2(string key, Vector2 defaultValue = default) => GetVec2(Fnv1a64(key), defaultValue);

    /// <inheritdoc />
    public bool SetVec2(ulong keyHash, Vector2 value, string? source = null) =>
        SetVec2Core(keyHash, string.Empty, value, source);

    /// <inheritdoc />
    public bool SetVec2(string key, Vector2 value, string? source = null) =>
        SetVec2Core(Fnv1a64(key), key ?? string.Empty, value, source);

    private bool SetVec2Core(ulong keyHash, string key, Vector2 value, string? source)
    {
        if (!UpsertVec2Slot(keyHash, value, out var changed))
            return false;
        if (changed && (_onChange is not null || CombatLog.IsActive))
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Vec2,
                Source = source ?? string.Empty,
                KeyHash = keyHash,
                Key = key,
                Vec2Value = value,
                SequenceLane = -1,
            });
        }
        return true;
    }

    /// <inheritdoc />
    public bool TryGetEntityId(ulong keyHash, out ulong entityId) =>
        TryGetSlot(_entityKeys, _entityValues, _entityCount, keyHash, out entityId);

    /// <inheritdoc />
    public bool TryGetEntityId(string key, out ulong entityId) => TryGetEntityId(Fnv1a64(key), out entityId);

    /// <inheritdoc />
    public ulong GetEntityId(ulong keyHash) =>
        TryGetEntityId(keyHash, out var value) ? value : 0UL;

    /// <inheritdoc />
    public ulong GetEntityId(string key) => GetEntityId(Fnv1a64(key));

    /// <inheritdoc />
    public bool SetEntityId(ulong keyHash, ulong entityId, string? source = null) =>
        SetEntityIdCore(keyHash, string.Empty, entityId, source);

    /// <inheritdoc />
    public bool SetEntityId(string key, ulong entityId, string? source = null) =>
        SetEntityIdCore(Fnv1a64(key), key ?? string.Empty, entityId, source);

    private bool SetEntityIdCore(ulong keyHash, string key, ulong entityId, string? source)
    {
        if (!UpsertSlot(_entityKeys, _entityValues, ref _entityCount, keyHash, entityId, out var changed))
            return false;
        if (changed && (_onChange is not null || CombatLog.IsActive))
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.EntityId,
                Source = source ?? string.Empty,
                KeyHash = keyHash,
                Key = key,
                UInt64Value = entityId,
                SequenceLane = -1,
            });
        }
        return true;
    }

    /// <inheritdoc />
    public bool TryGetMask(ulong keyHash, out TimelinePartyBitMask mask) =>
        TryGetSlot(_maskKeys, _maskValues, _maskCount, keyHash, out mask);

    /// <inheritdoc />
    public bool TryGetMask(string key, out TimelinePartyBitMask mask) => TryGetMask(Fnv1a64(key), out mask);

    /// <inheritdoc />
    public TimelinePartyBitMask GetMask(ulong keyHash) =>
        TryGetMask(keyHash, out var value) ? value : TimelinePartyBitMask.Empty;

    /// <inheritdoc />
    public TimelinePartyBitMask GetMask(string key) => GetMask(Fnv1a64(key));

    /// <inheritdoc />
    public bool SetMask(ulong keyHash, TimelinePartyBitMask mask, string? source = null) =>
        SetMaskCore(keyHash, string.Empty, mask, source);

    /// <inheritdoc />
    public bool SetMask(string key, TimelinePartyBitMask mask, string? source = null) =>
        SetMaskCore(Fnv1a64(key), key ?? string.Empty, mask, source);

    private bool SetMaskCore(ulong keyHash, string key, TimelinePartyBitMask mask, string? source)
    {
        if (!UpsertMaskSlot(keyHash, mask, out var changed))
            return false;
        if (changed && (_onChange is not null || CombatLog.IsActive))
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Mask,
                Source = source ?? string.Empty,
                KeyHash = keyHash,
                Key = key,
                UInt64Value = mask.Bits,
                SequenceLane = -1,
            });
        }
        return true;
    }

    // ─────────────────────────── SpatialRegistry（32 槽） ───────────────────────────

    /// <inheritdoc />
    public int GetSpatialCount() => _spatialCount;

    /// <inheritdoc />
    public bool RecordSpatial(
        string tag,
        ulong entityId,
        uint dataId,
        Vector2 posXZ,
        float facingRad,
        string phaseId,
        float recordedAtSec,
        uint flags = 0,
        string? source = null)
    {
        if (_spatialCount >= TimelineBlackboardLimits.MaxSpatialMarkers)
            return false;

        var tagSafe = tag ?? string.Empty;
        var tagHash = Fnv1a64(tagSafe);
        var marker = new TimelineSpatialMarker
        {
            TagHash = tagHash,
            Tag = tagSafe,
            EntityId = entityId,
            DataId = dataId,
            PosXZ = posXZ,
            FacingRad = facingRad,
            SpawnOrder = ++_nextSpawnOrder,
            PhaseId = phaseId ?? string.Empty,
            RecordedAtSec = recordedAtSec,
            Flags = flags,
        };
        _spatials[_spatialCount++] = marker;
        if (_onChange is not null || CombatLog.IsActive)
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Spatial,
                Source = source ?? string.Empty,
                KeyHash = tagHash,
                Key = tagSafe,
                StringValue = marker.PhaseId,
                Vec2Value = posXZ,
                UInt64Value = entityId,
                IntValue = marker.SpawnOrder,
                SequenceLane = -1,
            });
        }
        return true;
    }

    /// <inheritdoc />
    public bool UpsertSpatialByEntity(
        string tag,
        ulong entityId,
        uint dataId,
        Vector2 posXZ,
        float facingRad,
        string phaseId,
        float recordedAtSec,
        uint flags = 0,
        string? source = null)
    {
        var tagSafe = tag ?? string.Empty;
        var tagHash = Fnv1a64(tagSafe);

        if (entityId != 0UL)
        {
            for (var i = 0; i < _spatialCount; i++)
            {
                if (_spatials[i].EntityId == entityId)
                {
                    var existing = _spatials[i];
                    var resolvedPhase = string.IsNullOrEmpty(existing.PhaseId) ? (phaseId ?? string.Empty) : existing.PhaseId;
                    var updated = new TimelineSpatialMarker
                    {
                        TagHash = tagHash,
                        Tag = tagSafe,
                        EntityId = entityId,
                        DataId = dataId,
                        PosXZ = posXZ,
                        FacingRad = facingRad,
                        SpawnOrder = existing.SpawnOrder,
                        PhaseId = resolvedPhase,
                        RecordedAtSec = recordedAtSec,
                        Flags = flags,
                    };
                    var changed = existing.TagHash != updated.TagHash
                        || existing.DataId != updated.DataId
                        || Vector2.DistanceSquared(existing.PosXZ, updated.PosXZ) > 1e-6f
                        || MathF.Abs(existing.FacingRad - updated.FacingRad) > 1e-4f
                        || existing.Flags != updated.Flags;
                    _spatials[i] = updated;
                    if (changed && (_onChange is not null || CombatLog.IsActive))
                    {
                        Notify(new TimelineBlackboardChangeEvent
                        {
                            RunGeneration = _runGeneration,
                            Kind = TimelineBlackboardChangeKind.Spatial,
                            Source = source ?? string.Empty,
                            KeyHash = tagHash,
                            Key = tagSafe,
                            StringValue = resolvedPhase,
                            Vec2Value = posXZ,
                            UInt64Value = entityId,
                            IntValue = updated.SpawnOrder,
                            SequenceLane = -1,
                        });
                    }
                    return true;
                }
            }
        }

        return RecordSpatial(tagSafe, entityId, dataId, posXZ, facingRad, phaseId, recordedAtSec, flags, source);
    }

    /// <inheritdoc />
    public bool TryGetSpatialByEntity(ulong entityId, out TimelineSpatialMarker marker)
    {
        if (entityId != 0UL)
        {
            for (var i = 0; i < _spatialCount; i++)
            {
                if (_spatials[i].EntityId == entityId)
                {
                    marker = _spatials[i];
                    return true;
                }
            }
        }
        marker = default;
        return false;
    }

    /// <inheritdoc />
    public bool RemoveSpatialByEntity(ulong entityId, string? source = null)
    {
        if (entityId == 0UL)
            return false;

        for (var i = 0; i < _spatialCount; i++)
        {
            if (_spatials[i].EntityId != entityId)
                continue;

            var removed = _spatials[i];
            var remaining = _spatialCount - i - 1;
            if (remaining > 0)
                Array.Copy(_spatials, i + 1, _spatials, i, remaining);
            _spatials[--_spatialCount] = default;
            if (_onChange is not null || CombatLog.IsActive)
            {
                Notify(new TimelineBlackboardChangeEvent
                {
                    RunGeneration = _runGeneration,
                    Kind = TimelineBlackboardChangeKind.Spatial,
                    Source = source ?? string.Empty,
                    KeyHash = removed.TagHash,
                    Key = removed.Tag,
                    UInt64Value = entityId,
                    SequenceLane = -1,
                    Removed = true,
                });
            }
            return true;
        }
        return false;
    }

    /// <inheritdoc />
    public int GetSpatialsByTag(ulong tagHash, Span<TimelineSpatialMarker> buffer)
    {
        var written = 0;
        for (var i = 0; i < _spatialCount && written < buffer.Length; i++)
        {
            if (_spatials[i].TagHash == tagHash)
                buffer[written++] = _spatials[i];
        }
        return written;
    }

    /// <inheritdoc />
    public int GetSpatialsByTag(string tag, Span<TimelineSpatialMarker> buffer) =>
        GetSpatialsByTag(Fnv1a64(tag), buffer);

    /// <inheritdoc />
    public ReadOnlySpan<TimelineSpatialMarker> GetAllSpatials() => _spatials.AsSpan(0, _spatialCount);

    /// <inheritdoc />
    public void SortClockwiseAround(
        Vector2 centerXZ,
        Vector2 refNorthDirXZ,
        Span<TimelineSpatialMarker> markers) =>
        SortClockwiseAroundCore(centerXZ, refNorthDirXZ, markers);

    /// <summary>静态入口：按围绕中心的顺时针极角原地排序空间地标（稳态零堆分配）。</summary>
    public static void SortClockwiseAroundCore(
        Vector2 centerXZ,
        Vector2 refNorthDirXZ,
        Span<TimelineSpatialMarker> markers)
    {
        if (markers.Length <= 1)
            return;

        Span<float> angles = markers.Length <= 64
            ? stackalloc float[markers.Length]
            : new float[markers.Length];
        for (var i = 0; i < markers.Length; i++)
            angles[i] = ClockwiseAngleAround(centerXZ, refNorthDirXZ, markers[i].PosXZ);

        for (var i = 1; i < markers.Length; i++)
        {
            var keyMarker = markers[i];
            var keyAngle = angles[i];
            var j = i - 1;
            while (j >= 0 && (angles[j] > keyAngle + 1e-5f ||
                              (MathF.Abs(angles[j] - keyAngle) <= 1e-5f && markers[j].SpawnOrder > keyMarker.SpawnOrder)))
            {
                markers[j + 1] = markers[j];
                angles[j + 1] = angles[j];
                j--;
            }
            markers[j + 1] = keyMarker;
            angles[j + 1] = keyAngle;
        }
    }

    // ─────────────────────────── SequenceRegistry（数字通道 + 命名序列） ───────────────────────────

    /// <inheritdoc />
    public bool PushSequenceByte(int lane, byte value, string? source = null)
    {
        if ((uint)lane >= TimelineBlackboardLimits.MaxSequenceLanes)
            return false;

        var len = _laneSeqLengths[lane];
        if (len >= TimelineBlackboardLimits.MaxSequenceLength)
            return false;

        _laneSeqBuffer[(lane * TimelineBlackboardLimits.MaxSequenceLength) + len] = value;
        _laneSeqLengths[lane] = len + 1;
        if (_onChange is not null || CombatLog.IsActive)
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Sequence,
                Source = source ?? string.Empty,
                Key = string.Empty,
                SequenceLane = lane,
                SequenceByte = value,
                IntValue = len + 1,
            });
        }
        return true;
    }

    /// <inheritdoc />
    public bool TryPeekSequenceByte(int lane, out byte value)
    {
        if ((uint)lane < TimelineBlackboardLimits.MaxSequenceLanes && _laneSeqLengths[lane] > 0)
        {
            value = _laneSeqBuffer[lane * TimelineBlackboardLimits.MaxSequenceLength];
            return true;
        }
        value = 0;
        return false;
    }

    /// <inheritdoc />
    public bool TryPopSequenceByte(int lane, out byte value, string? source = null)
    {
        if ((uint)lane >= TimelineBlackboardLimits.MaxSequenceLanes || _laneSeqLengths[lane] <= 0)
        {
            value = 0;
            return false;
        }

        var baseOffset = lane * TimelineBlackboardLimits.MaxSequenceLength;
        value = _laneSeqBuffer[baseOffset];
        var len = _laneSeqLengths[lane] - 1;
        for (var i = 0; i < len; i++)
            _laneSeqBuffer[baseOffset + i] = _laneSeqBuffer[baseOffset + i + 1];
        _laneSeqBuffer[baseOffset + len] = 0;
        _laneSeqLengths[lane] = len;
        if (_onChange is not null || CombatLog.IsActive)
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Sequence,
                Source = source ?? string.Empty,
                Key = string.Empty,
                SequenceLane = lane,
                SequenceByte = value,
                IntValue = len,
                Removed = true,
            });
        }
        return true;
    }

    /// <inheritdoc />
    public int GetSequenceLength(int lane) =>
        (uint)lane < TimelineBlackboardLimits.MaxSequenceLanes ? _laneSeqLengths[lane] : 0;

    /// <inheritdoc />
    public ReadOnlySpan<byte> GetSequenceSpan(int lane)
    {
        if ((uint)lane >= TimelineBlackboardLimits.MaxSequenceLanes)
            return ReadOnlySpan<byte>.Empty;
        return _laneSeqBuffer.AsSpan(lane * TimelineBlackboardLimits.MaxSequenceLength, _laneSeqLengths[lane]);
    }

    /// <inheritdoc />
    public int GetSequence(int lane, Span<byte> buffer)
    {
        var span = GetSequenceSpan(lane);
        var count = Math.Min(span.Length, buffer.Length);
        if (count > 0)
            span[..count].CopyTo(buffer);
        return count;
    }

    /// <inheritdoc />
    public void ClearSequence(int lane, string? source = null)
    {
        if ((uint)lane >= TimelineBlackboardLimits.MaxSequenceLanes)
            return;
        var prevLen = _laneSeqLengths[lane];
        if (prevLen == 0)
            return;
        Array.Clear(_laneSeqBuffer, lane * TimelineBlackboardLimits.MaxSequenceLength, prevLen);
        _laneSeqLengths[lane] = 0;
        if (_onChange is not null || CombatLog.IsActive)
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Sequence,
                Source = source ?? string.Empty,
                Key = string.Empty,
                SequenceLane = lane,
                IntValue = 0,
                Removed = true,
            });
        }
    }

    /// <inheritdoc />
    public bool PushSequenceByte(string seqKey, byte value, string? source = null)
    {
        var keyHash = Fnv1a64(seqKey);
        if (keyHash == 0UL)
            return false;

        var slot = FindOrAllocateNamedSeqSlot(keyHash, seqKey ?? string.Empty);
        if (slot < 0)
            return false;

        var len = _namedSeqLengths[slot];
        if (len >= TimelineBlackboardLimits.MaxSequenceLength)
            return false;

        _namedSeqBuffer[(slot * TimelineBlackboardLimits.MaxSequenceLength) + len] = value;
        _namedSeqLengths[slot] = len + 1;
        if (_onChange is not null || CombatLog.IsActive)
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Sequence,
                Source = source ?? string.Empty,
                KeyHash = keyHash,
                Key = _namedSeqNames[slot],
                SequenceLane = -1,
                SequenceByte = value,
                IntValue = len + 1,
            });
        }
        return true;
    }

    /// <inheritdoc />
    public bool TryPeekSequenceByte(string seqKey, out byte value)
    {
        var slot = FindNamedSeqSlot(Fnv1a64(seqKey));
        if (slot >= 0 && _namedSeqLengths[slot] > 0)
        {
            value = _namedSeqBuffer[slot * TimelineBlackboardLimits.MaxSequenceLength];
            return true;
        }
        value = 0;
        return false;
    }

    /// <inheritdoc />
    public bool TryPopSequenceByte(string seqKey, out byte value, string? source = null)
    {
        var keyHash = Fnv1a64(seqKey);
        var slot = FindNamedSeqSlot(keyHash);
        if (slot < 0 || _namedSeqLengths[slot] <= 0)
        {
            value = 0;
            return false;
        }

        var baseOffset = slot * TimelineBlackboardLimits.MaxSequenceLength;
        value = _namedSeqBuffer[baseOffset];
        var len = _namedSeqLengths[slot] - 1;
        for (var i = 0; i < len; i++)
            _namedSeqBuffer[baseOffset + i] = _namedSeqBuffer[baseOffset + i + 1];
        _namedSeqBuffer[baseOffset + len] = 0;
        _namedSeqLengths[slot] = len;
        if (_onChange is not null || CombatLog.IsActive)
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Sequence,
                Source = source ?? string.Empty,
                KeyHash = keyHash,
                Key = _namedSeqNames[slot],
                SequenceLane = -1,
                SequenceByte = value,
                IntValue = len,
                Removed = true,
            });
        }
        return true;
    }

    /// <inheritdoc />
    public int GetSequenceLength(string seqKey)
    {
        var slot = FindNamedSeqSlot(Fnv1a64(seqKey));
        return slot >= 0 ? _namedSeqLengths[slot] : 0;
    }

    /// <inheritdoc />
    public ReadOnlySpan<byte> GetSequenceSpan(string seqKey)
    {
        var slot = FindNamedSeqSlot(Fnv1a64(seqKey));
        return slot >= 0
            ? _namedSeqBuffer.AsSpan(slot * TimelineBlackboardLimits.MaxSequenceLength, _namedSeqLengths[slot])
            : ReadOnlySpan<byte>.Empty;
    }

    /// <inheritdoc />
    public int GetSequence(string seqKey, Span<byte> buffer) =>
        GetSequence(Fnv1a64(seqKey), buffer);

    /// <inheritdoc />
    public int GetSequence(ulong seqKeyHash, Span<byte> buffer)
    {
        var slot = FindNamedSeqSlot(seqKeyHash);
        if (slot < 0)
            return 0;
        var span = _namedSeqBuffer.AsSpan(slot * TimelineBlackboardLimits.MaxSequenceLength, _namedSeqLengths[slot]);
        var count = Math.Min(span.Length, buffer.Length);
        if (count > 0)
            span[..count].CopyTo(buffer);
        return count;
    }

    /// <inheritdoc />
    public void ClearSequence(string seqKey, string? source = null)
    {
        var keyHash = Fnv1a64(seqKey);
        var slot = FindNamedSeqSlot(keyHash);
        if (slot < 0)
            return;
        var prevLen = _namedSeqLengths[slot];
        if (prevLen == 0)
            return;
        Array.Clear(_namedSeqBuffer, slot * TimelineBlackboardLimits.MaxSequenceLength, prevLen);
        _namedSeqLengths[slot] = 0;
        if (_onChange is not null || CombatLog.IsActive)
        {
            Notify(new TimelineBlackboardChangeEvent
            {
                RunGeneration = _runGeneration,
                Kind = TimelineBlackboardChangeKind.Sequence,
                Source = source ?? string.Empty,
                KeyHash = keyHash,
                Key = _namedSeqNames[slot],
                SequenceLane = -1,
                IntValue = 0,
                Removed = true,
            });
        }
    }

    // ─────────────────────────── Internal Helpers ───────────────────────────

    private void Notify(in TimelineBlackboardChangeEvent ev)
    {
        _onChange?.Invoke(ev);
        EmitCombatLog(in ev);
    }

    private static void EmitCombatLog(in TimelineBlackboardChangeEvent change)
    {
        if (!CombatLog.IsActive)
            return;

        if (change.Kind == TimelineBlackboardChangeKind.Reset)
        {
            CombatLog.Info(
                CombatLogCategory.Enc,
                "enc.bb.reset",
                nameof(TimelineBlackboard),
                null,
                CombatLog.Field("runGen", change.RunGeneration));
            return;
        }

        var kindLabel = FormatKind(change.Kind);
        var keyLabel = !string.IsNullOrEmpty(change.Key)
            ? change.Key
            : change.SequenceLane >= 0
                ? string.Create(CultureInfo.InvariantCulture, $"lane:{change.SequenceLane}")
                : string.Create(CultureInfo.InvariantCulture, $"0x{change.KeyHash:X16}");
        var valSummary = FormatValueSummary(in change);

        CombatLog.Info(
            CombatLogCategory.Enc,
            "enc.bb.write",
            nameof(TimelineBlackboard),
            null,
            CombatLog.Field("kind", kindLabel),
            CombatLog.Field("key", keyLabel),
            valSummary is null ? CombatLog.FieldNull("val") : CombatLog.Field("val", valSummary),
            CombatLog.Field("source", string.IsNullOrEmpty(change.Source) ? "enc" : change.Source),
            CombatLog.Field("entityId", change.UInt64Value),
            CombatLog.Field("runGen", change.RunGeneration));
    }

    private static string FormatKind(TimelineBlackboardChangeKind kind) => kind switch
    {
        TimelineBlackboardChangeKind.Variable => "variable",
        TimelineBlackboardChangeKind.Flag => "flag",
        TimelineBlackboardChangeKind.Int => "int",
        TimelineBlackboardChangeKind.Float => "float",
        TimelineBlackboardChangeKind.Vec2 => "vec2",
        TimelineBlackboardChangeKind.EntityId => "entityId",
        TimelineBlackboardChangeKind.Mask => "mask",
        TimelineBlackboardChangeKind.Spatial => "spatial",
        TimelineBlackboardChangeKind.Sequence => "sequence",
        _ => "reset",
    };

    private static string? FormatValueSummary(in TimelineBlackboardChangeEvent change) => change.Kind switch
    {
        TimelineBlackboardChangeKind.Variable => change.StringValue,
        TimelineBlackboardChangeKind.Flag => change.BoolValue ? "true" : "false",
        TimelineBlackboardChangeKind.Int => change.IntValue.ToString(CultureInfo.InvariantCulture),
        TimelineBlackboardChangeKind.Float => change.FloatValue.ToString("G6", CultureInfo.InvariantCulture),
        TimelineBlackboardChangeKind.Vec2 => string.Create(CultureInfo.InvariantCulture, $"({change.Vec2Value.X:F2},{change.Vec2Value.Y:F2})"),
        TimelineBlackboardChangeKind.EntityId => string.Create(CultureInfo.InvariantCulture, $"0x{change.UInt64Value:X}"),
        TimelineBlackboardChangeKind.Mask => string.Create(CultureInfo.InvariantCulture, $"0x{change.UInt64Value:X2}"),
        TimelineBlackboardChangeKind.Spatial => change.Removed
            ? "removed"
            : string.Create(CultureInfo.InvariantCulture, $"({change.Vec2Value.X:F2},{change.Vec2Value.Y:F2})@{change.StringValue}"),
        TimelineBlackboardChangeKind.Sequence => change.Removed
            ? string.Create(CultureInfo.InvariantCulture, $"len={change.IntValue}")
            : string.Create(CultureInfo.InvariantCulture, $"push={change.SequenceByte},len={change.IntValue}"),
        _ => null,
    };

    private int FindNamedSeqSlot(ulong keyHash)
    {
        if (keyHash == 0UL)
            return -1;
        for (var i = 0; i < _namedSeqCount; i++)
        {
            if (_namedSeqKeys[i] == keyHash)
                return i;
        }
        return -1;
    }

    private int FindOrAllocateNamedSeqSlot(ulong keyHash, string seqKey)
    {
        var existing = FindNamedSeqSlot(keyHash);
        if (existing >= 0)
            return existing;
        if (_namedSeqCount >= TimelineBlackboardLimits.MaxNamedSequences)
            return -1;
        var slot = _namedSeqCount++;
        _namedSeqKeys[slot] = keyHash;
        _namedSeqNames[slot] = seqKey;
        _namedSeqLengths[slot] = 0;
        return slot;
    }

    private static bool UpsertSlot<T>(ulong[] keys, T[] values, ref int count, ulong keyHash, T value, out bool changed)
        where T : IEquatable<T>
    {
        changed = false;
        if (keyHash == 0UL)
            return false;

        for (var i = 0; i < count; i++)
        {
            if (keys[i] == keyHash)
            {
                if (!values[i].Equals(value))
                {
                    values[i] = value;
                    changed = true;
                }
                return true;
            }
        }

        if (count >= keys.Length)
            return false;

        keys[count] = keyHash;
        values[count] = value;
        count++;
        changed = true;
        return true;
    }

    private bool UpsertFloatSlot(ulong keyHash, float value, out bool changed)
    {
        changed = false;
        if (keyHash == 0UL)
            return false;

        for (var i = 0; i < _floatCount; i++)
        {
            if (_floatKeys[i] == keyHash)
            {
                if (BitConverter.SingleToInt32Bits(_floatValues[i]) != BitConverter.SingleToInt32Bits(value))
                {
                    _floatValues[i] = value;
                    changed = true;
                }
                return true;
            }
        }

        if (_floatCount >= _floatKeys.Length)
            return false;

        _floatKeys[_floatCount] = keyHash;
        _floatValues[_floatCount] = value;
        _floatCount++;
        changed = true;
        return true;
    }

    private bool UpsertVec2Slot(ulong keyHash, Vector2 value, out bool changed)
    {
        changed = false;
        if (keyHash == 0UL)
            return false;

        for (var i = 0; i < _vecCount; i++)
        {
            if (_vecKeys[i] == keyHash)
            {
                if (BitConverter.SingleToInt32Bits(_vecValues[i].X) != BitConverter.SingleToInt32Bits(value.X)
                    || BitConverter.SingleToInt32Bits(_vecValues[i].Y) != BitConverter.SingleToInt32Bits(value.Y))
                {
                    _vecValues[i] = value;
                    changed = true;
                }
                return true;
            }
        }

        if (_vecCount >= _vecKeys.Length)
            return false;

        _vecKeys[_vecCount] = keyHash;
        _vecValues[_vecCount] = value;
        _vecCount++;
        changed = true;
        return true;
    }

    private bool UpsertMaskSlot(ulong keyHash, TimelinePartyBitMask value, out bool changed)
    {
        changed = false;
        if (keyHash == 0UL)
            return false;

        for (var i = 0; i < _maskCount; i++)
        {
            if (_maskKeys[i] == keyHash)
            {
                if (_maskValues[i].Bits != value.Bits)
                {
                    _maskValues[i] = value;
                    changed = true;
                }
                return true;
            }
        }

        if (_maskCount >= _maskKeys.Length)
            return false;

        _maskKeys[_maskCount] = keyHash;
        _maskValues[_maskCount] = value;
        _maskCount++;
        changed = true;
        return true;
    }

    private static bool TryGetSlot<T>(ulong[] keys, T[] values, int count, ulong keyHash, out T value)
    {
        if (keyHash != 0UL)
        {
            for (var i = 0; i < count; i++)
            {
                if (keys[i] == keyHash)
                {
                    value = values[i];
                    return true;
                }
            }
        }
        value = default!;
        return false;
    }

    private static float ClockwiseAngleAround(Vector2 centerXZ, Vector2 refNorthDirXZ, Vector2 pointXZ)
    {
        var lenSq = refNorthDirXZ.LengthSquared();
        var north = lenSq <= 1e-10f || !float.IsFinite(lenSq) ? TrueNorthXZ : refNorthDirXZ / MathF.Sqrt(lenSq);
        var east = new Vector2(-north.Y, north.X);
        var rel = pointXZ - centerXZ;
        var relLenSq = rel.LengthSquared();
        if (!float.IsFinite(relLenSq) || relLenSq <= 1e-10f)
            return 0f;

        var forwardDot = Vector2.Dot(rel, north);
        var rightDot = Vector2.Dot(rel, east);
        if (!float.IsFinite(forwardDot) || !float.IsFinite(rightDot))
            return 0f;
        var angle = MathF.Atan2(rightDot, forwardDot) % TwoPi;
        if (!float.IsFinite(angle))
            return 0f;
        if (angle < 0f)
            angle += TwoPi;
        return angle >= TwoPi ? 0f : angle;
    }
}
