using System.Numerics;
using System.Text.Json.Serialization;

namespace AEAssist4.Mechanics;

/// <summary>JSON 二维 XZ 坐标数据传输对象。</summary>
public sealed class Vec2Dto
{
    /// <summary>世界 X 坐标。</summary>
    [JsonPropertyName("x")]
    public float X { get; set; }

    /// <summary>世界 Z 坐标。</summary>
    [JsonPropertyName("z")]
    public float Z { get; set; }

    /// <summary>转为 <see cref="Vector2"/>。</summary>
    public Vector2 ToVector2() => new(X, Z);
}

/// <summary>副本默认场地边界 JSON DTO。</summary>
public sealed class ArenaBoundsDto
{
    /// <summary>形状类型（Unbounded/Circle/Rect/ConvexPolygon/CustomDiff）。</summary>
    [JsonPropertyName("shape")]
    public ArenaShape Shape { get; set; } = ArenaShape.Circle;

    /// <summary>场地中心 X。</summary>
    [JsonPropertyName("centerX")]
    public float CenterX { get; set; } = 100f;

    /// <summary>场地中心 Z。</summary>
    [JsonPropertyName("centerZ")]
    public float CenterZ { get; set; } = 100f;

    /// <summary>圆形半径或矩形半宽。</summary>
    [JsonPropertyName("halfWidthOrRadius")]
    public float HalfWidthOrRadius { get; set; } = 20f;

    /// <summary>矩形半长。</summary>
    [JsonPropertyName("halfLength")]
    public float HalfLength { get; set; }

    /// <summary>旋转弧度。</summary>
    [JsonPropertyName("rotationRad")]
    public float RotationRad { get; set; }

    /// <summary>边缘内缩（yalms）。</summary>
    [JsonPropertyName("edgeInsetYalms")]
    public float EdgeInsetYalms { get; set; } = ArenaBoundsSpec.DefaultEdgeInsetYalms;

    /// <summary>凸多边形顶点（最多 8 个）。</summary>
    [JsonPropertyName("vertices")]
    public List<Vec2Dto>? Vertices { get; set; }

    /// <summary>差集挖空洞中心 X（仅 <see cref="ArenaShape.CustomDiff"/> 可选）。</summary>
    [JsonPropertyName("cutoutCenterX")]
    public float? CutoutCenterX { get; set; }

    /// <summary>差集挖空洞中心 Z（仅 <see cref="ArenaShape.CustomDiff"/> 可选）。</summary>
    [JsonPropertyName("cutoutCenterZ")]
    public float? CutoutCenterZ { get; set; }

    /// <summary>差集挖空洞半径或半宽（仅 <see cref="ArenaShape.CustomDiff"/> 可选）。</summary>
    [JsonPropertyName("cutoutRadiusOrHalfWidth")]
    public float? CutoutRadiusOrHalfWidth { get; set; }

    /// <summary>差集挖空洞半长（0 或 null 表示圆形洞，&gt; 0 表示矩形洞）。</summary>
    [JsonPropertyName("cutoutHalfLength")]
    public float? CutoutHalfLength { get; set; }

    /// <summary>转换为运行时值类型 <see cref="ArenaBoundsSpec"/>。</summary>
    public ArenaBoundsSpec ToSpec()
    {
        var center = new Vector2(CenterX, CenterZ);
        if (Shape == ArenaShape.ConvexPolygon && Vertices is { Count: >= 3 })
        {
            Span<Vector2> pts = stackalloc Vector2[Math.Min(Vertices.Count, 8)];
            for (var i = 0; i < pts.Length; i++)
                pts[i] = Vertices[i].ToVector2();
            return ArenaBoundsSpec.ConvexPolygon(pts, EdgeInsetYalms);
        }

        if (Shape == ArenaShape.CustomDiff)
        {
            if (CutoutRadiusOrHalfWidth is > 0f)
            {
                var cutoutCenter = new Vector2(CutoutCenterX ?? CenterX, CutoutCenterZ ?? CenterZ);
                return ArenaBoundsSpec.CustomDiff(
                    center,
                    HalfWidthOrRadius,
                    HalfLength,
                    cutoutCenter,
                    CutoutRadiusOrHalfWidth.Value,
                    CutoutHalfLength ?? 0f,
                    EdgeInsetYalms);
            }
            return HalfLength > 0f
                ? ArenaBoundsSpec.Rect(center, HalfWidthOrRadius, HalfLength, RotationRad, EdgeInsetYalms)
                : ArenaBoundsSpec.Circle(center, HalfWidthOrRadius, EdgeInsetYalms);
        }

        return Shape switch
        {
            ArenaShape.Circle => ArenaBoundsSpec.Circle(center, HalfWidthOrRadius, EdgeInsetYalms),
            ArenaShape.Rect => ArenaBoundsSpec.Rect(center, HalfWidthOrRadius, HalfLength, RotationRad, EdgeInsetYalms),
            _ => ArenaBoundsSpec.Unbounded()
        };
    }
}

/// <summary>副本类型枚举。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DutyContentType>))]
public enum DutyContentType : byte
{
    /// <summary>未知。</summary>
    Unknown = 0,
    /// <summary>四人迷宫。</summary>
    Dungeon = 1,
    /// <summary>讨伐歼灭战。</summary>
    Trial = 2,
    /// <summary>大型任务/零式。</summary>
    Raid = 3,
    /// <summary>绝境战。</summary>
    Ultimate = 4,
    /// <summary>深层迷宫。</summary>
    DeepDungeon = 5,
    /// <summary>特殊探索/多变。</summary>
    Special = 6
}

/// <summary>副本元数据总表文件（<c>duties.json</c>）。</summary>
public sealed class DutiesMetadataDocument
{
    /// <summary>schema 版本。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = DutyManifest.CurrentSchemaVersion;

    /// <summary>副本元数据条目列表。</summary>
    [JsonPropertyName("duties")]
    public List<DutyMetadataEntry> Duties { get; set; } = [];
}

/// <summary>单个副本的权威元数据条目（<c>duties.json</c>）。</summary>
public sealed class DutyMetadataEntry
{
    /// <summary>统一副本稳定键。</summary>
    [JsonPropertyName("dutyKey")]
    public string DutyKey { get; set; } = string.Empty;

    /// <summary>真实 TerritoryId。</summary>
    [JsonPropertyName("territoryId")]
    public uint TerritoryId { get; set; }

    /// <summary>真实 ContentFinderConditionId。</summary>
    [JsonPropertyName("contentFinderConditionId")]
    public uint ContentFinderConditionId { get; set; }

    /// <summary>副本名称（ASCII 或本地化键）。</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>多语言官方副本名称映射（可选，键为小写语言代码如 <c>zh</c>、<c>en</c>、<c>ja</c>、<c>de</c>、<c>fr</c>）。</summary>
    [JsonPropertyName("localizedNames")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? LocalizedNames { get; set; }

    /// <summary>副本类型。</summary>
    [JsonPropertyName("contentType")]
    public DutyContentType ContentType { get; set; } = DutyContentType.Unknown;

    /// <summary>标准人数（4 / 8 / 24）。</summary>
    [JsonPropertyName("partySize")]
    public int PartySize { get; set; } = 8;

    /// <summary>是否属于高难副本（零式/极神/绝本）。</summary>
    [JsonPropertyName("isHighEnd")]
    public bool IsHighEnd { get; set; }

    /// <summary>默认场地边界。</summary>
    [JsonPropertyName("defaultArena")]
    public ArenaBoundsDto? DefaultArena { get; set; }

    /// <summary>BMR 兼容分类标识（可选，例如 Raid/Trial/Dungeon/Ultimate/DeepDungeon/Hunt）。</summary>
    [JsonPropertyName("bmrCategory")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BmrCategory { get; set; }

    /// <summary>资料片标识（可选，例如 ARR/HW/SB/ShB/EW/DT）。</summary>
    [JsonPropertyName("expansion")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Expansion { get; set; }

    /// <summary>队伍分组类型（可选，例如 Party/Alliance/Solo/FieldOperation）。</summary>
    [JsonPropertyName("groupType")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? GroupType { get; set; }

    /// <summary>模块成熟度标识（可选，例如 Verified/WIP/Experimental）。</summary>
    [JsonPropertyName("maturity")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Maturity { get; set; }

    /// <summary>建议/规划等级（可选，0 表示未指定）。</summary>
    [JsonPropertyName("planLevel")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PlanLevel { get; set; }

    /// <summary>主首领实体 DataId/OID（可选）。</summary>
    [JsonPropertyName("primaryActorOid")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? PrimaryActorOid { get; set; }

    /// <summary>UI 排序权重（可选）。</summary>
    [JsonPropertyName("sortOrder")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SortOrder { get; set; }

    /// <summary>是否已下线的幻巧战（可选）。</summary>
    [JsonPropertyName("isRemovedUnreal")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsRemovedUnreal { get; set; }

    /// <summary>
    /// 按语言代码解析官方本地化副本名（支持大小写无关与区域后缀回退，如 <c>zh-CN</c> 回退到 <c>zh</c>）。
    /// </summary>
    public bool TryGetLocalizedName(string? languageCode, out string localizedName)
    {
        localizedName = string.Empty;
        if (LocalizedNames is null || LocalizedNames.Count == 0 || string.IsNullOrWhiteSpace(languageCode))
            return false;

        var trimmed = languageCode.Trim();
        if (TryLookupIgnoreCase(LocalizedNames, trimmed, out localizedName))
            return true;

        var sepIndex = trimmed.IndexOfAny(['-', '_']);
        if (sepIndex > 0)
        {
            var baseLang = trimmed[..sepIndex];
            if (TryLookupIgnoreCase(LocalizedNames, baseLang, out localizedName))
                return true;
        }

        return false;
    }

    private static bool TryLookupIgnoreCase(Dictionary<string, string> map, string key, out string value)
    {
        if (map.TryGetValue(key, out var exact) && !string.IsNullOrWhiteSpace(exact))
        {
            value = exact;
            return true;
        }

        foreach (var kv in map)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(kv.Value))
            {
                value = kv.Value;
                return true;
            }
        }

        value = string.Empty;
        return false;
    }
}

/// <summary>野外遭遇分类（由 <see cref="OverworldEntry.EntryKey"/> 前缀解析，零分配 O(1) 判定）。</summary>
public enum OverworldCategory : byte
{
    /// <summary>未知分类。</summary>
    Unknown = 0,
    /// <summary>FATE 首领（<c>fate_*</c>）。</summary>
    Fate = 1,
    /// <summary>恶名精英狩猎（<c>hunt_*</c>）。</summary>
    Hunt = 2,
    /// <summary>任务单人战（<c>quest_*</c>）。</summary>
    Quest = 3,
    /// <summary>金碟游乐场 GATE（<c>goldsaucer_*</c>）。</summary>
    GoldSaucer = 4,
    /// <summary>已移除历史条目（<c>removed_*</c>，永不激活）。</summary>
    Removed = 5
}

/// <summary>野外脚本成熟度等级（由 <see cref="OverworldEntry.Maturity"/> 解析，零分配 O(1) 判定）。</summary>
public enum OverworldMaturity : byte
{
    /// <summary>未知或缺失成熟度。</summary>
    Unknown = 0,
    /// <summary>已验证（Verified）。</summary>
    Verified = 1,
    /// <summary>社区贡献（Contributed）。</summary>
    Contributed = 2,
    /// <summary>开发中（WIP）。</summary>
    Wip = 3
}

/// <summary>野外/开放区域 OID 索引条目（<c>global/overworld/overworld.json</c>）。</summary>
public sealed class OverworldEntry
{
    private string _entryKey = string.Empty;
    private string? _maturity;

    /// <summary>稳定野外机制键。</summary>
    [JsonPropertyName("entryKey")]
    public string EntryKey
    {
        get => _entryKey;
        set
        {
            _entryKey = value ?? string.Empty;
            Category = ParseCategory(_entryKey);
        }
    }

    /// <summary>关联敌对目标 DataId/OID。</summary>
    [JsonPropertyName("dataId")]
    public uint DataId { get; set; }

    /// <summary>名称（ASCII 或本地化键）。</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>可选区域 TerritoryId（0 表示跨区域通用）。</summary>
    [JsonPropertyName("territoryId")]
    public uint TerritoryId { get; set; }

    /// <summary>可选资料片标识。</summary>
    [JsonPropertyName("expansion")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Expansion { get; set; }

    /// <summary>可选成熟度标识。</summary>
    [JsonPropertyName("maturity")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Maturity
    {
        get => _maturity;
        set
        {
            _maturity = value;
            MaturityLevel = ParseMaturity(value);
        }
    }

    /// <summary>是否启用自定义 C# 脚本。</summary>
    [JsonPropertyName("hasCustomScript")]
    public bool HasCustomScript { get; set; }

    /// <summary>已解析的野外分类（热路径零分配）。</summary>
    [JsonIgnore]
    public OverworldCategory Category { get; private set; }

    /// <summary>已解析的成熟度枚举（热路径零分配）。</summary>
    [JsonIgnore]
    public OverworldMaturity MaturityLevel { get; private set; }

    /// <summary>从 entryKey 前缀解析野外分类。</summary>
    public static OverworldCategory ParseCategory(string? entryKey)
    {
        if (string.IsNullOrWhiteSpace(entryKey))
            return OverworldCategory.Unknown;
        if (entryKey.StartsWith("fate_", StringComparison.OrdinalIgnoreCase))
            return OverworldCategory.Fate;
        if (entryKey.StartsWith("hunt_", StringComparison.OrdinalIgnoreCase))
            return OverworldCategory.Hunt;
        if (entryKey.StartsWith("quest_", StringComparison.OrdinalIgnoreCase))
            return OverworldCategory.Quest;
        if (entryKey.StartsWith("goldsaucer_", StringComparison.OrdinalIgnoreCase))
            return OverworldCategory.GoldSaucer;
        if (entryKey.StartsWith("removed_", StringComparison.OrdinalIgnoreCase))
            return OverworldCategory.Removed;
        return OverworldCategory.Unknown;
    }

    /// <summary>从 maturity 字符串解析成熟度等级。</summary>
    public static OverworldMaturity ParseMaturity(string? maturity) => maturity switch
    {
        "Verified" => OverworldMaturity.Verified,
        "Contributed" => OverworldMaturity.Contributed,
        "WIP" => OverworldMaturity.Wip,
        _ => OverworldMaturity.Unknown
    };
}

/// <summary>野外/开放区域 OID 索引表文件（<c>global/overworld/overworld.json</c>）。</summary>
public sealed class OverworldRegistryDocument
{
    /// <summary>schema 版本。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = DutyManifest.CurrentSchemaVersion;

    /// <summary>野外条目列表。</summary>
    [JsonPropertyName("entries")]
    public List<OverworldEntry> Entries { get; set; } = [];
}
