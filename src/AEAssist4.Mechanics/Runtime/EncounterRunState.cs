using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>单场战斗私有跨阶段空间地标记录（随切本/团灭即毁，不依赖宿主全局黑板）。</summary>
public readonly struct PersistedSpatialMarker
{
    /// <summary>标签的确定性 64 位 FNV-1a 哈希。</summary>
    public ulong TagHash { get; init; }
    /// <summary>标签名（ASCII）。</summary>
    public string Tag { get; init; }
    /// <summary>关联实体 ID。</summary>
    public ulong EntityId { get; init; }
    /// <summary>实体 DataId。</summary>
    public uint DataId { get; init; }
    /// <summary>世界 XZ 坐标。</summary>
    public Vector2 PosXZ { get; init; }
    /// <summary>朝向弧度。</summary>
    public float FacingRad { get; init; }
    /// <summary>全局递增生成序号。</summary>
    public int SpawnOrder { get; init; }
    /// <summary>首次记录时所属阶段 ID。</summary>
    public string PhaseId { get; init; }
    /// <summary>记录时刻（秒）。</summary>
    public float RecordedAtSec { get; init; }
    /// <summary>自定义位标志。</summary>
    public uint Flags { get; init; }
    /// <summary>是否自动暴露给 2D 雷达。</summary>
    public bool ExposeToRadar { get; init; }
    /// <summary>2D 雷达显示短标签。</summary>
    public string RadarLabel { get; init; }
}

/// <summary>
/// 单场战斗私有的跨阶段运行态记忆（随切本/团灭调用 <see cref="ResetRun"/> 彻底销毁）。
/// 彻底移除对宿主全局 <c>IRunBlackboard</c> 的反向绑定，并提供零拷贝 <see cref="AllSpatials"/> 只读切片视图。
/// </summary>
public sealed class EncounterRunState
{
    /// <summary>空间地标最大槽位数。</summary>
    public const int MaxSpatialMarkers = 32;
    /// <summary>字节序列注册表通道数。</summary>
    public const int MaxSequenceLanes = 8;
    /// <summary>命名字节序列槽位数。</summary>
    public const int MaxNamedSequences = 8;
    /// <summary>每条字节序列最大长度。</summary>
    public const int MaxSequenceLength = 16;
    /// <summary>每类键值槽位定长容量。</summary>
    public const int MaxKeySlots = 64;

    private readonly PersistedSpatialMarker[] _spatials = new PersistedSpatialMarker[MaxSpatialMarkers];
    private int _spatialCount;
    private int _nextSpawnOrder;

    private readonly byte[] _sequenceBuffer = new byte[MaxSequenceLanes * MaxSequenceLength];
    private readonly int[] _sequenceLengths = new int[MaxSequenceLanes];

    private readonly ulong[] _namedSeqKeys = new ulong[MaxNamedSequences];
    private readonly byte[] _namedSeqBuffer = new byte[MaxNamedSequences * MaxSequenceLength];
    private readonly int[] _namedSeqLengths = new int[MaxNamedSequences];
    private int _namedSeqCount;

    private readonly ulong[] _maskKeys = new ulong[MaxKeySlots];
    private readonly PartyBitMask[] _maskValues = new PartyBitMask[MaxKeySlots];
    private int _maskCount;

    private readonly ulong[] _intKeys = new ulong[MaxKeySlots];
    private readonly long[] _intValues = new long[MaxKeySlots];
    private int _intCount;

    private readonly ulong[] _floatKeys = new ulong[MaxKeySlots];
    private readonly float[] _floatValues = new float[MaxKeySlots];
    private int _floatCount;

    private readonly ulong[] _vecKeys = new ulong[MaxKeySlots];
    private readonly Vector2[] _vecValues = new Vector2[MaxKeySlots];
    private int _vecCount;

    private readonly ulong[] _entityKeys = new ulong[MaxKeySlots];
    private readonly ulong[] _entityValues = new ulong[MaxKeySlots];
    private int _entityCount;

    /// <summary>当前已记录的空间地标数量。</summary>
    public int SpatialCount => _spatialCount;

    /// <summary>零拷贝只读空间地标切片（无堆分配、无栈拷贝）。</summary>
    public ReadOnlySpan<PersistedSpatialMarker> AllSpatials => _spatials.AsSpan(0, _spatialCount);

    /// <summary>团灭/切本时清空全部单局私有记忆。</summary>
    public void ResetRun()
    {
        Array.Clear(_spatials, 0, _spatialCount);
        _spatialCount = 0;
        _nextSpawnOrder = 0;

        Array.Clear(_sequenceBuffer, 0, _sequenceBuffer.Length);
        Array.Clear(_sequenceLengths, 0, _sequenceLengths.Length);

        Array.Clear(_namedSeqKeys, 0, _namedSeqCount);
        Array.Clear(_namedSeqBuffer, 0, _namedSeqCount * MaxSequenceLength);
        Array.Clear(_namedSeqLengths, 0, _namedSeqCount);
        _namedSeqCount = 0;

        Array.Clear(_maskKeys, 0, _maskCount);
        Array.Clear(_maskValues, 0, _maskCount);
        _maskCount = 0;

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
    }

    /// <summary>追加一条空间地标记录；槽位满时返回 false。</summary>
    public bool RecordSpatial(
        string tag, ulong entityId, uint dataId, Vector2 posXZ, float facingRad,
        string phaseId, float recordedAtSec, uint flags = 0, bool exposeToRadar = false, string? radarLabel = null)
    {
        if (_spatialCount >= MaxSpatialMarkers)
            return false;

        var tagSafe = tag ?? string.Empty;
        _spatials[_spatialCount++] = new PersistedSpatialMarker
        {
            TagHash = MechanicsMath.Fnv1a64(tagSafe),
            Tag = tagSafe,
            EntityId = entityId,
            DataId = dataId,
            PosXZ = posXZ,
            FacingRad = facingRad,
            SpawnOrder = ++_nextSpawnOrder,
            PhaseId = phaseId ?? string.Empty,
            RecordedAtSec = recordedAtSec,
            Flags = flags,
            ExposeToRadar = exposeToRadar,
            RadarLabel = radarLabel ?? string.Empty
        };
        return true;
    }

    /// <summary>按实体 ID 更新或新增空间地标。</summary>
    public bool UpsertSpatialByEntity(
        string tag, ulong entityId, uint dataId, Vector2 posXZ, float facingRad,
        string phaseId, float recordedAtSec, uint flags = 0, bool exposeToRadar = false, string? radarLabel = null)
    {
        var tagSafe = tag ?? string.Empty;
        var tagHash = MechanicsMath.Fnv1a64(tagSafe);
        if (entityId != 0UL)
        {
            for (var i = 0; i < _spatialCount; i++)
            {
                if (_spatials[i].EntityId != entityId)
                    continue;

                var existing = _spatials[i];
                _spatials[i] = new PersistedSpatialMarker
                {
                    TagHash = tagHash,
                    Tag = tagSafe,
                    EntityId = entityId,
                    DataId = dataId,
                    PosXZ = posXZ,
                    FacingRad = facingRad,
                    SpawnOrder = existing.SpawnOrder,
                    PhaseId = string.IsNullOrEmpty(existing.PhaseId) ? (phaseId ?? string.Empty) : existing.PhaseId,
                    RecordedAtSec = recordedAtSec,
                    Flags = flags,
                    ExposeToRadar = exposeToRadar,
                    RadarLabel = string.IsNullOrEmpty(radarLabel) ? existing.RadarLabel : radarLabel
                };
                return true;
            }
        }
        return RecordSpatial(tagSafe, entityId, dataId, posXZ, facingRad, phaseId, recordedAtSec, flags, exposeToRadar, radarLabel);
    }

    /// <summary>按实体 ID 查询空间地标。</summary>
    public bool TryGetSpatialByEntity(ulong entityId, out PersistedSpatialMarker marker)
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

    /// <summary>按实体 ID 移除空间地标。</summary>
    public bool RemoveSpatialByEntity(ulong entityId)
    {
        if (entityId == 0UL)
            return false;

        for (var i = 0; i < _spatialCount; i++)
        {
            if (_spatials[i].EntityId != entityId)
                continue;
            var remaining = _spatialCount - i - 1;
            if (remaining > 0)
                Array.Copy(_spatials, i + 1, _spatials, i, remaining);
            _spatials[--_spatialCount] = default;
            return true;
        }
        return false;
    }

    /// <summary>按标签哈希读取空间地标至调用方缓冲。</summary>
    public int GetSpatialsByTag(ulong tagHash, Span<PersistedSpatialMarker> buffer)
    {
        var written = 0;
        for (var i = 0; i < _spatialCount && written < buffer.Length; i++)
        {
            if (_spatials[i].TagHash == tagHash)
                buffer[written++] = _spatials[i];
        }
        return written;
    }

    /// <summary>按标签名读取空间地标至调用方缓冲。</summary>
    public int GetSpatialsByTag(string tag, Span<PersistedSpatialMarker> buffer) =>
        GetSpatialsByTag(MechanicsMath.Fnv1a64(tag), buffer);

    /// <summary>按相对基准北向的顺时针角度原地排序地标（零堆分配）。</summary>
    public static void SortClockwiseAround(Vector2 centerXZ, Vector2 refNorthDirXZ, Span<PersistedSpatialMarker> markers)
    {
        if (markers.Length <= 1)
            return;

        var len = markers.Length;
        float[]? pooled = null;
        Span<float> angles = len <= 64
            ? stackalloc float[len]
            : (pooled = System.Buffers.ArrayPool<float>.Shared.Rent(len)).AsSpan(0, len);
        try
        {
            for (var i = 0; i < len; i++)
                angles[i] = MechanicsMath.ClockwiseAngleAround(centerXZ, refNorthDirXZ, markers[i].PosXZ);

            for (var i = 1; i < len; i++)
            {
                var km = markers[i];
                var ka = angles[i];
                var j = i - 1;
                while (j >= 0 && (angles[j] > ka + 1e-5f || (MathF.Abs(angles[j] - ka) <= 1e-5f && markers[j].SpawnOrder > km.SpawnOrder)))
                {
                    markers[j + 1] = markers[j];
                    angles[j + 1] = angles[j];
                    j--;
                }
                markers[j + 1] = km;
                angles[j + 1] = ka;
            }
        }
        finally
        {
            if (pooled is not null)
                System.Buffers.ArrayPool<float>.Shared.Return(pooled);
        }
    }

    /// <summary>向数字序列通道压入字节。</summary>
    public bool PushSequenceByte(int lane, byte value)
    {
        if ((uint)lane >= MaxSequenceLanes || _sequenceLengths[lane] >= MaxSequenceLength)
            return false;
        _sequenceBuffer[(lane * MaxSequenceLength) + _sequenceLengths[lane]++] = value;
        return true;
    }

    /// <summary>获取数字序列只读切片。</summary>
    public ReadOnlySpan<byte> GetSequenceSpan(int lane) =>
        (uint)lane < MaxSequenceLanes ? _sequenceBuffer.AsSpan(lane * MaxSequenceLength, _sequenceLengths[lane]) : ReadOnlySpan<byte>.Empty;

    /// <summary>清空数字序列通道。</summary>
    public void ClearSequence(int lane)
    {
        if ((uint)lane >= MaxSequenceLanes)
            return;
        Array.Clear(_sequenceBuffer, lane * MaxSequenceLength, _sequenceLengths[lane]);
        _sequenceLengths[lane] = 0;
    }

    /// <summary>向命名序列压入字节。</summary>
    public bool PushSequenceByte(string seqKey, byte value)
    {
        var keyHash = MechanicsMath.Fnv1a64(seqKey);
        if (keyHash == 0UL)
            return false;
        var slot = FindOrAllocateNamedSeqSlot(keyHash);
        if (slot < 0 || _namedSeqLengths[slot] >= MaxSequenceLength)
            return false;
        _namedSeqBuffer[(slot * MaxSequenceLength) + _namedSeqLengths[slot]++] = value;
        return true;
    }

    /// <summary>获取命名序列只读切片。</summary>
    public ReadOnlySpan<byte> GetSequenceSpan(string seqKey)
    {
        var slot = FindNamedSeqSlot(MechanicsMath.Fnv1a64(seqKey));
        return slot >= 0 ? _namedSeqBuffer.AsSpan(slot * MaxSequenceLength, _namedSeqLengths[slot]) : ReadOnlySpan<byte>.Empty;
    }

    /// <summary>清空命名序列。</summary>
    public void ClearSequence(string seqKey)
    {
        var slot = FindNamedSeqSlot(MechanicsMath.Fnv1a64(seqKey));
        if (slot < 0)
            return;
        Array.Clear(_namedSeqBuffer, slot * MaxSequenceLength, _namedSeqLengths[slot]);
        _namedSeqLengths[slot] = 0;
    }

    /// <summary>写入小队位掩码。</summary>
    public bool SetBitMask(string key, PartyBitMask value) => UpsertSlot(_maskKeys, _maskValues, ref _maskCount, MechanicsMath.Fnv1a64(key), value);
    /// <summary>读取小队位掩码。</summary>
    public PartyBitMask GetBitMask(string key) => TryGetSlot(_maskKeys, _maskValues, _maskCount, MechanicsMath.Fnv1a64(key), out var v) ? v : PartyBitMask.Empty;
    /// <summary>写入整数。</summary>
    public bool SetInt64(string key, long value) => UpsertSlot(_intKeys, _intValues, ref _intCount, MechanicsMath.Fnv1a64(key), value);
    /// <summary>读取整数。</summary>
    public long GetInt64(string key, long defaultValue = 0L) => TryGetSlot(_intKeys, _intValues, _intCount, MechanicsMath.Fnv1a64(key), out var v) ? v : defaultValue;
    /// <summary>写入浮点数。</summary>
    public bool SetFloat(string key, float value) => UpsertSlot(_floatKeys, _floatValues, ref _floatCount, MechanicsMath.Fnv1a64(key), value);
    /// <summary>读取浮点数。</summary>
    public float GetFloat(string key, float defaultValue = 0f) => TryGetSlot(_floatKeys, _floatValues, _floatCount, MechanicsMath.Fnv1a64(key), out var v) ? v : defaultValue;
    /// <summary>写入二维向量。</summary>
    public bool SetVector2(string key, Vector2 value) => UpsertSlot(_vecKeys, _vecValues, ref _vecCount, MechanicsMath.Fnv1a64(key), value);
    /// <summary>写入实体 ID。</summary>
    public bool SetEntityId(string key, ulong value) => UpsertSlot(_entityKeys, _entityValues, ref _entityCount, MechanicsMath.Fnv1a64(key), value);
    /// <summary>读取实体 ID。</summary>
    public ulong GetEntityId(string key) => TryGetSlot(_entityKeys, _entityValues, _entityCount, MechanicsMath.Fnv1a64(key), out var v) ? v : 0UL;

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

    private int FindOrAllocateNamedSeqSlot(ulong keyHash)
    {
        var existing = FindNamedSeqSlot(keyHash);
        if (existing >= 0)
            return existing;
        if (_namedSeqCount >= MaxNamedSequences)
            return -1;
        var slot = _namedSeqCount++;
        _namedSeqKeys[slot] = keyHash;
        _namedSeqLengths[slot] = 0;
        return slot;
    }

    private static bool UpsertSlot<T>(ulong[] keys, T[] values, ref int count, ulong keyHash, T value)
    {
        if (keyHash == 0UL)
            return false;
        for (var i = 0; i < count; i++)
        {
            if (keys[i] == keyHash)
            {
                values[i] = value;
                return true;
            }
        }
        if (count >= keys.Length)
            return false;
        keys[count] = keyHash;
        values[count] = value;
        count++;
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
}
