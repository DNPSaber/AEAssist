using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>副本阶段编排（Choreography）参考坐标系类型。</summary>
public enum ChoreographyReferenceFrame : byte
{
    /// <summary>场地绝对世界坐标（直接使用 <c>(X, Z)</c>）。</summary>
    ArenaWorld = 0,
    /// <summary>场地中心相对坐标（以场地几何中心为原点，正北 <c>(0, -1)</c> 为基准）。</summary>
    ArenaCenter = 1,
    /// <summary>标点预设相对坐标（以匹配 <c>strategyId</c> 的标点为原点，正北 <c>(0, -1)</c> 为基准）。</summary>
    Waymark = 2,
    /// <summary>目标真北相对坐标（以战斗目标为原点，正北 <c>(0, -1)</c> 为基准，支持目标圈偏移）。</summary>
    TargetTrueNorth = 3,
    /// <summary>目标朝向相对坐标（以战斗目标为原点，目标前向为基准，支持目标圈偏移）。</summary>
    TargetRelative = 4
}

/// <summary>副本阶段编排提示类型。</summary>
public enum ChoreographyCueKind : byte
{
    /// <summary>固定职能锚点（软漂移预站位 → 动态不可逆点硬承诺）。</summary>
    FixedRoleAnchor = 0,
    /// <summary>多分支极小极大预站位（存在 2..8 个等权或候选安全区）。</summary>
    BranchMinimax = 1
}

/// <summary>编排锚点声明式 DTO（与攻略 JSON 对齐）。</summary>
public sealed class ChoreographyAnchorDto
{
    /// <summary>参考坐标系名称（<c>ArenaWorld</c>/<c>ArenaCenter</c>/<c>Waymark</c>/<c>TargetTrueNorth</c>/<c>TargetRelative</c>）。</summary>
    [JsonPropertyName("frame")]
    public string Frame { get; set; } = "ArenaCenter";

    /// <summary>东向/世界 X 偏移（yalms）。</summary>
    [JsonPropertyName("x")]
    public float X { get; set; }

    /// <summary>南向/世界 Z 偏移（yalms）。</summary>
    [JsonPropertyName("z")]
    public float Z { get; set; }

    /// <summary>关联标点名称（仅 <c>Waymark</c> 坐标系使用，如 <c>A</c>..<c>D</c> 或 <c>1</c>..<c>4</c>）。</summary>
    [JsonPropertyName("waymark")]
    public string? Waymark { get; set; }

    /// <summary>极坐标半径（yalms）。</summary>
    [JsonPropertyName("radiusYalms")]
    public float RadiusYalms { get; set; }

    /// <summary>目标圈外扩偏移（yalms；仅目标相对坐标系有效，优先于 <see cref="RadiusYalms"/>）。</summary>
    [JsonPropertyName("hitboxOffsetYalms")]
    public float? HitboxOffsetYalms { get; set; }

    /// <summary>相对基准北向的顺时针角度（度）。</summary>
    [JsonPropertyName("clockwiseDeg")]
    public float ClockwiseDeg { get; set; }

    /// <summary>到达容差半径（yalms，默认 1.2y）。</summary>
    [JsonPropertyName("toleranceYalms")]
    public float ToleranceYalms { get; set; } = 1.2f;
}

/// <summary>单个职能组编排站位分配 DTO。</summary>
public sealed class ChoreographyRoleAssignmentDto
{
    /// <summary>适用的职能标签列表（支持 <c>MT</c>..<c>D4</c>、<c>Tanks</c>、<c>Healers</c>、<c>Melee</c>、<c>Ranged</c>、<c>Group1</c>、<c>Group2</c>、<c>All</c>）。</summary>
    [JsonPropertyName("roles")]
    public List<string> Roles { get; set; } = [];

    /// <summary>固定职能锚点规约（<see cref="ChoreographyCueKind.FixedRoleAnchor"/> 使用）。</summary>
    [JsonPropertyName("anchor")]
    public ChoreographyAnchorDto? Anchor { get; set; }

    /// <summary>分支候选锚点列表（<see cref="ChoreographyCueKind.BranchMinimax"/> 使用，须 2..8 项）。</summary>
    [JsonPropertyName("branches")]
    public List<ChoreographyAnchorDto>? Branches { get; set; }
}

/// <summary>攻略阶段编排提示条目 DTO（与时间轴阶段和运行时传感器无缝衔接）。</summary>
public sealed class StrategyChoreographyCueDto
{
    /// <summary>提示唯一标识。</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>绑定的时间轴阶段 ID（可选；为空时按战斗根时长匹配）。</summary>
    [JsonPropertyName("phaseId")]
    public string? PhaseId { get; set; }

    /// <summary>机制结算相对于阶段起始（或战斗起始）的偏移毫秒。</summary>
    [JsonPropertyName("resolveOffsetMs")]
    public long ResolveOffsetMs { get; set; }

    /// <summary>提前进入软预站位漂移窗口的毫秒数（默认 6000，钳制 500..30000）。</summary>
    [JsonPropertyName("preMoveLeadMs")]
    public int PreMoveLeadMs { get; set; } = 6000;

    /// <summary>硬承诺提前窗口毫秒数（默认 1800，钳制 0..preMoveLeadMs）。</summary>
    [JsonPropertyName("hardCommitLeadMs")]
    public int HardCommitLeadMs { get; set; } = 1800;

    /// <summary>结算后保持站位的毫秒数（默认 250，钳制 0..3000）。</summary>
    [JsonPropertyName("holdAfterResolveMs")]
    public int HoldAfterResolveMs { get; set; } = 250;

    /// <summary>编排类型（<c>FixedRoleAnchor</c> 或 <c>BranchMinimax</c>）。</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "FixedRoleAnchor";

    /// <summary>软预站位窗口起始斜率权重。</summary>
    [JsonPropertyName("softStartWeight")]
    public float SoftStartWeight { get; set; } = 0.45f;

    /// <summary>软预站位窗口接近硬承诺时的峰值斜率权重。</summary>
    [JsonPropertyName("softPeakWeight")]
    public float SoftPeakWeight { get; set; } = 3.2f;

    /// <summary>检测到运行时动态槽位/目标时是否主动礼让交权。</summary>
    [JsonPropertyName("yieldOnDynamicSlot")]
    public bool YieldOnDynamicSlot { get; set; } = true;

    /// <summary>触发运行时主动交权的危险动作 ID 列表。</summary>
    [JsonPropertyName("handoffActionIds")]
    public List<uint>? HandoffActionIds { get; set; }

    /// <summary>职能分配条目列表。</summary>
    [JsonPropertyName("assignments")]
    public List<ChoreographyRoleAssignmentDto> Assignments { get; set; } = [];
}

/// <summary>预烘焙锚点值类型（零堆分配，已预解标点坐标与弧度角）。</summary>
public readonly struct BakedAnchorSpec
{
    /// <summary>参考坐标系。</summary>
    public ChoreographyReferenceFrame Frame { get; init; }
    /// <summary>东向/世界 X 偏移或标点预解 X。</summary>
    public float X { get; init; }
    /// <summary>南向/世界 Z 偏移或标点预解 Z。</summary>
    public float Z { get; init; }
    /// <summary>预解的标点世界 X 坐标（仅 <see cref="ChoreographyReferenceFrame.Waymark"/> 有效）。</summary>
    public float WaymarkWorldX { get; init; }
    /// <summary>预解的标点世界 Z 坐标（仅 <see cref="ChoreographyReferenceFrame.Waymark"/> 有效）。</summary>
    public float WaymarkWorldZ { get; init; }
    /// <summary>标点是否成功解析。</summary>
    public bool HasResolvedWaymark { get; init; }
    /// <summary>极坐标半径（yalms）。</summary>
    public float RadiusYalms { get; init; }
    /// <summary>是否启用了目标圈外扩偏移。</summary>
    public bool HasHitboxOffset { get; init; }
    /// <summary>目标圈外扩偏移（yalms）。</summary>
    public float HitboxOffsetYalms { get; init; }
    /// <summary>顺时针弧度角。</summary>
    public float ClockwiseRad { get; init; }
    /// <summary>到达容差半径（yalms，已钳制 &gt;= 0.25f）。</summary>
    public float ToleranceYalms { get; init; }
}

/// <summary>定长 8 锚点内联缓冲（零堆分配）。</summary>
[InlineArray(8)]
public struct BakedAnchorBuffer8
{
    private BakedAnchorSpec _element0;
}

/// <summary>预烘焙职能分配条目（纯值类型）。</summary>
public readonly struct BakedChoreographyAssignment
{
    /// <summary>适用的职能位掩码。</summary>
    public PartyPositionMask RoleMask { get; init; }
    /// <summary>固定锚点或分支候选数量（固定锚点为 1，分支为 2..8）。</summary>
    public byte AnchorCount { get; init; }
    /// <summary>内联锚点缓冲。</summary>
    public BakedAnchorBuffer8 Anchors { get; init; }
}

/// <summary>定长 8 项交权动作 ID 内联缓冲（零堆分配）。</summary>
[InlineArray(8)]
public struct HandoffActionIdBuffer8
{
    private uint _element0;
}

/// <summary>定长 8 项职能分配内联缓冲（零堆分配）。</summary>
[InlineArray(8)]
public struct BakedChoreographyAssignmentBuffer8
{
    private BakedChoreographyAssignment _element0;
}

/// <summary>预烘焙阶段编排提示条目（纯值类型，热路径零堆分配）。</summary>
public readonly struct BakedChoreographyCue
{
    /// <summary>提示唯一标识字符串引用（仅用于诊断显示，匹配使用哈希）。</summary>
    public string Id { get; init; }
    /// <summary>提示 ID 的 FNV-1a 64 位确定性哈希。</summary>
    public ulong IdHash { get; init; }
    /// <summary>绑定阶段 ID 的 FNV-1a 64 位确定性哈希（0 表示不限阶段，按战斗根时长匹配）。</summary>
    public ulong PhaseIdHash { get; init; }
    /// <summary>结算偏移（秒）。</summary>
    public float ResolveOffsetSec { get; init; }
    /// <summary>软预站位提前窗口（秒）。</summary>
    public float PreMoveLeadSec { get; init; }
    /// <summary>硬承诺提前窗口（秒）。</summary>
    public float HardCommitLeadSec { get; init; }
    /// <summary>结算后保持窗口（秒）。</summary>
    public float HoldAfterResolveSec { get; init; }
    /// <summary>编排类型。</summary>
    public ChoreographyCueKind Kind { get; init; }
    /// <summary>软漂移起始斜率权重。</summary>
    public float SoftStartWeight { get; init; }
    /// <summary>软漂移峰值斜率权重。</summary>
    public float SoftPeakWeight { get; init; }
    /// <summary>遇到动态槽位或目标时是否交权。</summary>
    public bool YieldOnDynamicSlot { get; init; }
    /// <summary>交权动作 ID 数量（0..8）。</summary>
    public byte HandoffActionIdCount { get; init; }
    /// <summary>交权动作 ID 内联缓冲。</summary>
    public HandoffActionIdBuffer8 HandoffActionIds { get; init; }
    /// <summary>职能分配数量（0..8）。</summary>
    public byte AssignmentCount { get; init; }
    /// <summary>职能分配内联缓冲。</summary>
    public BakedChoreographyAssignmentBuffer8 Assignments { get; init; }

    /// <summary>查找匹配指定职能位的分配条目（零堆分配）。</summary>
    public bool TryFindAssignment(PartyPosition position, out BakedChoreographyAssignment assignment)
    {
        for (var i = 0; i < AssignmentCount; i++)
        {
            if (Assignments[i].RoleMask.Matches(position) && Assignments[i].AnchorCount > 0)
            {
                assignment = Assignments[i];
                return true;
            }
        }
        assignment = default;
        return false;
    }

    /// <summary>判断指定动作 ID 是否属于本提示的运行时交权集合（零堆分配）。</summary>
    public bool ContainsHandoffActionId(uint actionId)
    {
        if (actionId == 0u)
            return false;
        for (var i = 0; i < HandoffActionIdCount; i++)
        {
            if (HandoffActionIds[i] == actionId)
                return true;
        }
        return false;
    }
}

/// <summary>阶段编排枚举与标签的大小写无关解析辅助器。</summary>
public static class ChoreographyParsing
{
    /// <summary>标准 1 组职能掩码（MT + H1 + D1 + D3）。</summary>
    public const PartyPositionMask Group1Mask =
        PartyPositionMask.MT | PartyPositionMask.H1 | PartyPositionMask.D1 | PartyPositionMask.D3;

    /// <summary>标准 2 组职能掩码（ST + H2 + D2 + D4）。</summary>
    public const PartyPositionMask Group2Mask =
        PartyPositionMask.ST | PartyPositionMask.H2 | PartyPositionMask.D2 | PartyPositionMask.D4;

    /// <summary>解析参考坐标系字符串。</summary>
    public static bool TryParseFrame(string? text, out ChoreographyReferenceFrame frame)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            frame = ChoreographyReferenceFrame.ArenaCenter;
            return false;
        }

        switch (text.Trim().ToLowerInvariant())
        {
            case "arenaworld":
                frame = ChoreographyReferenceFrame.ArenaWorld;
                return true;
            case "arenacenter":
                frame = ChoreographyReferenceFrame.ArenaCenter;
                return true;
            case "waymark":
                frame = ChoreographyReferenceFrame.Waymark;
                return true;
            case "targettruenorth":
                frame = ChoreographyReferenceFrame.TargetTrueNorth;
                return true;
            case "targetrelative":
                frame = ChoreographyReferenceFrame.TargetRelative;
                return true;
            default:
                frame = ChoreographyReferenceFrame.ArenaCenter;
                return false;
        }
    }

    /// <summary>解析编排类型字符串。</summary>
    public static bool TryParseCueKind(string? text, out ChoreographyCueKind kind)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            kind = ChoreographyCueKind.FixedRoleAnchor;
            return false;
        }

        switch (text.Trim().ToLowerInvariant())
        {
            case "fixedroleanchor":
                kind = ChoreographyCueKind.FixedRoleAnchor;
                return true;
            case "branchminimax":
                kind = ChoreographyCueKind.BranchMinimax;
                return true;
            default:
                kind = ChoreographyCueKind.FixedRoleAnchor;
                return false;
        }
    }

    /// <summary>解析单个职能标签字符串为 <see cref="PartyPositionMask"/>。</summary>
    public static bool TryParseRoleToken(string? token, out PartyPositionMask mask)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            mask = PartyPositionMask.None;
            return false;
        }

        switch (token.Trim().ToLowerInvariant())
        {
            case "mt": mask = PartyPositionMask.MT; return true;
            case "st": mask = PartyPositionMask.ST; return true;
            case "h1": mask = PartyPositionMask.H1; return true;
            case "h2": mask = PartyPositionMask.H2; return true;
            case "d1": mask = PartyPositionMask.D1; return true;
            case "d2": mask = PartyPositionMask.D2; return true;
            case "d3": mask = PartyPositionMask.D3; return true;
            case "d4": mask = PartyPositionMask.D4; return true;
            case "tanks": mask = PartyPositionMask.Tanks; return true;
            case "healers": mask = PartyPositionMask.Healers; return true;
            case "melee":
            case "melees": mask = PartyPositionMask.Melees; return true;
            case "ranged": mask = PartyPositionMask.Ranged; return true;
            case "dps": mask = PartyPositionMask.Dps; return true;
            case "group1": mask = Group1Mask; return true;
            case "group2": mask = Group2Mask; return true;
            case "all": mask = PartyPositionMask.All; return true;
            default: mask = PartyPositionMask.None; return false;
        }
    }

    /// <summary>将职能标签列表解析为合并后的位掩码。</summary>
    public static PartyPositionMask ParseRoleMask(IReadOnlyList<string>? roles)
    {
        if (roles is null || roles.Count == 0)
            return PartyPositionMask.None;

        var mask = PartyPositionMask.None;
        for (var i = 0; i < roles.Count; i++)
        {
            if (TryParseRoleToken(roles[i], out var part))
                mask |= part;
        }
        return mask;
    }

    /// <summary>根据攻略 ID（回退首个预设）查找匹配的标点预设。</summary>
    public static DutyWaymarkPreset? ResolveWaymarkPreset(DutyWaymarksDocument? waymarks, string? strategyId)
    {
        if (waymarks?.Presets is not { Count: > 0 })
            return null;

        if (!string.IsNullOrWhiteSpace(strategyId))
        {
            var trimmed = strategyId.Trim();
            for (var i = 0; i < waymarks.Presets.Count; i++)
            {
                var preset = waymarks.Presets[i];
                if (string.Equals(preset.StrategyId?.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
                    return preset;
            }
        }
        return waymarks.Presets[0];
    }

    /// <summary>将声明式锚点 DTO 烘焙为零分配值类型。</summary>
    public static BakedAnchorSpec BakeAnchor(ChoreographyAnchorDto dto, DutyWaymarkPreset? waymarkPreset)
    {
        TryParseFrame(dto.Frame, out var frame);
        float wmX = 0f;
        float wmZ = 0f;
        var hasWm = false;
        if (frame == ChoreographyReferenceFrame.Waymark
            && waymarkPreset?.Marks is not null
            && !string.IsNullOrWhiteSpace(dto.Waymark)
            && waymarkPreset.Marks.TryGetValue(dto.Waymark.Trim(), out var pt))
        {
            wmX = pt.X;
            wmZ = pt.Z;
            hasWm = true;
        }

        var tol = float.IsFinite(dto.ToleranceYalms) ? MathF.Max(0.25f, dto.ToleranceYalms) : 1.2f;
        var cwRad = float.IsFinite(dto.ClockwiseDeg) ? dto.ClockwiseDeg * (MathF.PI / 180f) : 0f;
        var hasHitbox = dto.HitboxOffsetYalms.HasValue && float.IsFinite(dto.HitboxOffsetYalms.Value);

        return new BakedAnchorSpec
        {
            Frame = frame,
            X = float.IsFinite(dto.X) ? dto.X : 0f,
            Z = float.IsFinite(dto.Z) ? dto.Z : 0f,
            WaymarkWorldX = wmX,
            WaymarkWorldZ = wmZ,
            HasResolvedWaymark = hasWm,
            RadiusYalms = float.IsFinite(dto.RadiusYalms) ? dto.RadiusYalms : 0f,
            HasHitboxOffset = hasHitbox,
            HitboxOffsetYalms = hasHitbox ? dto.HitboxOffsetYalms!.Value : 0f,
            ClockwiseRad = cwRad,
            ToleranceYalms = tol
        };
    }

    /// <summary>将声明式编排提示列表烘焙为预计算不可变数组。</summary>
    public static BakedChoreographyCue[] BakeCues(IReadOnlyList<StrategyChoreographyCueDto>? cues, DutyWaymarkPreset? waymarkPreset)
    {
        if (cues is null || cues.Count == 0)
            return [];

        var list = new List<BakedChoreographyCue>(cues.Count);
        for (var i = 0; i < cues.Count; i++)
        {
            var dto = cues[i];
            if (dto is null || string.IsNullOrWhiteSpace(dto.Id))
                continue;

            var preMs = Math.Clamp(dto.PreMoveLeadMs, 500, 30000);
            var hardMs = Math.Clamp(dto.HardCommitLeadMs, 0, preMs);
            var holdMs = Math.Clamp(dto.HoldAfterResolveMs, 0, 3000);
            TryParseCueKind(dto.Kind, out var kind);

            var handoffIds = default(HandoffActionIdBuffer8);
            byte handoffCount = 0;
            if (dto.HandoffActionIds is not null)
            {
                for (var h = 0; h < dto.HandoffActionIds.Count && handoffCount < 8; h++)
                {
                    if (dto.HandoffActionIds[h] != 0u)
                        handoffIds[handoffCount++] = dto.HandoffActionIds[h];
                }
            }

            var assigns = default(BakedChoreographyAssignmentBuffer8);
            byte assignCount = 0;
            if (dto.Assignments is not null)
            {
                for (var a = 0; a < dto.Assignments.Count && assignCount < 8; a++)
                {
                    var adto = dto.Assignments[a];
                    if (adto is null)
                        continue;

                    var mask = ParseRoleMask(adto.Roles);
                    if (mask == PartyPositionMask.None)
                        continue;

                    var anchors = default(BakedAnchorBuffer8);
                    byte anchorCount = 0;
                    if (kind == ChoreographyCueKind.BranchMinimax)
                    {
                        if (adto.Branches is not null)
                        {
                            for (var b = 0; b < adto.Branches.Count && anchorCount < 8; b++)
                            {
                                if (adto.Branches[b] is not null)
                                    anchors[anchorCount++] = BakeAnchor(adto.Branches[b], waymarkPreset);
                            }
                        }
                    }
                    else if (adto.Anchor is not null)
                    {
                        anchors[anchorCount++] = BakeAnchor(adto.Anchor, waymarkPreset);
                    }

                    if (anchorCount == 0)
                        continue;

                    assigns[assignCount++] = new BakedChoreographyAssignment
                    {
                        RoleMask = mask,
                        AnchorCount = anchorCount,
                        Anchors = anchors
                    };
                }
            }

            if (assignCount == 0)
                continue;

            var startW = float.IsFinite(dto.SoftStartWeight) ? MathF.Max(0.01f, dto.SoftStartWeight) : 0.45f;
            var peakW = float.IsFinite(dto.SoftPeakWeight) ? MathF.Max(startW, dto.SoftPeakWeight) : 3.2f;
            var idTrim = dto.Id.Trim();
            var phaseHash = string.IsNullOrWhiteSpace(dto.PhaseId) ? 0UL : MechanicsMath.Fnv1a64(dto.PhaseId.Trim());

            list.Add(new BakedChoreographyCue
            {
                Id = idTrim,
                IdHash = MechanicsMath.Fnv1a64(idTrim),
                PhaseIdHash = phaseHash,
                ResolveOffsetSec = dto.ResolveOffsetMs * 0.001f,
                PreMoveLeadSec = preMs * 0.001f,
                HardCommitLeadSec = hardMs * 0.001f,
                HoldAfterResolveSec = holdMs * 0.001f,
                Kind = kind,
                SoftStartWeight = startW,
                SoftPeakWeight = peakW,
                YieldOnDynamicSlot = dto.YieldOnDynamicSlot,
                HandoffActionIdCount = handoffCount,
                HandoffActionIds = handoffIds,
                AssignmentCount = assignCount,
                Assignments = assigns
            });
        }

        return list.Count == 0 ? [] : list.ToArray();
    }
}
