namespace AEAssist4.Mechanics;

/// <summary>
/// 机制世界代际实体句柄（4 字节纯值类型）：通过槽位索引与单调代际号在 O(1) 时间内检测悬空引用。
/// </summary>
public readonly record struct EntityHandle(ushort Index, ushort Generation)
{
    /// <summary>空句柄常量。</summary>
    public static readonly EntityHandle Null = default;

    /// <summary>是否为无效空句柄。</summary>
    public bool IsNull => Generation == 0;

    /// <summary>打包为 32 位无符号键以便无装箱比较与哈希。</summary>
    public uint Packed => ((uint)Generation << 16) | Index;
}

/// <summary>
/// 实体生命周期作用域：由 <see cref="LifetimeGcSystem"/> 统一执行自动回收，彻底根除手写魔法超时。
/// </summary>
public enum LifecycleScope : byte
{
    /// <summary>单帧作用域：本帧结束后自动回收（例如推导生成的选敌指令）。</summary>
    Frame = 0,
    /// <summary>绑定咏唱作用域：关联咏唱结束、被打断或施法者死亡/销毁时自动回收。</summary>
    BoundToCast = 1,
    /// <summary>绑定状态作用域：关联状态移除或目标死亡/销毁时自动回收。</summary>
    BoundToStatus = 2,
    /// <summary>绑定实体作用域：关联实体死亡或销毁时自动回收。</summary>
    BoundToActor = 3,
    /// <summary>定时作用域：当前时间达到 <c>ExpireAtSec</c> 时自动回收。</summary>
    Timed = 4,
    /// <summary>阶段作用域：阶段切换（<c>PhaseGeneration</c> 递增）时自动回收。</summary>
    PhaseScoped = 5,
    /// <summary>整场战斗常驻作用域：跨阶段与玩家死亡保留，仅在 <see cref="MechWorld.ResetRun"/> 时清空。</summary>
    RunPersistent = 6
}

/// <summary>机制世界定长 SOA 表标识（用于确定性溢出降级计数）。</summary>
public enum MechStoreKind : byte
{
    /// <summary>实体槽位池。</summary>
    Entity = 0,
    /// <summary>活跃/未来危险表。</summary>
    Hazard = 1,
    /// <summary>场地修改器表。</summary>
    ArenaModifier = 2,
    /// <summary>场地完整边界旁路池。</summary>
    ArenaBoundsPool = 3,
    /// <summary>多边形顶点旁路池。</summary>
    PolyVertexPool = 4,
    /// <summary>跨阶段预兆记忆表。</summary>
    TellToken = 5,
    /// <summary>选敌指令表。</summary>
    TargetDirective = 6,
    /// <summary>分摊/分散/踩塔/连线契约表。</summary>
    Contract = 7,
    /// <summary>运动学/控场效果表。</summary>
    Kinematics = 8,
    /// <summary>空间价值区表。</summary>
    ValueZone = 9,
    /// <summary>延迟生成/分身投影表。</summary>
    DelayedSpawn = 10,
    /// <summary>运行时实体表。</summary>
    Actor = 11,
    /// <summary>地砖运行时状态表。</summary>
    TileGrid = 12,
    /// <summary>计数枚举上界。</summary>
    Count = 13
}

/// <summary>实体挂载组件位掩码（最多 64 类，零反射、零装箱）。</summary>
[Flags]
public enum MechCompMask : ulong
{
    /// <summary>无组件。</summary>
    None = 0,
    /// <summary>生命周期组件。</summary>
    Lifetime = 1UL << 0,
    /// <summary>危险几何组件。</summary>
    Hazard = 1UL << 1,
    /// <summary>场地修改器组件。</summary>
    ArenaModifier = 1UL << 2,
    /// <summary>预兆记忆令牌组件。</summary>
    TellToken = 1UL << 3,
    /// <summary>选敌指令组件。</summary>
    TargetDirective = 1UL << 4,
    /// <summary>契约组件。</summary>
    Contract = 1UL << 5,
    /// <summary>运动学控场组件。</summary>
    Kinematics = 1UL << 6,
    /// <summary>空间价值区组件。</summary>
    ValueZone = 1UL << 7,
    /// <summary>延迟生成组件。</summary>
    DelayedSpawn = 1UL << 8
}
