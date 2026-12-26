namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>副本机制事件类别，用于区分团伤、死刑、Dot、连续分摊、击退等语义。</summary>
public enum TimelineEncounterEventKind : byte
{
    /// <summary>全屏团队伤害。</summary>
    Raidwide = 0,

    /// <summary>坦克死刑。</summary>
    TankBuster = 1,

    /// <summary>持续流血伤害。</summary>
    Bleed = 2,

    /// <summary>多段连续判定（多段分摊/连续重击）。</summary>
    MultiHit = 3,

    /// <summary>击退机制。</summary>
    Knockback = 4,

    /// <summary>分摊机制。</summary>
    Stack = 5,

    /// <summary>分散机制。</summary>
    Spread = 6,

    /// <summary>狂暴机制。</summary>
    Enrage = 7,

    /// <summary>通用机制。</summary>
    Mechanic = 8,
}

/// <summary>副本机制事件的伤害属性。</summary>
public enum TimelineDamageType : byte
{
    /// <summary>未知或无伤害属性。</summary>
    Unknown = 0,

    /// <summary>物理伤害。</summary>
    Physical = 1,

    /// <summary>魔法伤害。</summary>
    Magical = 2,

    /// <summary>无属性（暗属性）伤害。</summary>
    Darkness = 3,
}

/// <summary>副本机制事件的严重程度分级。</summary>
public enum TimelineEventSeverity : byte
{
    /// <summary>低威胁。</summary>
    Low = 0,

    /// <summary>中等威胁。</summary>
    Medium = 1,

    /// <summary>高威胁，需减伤或抬血覆盖。</summary>
    High = 2,

    /// <summary>致死级机制。</summary>
    Lethal = 3,
}

/// <summary>
/// 副本时间轴中的单条机制事件纯值：记录唯一标识、相对时间偏移、技能 ID、读条与命中时刻、机制分类与标签。
/// </summary>
public sealed record TimelineEncounterEvent
{
    /// <summary>构造一条副本机制事件；标签列表会被复制为不可变副本。</summary>
    public TimelineEncounterEvent(
        string id,
        long offsetMs,
        uint actionId,
        string? name,
        long castMs,
        long impactOffsetMs,
        TimelineEncounterEventKind kind,
        TimelineDamageType damageType,
        TimelineEventSeverity severity,
        string? phaseId = null,
        bool skippable = false,
        IReadOnlyList<string>? tags = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentOutOfRangeException.ThrowIfNegative(offsetMs);
        ArgumentOutOfRangeException.ThrowIfNegative(castMs);
        ArgumentOutOfRangeException.ThrowIfNegative(impactOffsetMs);
        if (!Enum.IsDefined(kind))
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Invalid encounter event kind.");
        if (!Enum.IsDefined(damageType))
            throw new ArgumentOutOfRangeException(nameof(damageType), damageType, "Invalid damage type.");
        if (!Enum.IsDefined(severity))
            throw new ArgumentOutOfRangeException(nameof(severity), severity, "Invalid event severity.");

        Id = id;
        OffsetMs = offsetMs;
        ActionId = actionId;
        Name = name;
        CastMs = castMs;
        ImpactOffsetMs = impactOffsetMs;
        Kind = kind;
        DamageType = damageType;
        Severity = severity;
        PhaseId = string.IsNullOrWhiteSpace(phaseId) ? null : phaseId;
        Skippable = skippable;
        Tags = tags is null ? [] : Array.AsReadOnly(tags.ToArray());
    }

    private readonly IReadOnlyList<uint> _actionIds = [];
    private readonly IReadOnlyDictionary<string, string>? _nameI18n;

    /// <summary>与规范 <see cref="ActionId"/> 表示同一机制分支的可选技能 ID。</summary>
    public IReadOnlyList<uint> ActionIds
    {
        get => _actionIds;
        init => _actionIds = value is null || value.Count == 0 ? [] : Array.AsReadOnly(value.ToArray());
    }

    /// <summary>判断技能 ID 是否为此事件的规范 ID 或互斥变体 ID。</summary>
    public bool MatchesActionId(uint actionId)
    {
        if (ActionId == actionId)
            return true;
        var aliases = ActionIds;
        for (var i = 0; i < aliases.Count; i++)
        {
            if (aliases[i] == actionId)
                return true;
        }
        return false;
    }

    /// <summary>事件唯一标识。</summary>
    public string Id { get; }

    /// <summary>事件相对所属阶段（或战斗起点）的时间偏移（毫秒）。</summary>
    public long OffsetMs { get; }

    /// <summary>关联的游戏技能 ID（0 表示无特定技能 ID）。</summary>
    public uint ActionId { get; }

    /// <summary>可选人读名称。</summary>
    public string? Name { get; }

    /// <summary>可选多语言名称映射（键为语言标识，如 <c>zh-CN</c>、<c>en</c>）。</summary>
    public IReadOnlyDictionary<string, string>? NameI18n
    {
        get => _nameI18n;
        init => _nameI18n = TimelineLocale.NormalizeOptionalMap(value);
    }

    /// <summary>按指定语言解析事件展示名，缺失时依次回退 <c>en</c>、<c>zh-CN</c>、<see cref="Name"/> 与 <see cref="Id"/>。</summary>
    public string GetDisplayName(string? lang)
        => TimelineLocale.Resolve(NameI18n, string.IsNullOrWhiteSpace(Name) ? Id : Name, lang);

    /// <summary>读条时长（毫秒，0 表示瞬发或未知）。</summary>
    public long CastMs { get; }

    /// <summary>相对事件起点的实际判定命中偏移（毫秒）。</summary>
    public long ImpactOffsetMs { get; }

    /// <summary>相对阶段或全局起点的命中时刻；缺少实测延迟时按读条结束估计。</summary>
    public long ImpactAtMs => OffsetMs + Math.Min(long.MaxValue - OffsetMs, ImpactOffsetMs > 0 ? ImpactOffsetMs : CastMs);

    /// <summary>机制分类。</summary>
    public TimelineEncounterEventKind Kind { get; }

    /// <summary>伤害属性。</summary>
    public TimelineDamageType DamageType { get; }

    /// <summary>严重程度。</summary>
    public TimelineEventSeverity Severity { get; }

    /// <summary>所属阶段 ID；null 表示位于顶层全局轴。</summary>
    public string? PhaseId { get; }

    /// <summary>是否可能因击杀速度跳过。</summary>
    public bool Skippable { get; }

    /// <summary>附加标签集合。</summary>
    public IReadOnlyList<string> Tags { get; }

    /// <summary>可选近战身位锁定元数据；null 表示该事件不附带显式身位锁窗。</summary>
    public TimelineEventPositionalLock? PositionalLock { get; init; }

    /// <summary>按值比较副本机制事件及集合字段。</summary>
    public bool Equals(TimelineEncounterEvent? other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (other is null)
            return false;

        if (!string.Equals(Id, other.Id, StringComparison.Ordinal)
            || OffsetMs != other.OffsetMs
            || ActionId != other.ActionId
            || !string.Equals(Name, other.Name, StringComparison.Ordinal)
            || CastMs != other.CastMs
            || ImpactOffsetMs != other.ImpactOffsetMs
            || Kind != other.Kind
            || DamageType != other.DamageType
            || Severity != other.Severity
            || !string.Equals(PhaseId, other.PhaseId, StringComparison.Ordinal)
            || Skippable != other.Skippable
            || PositionalLock != other.PositionalLock)
        {
            return false;
        }

        if (Tags.Count != other.Tags.Count || ActionIds.Count != other.ActionIds.Count)
            return false;
        for (var i = 0; i < Tags.Count; i++)
        {
            if (!string.Equals(Tags[i], other.Tags[i], StringComparison.Ordinal))
                return false;
        }
        for (var i = 0; i < ActionIds.Count; i++)
        {
            if (ActionIds[i] != other.ActionIds[i])
                return false;
        }

        return TimelineLocale.MapsEqual(NameI18n, other.NameI18n);
    }

    /// <summary>计算副本机制事件及集合字段的值哈希。</summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Id, StringComparer.Ordinal);
        hash.Add(OffsetMs);
        hash.Add(ActionId);
        hash.Add(Name, StringComparer.Ordinal);
        hash.Add(CastMs);
        hash.Add(ImpactOffsetMs);
        hash.Add(Kind);
        hash.Add(DamageType);
        hash.Add(Severity);
        hash.Add(PhaseId, StringComparer.Ordinal);
        hash.Add(Skippable);
        hash.Add(PositionalLock);
        for (var i = 0; i < Tags.Count; i++)
            hash.Add(Tags[i], StringComparer.Ordinal);
        for (var i = 0; i < ActionIds.Count; i++)
            hash.Add(ActionIds[i]);
        TimelineLocale.AddMapHash(ref hash, NameI18n);
        return hash.ToHashCode();
    }
}
