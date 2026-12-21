using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

/// <summary>FFLogs 站点区域。</summary>
public enum FflogsSiteRealm : byte
{
    /// <summary>国际服（www.fflogs.com）。</summary>
    Global = 0,

    /// <summary>国服（cn.fflogs.com）。</summary>
    Cn = 1,
}

/// <summary>按击杀时长分桶的样本类别。</summary>
public enum KillTimeBucket : byte
{
    /// <summary>快速击杀桶（P5–P15）。</summary>
    Fast = 0,

    /// <summary>中位击杀桶（P40–P60）。</summary>
    Median = 1,

    /// <summary>慢速击杀桶（P85–P95）。</summary>
    Slow = 2,
}

/// <summary>指定的报告战斗引用（<c>code:fightId</c>）。</summary>
public sealed record ReportFightRef(string ReportCode, int FightId, KillTimeBucket? BucketHint = null);

/// <summary>单场战斗日志中的 Actor 元数据。</summary>
public sealed record FflogsEncounterActor(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("gameID")] long GameId,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("subType")] string? SubType);

/// <summary>单场战斗日志中的事件记录，兼容扁平缓存字段与 FFLogs GraphQL 原始嵌套字段。</summary>
public sealed record FflogsEncounterEvent
{
    [JsonPropertyName("timestamp")]
    public long Timestamp { get; init; }

    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    [JsonPropertyName("sourceID")]
    public long? SourceId { get; init; }

    [JsonPropertyName("targetID")]
    public long? TargetId { get; init; }

    [JsonPropertyName("sourceInstance")]
    public long? SourceInstance { get; init; }

    [JsonPropertyName("targetInstance")]
    public long? TargetInstance { get; init; }

    [JsonPropertyName("abilityGameID")]
    public uint? AbilityGameId { get; init; }

    [JsonPropertyName("abilityName")]
    public string? AbilityName { get; init; }

    [JsonPropertyName("abilityType")]
    public string? AbilityType { get; init; }

    [JsonPropertyName("ability")]
    public FflogsAbilityRef? Ability { get; init; }

    [JsonPropertyName("amount")]
    public long? Amount { get; init; }

    [JsonPropertyName("unmitigatedAmount")]
    public long? UnmitigatedAmount { get; init; }

    [JsonPropertyName("packetID")]
    public long? PacketId { get; init; }

    [JsonPropertyName("targetable")]
    public long? Targetable { get; init; }

    [JsonPropertyName("weatherID")]
    public byte? WeatherId { get; init; }

    [JsonPropertyName("tick")]
    public bool? Tick { get; init; }

    [JsonPropertyName("knockback")]
    public bool? Knockback { get; init; }

    [JsonPropertyName("sourceHitPoints")]
    public long? SourceHitPoints { get; init; }

    [JsonPropertyName("sourceMaxHitPoints")]
    public long? SourceMaxHitPoints { get; init; }

    [JsonPropertyName("targetHitPoints")]
    public long? TargetHitPoints { get; init; }

    [JsonPropertyName("targetMaxHitPoints")]
    public long? TargetMaxHitPoints { get; init; }

    [JsonPropertyName("sourceResources")]
    public FflogsResourceSnapshot? SourceResources { get; init; }

    [JsonPropertyName("targetResources")]
    public FflogsResourceSnapshot? TargetResources { get; init; }

    /// <summary>解析统一技能 ID（优先扁平字段，其次嵌套 ability.guid）。</summary>
    [JsonIgnore]
    public uint ResolvedAbilityId => AbilityGameId ?? Ability?.Guid ?? 0u;

    /// <summary>解析统一技能名。</summary>
    [JsonIgnore]
    public string? ResolvedAbilityName => AbilityName ?? Ability?.Name;

    /// <summary>解析统一技能伤害属性文本/编号。</summary>
    [JsonIgnore]
    public string? ResolvedAbilityType => AbilityType ?? Ability?.TypeText;

    /// <summary>解析来源当前血量。</summary>
    [JsonIgnore]
    public long? ResolvedSourceHp => SourceHitPoints ?? SourceResources?.HitPoints;

    /// <summary>解析来源最大血量。</summary>
    [JsonIgnore]
    public long? ResolvedSourceMaxHp => SourceMaxHitPoints ?? SourceResources?.MaxHitPoints;

    /// <summary>解析目标当前血量。</summary>
    [JsonIgnore]
    public long? ResolvedTargetHp => TargetHitPoints ?? TargetResources?.HitPoints;

    /// <summary>解析目标最大血量。</summary>
    [JsonIgnore]
    public long? ResolvedTargetMaxHp => TargetMaxHitPoints ?? TargetResources?.MaxHitPoints;
}

/// <summary>FFLogs 嵌套技能描述。</summary>
public sealed record FflogsAbilityRef(
    [property: JsonPropertyName("guid")] uint Guid,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("type")] JsonElement? Type)
{
    /// <summary>
    /// 技能类型文本：FFLogs v2 将类型编码为数字（1/128=物理、64/1024=魔法、32=暗），
    /// 部分导出也可能是字符串；统一转成文本以复用伤害属性解析。
    /// </summary>
    [JsonIgnore]
    public string? TypeText => Type switch
    {
        { ValueKind: JsonValueKind.Number } element => element.GetRawText(),
        { ValueKind: JsonValueKind.String } element => element.GetString(),
        _ => null,
    };
}

/// <summary>FFLogs 嵌套资源快照（血量与位置）。</summary>
public sealed record FflogsResourceSnapshot(
    [property: JsonPropertyName("hitPoints")] long? HitPoints,
    [property: JsonPropertyName("maxHitPoints")] long? MaxHitPoints);

/// <summary>单场完整战斗样本（可直接序列化至 `--cache-dir` 实现零网络确定性复现）。</summary>
public sealed record FflogsCachedFightBundle
{
    /// <summary>当前支持的缓存 schema 版本（v2 起包含玩家防御/换坦/防击退施法流）。</summary>
    public const int CurrentCacheSchemaVersion = 2;

    [JsonPropertyName("cacheSchemaVersion")]
    public int CacheSchemaVersion { get; init; }

    [JsonPropertyName("reportCode")]
    public string ReportCode { get; init; } = string.Empty;

    [JsonPropertyName("fightId")]
    public int FightId { get; init; }

    [JsonPropertyName("encounterId")]
    public int EncounterId { get; init; }

    [JsonPropertyName("encounterName")]
    public string? EncounterName { get; init; }

    [JsonPropertyName("zoneId")]
    public int? ZoneId { get; init; }

    [JsonPropertyName("startTime")]
    public long StartTime { get; init; }

    [JsonPropertyName("endTime")]
    public long EndTime { get; init; }

    [JsonPropertyName("kill")]
    public bool Kill { get; init; } = true;

    [JsonPropertyName("bucket")]
    public string? Bucket { get; init; }

    [JsonPropertyName("actors")]
    public IReadOnlyList<FflogsEncounterActor> Actors { get; init; } = [];

    [JsonPropertyName("events")]
    public IReadOnlyList<FflogsEncounterEvent> Events { get; init; } = [];

    /// <summary>整场战斗总时长（毫秒）。</summary>
    [JsonIgnore]
    public long DurationMs => Math.Max(0L, EndTime - StartTime);
}
