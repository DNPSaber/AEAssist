using System.Numerics;
using System.Text.Json.Serialization;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyDataGen.Deathwall;

/// <summary>挖掘候选边界的置信度等级。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DeathwallConfidenceLevel
{
    /// <summary>低置信度（缺少负样本、间隙过大或正样本不足）。</summary>
    Low = 0,

    /// <summary>中置信度（已有负样本但间隙中等）。</summary>
    Medium = 1,

    /// <summary>高置信度（样本充足且上下界收敛）。</summary>
    High = 2,
}

/// <summary>挖掘候选边界的几何形状。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DeathwallGeometryKind
{
    /// <summary>圆形场地。</summary>
    Circle = 0,

    /// <summary>可旋转矩形场地。</summary>
    Rect = 1,

    /// <summary>带内部挖空洞/裂隙的差集场地（外圆或外框减去内部死区）。</summary>
    CustomDiff = 2,
}

/// <summary>负样本触墙证据类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DeathwallNegativeEvidenceKind
{
    /// <summary>环境源即死（无敌方来源 Actor）。</summary>
    EnvironmentalDeath = 0,

    /// <summary>环境源致死伤害。</summary>
    EnvironmentalLethalDamage = 1,

    /// <summary>命中场边持续伤害 / 即死状态白名单。</summary>
    BoundaryDotStatus = 2,

    /// <summary>外缘无归因死亡（近期无敌方直接攻击命中）。</summary>
    UnattributedOuterDeath = 3,
}

/// <summary>MapEffect 触发前后的场地切换类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MapEffectTransitionKind
{
    /// <summary>边界未发生显著变化。</summary>
    NoChange = 0,

    /// <summary>边界向内收缩。</summary>
    Shrink = 1,

    /// <summary>边界向外扩张。</summary>
    Expand = 2,

    /// <summary>恢复到基础场地。</summary>
    Reset = 3,

    /// <summary>几何形状发生改变。</summary>
    ShapeChange = 4,
}

/// <summary>MapEffect 触发标识键。</summary>
public readonly record struct MapEffectKey(byte Index, uint State)
{
    /// <summary>十六进制状态字表示。</summary>
    public string StateHex => $"0x{State:X8}";
}

/// <summary>MapEffect 触发摘要信息。</summary>
public sealed class MapEffectTriggerSummary
{
    /// <summary>机关槽位索引。</summary>
    public byte Index { get; init; }

    /// <summary>机关状态字。</summary>
    public uint State { get; init; }

    /// <summary>机关状态字十六进制字符串。</summary>
    public string StateHex => $"0x{State:X8}";

    /// <summary>首次观测时刻（相对开战毫秒）。</summary>
    public long FirstSeenAtMs { get; init; }

    /// <summary>累计出现次数。</summary>
    public int OccurrenceCount { get; init; }
}

/// <summary>单条被筛选记录的触墙负样本证据。</summary>
public sealed class DeathwallNegativeSample
{
    /// <summary>所属战斗键。</summary>
    public string FightKey { get; init; } = string.Empty;

    /// <summary>事件发生时刻（相对开战毫秒）。</summary>
    public long AtMs { get; init; }

    /// <summary>玩家 ActorId。</summary>
    public long ActorId { get; init; }

    /// <summary>玩家名称。</summary>
    public string ActorName { get; init; } = string.Empty;

    /// <summary>采样 X 坐标。</summary>
    public float X { get; init; }

    /// <summary>采样 Z 坐标。</summary>
    public float Z { get; init; }

    /// <summary>距场地中心径向距离（yalms）。</summary>
    public float RadialDistanceYalms { get; init; }

    /// <summary>局部矩形宽轴绝对投影距离（yalms）。</summary>
    public float LocalAbsU { get; init; }

    /// <summary>局部矩形长轴绝对投影距离（yalms）。</summary>
    public float LocalAbsV { get; init; }

    /// <summary>证据类型。</summary>
    public DeathwallNegativeEvidenceKind EvidenceKind { get; init; }

    /// <summary>关联动作或状态 ID。</summary>
    public uint ActionId { get; init; }

    /// <summary>动作或状态名称。</summary>
    public string? Label { get; init; }

    /// <summary>伤害量（Damage 事件有效）。</summary>
    public long Amount { get; init; }

    /// <summary>多信号综合得分（0..1）。</summary>
    public float SignalScore { get; init; }

    /// <summary>筛选判定说明。</summary>
    public string Reason { get; init; } = string.Empty;
}

/// <summary>挖掘得到的内部挖空洞或裂隙负样本簇描述（对应 <c>ArenaCutout</c>）。</summary>
public sealed class MinedVoidCutout
{
    /// <summary>挖空洞形状（Circle 或 Rect）。</summary>
    public DeathwallGeometryKind Shape { get; init; } = DeathwallGeometryKind.Circle;

    /// <summary>挖空洞中心 X 坐标。</summary>
    public float CenterX { get; init; }

    /// <summary>挖空洞中心 Z 坐标。</summary>
    public float CenterZ { get; init; }

    /// <summary>圆形洞半径或矩形裂隙半宽（yalms）。</summary>
    public float RadiusOrHalfWidthYalms { get; init; }

    /// <summary>矩形裂隙半长（yalms；圆形洞为 0）。</summary>
    public float HalfLengthYalms { get; init; }

    /// <summary>矩形裂隙旋转弧度。</summary>
    public float RotationRad { get; init; }

    /// <summary>归属该内部死区簇的负样本数量。</summary>
    public int NegativeSampleCount { get; init; }

    /// <summary>该内部挖空洞的置信度等级。</summary>
    public DeathwallConfidenceLevel Confidence { get; init; }

    /// <summary>转换为运行时 <see cref="ArenaCutout"/> 结构。</summary>
    public ArenaCutout ToArenaCutout()
    {
        var center = new Vector2(CenterX, CenterZ);
        if (Shape == DeathwallGeometryKind.Rect && HalfLengthYalms > 0f)
            return ArenaCutout.Rect(center, MathF.Max(0.1f, RadiusOrHalfWidthYalms), MathF.Max(0.1f, HalfLengthYalms), RotationRad);
        return ArenaCutout.Circle(center, MathF.Max(0.1f, RadiusOrHalfWidthYalms));
    }
}

/// <summary>夹逼拟合得到的候选场地边界。</summary>
public sealed class MinedBoundsCandidate
{
    /// <summary>几何形状。</summary>
    public DeathwallGeometryKind Shape { get; init; }

    /// <summary>中心 X 坐标。</summary>
    public float CenterX { get; init; }

    /// <summary>中心 Z 坐标。</summary>
    public float CenterZ { get; init; }

    /// <summary>旋转角度（弧度，矩形有效）。</summary>
    public float RotationRad { get; init; }

    /// <summary>圆形正样本安全内界 R_in（yalms）。</summary>
    public float InnerBoundYalms { get; init; }

    /// <summary>圆形负样本触墙外界 R_out（yalms，无负样本时为 null）。</summary>
    public float? OuterBoundYalms { get; init; }

    /// <summary>圆形推荐安全半径（yalms）。</summary>
    public float RecommendedRadiusYalms { get; init; }

    /// <summary>矩形正样本宽轴内界（yalms）。</summary>
    public float? InnerHalfWidthYalms { get; init; }

    /// <summary>矩形正样本长轴内界（yalms）。</summary>
    public float? InnerHalfLengthYalms { get; init; }

    /// <summary>矩形负样本宽轴外界（yalms）。</summary>
    public float? OuterHalfWidthYalms { get; init; }

    /// <summary>矩形负样本长轴外界（yalms）。</summary>
    public float? OuterHalfLengthYalms { get; init; }

    /// <summary>矩形推荐半宽（yalms）。</summary>
    public float? RecommendedHalfWidthYalms { get; init; }

    /// <summary>矩形推荐半长（yalms）。</summary>
    public float? RecommendedHalfLengthYalms { get; init; }

    /// <summary>内外夹逼间隙（yalms，无负样本时为 null）。</summary>
    public float? GapYalms { get; init; }

    /// <summary>置信度等级。</summary>
    public DeathwallConfidenceLevel Confidence { get; init; }

    /// <summary>置信度判定说明。</summary>
    public string ConfidenceReason { get; init; } = string.Empty;

    /// <summary>可选外边界形状（仅 <see cref="Shape"/> 为 <see cref="DeathwallGeometryKind.CustomDiff"/> 时填充）。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DeathwallGeometryKind? OuterShape { get; init; }

    /// <summary>检测到的内部挖空洞/裂隙列表（为空时省略，保持与旧版 JSON 输出向后兼容）。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<MinedVoidCutout>? InteriorCutouts { get; init; }

    /// <summary>转换为运行时 <see cref="ArenaBoundsSpec"/> 规约。</summary>
    public ArenaBoundsSpec ToArenaBoundsSpec()
    {
        var center = new Vector2(CenterX, CenterZ);
        if (InteriorCutouts is { Count: > 0 })
        {
            var isRectOuter = OuterShape == DeathwallGeometryKind.Rect
                || (OuterShape is null && RecommendedHalfWidthYalms.HasValue && RecommendedHalfLengthYalms.HasValue);
            var outerRorHw = MathF.Max(0.1f, isRectOuter
                ? (RecommendedHalfWidthYalms ?? InnerHalfWidthYalms ?? RecommendedRadiusYalms)
                : RecommendedRadiusYalms);
            var outerHl = isRectOuter
                ? MathF.Max(0.1f, RecommendedHalfLengthYalms ?? InnerHalfLengthYalms ?? RecommendedRadiusYalms)
                : 0f;

            if (InteriorCutouts.Count == 1
                && MathF.Abs(RotationRad) < 1e-4f
                && MathF.Abs(InteriorCutouts[0].RotationRad) < 1e-4f)
            {
                var c = InteriorCutouts[0];
                return ArenaBoundsSpec.CustomDiff(
                    center,
                    outerRorHw,
                    outerHl,
                    new Vector2(c.CenterX, c.CenterZ),
                    MathF.Max(0.1f, c.RadiusOrHalfWidthYalms),
                    c.Shape == DeathwallGeometryKind.Rect ? MathF.Max(0f, c.HalfLengthYalms) : 0f);
            }

            var cutoutCount = Math.Min(InteriorCutouts.Count, ArenaBoundsSpec.MaxCutouts);
            var cutouts = new ArenaCutout[cutoutCount];
            for (var i = 0; i < cutoutCount; i++)
                cutouts[i] = InteriorCutouts[i].ToArenaCutout();
            return ArenaBoundsSpec.CustomMultiDiff(center, outerRorHw, outerHl, cutouts, RotationRad);
        }

        if (Shape == DeathwallGeometryKind.Rect)
        {
            var hw = RecommendedHalfWidthYalms ?? InnerHalfWidthYalms ?? RecommendedRadiusYalms;
            var hl = RecommendedHalfLengthYalms ?? InnerHalfLengthYalms ?? RecommendedRadiusYalms;
            return ArenaBoundsSpec.Rect(center, MathF.Max(0.1f, hw), MathF.Max(0.1f, hl), RotationRad);
        }

        return ArenaBoundsSpec.Circle(center, MathF.Max(0.1f, RecommendedRadiusYalms));
    }
}

/// <summary>单场战斗内按 MapEffect 切分后的一个分段结果。</summary>
public sealed class MinedArenaSegment
{
    /// <summary>分段编号。</summary>
    public string SegmentId { get; init; } = string.Empty;

    /// <summary>归属的聚类簇 ID。</summary>
    public string ClusterId { get; set; } = string.Empty;

    /// <summary>所属战斗键。</summary>
    public string FightKey { get; init; } = string.Empty;

    /// <summary>分段起始时刻（毫秒）。</summary>
    public long StartMs { get; init; }

    /// <summary>分段结束时刻（毫秒）。</summary>
    public long EndMs { get; init; }

    /// <summary>触发该分段的 MapEffect（首段为 null）。</summary>
    public MapEffectTriggerSummary? TriggerMapEffect { get; init; }

    /// <summary>分段内有效正样本数。</summary>
    public int PositiveSampleCount { get; init; }

    /// <summary>分段内初筛负样本候选总数。</summary>
    public int RawNegativeCandidateCount { get; init; }

    /// <summary>分段内通过多信号过滤的负样本数。</summary>
    public int AcceptedNegativeSampleCount { get; init; }

    /// <summary>分段拟合候选边界。</summary>
    public MinedBoundsCandidate Candidate { get; init; } = new();

    /// <summary>分段采纳的负样本证据列表。</summary>
    public List<DeathwallNegativeSample> NegativeEvidence { get; init; } = [];
}

/// <summary>跨场同构分段联合再夹逼后的场地簇。</summary>
public sealed class MinedArenaCluster
{
    /// <summary>聚类簇唯一标识。</summary>
    public string ClusterId { get; init; } = string.Empty;

    /// <summary>是否为初始基础场地。</summary>
    public bool IsBaseArena { get; init; }

    /// <summary>合并的分段数量。</summary>
    public int SegmentCount { get; init; }

    /// <summary>合并的正样本总量。</summary>
    public int PositiveSampleCount { get; init; }

    /// <summary>合并且去重后的有效负样本总量。</summary>
    public int NegativeSampleCount { get; init; }

    /// <summary>联合再夹逼后的候选边界。</summary>
    public MinedBoundsCandidate Candidate { get; init; } = new();

    /// <summary>联合负样本证据列表。</summary>
    public List<DeathwallNegativeSample> NegativeEvidence { get; init; } = [];
}

/// <summary>提炼得到的 MapEffect 场地切换规则。</summary>
public sealed class MinedMapEffectRule
{
    /// <summary>机关槽位索引。</summary>
    public byte Index { get; init; }

    /// <summary>机关状态字。</summary>
    public uint State { get; init; }

    /// <summary>机关状态字十六进制字符串。</summary>
    public string StateHex => $"0x{State:X8}";

    /// <summary>切换前聚类簇 ID。</summary>
    public string FromClusterId { get; init; } = string.Empty;

    /// <summary>切换后聚类簇 ID。</summary>
    public string ToClusterId { get; init; } = string.Empty;

    /// <summary>判定得到的切换类别。</summary>
    public MapEffectTransitionKind TransitionKind { get; init; }

    /// <summary>观测到的切换次数。</summary>
    public int ObservedTransitions { get; init; }

    /// <summary>目标簇候选边界。</summary>
    public MinedBoundsCandidate CandidateBounds { get; init; } = new();
}

/// <summary>候选边界与生成脚本的不变量校验摘要。</summary>
public sealed class DeathwallInvariantSummary
{
    /// <summary>是否通过所有错误级校验。</summary>
    public bool IsValid { get; set; } = true;

    /// <summary>错误消息列表。</summary>
    public List<string> Errors { get; init; } = [];

    /// <summary>告警消息列表。</summary>
    public List<string> Warnings { get; init; } = [];
}

/// <summary>即死圈离线夹逼挖掘完整报告。</summary>
public sealed class DeathwallMiningReport
{
    /// <summary>报告模式版本。</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>游戏区域 TerritoryId。</summary>
    public uint TerritoryId { get; init; }

    /// <summary>副本键名。</summary>
    public string DutyKey { get; init; } = string.Empty;

    /// <summary>副本名称。</summary>
    public string? DutyName { get; init; }

    /// <summary>参与挖掘的战斗场次数。</summary>
    public int InputFightCount { get; init; }

    /// <summary>参与挖掘的战斗键列表。</summary>
    public List<string> FightKeys { get; init; } = [];

    /// <summary>全局估算场地中心 X 坐标。</summary>
    public float EstimatedCenterX { get; init; }

    /// <summary>全局估算场地中心 Z 坐标。</summary>
    public float EstimatedCenterZ { get; init; }

    /// <summary>基础场地候选。</summary>
    public MinedBoundsCandidate BaseArena { get; init; } = new();

    /// <summary>跨场聚类后的场地簇列表。</summary>
    public List<MinedArenaCluster> Clusters { get; init; } = [];

    /// <summary>各场分段明细。</summary>
    public List<MinedArenaSegment> Segments { get; init; } = [];

    /// <summary>提炼的 MapEffect 切换规则。</summary>
    public List<MinedMapEffectRule> MapEffectRules { get; init; } = [];

    /// <summary>不变量与脚本校验摘要。</summary>
    public DeathwallInvariantSummary InvariantChecks { get; init; } = new();

    /// <summary>挖掘过程告警列表。</summary>
    public List<string> Warnings { get; init; } = [];
}
