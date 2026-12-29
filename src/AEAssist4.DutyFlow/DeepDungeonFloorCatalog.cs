using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.DutyFlow;

/// <summary>深层迷宫小怪读条条目（映射自 <c>data/packs/_official/global/deepdungeon/trash-casts.json</c>）。</summary>
public sealed class DeepDungeonTrashCast
{
    /// <summary>技能 ActionId。</summary>
    public uint ActionId { get; set; }

    /// <summary>技能名称。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>来源模块文件名。</summary>
    public string Source { get; set; } = string.Empty;
}

/// <summary><c>trash-casts.json</c> 根结构。</summary>
public sealed class DeepDungeonTrashCastsFile
{
    /// <summary>数据模式版本号。</summary>
    public int SchemaVersion { get; set; }

    /// <summary>小怪读条集合。</summary>
    public List<DeepDungeonTrashCast> Casts { get; set => field = value ?? []; } = [];
}

/// <summary>深层迷宫平面陷阱坐标点（X/Z 世界坐标）。</summary>
public readonly record struct DeepDungeonTrapPoint(float X, float Z);

/// <summary>深层迷宫楼层集合内的障碍/陷阱圆域（映射自 <c>floors.json</c>）。</summary>
public sealed class DeepDungeonFloorObstacle
{
    /// <summary>世界 X 坐标。</summary>
    public float X { get; set; }

    /// <summary>世界 Z 坐标。</summary>
    public float Z { get; set; }

    /// <summary>圆域半径（米）。</summary>
    public float R { get; set; }
}

/// <summary>单个深层迷宫楼层集条目。</summary>
public sealed class DeepDungeonFloorSetEntry
{
    /// <summary>楼层集键名（如 <c>1.1</c>）。</summary>
    public string FloorKey { get; set; } = string.Empty;

    /// <summary>该楼层集预置的陷阱/壁障圆域集合（源 JSON 字段名为 <c>traps</c>）。</summary>
    [JsonPropertyName("traps")]
    public List<DeepDungeonFloorObstacle> Traps { get; set => field = value ?? []; } = [];
}

/// <summary><c>traps.json</c> 根结构。</summary>
public sealed class DeepDungeonTrapsFile
{
    /// <summary>数据模式版本号。</summary>
    public int SchemaVersion { get; set; }

    /// <summary>已显露陷阱物件 DataId 列表。</summary>
    public List<uint> RevealedTrapOids { get; set => field = value ?? []; } = [];

    /// <summary>铜宝箱物件 DataId 列表。</summary>
    public List<uint> BronzeChestOids { get; set => field = value ?? []; } = [];

    /// <summary>已知误报/异常陷阱坐标列表。</summary>
    public List<float[]> BadTraps { get; set => field = value ?? []; } = [];

    /// <summary>按 TerritoryId 分组的 PalacePal 预测陷阱坐标映射。</summary>
    public Dictionary<string, List<float[]>> TrapsByTerritory { get; set => field = value ?? []; } = [];
}

/// <summary><c>floors.json</c> 根结构。</summary>
public sealed class DeepDungeonFloorsFile
{
    /// <summary>数据模式版本号。</summary>
    public int SchemaVersion { get; set; }

    /// <summary>楼层集总数。</summary>
    public int FloorSetCount { get; set; }

    /// <summary>楼层集列表。</summary>
    public List<DeepDungeonFloorSetEntry> Floors { get; set => field = value ?? []; } = [];
}

/// <summary>深层迷宫目录源生成 JSON 序列化上下文（AOT 安全）。</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    WriteIndented = true)]
[JsonSerializable(typeof(DeepDungeonTrashCastsFile))]
[JsonSerializable(typeof(DeepDungeonTrashCast))]
[JsonSerializable(typeof(DeepDungeonTrapsFile))]
[JsonSerializable(typeof(DeepDungeonFloorsFile))]
[JsonSerializable(typeof(DeepDungeonFloorSetEntry))]
[JsonSerializable(typeof(DeepDungeonFloorObstacle))]
public sealed partial class DeepDungeonJsonContext : JsonSerializerContext
{
}

/// <summary>
/// 深层迷宫静态数据目录：
/// 加载 <c>trash-casts.json</c>、<c>traps.json</c> 与 <c>floors.json</c>，
/// 零 Dalamud / Core / Mechanics 依赖、零后台线程、零可变静态状态。
/// </summary>
public sealed class DeepDungeonFloorCatalog
{
    /// <summary>小怪读条文件名。</summary>
    public const string TrashCastsFileName = "trash-casts.json";

    /// <summary>陷阱坐标文件名。</summary>
    public const string TrapsFileName = "traps.json";

    /// <summary>楼层集文件名。</summary>
    public const string FloorsFileName = "floors.json";

    private readonly List<DeepDungeonTrashCast> _trashCasts = [];
    private readonly Dictionary<uint, DeepDungeonTrashCast> _trashCastById = [];
    private readonly HashSet<uint> _revealedTrapOids = [];
    private readonly HashSet<uint> _bronzeChestOids = [];
    private readonly List<DeepDungeonTrapPoint> _badTraps = [];
    private readonly Dictionary<uint, IReadOnlyList<DeepDungeonTrapPoint>> _trapsByTerritory = [];
    private readonly Dictionary<string, IReadOnlyList<DeepDungeonFloorObstacle>> _floors = new(StringComparer.OrdinalIgnoreCase);

    private readonly ReadOnlyCollection<DeepDungeonTrashCast> _trashCastsReadOnly;
    private readonly ReadOnlyCollection<DeepDungeonTrapPoint> _badTrapsReadOnly;
    private readonly ReadOnlyDictionary<uint, IReadOnlyList<DeepDungeonTrapPoint>> _trapsByTerritoryReadOnly;
    private readonly ReadOnlyDictionary<string, IReadOnlyList<DeepDungeonFloorObstacle>> _floorsReadOnly;

    /// <summary>构造空的深层迷宫楼层目录。</summary>
    public DeepDungeonFloorCatalog()
    {
        _trashCastsReadOnly = _trashCasts.AsReadOnly();
        _badTrapsReadOnly = _badTraps.AsReadOnly();
        _trapsByTerritoryReadOnly = new ReadOnlyDictionary<uint, IReadOnlyList<DeepDungeonTrapPoint>>(_trapsByTerritory);
        _floorsReadOnly = new ReadOnlyDictionary<string, IReadOnlyList<DeepDungeonFloorObstacle>>(_floors);
    }

    /// <summary>小怪读条只读列表。</summary>
    public IReadOnlyList<DeepDungeonTrashCast> TrashCasts => _trashCastsReadOnly;

    /// <summary>已显露陷阱 DataId 集合。</summary>
    public IReadOnlySet<uint> RevealedTrapOids => _revealedTrapOids;

    /// <summary>铜宝箱 DataId 集合。</summary>
    public IReadOnlySet<uint> BronzeChestOids => _bronzeChestOids;

    /// <summary>已知误报/异常陷阱坐标列表。</summary>
    public IReadOnlyList<DeepDungeonTrapPoint> BadTraps => _badTrapsReadOnly;

    /// <summary>按 TerritoryId 分组的 PalacePal 陷阱坐标映射。</summary>
    public IReadOnlyDictionary<uint, IReadOnlyList<DeepDungeonTrapPoint>> TrapsByTerritory => _trapsByTerritoryReadOnly;

    /// <summary>按 <c>floorKey</c> 分组的楼层集障碍/陷阱圆域映射。</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<DeepDungeonFloorObstacle>> Floors => _floorsReadOnly;

    /// <summary>全部区域 PalacePal 陷阱坐标总数。</summary>
    public int TotalTerritoryTrapCount { get; private set; }

    /// <summary>已加载的楼层集总数。</summary>
    public int FloorSetCount => _floors.Count;

    /// <summary>全部楼层集中的障碍/陷阱圆域总数。</summary>
    public int TotalFloorTrapCount { get; private set; }

    /// <summary>清空全部目录数据。</summary>
    public void Clear()
    {
        _trashCasts.Clear();
        _trashCastById.Clear();
        _revealedTrapOids.Clear();
        _bronzeChestOids.Clear();
        _badTraps.Clear();
        _trapsByTerritory.Clear();
        _floors.Clear();
        TotalTerritoryTrapCount = 0;
        TotalFloorTrapCount = 0;
    }

    /// <summary>从指定目录加载 <c>trash-casts.json</c>、<c>traps.json</c> 与 <c>floors.json</c>。</summary>
    public void LoadFromDirectory(string deepDungeonDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deepDungeonDir);

        Clear();

        var trashPath = Path.Combine(deepDungeonDir, TrashCastsFileName);
        var trapsPath = Path.Combine(deepDungeonDir, TrapsFileName);
        var floorsPath = Path.Combine(deepDungeonDir, FloorsFileName);

        if (File.Exists(trashPath))
            LoadTrashCastsFromJson(File.ReadAllText(trashPath));
        if (File.Exists(trapsPath))
            LoadTrapsFromJson(File.ReadAllText(trapsPath));
        if (File.Exists(floorsPath))
            LoadFloorsFromJson(File.ReadAllText(floorsPath));
    }

    /// <summary>从 JSON 字符串加载 <c>trash-casts.json</c>。</summary>
    public void LoadTrashCastsFromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var parsed = JsonSerializer.Deserialize(json, DeepDungeonJsonContext.Default.DeepDungeonTrashCastsFile)
            ?? throw new InvalidDataException("Invalid trash-casts.json payload.");

        _trashCasts.Clear();
        _trashCastById.Clear();

        var casts = parsed.Casts;
        if (casts is not null)
        {
            for (var i = 0; i < casts.Count; i++)
            {
                var cast = casts[i];
                if (cast is null || cast.ActionId == 0u)
                    continue;

                _trashCasts.Add(cast);
                _trashCastById[cast.ActionId] = cast;
            }
        }
    }

    /// <summary>从 JSON 字符串加载 <c>traps.json</c>。</summary>
    public void LoadTrapsFromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var parsed = JsonSerializer.Deserialize(json, DeepDungeonJsonContext.Default.DeepDungeonTrapsFile)
            ?? throw new InvalidDataException("Invalid traps.json payload.");

        _revealedTrapOids.Clear();
        _bronzeChestOids.Clear();
        _badTraps.Clear();
        _trapsByTerritory.Clear();
        TotalTerritoryTrapCount = 0;

        if (parsed.RevealedTrapOids is { } revealedOids)
        {
            for (var i = 0; i < revealedOids.Count; i++)
            {
                var oid = revealedOids[i];
                if (oid != 0u)
                    _revealedTrapOids.Add(oid);
            }
        }

        if (parsed.BronzeChestOids is { } bronzeOids)
        {
            for (var i = 0; i < bronzeOids.Count; i++)
            {
                var oid = bronzeOids[i];
                if (oid != 0u)
                    _bronzeChestOids.Add(oid);
            }
        }

        if (parsed.BadTraps is { } badTraps)
        {
            for (var i = 0; i < badTraps.Count; i++)
            {
                var pair = badTraps[i];
                if (pair is { Length: >= 2 })
                    _badTraps.Add(new DeepDungeonTrapPoint(pair[0], pair[1]));
            }
        }

        if (parsed.TrapsByTerritory is { } trapsByTerritory)
        {
            foreach (var (territoryKey, rawPoints) in trapsByTerritory)
            {
                if (!uint.TryParse(territoryKey, NumberStyles.Integer, CultureInfo.InvariantCulture, out var territoryId))
                    continue;

                var points = new List<DeepDungeonTrapPoint>(rawPoints?.Count ?? 0);
                if (rawPoints is not null)
                {
                    for (var i = 0; i < rawPoints.Count; i++)
                    {
                        var pair = rawPoints[i];
                        if (pair is { Length: >= 2 })
                            points.Add(new DeepDungeonTrapPoint(pair[0], pair[1]));
                    }
                }

                _trapsByTerritory[territoryId] = points.AsReadOnly();
                TotalTerritoryTrapCount += points.Count;
            }
        }
    }

    /// <summary>从 JSON 字符串加载 <c>floors.json</c>。</summary>
    public void LoadFloorsFromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var parsed = JsonSerializer.Deserialize(json, DeepDungeonJsonContext.Default.DeepDungeonFloorsFile)
            ?? throw new InvalidDataException("Invalid floors.json payload.");

        _floors.Clear();
        TotalFloorTrapCount = 0;

        if (parsed.Floors is { } floors)
        {
            for (var i = 0; i < floors.Count; i++)
            {
                var entry = floors[i];
                if (entry is null || string.IsNullOrWhiteSpace(entry.FloorKey))
                    continue;

                var obstacles = (entry.Traps ?? []).AsReadOnly();
                _floors[entry.FloorKey] = obstacles;
                TotalFloorTrapCount += obstacles.Count;
            }
        }
    }

    /// <summary>判断给定 ActionId 是否在已知深层迷宫小怪读条表中。</summary>
    public bool IsKnownTrashCast(uint actionId) => actionId != 0u && _trashCastById.ContainsKey(actionId);

    /// <summary>按 ActionId 查询小怪读条详情。</summary>
    public bool TryGetTrashCast(uint actionId, out DeepDungeonTrashCast cast)
    {
        if (actionId == 0u)
        {
            cast = null!;
            return false;
        }

        return _trashCastById.TryGetValue(actionId, out cast!);
    }

    /// <summary>判断给定 DataId 是否为已显露陷阱物件。</summary>
    public bool IsRevealedTrapOid(uint dataId) => dataId != 0u && _revealedTrapOids.Contains(dataId);

    /// <summary>判断给定 DataId 是否为铜宝箱物件。</summary>
    public bool IsBronzeChestOid(uint dataId) => dataId != 0u && _bronzeChestOids.Contains(dataId);

    /// <summary>获取指定区域的 PalacePal 预测陷阱坐标列表。</summary>
    public IReadOnlyList<DeepDungeonTrapPoint> GetTrapsForTerritory(uint territoryId) =>
        _trapsByTerritory.TryGetValue(territoryId, out var traps) ? traps : [];

    /// <summary>获取指定楼层集（如 <c>1.1</c>）的障碍/陷阱圆域列表。</summary>
    public bool TryGetFloorObstacles(string floorKey, out IReadOnlyList<DeepDungeonFloorObstacle> obstacles)
    {
        if (string.IsNullOrWhiteSpace(floorKey))
        {
            obstacles = [];
            return false;
        }

        return _floors.TryGetValue(floorKey, out obstacles!);
    }

    /// <summary>判断给定坐标是否落入已知误报/异常陷阱半径内。</summary>
    public bool IsNearBadTrap(float x, float z, float radiusYalms = 1.5f)
    {
        var rSq = radiusYalms * radiusYalms;
        for (var i = 0; i < _badTraps.Count; i++)
        {
            var dx = x - _badTraps[i].X;
            var dz = z - _badTraps[i].Z;
            if ((dx * dx) + (dz * dz) <= rSq)
                return true;
        }

        return false;
    }
}
