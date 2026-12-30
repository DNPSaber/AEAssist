using System.Numerics;
using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>8 人槽位组合匹配模式。</summary>
public enum SlotAssignmentMode : byte
{
    /// <summary>优先级队列匹配。</summary>
    PriorityQueue = 0,
    /// <summary>4 组双人符号配对。</summary>
    SymbolPairing = 1,
    /// <summary>拓扑防交叉换位。</summary>
    TopologyUncrossing = 2,
    /// <summary>双人分摊职能配平。</summary>
    RoleBalancedPairStack = 3,
    /// <summary>动态层数/序号重排。</summary>
    DynamicStackRank = 4
}

/// <summary>成对点名符号标识。</summary>
public enum PairSymbol : byte
{
    /// <summary>无符号。</summary>
    None = 0,
    /// <summary>圆形。</summary>
    Circle = 1,
    /// <summary>叉形。</summary>
    Cross = 2,
    /// <summary>三角。</summary>
    Triangle = 3,
    /// <summary>方形。</summary>
    Square = 4
}

/// <summary>槽位分组标签（用于分摊/塔组约束）。</summary>
public enum SlotGroupTag : byte
{
    /// <summary>无分组限制。</summary>
    None = 0,
    /// <summary>Group A / 北组 / 1 组。</summary>
    GroupA = 1,
    /// <summary>Group B / 南组 / 2 组。</summary>
    GroupB = 2,
    /// <summary>坦克/治疗 Support 组。</summary>
    Support = 3,
    /// <summary>DPS 组。</summary>
    Dps = 4
}

/// <summary>槽位输出保持（Uptime）职能亲和偏好。</summary>
public enum SlotUptimeAffinity : byte
{
    /// <summary>无特殊输出亲和偏好。</summary>
    Default = 0,
    /// <summary>近战最大输出保持。</summary>
    MeleeMaxUptime = 1,
    /// <summary>法系与读条治疗低移动保读条。</summary>
    CasterLowMove = 2,
    /// <summary>远程高机动灵活位。</summary>
    RangedFlex = 3,
    /// <summary>外圈/远端引导位。</summary>
    OuterBait = 4
}

/// <summary>单个离散候选槽位规约（纯值类型）。</summary>
public readonly struct SlotCandidateSpec
{
    /// <summary>槽位稳定序号（0..7）。</summary>
    public byte SlotIndex { get; init; }

    /// <summary>槽位世界锚点（X, Z）。</summary>
    public Vector2 AnchorXZ { get; init; }

    /// <summary>核心占用半径（yalms）。</summary>
    public float CoreRadiusYalms { get; init; }

    /// <summary>配对符号。</summary>
    public PairSymbol Symbol { get; init; }

    /// <summary>配对/分组 ID。</summary>
    public byte PairGroupId { get; init; }

    /// <summary>攻略推荐职能位。</summary>
    public PartyPosition PreferredPosition { get; init; }

    /// <summary>允许占领该槽位的职能位掩码。</summary>
    public PartyPositionMask AllowedPositions { get; init; }

    /// <summary>显式禁止占领该槽位的小队成员位掩码（零初始化 = 无禁止）。</summary>
    public PartyBitMask ForbiddenPartyMask { get; init; }

    /// <summary>是否为致命必踩槽位。</summary>
    public bool IsVitalSlot { get; init; }

    /// <summary>槽位输出保持（Uptime）职能亲和偏好。</summary>
    public SlotUptimeAffinity UptimeAffinity { get; init; }

    /// <summary>该槽位最小容纳人数（0 或 1 表示单人）。</summary>
    public byte MinSoakers { get; init; }

    /// <summary>该槽位最大容纳人数（0 表示默认等于 MinSoakers 或 1）。</summary>
    public byte MaxSoakers { get; init; }
}

/// <summary>8 槽位定长内联缓冲（零堆分配）。</summary>
[InlineArray(8)]
public struct SlotCandidateBuffer8
{
    private SlotCandidateSpec _element0;
}

/// <summary>16 槽位定长内联缓冲（零堆分配，支持最多 16 座并发塔等大槽位集合）。</summary>
[InlineArray(16)]
public struct SlotCandidateBuffer16
{
    private SlotCandidateSpec _element0;

    /// <summary>从 8 槽位缓冲隐式零分配扩展为 16 槽位缓冲。</summary>
    public static implicit operator SlotCandidateBuffer16(SlotCandidateBuffer8 src)
    {
        var dst = default(SlotCandidateBuffer16);
        for (var i = 0; i < 8; i++)
            dst[i] = src[i];
        return dst;
    }
}

/// <summary>8 人槽位分配规约（保留真实 <see cref="StageIndex"/> 与 <see cref="AllowedPartyMask"/>，支持最多 16 个候选槽位）。</summary>
public readonly struct SlotAssignmentSpec
{
    /// <summary>规则稳定 ID。</summary>
    public uint RuleId { get; init; }

    /// <summary>真实阶段内波次序号（0..7，不再硬写 0）。</summary>
    public byte StageIndex { get; init; }

    /// <summary>组合匹配模式。</summary>
    public SlotAssignmentMode Mode { get; init; }

    /// <summary>有效槽位数量（0..16）。</summary>
    public byte SlotCount { get; init; }

    /// <summary>定长 16 槽位缓冲。</summary>
    public SlotCandidateBuffer16 Slots { get; init; }

    /// <summary>判定结算时刻（秒）。</summary>
    public float ResolveAtSec { get; init; }

    /// <summary>允许参与本次分配的小队成员位掩码（不再丢弃为 0UL）。</summary>
    public PartyBitMask AllowedPartyMask { get; init; }

    /// <summary>是否为单人踩塔集合（允许按全队实时占位动态补位）。</summary>
    public bool IsSingleSoakerTowerSet { get; init; }
}

/// <summary>耦合距离带原语类型。</summary>
public enum CoupledBandKind : byte
{
    /// <summary>双边距离带。</summary>
    PairDistanceBand = 0,
    /// <summary>极值引导。</summary>
    ExtremumBait = 1,
    /// <summary>友方水晶/冰柱 Minkowski 禁区保护带。</summary>
    AllyCrystalMinkowski = 2
}

/// <summary>双边距离带 / 极值引导 / 友方水晶禁区规约（纯值类型）。</summary>
public readonly struct CoupledBandSpec
{
    /// <summary>规则稳定 ID。</summary>
    public uint RuleId { get; init; }

    /// <summary>耦合距离带类型。</summary>
    public CoupledBandKind Kind { get; init; }

    /// <summary>关联伙伴或锚点实体 ID。</summary>
    public ulong PartnerEntityId { get; init; }

    /// <summary>固定锚点 XZ 坐标。</summary>
    public Vector2 AnchorXZ { get; init; }

    /// <summary>最小允许距离（yalms）。</summary>
    public float MinDistanceYalms { get; init; }

    /// <summary>最大允许距离（yalms，0 表示无上限）。</summary>
    public float MaxDistanceYalms { get; init; }

    /// <summary>额外排斥/膨胀半径（yalms）。</summary>
    public float ExclusionRadiusYalms { get; init; }

    /// <summary>生效起始时刻（秒）。</summary>
    public float StartSec { get; init; }

    /// <summary>生效结束时刻（秒）。</summary>
    public float EndSec { get; init; }

    /// <summary>权重。</summary>
    public float Weight { get; init; }

    /// <summary>关联的技能 ActionId（0 表示未绑定，供回放与受击归因使用）。</summary>
    public uint ActionId { get; init; }

    /// <summary>是否为持续生效型约束（如持续跳伤锁链）：true 时危险从当前时刻立即生效，不延迟至结算前 0.35s 快照窗。</summary>
    public bool IsContinuous { get; init; }
}

/// <summary>时间回返（Return）锚点与定身前锁向规约（纯值类型）。</summary>
public readonly struct TemporalAnchorSpec
{
    /// <summary>规则稳定 ID。</summary>
    public uint RuleId { get; init; }

    /// <summary>回返放置/生效的 XZ 锚点。</summary>
    public Vector2 AnchorXZ { get; init; }

    /// <summary>定身前需要锁定的目标朝向弧度。</summary>
    public float LockFacingRad { get; init; }

    /// <summary>是否启用朝向锁定。</summary>
    public bool HasFacingLock { get; init; }

    /// <summary>回返生效时刻（秒）。</summary>
    public float ReturnAtSec { get; init; }

    /// <summary>定身前锁向截止时刻（秒）。</summary>
    public float FreezeBeforeSec { get; init; }

    /// <summary>锚点容差半径（yalms）。</summary>
    public float AnchorRadiusYalms { get; init; }
}

/// <summary>分身/场外幻影投影危险规约（纯值类型）。</summary>
public readonly struct CloneProjectionSpec
{
    /// <summary>分身实体 ID。</summary>
    public ulong CloneEntityId { get; init; }

    /// <summary>本体/关联源实体 ID。</summary>
    public ulong SourceEntityId { get; init; }

    /// <summary>投影原点（X, Z）。</summary>
    public Vector2 OriginXZ { get; init; }

    /// <summary>投影朝向弧度。</summary>
    public float FacingRad { get; init; }

    /// <summary>投影攻击形状。</summary>
    public HazardShape Shape { get; init; }

    /// <summary>主尺寸参数。</summary>
    public float Param1 { get; init; }

    /// <summary>次尺寸参数。</summary>
    public float Param2 { get; init; }

    /// <summary>第三尺寸参数。</summary>
    public float Param3 { get; init; }

    /// <summary>结算时刻（秒）。</summary>
    public float ResolveAtSec { get; init; }
}

/// <summary>Debuff 波次规约（多波倒计时分散/分摊/净化）。</summary>
public readonly struct DebuffWaveSpec
{
    /// <summary>波次稳定 ID。</summary>
    public uint WaveId { get; init; }

    /// <summary>关联状态 StatusId。</summary>
    public uint StatusId { get; init; }

    /// <summary>受影响小队成员位掩码。</summary>
    public PartyBitMask AffectedPartyMask { get; init; }

    /// <summary>波次建议聚集/避让参考点（X, Z）。</summary>
    public Vector2 TargetXZ { get; init; }

    /// <summary>波次影响半径（yalms）。</summary>
    public float RadiusYalms { get; init; }

    /// <summary>波次结算时刻（秒）。</summary>
    public float ResolveAtSec { get; init; }

    /// <summary>是否要求分散。</summary>
    public bool RequiresSpread { get; init; }

    /// <summary>是否要求分摊。</summary>
    public bool RequiresStack { get; init; }

    /// <summary>是否需要康复净化。</summary>
    public bool CleanseRequired { get; init; }

    /// <summary>为 true 时仅记录波次元数据与净化掩码，不自动发射分散危险圈或中心分摊目标。</summary>
    public bool IsMetadataOnly { get; init; }
}

/// <summary>穿尾行进波（地火 / 追踪连爆）规约（纯值类型）。</summary>
public readonly struct TrailingWaveSpec
{
    /// <summary>波次稳定 ID。</summary>
    public uint WaveId { get; init; }

    /// <summary>关联的技能 ActionId（0 表示未绑定，供回放归因与诊断使用）。</summary>
    public uint ActionId { get; init; }

    /// <summary>当前波头原点（X, Z）。</summary>
    public Vector2 OriginXZ { get; init; }

    /// <summary>行进单位方向向量（X, Z）。</summary>
    public Vector2 DirectionXZ { get; init; }

    /// <summary>单次爆炸半径（yalms）。</summary>
    public float RadiusYalms { get; init; }

    /// <summary>相邻两步前进距离（yalms）。</summary>
    public float StepDistanceYalms { get; init; }

    /// <summary>相邻两步间隔（秒）。</summary>
    public float IntervalSec { get; init; }

    /// <summary>下一跳命中时刻（秒）。</summary>
    public float FirstHitAtSec { get; init; }

    /// <summary>剩余爆炸步数。</summary>
    public int RemainingSteps { get; init; }

    /// <summary>最近一次 ActionEffect 确认时刻（秒，&lt;= 0 表示预测）。</summary>
    public float ActionEffectConfirmedAtSec { get; init; }
}
