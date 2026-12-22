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
}
