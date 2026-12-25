using AEAssist4.Framework.Di;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 当帧近战身位评估快照的单线程发布槽（零堆分配），供机制空间规划等下游无循环依赖直接读取。
/// </summary>
[Service]
public sealed class MeleePositionalSnapshotChannel
{
    /// <summary>最新一帧的近战身位评估快照。</summary>
    public MeleePositionalSnapshot Latest { get; private set; }

    /// <summary>发布当帧最新近战身位快照。</summary>
    internal void Publish(in MeleePositionalSnapshot snapshot) => Latest = snapshot;

    /// <summary>清空当前身位快照。</summary>
    internal void Clear() => Latest = MeleePositionalSnapshot.Empty;
}
