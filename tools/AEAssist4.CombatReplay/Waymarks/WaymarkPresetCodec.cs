using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.CombatReplay.Waymarks;

/// <summary>
/// <c>Em-Six/FFXIVWaymarkPresets</c>（<c>WaymarkPresetPlugin</c>）纯 JSON 编解码器：
/// 同时兼容单对象 <c>{ ... }</c> 与预设数组 <c>[ { ... }, ... ]</c>；空输入或缺失字段安全返回空预设。
/// </summary>
public static class WaymarkPresetCodec
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>从 JSON 文本解析单个标点预设（若输入为数组则取首项）；空文本返回 <see cref="WaymarkPresetDocument.Empty"/>。</summary>
    public static WaymarkPresetDocument ParseSingle(string? json)
    {
        var list = ParseMany(json);
        return list.Count > 0 ? list[0] : WaymarkPresetDocument.Empty;
    }

    /// <summary>从 JSON 文本解析一个或多个标点预设（兼容单对象或数组）。</summary>
    public static IReadOnlyList<WaymarkPresetDocument> ParseMany(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });

        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            var single = doc.RootElement.Deserialize<WaymarkPresetDocument>(ReadOptions);
            return single is null ? [] : [NormalizeSlotIds(single)];
        }

        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            var list = new List<WaymarkPresetDocument>(doc.RootElement.GetArrayLength());
            foreach (var elem in doc.RootElement.EnumerateArray())
            {
                if (elem.ValueKind != JsonValueKind.Object)
                    continue;
                var parsed = elem.Deserialize<WaymarkPresetDocument>(ReadOptions);
                if (parsed is not null)
                    list.Add(NormalizeSlotIds(parsed));
            }

            return list;
        }

        throw new FormatException("Waymark preset JSON must be an object or an array of objects.");
    }

    /// <summary>尝试从 JSON 解析标点预设；失败或为空时不抛异常并返回 <see langword="false"/>。</summary>
    public static bool TryParseMany(string? json, out IReadOnlyList<WaymarkPresetDocument> presets, out string? error)
    {
        presets = [];
        error = null;
        if (string.IsNullOrWhiteSpace(json))
            return false;

        try
        {
            presets = ParseMany(json);
            return presets.Count > 0;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>序列化标点预设为兼容 <c>WaymarkPresetPlugin</c> 的纯 JSON。</summary>
    public static string Serialize(WaymarkPresetDocument preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        return JsonSerializer.Serialize(NormalizeSlotIds(preset), WriteOptions);
    }

    /// <summary>从 8 槽 <see cref="FieldMarkerState"/> 数组构造标准预设文档。</summary>
    public static WaymarkPresetDocument FromFieldMarkerStates(
        string name,
        uint mapId,
        ReadOnlySpan<FieldMarkerState> markers)
    {
        var slots = new WaymarkSlotJson[IMemApiFieldMarkers.SlotCount];
        for (var i = 0; i < slots.Length; i++)
        {
            slots[i] = i < markers.Length
                ? WaymarkSlotJson.FromFieldMarkerState(i, markers[i])
                : new WaymarkSlotJson { Id = i, Active = false };
        }

        return new WaymarkPresetDocument
        {
            Name = name,
            MapId = mapId,
            A = slots[0],
            B = slots[1],
            C = slots[2],
            D = slots[3],
            One = slots[4],
            Two = slots[5],
            Three = slots[6],
            Four = slots[7],
        };
    }

    private static WaymarkPresetDocument NormalizeSlotIds(WaymarkPresetDocument preset) => preset with
    {
        A = NormalizeSlot(preset.A, 0),
        B = NormalizeSlot(preset.B, 1),
        C = NormalizeSlot(preset.C, 2),
        D = NormalizeSlot(preset.D, 3),
        One = NormalizeSlot(preset.One, 4),
        Two = NormalizeSlot(preset.Two, 5),
        Three = NormalizeSlot(preset.Three, 6),
        Four = NormalizeSlot(preset.Four, 7),
    };

    private static WaymarkSlotJson NormalizeSlot(WaymarkSlotJson? slot, int id) =>
        slot is null
            ? new WaymarkSlotJson { Id = id, Active = false }
            : slot with { Id = id };
}
