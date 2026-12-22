using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 时间轴单局跨阶段黑板只读视图（归属时间轴解释器实例，供职业时间轴脚本 <see cref="ITimelineJobContext"/> 消费）。
/// 跨越同一 Pull 的全部转阶段持久保留，仅在解释器 Run 代次变化复位时清空；稳态读取零堆分配。
/// </summary>
public interface ITimelineBlackboardRead
{
    /// <summary>当前绑定的 Run 代次编号。</summary>
    long RunGeneration { get; }

    /// <summary>尝试按名称读取字符串变量。</summary>
    bool TryGetVariable(string name, out string value);

    /// <summary>按名称读取字符串变量（不存在时返回默认值）。</summary>
    string GetVariable(string name, string defaultValue = "");

    /// <summary>尝试按名称读取布尔标志。</summary>
    bool TryGetFlag(string name, out bool value);

    /// <summary>按名称读取布尔标志（不存在时返回默认值）。</summary>
    bool GetFlag(string name, bool defaultValue = false);

    /// <summary>尝试按哈希键读取 64 位整数。</summary>
    bool TryGetInt(ulong keyHash, out long value);

    /// <summary>尝试按字符串键读取 64 位整数。</summary>
    bool TryGetInt(string key, out long value);

    /// <summary>按哈希键读取 64 位整数（不存在时返回默认值）。</summary>
    long GetInt(ulong keyHash, long defaultValue = 0L);

    /// <summary>按字符串键读取 64 位整数（不存在时返回默认值）。</summary>
    long GetInt(string key, long defaultValue = 0L);

    /// <summary>尝试按哈希键读取单精度浮点数。</summary>
    bool TryGetFloat(ulong keyHash, out float value);

    /// <summary>尝试按字符串键读取单精度浮点数。</summary>
    bool TryGetFloat(string key, out float value);

    /// <summary>按哈希键读取单精度浮点数（不存在时返回默认值）。</summary>
    float GetFloat(ulong keyHash, float defaultValue = 0f);

    /// <summary>按字符串键读取单精度浮点数（不存在时返回默认值）。</summary>
    float GetFloat(string key, float defaultValue = 0f);

    /// <summary>尝试按哈希键读取 XZ 二维坐标。</summary>
    bool TryGetVec2(ulong keyHash, out Vector2 value);

    /// <summary>尝试按字符串键读取 XZ 二维坐标。</summary>
    bool TryGetVec2(string key, out Vector2 value);

    /// <summary>按哈希键读取 XZ 二维坐标（不存在时返回默认值）。</summary>
    Vector2 GetVec2(ulong keyHash, Vector2 defaultValue = default);

    /// <summary>按字符串键读取 XZ 二维坐标（不存在时返回默认值）。</summary>
    Vector2 GetVec2(string key, Vector2 defaultValue = default);

    /// <summary>尝试按哈希键读取实体 ObjectId。</summary>
    bool TryGetEntityId(ulong keyHash, out ulong entityId);

    /// <summary>尝试按字符串键读取实体 ObjectId。</summary>
    bool TryGetEntityId(string key, out ulong entityId);

    /// <summary>按哈希键读取实体 ObjectId（不存在时返回 0）。</summary>
    ulong GetEntityId(ulong keyHash);

    /// <summary>按字符串键读取实体 ObjectId（不存在时返回 0）。</summary>
    ulong GetEntityId(string key);

    /// <summary>尝试按哈希键读取小队位掩码。</summary>
    bool TryGetMask(ulong keyHash, out TimelinePartyBitMask mask);

    /// <summary>尝试按字符串键读取小队位掩码。</summary>
    bool TryGetMask(string key, out TimelinePartyBitMask mask);

    /// <summary>按哈希键读取小队位掩码（不存在时返回空掩码）。</summary>
    TimelinePartyBitMask GetMask(ulong keyHash);

    /// <summary>按字符串键读取小队位掩码（不存在时返回空掩码）。</summary>
    TimelinePartyBitMask GetMask(string key);

    /// <summary>获取当前已记录的空间地标总数。</summary>
    int GetSpatialCount();

    /// <summary>按实体 ID 查询空间地标。</summary>
    bool TryGetSpatialByEntity(ulong entityId, out TimelineSpatialMarker marker);

    /// <summary>按标签哈希批量读取空间地标写入调用方缓冲，返回写入条数（零堆分配）。</summary>
    int GetSpatialsByTag(ulong tagHash, Span<TimelineSpatialMarker> buffer);

    /// <summary>按标签名批量读取空间地标写入调用方缓冲，返回写入条数（零堆分配）。</summary>
    int GetSpatialsByTag(string tag, Span<TimelineSpatialMarker> buffer);

    /// <summary>获取当前全部空间地标的只读切片（零堆分配）。</summary>
    ReadOnlySpan<TimelineSpatialMarker> GetAllSpatials();

    /// <summary>
    /// 按围绕中心 <paramref name="centerXZ"/> 相对参考北向 <paramref name="refNorthDirXZ"/> 的顺时针角度原地排序空间地标（零堆分配）。
    /// </summary>
    void SortClockwiseAround(Vector2 centerXZ, Vector2 refNorthDirXZ, Span<TimelineSpatialMarker> markers);

    /// <summary>将数字通道（0..7）字节序列复制到调用方缓冲，返回写入字节数（零堆分配）。</summary>
    int GetSequence(int lane, Span<byte> buffer);

    /// <summary>获取数字通道（0..7）字节序列当前长度。</summary>
    int GetSequenceLength(int lane);

    /// <summary>获取数字通道（0..7）字节序列的只读切片（零堆分配）。</summary>
    ReadOnlySpan<byte> GetSequenceSpan(int lane);

    /// <summary>查看数字通道（0..7）队首字节。</summary>
    bool TryPeekSequenceByte(int lane, out byte value);

    /// <summary>按命名序列键将字节序列复制到调用方缓冲，返回写入字节数（零堆分配）。</summary>
    int GetSequence(string seqKey, Span<byte> buffer);

    /// <summary>按命名序列键哈希将字节序列复制到调用方缓冲，返回写入字节数（零堆分配）。</summary>
    int GetSequence(ulong seqKeyHash, Span<byte> buffer);

    /// <summary>获取命名序列当前长度。</summary>
    int GetSequenceLength(string seqKey);

    /// <summary>获取命名序列只读切片（零堆分配）。</summary>
    ReadOnlySpan<byte> GetSequenceSpan(string seqKey);

    /// <summary>查看命名序列队首字节。</summary>
    bool TryPeekSequenceByte(string seqKey, out byte value);
}
