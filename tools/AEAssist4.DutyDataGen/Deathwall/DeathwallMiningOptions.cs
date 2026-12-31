using System.Numerics;

namespace AEAssist4.DutyDataGen.Deathwall;

/// <summary>即死圈拟合形状提示。</summary>
public enum DeathwallShapeHint
{
    /// <summary>自动判别圆形或旋转矩形。</summary>
    Auto = 0,

    /// <summary>强制按圆形拟合。</summary>
    Circle = 1,

    /// <summary>强制按旋转矩形拟合。</summary>
    Rect = 2,
}

/// <summary>外部 JSON 负样本过滤规则扩展配置。</summary>
public sealed class DeathwallNegativeRuleConfig
{
    /// <summary>追加的场边 DoT / 死亡状态 ID 列表。</summary>
    public List<uint> ExtraDotStatusIds { get; set; } = [];

    /// <summary>追加的场边 DoT 名称关键词（不区分大小写）。</summary>
    public List<string> ExtraDotKeywords { get; set; } = [];

    /// <summary>明确排除的非场边技能/状态 ID。</summary>
    public List<uint> ExcludedActionIds { get; set; } = [];

    /// <summary>可选覆盖外缘距离分位门槛（0..1）。</summary>
    public float? OuterDistanceQuantile { get; set; }

    /// <summary>可选覆盖近期敌方归因攻击排除窗口（毫秒）。</summary>
    public long? RecentAttackWindowMs { get; set; }

    /// <summary>可选覆盖负样本内缩安全余量（yalms）。</summary>
    public float? NegativeSafetyInsetYalms { get; set; }
}

/// <summary>即死圈离线夹逼挖掘参数。</summary>
public sealed class DeathwallMiningOptions
{
    /// <summary>可选的场地中心覆写（XZ 平面）。</summary>
    public Vector2? CenterOverrideXZ { get; set; }

    /// <summary>形状拟合提示（默认自动判别）。</summary>
    public DeathwallShapeHint ShapeHint { get; set; } = DeathwallShapeHint.Auto;

    /// <summary>外缘距离分位门槛（默认 P85）。</summary>
    public float OuterDistanceQuantile { get; set; } = 0.85f;

    /// <summary>判定无近期敌方归因攻击的时间窗口（毫秒）。</summary>
    public long RecentAttackWindowMs { get; set; } = 1500L;

    /// <summary>从负样本触墙上界向内保守收缩的安全余量（yalms）。</summary>
    public float NegativeSafetyInsetYalms { get; set; } = 0.5f;

    /// <summary>高置信度要求的内外界最大间隙（yalms）。</summary>
    public float HighConfidenceGapYalms { get; set; } = 1.0f;

    /// <summary>中置信度要求的内外界最大间隙（yalms）。</summary>
    public float MediumConfidenceGapYalms { get; set; } = 2.5f;

    /// <summary>单个分段达到高置信度所需的最少正样本数。</summary>
    public int MinPositiveSamplesPerSegment { get; set; } = 16;

    /// <summary>高置信度所需的最少独立负样本数。</summary>
    public int MinNegativeSamplesForHighConfidence { get; set; } = 2;

    /// <summary>采样玩家坐标时允许的最大轨迹点陈旧时间（毫秒）。</summary>
    public long WaypointMaxStalenessMs { get; set; } = 3000L;

    /// <summary>同玩家连续触墙事件的去重时间窗口（毫秒）。</summary>
    public long NegativeDedupWindowMs { get; set; } = 2000L;

    /// <summary>环境伤害视为致死伤害的血量占比阈值。</summary>
    public float LethalDamageHpRatioThreshold { get; set; } = 0.85f;

    /// <summary>分段聚类与变化判定的几何容差（yalms）。</summary>
    public float MergeToleranceYalms { get; set; } = 0.75f;

    /// <summary>轨迹均匀重采样间隔（毫秒）。</summary>
    public long ResampleIntervalMs { get; set; } = 250L;

    /// <summary>可选覆盖报告中的 DutyKey 与 C# 类型名。</summary>
    public string? DutyKeyHint { get; set; }

    /// <summary>常见场边持续伤害 / 即死状态 ID 白名单（与 <c>RuntimeDeathwallLearner.IsBoundaryDotStatus</c> 保持同步）。</summary>
    public HashSet<uint> BoundaryDotStatusIds { get; } =
    [
        // Burns
        267u, 284u, 530u, 2082u, 2194u, 2916u, 2945u, 3065u, 3066u, 4503u,
        // Bleed
        273u, 320u, 643u, 2088u, 2922u, 2951u, 3077u, 3078u,
        // Electrocution
        271u, 288u, 1899u, 2086u, 2920u, 2949u, 3073u, 3074u, 4504u,
        // Frostbite
        268u, 285u, 2083u, 2917u, 2946u, 3067u, 3068u,
        // Dropsy
        272u, 289u, 2087u, 2921u, 2950u, 3075u, 3076u,
        // Sludge
        270u, 287u, 2085u, 2919u, 2948u, 3071u, 3072u, 3086u,
        // Windburn
        269u, 286u, 2084u, 2918u, 2947u, 3069u, 3070u,
        // Doom
        210u, 910u, 1769u, 1970u, 2519u, 3364u,
    ];

    /// <summary>场边持续伤害 / 即死状态名称关键词集合（忽略大小写）。</summary>
    public HashSet<string> BoundaryDotKeywords { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        "bleed",
        "burns",
        "burn",
        "electrocution",
        "frostbite",
        "dropsy",
        "sludge",
        "windburn",
        "doom",
        "deathwall",
        "abyss",
        "poison",
        "toxin",
        "suffocation",
        "corrosion",
    };

    /// <summary>人工排除的非场边技能/状态 ID。</summary>
    public HashSet<uint> ExcludedActionIds { get; } = [];

    /// <summary>将外部规则配置文件合并到当前参数。</summary>
    public void ApplyRuleConfig(DeathwallNegativeRuleConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (config.ExtraDotStatusIds is not null)
        {
            foreach (var id in config.ExtraDotStatusIds)
            {
                if (id != 0u)
                    BoundaryDotStatusIds.Add(id);
            }
        }

        if (config.ExtraDotKeywords is not null)
        {
            foreach (var keyword in config.ExtraDotKeywords)
            {
                if (!string.IsNullOrWhiteSpace(keyword))
                    BoundaryDotKeywords.Add(keyword.Trim());
            }
        }

        if (config.ExcludedActionIds is not null)
        {
            foreach (var id in config.ExcludedActionIds)
            {
                if (id != 0u)
                    ExcludedActionIds.Add(id);
            }
        }

        if (config.OuterDistanceQuantile is { } q && float.IsFinite(q) && q is > 0f and < 1f)
            OuterDistanceQuantile = q;

        if (config.RecentAttackWindowMs is { } win && win >= 0L)
            RecentAttackWindowMs = win;

        if (config.NegativeSafetyInsetYalms is { } inset && float.IsFinite(inset) && inset >= 0f)
            NegativeSafetyInsetYalms = inset;
    }
}
