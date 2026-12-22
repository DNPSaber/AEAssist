using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 时间轴单局跨阶段黑板读写接口（供副本感知脚本 <see cref="ITimelineEncounterContext"/> 读写）。
/// 生命周期归属宿主时间轴解释器实例，随 Run 代次变化自动清空复位，不向脚本暴露整板复位方法。
/// </summary>
public interface ITimelineBlackboard : ITimelineBlackboardRead
{
    /// <summary>写入字符串变量。</summary>
    bool SetVariable(string name, string value, string? source = null);

    /// <summary>写入布尔标志。</summary>
    bool SetFlag(string name, bool value, string? source = null);

    /// <summary>按哈希键写入 64 位整数。</summary>
    bool SetInt(ulong keyHash, long value, string? source = null);

    /// <summary>按字符串键写入 64 位整数。</summary>
    bool SetInt(string key, long value, string? source = null);

    /// <summary>按哈希键写入单精度浮点数。</summary>
    bool SetFloat(ulong keyHash, float value, string? source = null);

    /// <summary>按字符串键写入单精度浮点数。</summary>
    bool SetFloat(string key, float value, string? source = null);

    /// <summary>按哈希键写入 XZ 二维坐标。</summary>
    bool SetVec2(ulong keyHash, Vector2 value, string? source = null);

    /// <summary>按字符串键写入 XZ 二维坐标。</summary>
    bool SetVec2(string key, Vector2 value, string? source = null);

    /// <summary>按哈希键写入实体 ObjectId。</summary>
    bool SetEntityId(ulong keyHash, ulong entityId, string? source = null);

    /// <summary>按字符串键写入实体 ObjectId。</summary>
    bool SetEntityId(string key, ulong entityId, string? source = null);

    /// <summary>按哈希键写入小队位掩码。</summary>
    bool SetMask(ulong keyHash, TimelinePartyBitMask mask, string? source = null);

    /// <summary>按字符串键写入小队位掩码。</summary>
    bool SetMask(string key, TimelinePartyBitMask mask, string? source = null);

    /// <summary>追加一条空间地标记录；槽位满时返回 false。</summary>
    bool RecordSpatial(
        string tag,
        ulong entityId,
        uint dataId,
        Vector2 posXZ,
        float facingRad,
        string phaseId,
        float recordedAtSec,
        uint flags = 0,
        string? source = null);

    /// <summary>按实体 ID 更新已有地标或新增地标（保留原始生成序号与首见阶段）。</summary>
    bool UpsertSpatialByEntity(
        string tag,
        ulong entityId,
        uint dataId,
        Vector2 posXZ,
        float facingRad,
        string phaseId,
        float recordedAtSec,
        uint flags = 0,
        string? source = null);

    /// <summary>按实体 ID 移除空间地标（保持剩余地标相对顺序）。</summary>
    bool RemoveSpatialByEntity(ulong entityId, string? source = null);

    /// <summary>向数字通道（0..7）尾端压入一个字节。</summary>
    bool PushSequenceByte(int lane, byte value, string? source = null);

    /// <summary>从数字通道（0..7）队首弹出一个字节。</summary>
    bool TryPopSequenceByte(int lane, out byte value, string? source = null);

    /// <summary>清空数字通道（0..7）字节序列。</summary>
    void ClearSequence(int lane, string? source = null);

    /// <summary>向命名序列尾端压入一个字节。</summary>
    bool PushSequenceByte(string seqKey, byte value, string? source = null);

    /// <summary>从命名序列队首弹出一个字节。</summary>
    bool TryPopSequenceByte(string seqKey, out byte value, string? source = null);

    /// <summary>清空命名序列。</summary>
    void ClearSequence(string seqKey, string? source = null);
}
