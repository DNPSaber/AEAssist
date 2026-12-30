using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>副本多攻略配置文件（<c>*.strategies.json</c>，统一 <c>dutyKey</c> 与 <c>strategyId</c>）。</summary>
public sealed class DutyStrategiesDocument
{
    /// <summary>schema 版本。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = DutyManifest.CurrentSchemaVersion;

    /// <summary>统一副本标识。</summary>
    [JsonPropertyName("dutyKey")]
    public string DutyKey { get; set; } = string.Empty;

    /// <summary>攻略方案列表。</summary>
    [JsonPropertyName("strategies")]
    public List<DutyStrategyProfile> Strategies { get; set; } = [];
}

/// <summary>单个攻略方案配置（统一 <c>dutyKey</c> 与 <c>strategyId</c>）。</summary>
public sealed class DutyStrategyProfile
{
    /// <summary>统一副本标识。</summary>
    [JsonPropertyName("dutyKey")]
    public string DutyKey { get; set; } = string.Empty;

    /// <summary>攻略唯一标识（与 waymarks 的 strategyId 严格对齐）。</summary>
    [JsonPropertyName("strategyId")]
    public string StrategyId { get; set; } = "default";

    /// <summary>展示名称（ASCII 或本地化键）。</summary>
    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = "Default";

    /// <summary>是否偏好顺时针绕场。</summary>
    [JsonPropertyName("preferClockwise")]
    public bool PreferClockwise { get; set; } = true;

    /// <summary>8 人职能优先级顺序（MT..D4）。</summary>
    [JsonPropertyName("rolePriorityOrder")]
    public List<PartyPosition> RolePriorityOrder { get; set; } =
    [
        PartyPosition.H1, PartyPosition.MT, PartyPosition.ST, PartyPosition.D1,
        PartyPosition.D2, PartyPosition.D3, PartyPosition.D4, PartyPosition.H2
    ];

    /// <summary>细粒度机制选项默认键值表。</summary>
    [JsonPropertyName("options")]
    public Dictionary<string, string> Options { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>预设疾跑硬需求窗口。</summary>
    [JsonPropertyName("sprintWindows")]
    public List<StrategySprintWindowEntry> SprintWindows { get; set; } = [];

    /// <summary>声明式阶段编排预站位提示列表。</summary>
    [JsonPropertyName("choreography")]
    public List<StrategyChoreographyCueDto> Choreography { get; set; } = [];
}

/// <summary>攻略关联疾跑需求窗口条目。</summary>
public sealed class StrategySprintWindowEntry
{
    /// <summary>阶段 ID（可选）。</summary>
    [JsonPropertyName("phaseId")]
    public string? PhaseId { get; set; }

    /// <summary>阶段内偏移毫秒。</summary>
    [JsonPropertyName("offsetMs")]
    public long OffsetMs { get; set; }

    /// <summary>ASCII 标签。</summary>
    [JsonPropertyName("tag")]
    public string Tag { get; set; } = "sprint_required";

    /// <summary>是否必交硬需求。</summary>
    [JsonPropertyName("isMandatory")]
    public bool IsMandatory { get; set; } = true;
}

/// <summary>持久化攻略选择。</summary>
public sealed class DutyStrategySelection
{
    /// <summary>选中的攻略 ID。</summary>
    [JsonPropertyName("strategyId")]
    public string StrategyId { get; set; } = string.Empty;

    /// <summary>用户覆写的机制选项表。</summary>
    [JsonPropertyName("optionOverrides")]
    public Dictionary<string, string> OptionOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>不可变多攻略目录。</summary>
public sealed class DutyStrategyCatalog
{
    /// <summary>空攻略目录单例。</summary>
    public static DutyStrategyCatalog Empty { get; } = new([]);

    private readonly DutyStrategyProfile[] _profiles;
    private readonly Dictionary<string, DutyStrategyProfile> _byId;

    /// <summary>从攻略配置列表构造目录。</summary>
    public DutyStrategyCatalog(IEnumerable<DutyStrategyProfile> profiles)
    {
        _profiles = profiles.Where(static p => p is not null).ToArray();
        _byId = new Dictionary<string, DutyStrategyProfile>(_profiles.Length, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < _profiles.Length; i++)
        {
            if (!string.IsNullOrWhiteSpace(_profiles[i].StrategyId))
                _byId[_profiles[i].StrategyId.Trim()] = _profiles[i];
        }
    }

    /// <summary>是否包含至少一套攻略。</summary>
    public bool HasStrategies => _profiles.Length > 0;
    /// <summary>全部攻略方案列表。</summary>
    public IReadOnlyList<DutyStrategyProfile> Profiles => _profiles;
    /// <summary>默认攻略。</summary>
    public DutyStrategyProfile? DefaultProfile => _profiles.Length > 0 ? _profiles[0] : null;

    /// <summary>按 strategyId 查找攻略（支持 <c>Moogle</c> ↔ <c>cn_moogle</c> 大小写不敏感别名解析）。</summary>
    public bool TryGetProfile(string? strategyId, out DutyStrategyProfile profile)
    {
        if (!string.IsNullOrWhiteSpace(strategyId))
        {
            var trimmed = strategyId.Trim();
            if (_byId.TryGetValue(trimmed, out var found))
            {
                profile = found;
                return true;
            }
            if (TryResolveAlias(trimmed, out var alias) && _byId.TryGetValue(alias, out found))
            {
                profile = found;
                return true;
            }
        }
        profile = null!;
        return false;
    }

    private static bool TryResolveAlias(string strategyId, out string alias)
    {
        if (string.Equals(strategyId, "Moogle", StringComparison.OrdinalIgnoreCase))
        {
            alias = "cn_moogle";
            return true;
        }
        if (string.Equals(strategyId, "cn_moogle", StringComparison.OrdinalIgnoreCase)
            || string.Equals(strategyId, "cn-moogle", StringComparison.OrdinalIgnoreCase))
        {
            alias = "Moogle";
            return true;
        }
        alias = string.Empty;
        return false;
    }

    /// <summary>将选择与目录烘焙为 O(1) 零分配运行态（无标点预设）。</summary>
    public DutyStrategyRuntime CreateRuntime(DutyStrategySelection? selection = null) =>
        CreateRuntime(selection, waymarks: null);

    /// <summary>将选择、目录与标点预设烘焙为 O(1) 零分配运行态（预解编排标点与哈希）。</summary>
    public DutyStrategyRuntime CreateRuntime(DutyStrategySelection? selection, DutyWaymarksDocument? waymarks)
    {
        if (!HasStrategies)
            return DutyStrategyRuntime.Default;

        DutyStrategyProfile? active = null;
        if (selection is not null && !string.IsNullOrWhiteSpace(selection.StrategyId))
            TryGetProfile(selection.StrategyId, out active);
        active ??= DefaultProfile;

        var opts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (active?.Options is not null)
        {
            foreach (var kv in active.Options)
                if (!string.IsNullOrWhiteSpace(kv.Key)) opts[kv.Key.Trim()] = kv.Value ?? string.Empty;
        }
        if (selection?.OptionOverrides is not null)
        {
            foreach (var kv in selection.OptionOverrides)
                if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                    opts[kv.Key.Trim()] = kv.Value.Trim();
        }

        var roleOrder = active?.RolePriorityOrder is { Count: > 0 }
            ? active.RolePriorityOrder.ToArray()
            : DutyStrategyRuntime.CreateDefaultRoleOrder();

        var waymarkPreset = ChoreographyParsing.ResolveWaymarkPreset(waymarks, active?.StrategyId);
        var bakedCues = ChoreographyParsing.BakeCues(active?.Choreography, waymarkPreset);

        return new DutyStrategyRuntime(
            active?.StrategyId ?? "default",
            active?.DisplayName ?? "Default",
            roleOrder,
            active?.PreferClockwise ?? true,
            opts,
            bakedCues);
    }
}

/// <summary>预烘焙攻略运行态（热路径 O(1) 零分配查询）。</summary>
public sealed class DutyStrategyRuntime
{
    private static readonly PartyPosition[] DefaultOrder =
    [
        PartyPosition.H1, PartyPosition.MT, PartyPosition.ST, PartyPosition.D1,
        PartyPosition.D2, PartyPosition.D3, PartyPosition.D4, PartyPosition.H2
    ];

    /// <summary>默认零开销运行态。</summary>
    public static DutyStrategyRuntime Default { get; } = new(
        "default", "Default", CreateDefaultRoleOrder(), true, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

    private readonly PartyPosition[] _roleOrder;
    private readonly int[] _rankByPos;
    private readonly Dictionary<string, string> _options;
    private readonly BakedChoreographyCue[] _choreographyCues;

    internal DutyStrategyRuntime(string strategyId, string displayName, PartyPosition[] roleOrder,
        bool preferClockwise, Dictionary<string, string> options, BakedChoreographyCue[]? choreographyCues = null)
    {
        StrategyId = strategyId;
        DisplayName = displayName;
        _roleOrder = roleOrder;
        PreferClockwise = preferClockwise;
        _options = options;
        _choreographyCues = choreographyCues ?? [];
        _rankByPos = new int[9];
        Array.Fill(_rankByPos, 4);
        for (var i = 0; i < roleOrder.Length && i < 8; i++)
        {
            var idx = (int)roleOrder[i];
            if ((uint)idx < (uint)_rankByPos.Length) _rankByPos[idx] = i;
        }
    }

    /// <summary>激活的攻略 ID。</summary>
    public string StrategyId { get; }
    /// <summary>展示名称。</summary>
    public string DisplayName { get; }
    /// <summary>顺时针偏好。</summary>
    public bool PreferClockwise { get; }
    /// <summary>8 人职能优先级切片。</summary>
    public ReadOnlySpan<PartyPosition> RolePriorityOrder => _roleOrder;
    /// <summary>生效选项只读字典。</summary>
    public IReadOnlyDictionary<string, string> EffectiveOptions => _options;
    /// <summary>是否包含预烘焙阶段编排提示。</summary>
    public bool HasChoreographyCues => _choreographyCues.Length > 0;
    /// <summary>预烘焙阶段编排提示只读切片（热路径零堆分配）。</summary>
    public ReadOnlySpan<BakedChoreographyCue> ChoreographyCues => _choreographyCues;

    /// <summary>O(1) 获取选项值。</summary>
    public string GetOption(string key, string fallback = "") =>
        !string.IsNullOrEmpty(key) && _options.TryGetValue(key, out var v) ? v : fallback;

    /// <summary>O(1) 查询职能排名（0=最高，7=最低）。</summary>
    public int GetRoleRank(PartyPosition pos) =>
        (uint)(int)pos < (uint)_rankByPos.Length ? _rankByPos[(int)pos] : 4;

    /// <summary>非对称礼让驻留阈值（高优先级角色驻留更久，防双人礼让死锁）。</summary>
    public float GetAsymmetricYieldDwellSec(PartyPosition pos) =>
        Math.Clamp(0.75f - (GetRoleRank(pos) * 0.043f), 0.45f, 0.75f);

    internal static PartyPosition[] CreateDefaultRoleOrder()
    {
        var copy = new PartyPosition[DefaultOrder.Length];
        Array.Copy(DefaultOrder, copy, DefaultOrder.Length);
        return copy;
    }
}
