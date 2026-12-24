using System.Text.Json.Serialization;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.CombatReplay.Waymarks;

/// <summary>
/// 单个场地标点槽位纯数据模型，100% 兼容 <c>Em-Six/FFXIVWaymarkPresets</c>（<c>WaymarkPresetPlugin</c>）JSON 格式。
/// </summary>
public sealed record WaymarkSlotJson
{
    /// <summary>世界 X 坐标（yalms）。</summary>
    [JsonPropertyName("X")]
    public float X { get; init; }

    /// <summary>世界 Y 高度坐标（yalms）。</summary>
    [JsonPropertyName("Y")]
    public float Y { get; init; }

    /// <summary>世界 Z 坐标（yalms）。</summary>
    [JsonPropertyName("Z")]
    public float Z { get; init; }

    /// <summary>槽位编号（0=A..3=D，4=One..7=Four）。</summary>
    [JsonPropertyName("ID")]
    public int Id { get; init; }

    /// <summary>该标点是否启用。</summary>
    [JsonPropertyName("Active")]
    public bool Active { get; init; }

    /// <summary>转换为宿主原生毫米整数 <see cref="FieldMarkerState"/>。</summary>
    public FieldMarkerState ToFieldMarkerState() =>
        Active && float.IsFinite(X) && float.IsFinite(Y) && float.IsFinite(Z)
            ? new FieldMarkerState(
                Active: true,
                XMm: ToClampedMillimeters(X),
                YMm: ToClampedMillimeters(Y),
                ZMm: ToClampedMillimeters(Z))
            : default;

    private static int ToClampedMillimeters(float yalms)
    {
        var mm = Math.Round((double)yalms * 1000.0);
        return (int)Math.Clamp(mm, int.MinValue, int.MaxValue);
    }

    /// <summary>从 <see cref="FieldMarkerState"/> 构建 JSON 槽位。</summary>
    public static WaymarkSlotJson FromFieldMarkerState(int slotId, FieldMarkerState state) =>
        new()
        {
            X = state.XMm * 0.001f,
            Y = state.YMm * 0.001f,
            Z = state.ZMm * 0.001f,
            Id = slotId,
            Active = state.Active,
        };
}

/// <summary>
/// 完整 8 槽场地标点预设文档，直接兼容 <c>Em-Six/FFXIVWaymarkPresets</c> Wiki JSON 格式。
/// 标点属于可选增强数据；缺失或全未激活时必须不影响任何仿真或回放流程。
/// </summary>
public sealed record WaymarkPresetDocument
{
    /// <summary>预设名称（如攻略名）。</summary>
    [JsonPropertyName("Name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>游戏 TerritoryType / MapID（如 UCOB=733, UWU=777, TEA=887, DSR=968, TOP=1122, FRU=1238）。</summary>
    [JsonPropertyName("MapID")]
    public uint MapId { get; init; }

    /// <summary>标点 A（槽位 0）。</summary>
    [JsonPropertyName("A")]
    public WaymarkSlotJson? A { get; init; }

    /// <summary>标点 B（槽位 1）。</summary>
    [JsonPropertyName("B")]
    public WaymarkSlotJson? B { get; init; }

    /// <summary>标点 C（槽位 2）。</summary>
    [JsonPropertyName("C")]
    public WaymarkSlotJson? C { get; init; }

    /// <summary>标点 D（槽位 3）。</summary>
    [JsonPropertyName("D")]
    public WaymarkSlotJson? D { get; init; }

    /// <summary>标点 1（槽位 4）。</summary>
    [JsonPropertyName("One")]
    public WaymarkSlotJson? One { get; init; }

    /// <summary>标点 2（槽位 5）。</summary>
    [JsonPropertyName("Two")]
    public WaymarkSlotJson? Two { get; init; }

    /// <summary>标点 3（槽位 6）。</summary>
    [JsonPropertyName("Three")]
    public WaymarkSlotJson? Three { get; init; }

    /// <summary>标点 4（槽位 7）。</summary>
    [JsonPropertyName("Four")]
    public WaymarkSlotJson? Four { get; init; }

    /// <summary>空的无标点预设单例（用于无标点降级）。</summary>
    public static WaymarkPresetDocument Empty { get; } = new() { Name = "None", MapId = 0 };

    /// <summary>当前预设是否包含至少一个激活标点。</summary>
    [JsonIgnore]
    public bool HasAnyActive =>
        (A?.Active ?? false)
        || (B?.Active ?? false)
        || (C?.Active ?? false)
        || (D?.Active ?? false)
        || (One?.Active ?? false)
        || (Two?.Active ?? false)
        || (Three?.Active ?? false)
        || (Four?.Active ?? false);

    /// <summary>按固定顺序返回 8 个槽位（索引 0..7 对应 A, B, C, D, 1, 2, 3, 4）。</summary>
    public WaymarkSlotJson? GetSlot(int slotIndex) => slotIndex switch
    {
        0 => A,
        1 => B,
        2 => C,
        3 => D,
        4 => One,
        5 => Two,
        6 => Three,
        7 => Four,
        _ => null,
    };

    /// <summary>转换为 8 槽 <see cref="FieldMarkerState"/> 数组。</summary>
    public FieldMarkerState[] ToFieldMarkerStates()
    {
        var result = new FieldMarkerState[IMemApiFieldMarkers.SlotCount];
        for (var i = 0; i < result.Length; i++)
        {
            var slot = GetSlot(i);
            if (slot is not null)
                result[i] = slot.ToFieldMarkerState();
        }

        return result;
    }

    /// <summary>计算所有激活标点在 XZ 平面的几何质心；无激活标点时返回 null。</summary>
    public (float X, float Z)? TryComputeCentroidXZ()
    {
        double sx = 0;
        double sz = 0;
        var count = 0;
        for (var i = 0; i < IMemApiFieldMarkers.SlotCount; i++)
        {
            var slot = GetSlot(i);
            if (slot is not { Active: true })
                continue;
            sx += slot.X;
            sz += slot.Z;
            count++;
        }

        return count == 0 ? null : ((float)(sx / count), (float)(sz / count));
    }

    /// <summary>获取标准槽位显示标签（A/B/C/D/1/2/3/4）。</summary>
    public static string GetSlotLabel(int slotIndex) => slotIndex switch
    {
        0 => "A",
        1 => "B",
        2 => "C",
        3 => "D",
        4 => "1",
        5 => "2",
        6 => "3",
        7 => "4",
        _ => "?",
    };
}

/// <summary>仓库内 <c>config/waymarks/index.json</c> 条目。</summary>
public sealed record WaymarkIndexEntry
{
    /// <summary>副本短键（如 ucob/uwu/tea/dsr/top/fru）。</summary>
    [JsonPropertyName("encounterKey")]
    public string EncounterKey { get; init; } = string.Empty;

    /// <summary>对应游戏 TerritoryId / MapID。</summary>
    [JsonPropertyName("mapId")]
    public uint MapId { get; init; }

    /// <summary>可选别名列表（如 dsw1/dsw2 指向 dsr）。</summary>
    [JsonPropertyName("aliases")]
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /// <summary>该副本支持的标点策略变体文件名（不含 .json 后缀）。</summary>
    [JsonPropertyName("strategies")]
    public IReadOnlyList<string> Strategies { get; init; } = [];

    /// <summary>场地默认中心 XZ（用于无标点参考）。</summary>
    [JsonPropertyName("defaultCenterX")]
    public float DefaultCenterX { get; init; }

    /// <summary>场地默认中心 Z（用于无标点参考）。</summary>
    [JsonPropertyName("defaultCenterZ")]
    public float DefaultCenterZ { get; init; }
}

/// <summary>仓库内 <c>config/waymarks/index.json</c> 根索引。</summary>
public sealed record WaymarkIndexFile
{
    /// <summary>索引版本。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = 1;

    /// <summary>副本标点索引条目。</summary>
    [JsonPropertyName("encounters")]
    public IReadOnlyList<WaymarkIndexEntry> Encounters { get; init; } = [];
}

/// <summary>标点解析来源报告。</summary>
public sealed record WaymarkResolutionResult(
    WaymarkPresetDocument Preset,
    string Source,
    string? SourcePath = null)
{
    /// <summary>是否已解析出至少一个激活标点。</summary>
    public bool HasWaymarks => Preset.HasAnyActive;

    /// <summary>空无标点结果。</summary>
    public static WaymarkResolutionResult None { get; } = new(WaymarkPresetDocument.Empty, "none");
}
