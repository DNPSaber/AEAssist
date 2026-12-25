using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs;

/// <summary>不透明空间价值区与驻留锚点语义标签常量（供求解器与执行层解耦引用）。</summary>
public static class JobZoneTags
{
    /// <summary>未指定标签。</summary>
    public const uint None = 0u;
    /// <summary>自身施法/驻留增益锚点（例如黑魔纹）。</summary>
    public const uint SelfCastSpeedAura = 1u;
    /// <summary>友方持续治疗/减伤地面罩子（例如庇护所、野战治疗阵）。</summary>
    public const uint FriendlyMitigationBubble = 2u;
    /// <summary>近战身位扇区。</summary>
    public const uint MeleePositional = 3u;
    /// <summary>阶段编排软预站位引力区。</summary>
    public const uint ChoreographySoftDrift = 4u;
    /// <summary>时间轴法系预站位引导区。</summary>
    public const uint TimelinePrePosition = 5u;
    /// <summary>自身回归传送门锚点（例如地狱之门）。</summary>
    public const uint SelfReturnPortal = 6u;
}

/// <summary>驻留锚点归属过滤策略。</summary>
public enum StationAnchorOwnerFilter : byte
{
    /// <summary>任意友方释放的地面物件均可匹配。</summary>
    AnyFriendly = 0,
    /// <summary>仅本地玩家本人释放的地面物件可匹配。</summary>
    SelfOnly = 1
}

/// <summary>单个职业空间驻留锚点的静态事实规约（纯值类型，零堆分配）。</summary>
public readonly struct StationAnchorSpec
{
    /// <summary>关联的不透明空间标签。</summary>
    public uint ZoneTagId { get; init; }
    /// <summary>关联职业（<see cref="JobId.None"/> 表示全职业可见）。</summary>
    public JobId OwnerJob { get; init; }
    /// <summary>要求自身持有的状态 ID（0 表示不要求状态）。</summary>
    public uint RequiredStatusId { get; init; }
    /// <summary>场上地面物件实体 DataId。</summary>
    public uint EntityDataId { get; init; }
    /// <summary>归属过滤策略。</summary>
    public StationAnchorOwnerFilter OwnerFilter { get; init; }
    /// <summary>有效求解半径（yalms，略小于判定边界）。</summary>
    public float EffectiveRadiusYalms { get; init; }
    /// <summary>判定硬边界半径（yalms）。</summary>
    public float HardRadiusYalms { get; init; }
    /// <summary>离开锚点的阶跃惩罚代价（yalms 等效）。</summary>
    public float LeaveCliffPenalty { get; init; }
    /// <summary>锚点内边界软余量缩放系数。</summary>
    public float EdgeSoftWeightScale { get; init; }
    /// <summary>锚点中心安全前瞻窗（秒）。</summary>
    public float SafeHorizonSec { get; init; }
    /// <summary>L0 边界环采样点数（0 表示不采样圆环）。</summary>
    public byte BoundarySampleCount { get; init; }
    /// <summary>是否为高优先级自身驻留锚点（否则为低优先级友方增益区）。</summary>
    public bool IsSelfAnchor { get; init; }
    /// <summary>驻留期间是否抑制额外安全余量。</summary>
    public bool SuppressExtraClearance { get; init; }
    /// <summary>是否跟踪离区持续时间（供回锚或重开决策防抖）。</summary>
    public bool TrackDisplacementTimer { get; init; }
}

/// <summary>
/// 全职业空间驻留锚点与位移前提状态静态事实表（唯一真源，对外仅暴露 <see cref="ReadOnlySpan{T}"/> 满足 AEAS0011）。
/// </summary>
public static class JobStationCatalog
{
    /// <summary>黑魔纹实体 DataId。</summary>
    public const uint LeyLinesAnchorDataId = 0x179u;
    /// <summary>黑魔纹状态 ID。</summary>
    public const uint LeyLinesStatusId = 737u;
    /// <summary>白魔庇护所实体 DataId。</summary>
    public const uint AsylumBubbleDataId = 0x17Au;
    /// <summary>学者野战治疗阵实体 DataId。</summary>
    public const uint SacredSoilBubbleDataId = 0x17Bu;
    /// <summary>钐镰客地狱之门实体 DataId。</summary>
    public const uint HellsGateAnchorDataId = 0x4C3u;
    /// <summary>钐镰客回归预备（门槛）状态 ID。</summary>
    public const uint ThresholdStatusId = 2595u;
    /// <summary>忍者月影雷兽预备状态 ID。</summary>
    public const uint RaijuReadyStatusId = 2690u;
    /// <summary>召唤师火神宠爱状态 ID。</summary>
    public const uint IfritsFavorStatusId = 2724u;

    private static readonly StationAnchorSpec[] AnchorBacking =
    [
        new()
        {
            ZoneTagId = JobZoneTags.SelfCastSpeedAura,
            OwnerJob = JobId.BlackMage,
            RequiredStatusId = LeyLinesStatusId,
            EntityDataId = LeyLinesAnchorDataId,
            OwnerFilter = StationAnchorOwnerFilter.SelfOnly,
            EffectiveRadiusYalms = 2.85f,
            HardRadiusYalms = 3.0f,
            LeaveCliffPenalty = 50.0f,
            EdgeSoftWeightScale = 0.15f,
            SafeHorizonSec = 10.0f,
            BoundarySampleCount = 12,
            IsSelfAnchor = true,
            SuppressExtraClearance = true,
            TrackDisplacementTimer = true
        },
        new()
        {
            ZoneTagId = JobZoneTags.FriendlyMitigationBubble,
            OwnerJob = JobId.WhiteMage,
            RequiredStatusId = 0u,
            EntityDataId = AsylumBubbleDataId,
            OwnerFilter = StationAnchorOwnerFilter.AnyFriendly,
            EffectiveRadiusYalms = 8.0f,
            HardRadiusYalms = 8.0f,
            LeaveCliffPenalty = 4.0f,
            EdgeSoftWeightScale = 1.0f,
            SafeHorizonSec = 0.0f,
            BoundarySampleCount = 0,
            IsSelfAnchor = false,
            SuppressExtraClearance = false,
            TrackDisplacementTimer = false
        },
        new()
        {
            ZoneTagId = JobZoneTags.FriendlyMitigationBubble,
            OwnerJob = JobId.Scholar,
            RequiredStatusId = 0u,
            EntityDataId = SacredSoilBubbleDataId,
            OwnerFilter = StationAnchorOwnerFilter.AnyFriendly,
            EffectiveRadiusYalms = 8.0f,
            HardRadiusYalms = 8.0f,
            LeaveCliffPenalty = 4.0f,
            EdgeSoftWeightScale = 1.0f,
            SafeHorizonSec = 0.0f,
            BoundarySampleCount = 0,
            IsSelfAnchor = false,
            SuppressExtraClearance = false,
            TrackDisplacementTimer = false
        }
    ];

    /// <summary>全部内置空间驻留锚点事实只读视图。</summary>
    public static ReadOnlySpan<StationAnchorSpec> Anchors => AnchorBacking;

    /// <summary>按空间标签查询首条匹配的锚点事实规约。</summary>
    public static bool TryGetByZoneTag(uint zoneTagId, out StationAnchorSpec spec)
    {
        if (zoneTagId != JobZoneTags.None)
        {
            for (var i = 0; i < AnchorBacking.Length; i++)
            {
                if (AnchorBacking[i].ZoneTagId == zoneTagId)
                {
                    spec = AnchorBacking[i];
                    return true;
                }
            }
        }

        spec = default;
        return false;
    }

    /// <summary>按地面物件实体 DataId 查询匹配的锚点事实规约。</summary>
    public static bool TryGetByEntityDataId(uint dataId, out StationAnchorSpec spec)
    {
        if (dataId != 0u)
        {
            for (var i = 0; i < AnchorBacking.Length; i++)
            {
                if (AnchorBacking[i].EntityDataId == dataId)
                {
                    spec = AnchorBacking[i];
                    return true;
                }
            }
        }

        spec = default;
        return false;
    }
}
