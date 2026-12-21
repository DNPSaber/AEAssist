using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

/// <summary>单场战斗中的敌方状态变化观测记录（供 <c>eventKind: "status"</c> 锚点解析）。</summary>
public sealed record EncounterStatusObservation(
    uint StatusId,
    long OffsetMs,
    long GameId = 0,
    uint? EntityDataId = null,
    bool Gained = true);

/// <summary>
/// 单场战斗的分析元数据（对齐后的绝对时间）。
/// </summary>
public sealed record EncounterAnalysisFight(
    string ReportCode,
    int FightId,
    long DurationMs,
    string? Bucket,
    IReadOnlyList<TimelineInterval> DowntimeWindows,
    IReadOnlyList<EncounterTargetability>? Targetability = null,
    IReadOnlyList<EncounterStatusObservation>? Statuses = null);

/// <summary>角色可选中边沿与同一实例最近的血量证据；GameId 仅用来查询报告。</summary>
public sealed record EncounterTargetability(long GameId, long ActorId, long Instance, long OffsetMs,
    bool Targetable, double? HpPercent, long? HpAgeMs);

/// <summary>某个 Boss 在单场战斗中的血量采样（绝对值，用于阶段切分佐证）。</summary>
public sealed record EncounterAnalysisHpSample(
    int FightIndex,
    long OffsetMs,
    double HpPercent);

/// <summary>
/// 分析包中的 Boss 摘要：身份、活跃区间、首施法与血量曲线。
/// </summary>
public sealed record EncounterAnalysisBoss(
    string? Name,
    int GameId,
    IReadOnlyList<long> ActorIds,
    int EventCount,
    int CastCount,
    long FirstMs,
    long LastMs,
    double MaxHpPercent,
    long? FirstCastMs,
    uint? FirstCastActionId,
    string? FirstCastName,
    IReadOnlyList<EncounterAnalysisHpSample> HpSamples);

/// <summary>
/// 跨日志对齐后的机制事件：同一 <c>(actionId, occurrence)</c> 在各场战斗中的绝对偏移。
/// 某个下标为 null 表示该场战斗没有观测到这条事件。
/// </summary>
public sealed record EncounterAnalysisEvent(
    uint ActionId,
    int Occurrence,
    string? Name,
    string Kind,
    string DamageType,
    string Severity,
    long CastMs,
    long ImpactOffsetMs,
    double? HpBeforePercent,
    IReadOnlyList<long?> OffsetsMs,
    IReadOnlyList<bool>? CastStarts = null)
{
    /// <summary>观测到该事件的场次中，至少命中 1 名玩家的比率（0..1）。</summary>
    public double PlayerHitPresenceRate { get; init; }

    /// <summary>观测到该事件的场次中，有团队减伤覆盖的比率（0..1）。</summary>
    public double PartyMitigationRate { get; init; }

    /// <summary>观测到该事件的场次中，有坦克单保/单减覆盖的比率（0..1）。</summary>
    public double TankMitigationRate { get; init; }

    /// <summary>观测到该事件的场次中，有 7548/7559 防击退响应的比率（0..1）。</summary>
    public double AntiKnockbackRate { get; init; }

    /// <summary>观测到该事件的场次中，有换坦（挑衅/退避主信号 + 开场 5s 后盾姿次级佐证）的比率（0..1）。</summary>
    public double TankSwapRate { get; init; }

    /// <summary>跨场次玩家受击去重目标数的中位数。</summary>
    public double MedianPlayerHitCount { get; init; }

    /// <summary>跨场次最高未减伤单次伤害占目标最大生命值之比（0..N）。</summary>
    public double MaxUnmitigatedRatio { get; init; }

    /// <summary>跨场次观测到有效防击退响应的场次数。</summary>
    public int AntiKnockbackFightCount { get; init; }

    /// <summary>是否观测到坦克受击或被施加坦克 debuff。</summary>
    public bool HasTankDebuffOrHit { get; init; }

    /// <summary>观测到该事件的场次中，命中坦克或施加坦克 debuff 的比率（0..1）。</summary>
    public double TankHitOrDebuffRate { get; init; }

    /// <summary>元数据或跳伤是否指示流血机制。</summary>
    public bool IsBleedMetadata { get; init; }

    /// <summary>聚合后的伤害波次数。</summary>
    public int WaveCount { get; init; } = 1;

    /// <summary>单场归一化附带的标签（如 <c>hits:8</c>）。</summary>
    public IReadOnlyList<string>? Tags { get; init; }
}

/// <summary>
/// 供作者（人或 AI）选用阶段切点的候选锚点，只描述可观测事实，不携带任何阶段猜测。
/// </summary>
public sealed record EncounterAnalysisCandidate(
    string Kind,
    string Label,
    long OffsetMs,
    uint? ActionId,
    string? ActionName,
    string? Note);

/// <summary>
/// <c>analyze-encounter</c> 的输出：一份自包含、可离线复现的分析包。
/// 它只包含机械统计与对齐结果，阶段划分由 <c>compose-encounter</c> 依据作者编写的阶段规格决定。
/// </summary>
public sealed record EncounterAnalysisDocument(
    string Schema,
    string EncounterId,
    string Title,
    uint? TerritoryId,
    uint? ContentId,
    int? FflogsEncounterId,
    int? ZoneId,
    string? Patch,
    long LengthMs,
    double StableTimeStdDevMs,
    double DivergentTimeStdDevMs,
    IReadOnlyList<TimelineSegment> Segments,
    IReadOnlyList<TimelineTarget> Targets,
    IReadOnlyList<EncounterAnalysisFight> Fights,
    IReadOnlyList<EncounterAnalysisBoss> Bosses,
    IReadOnlyList<EncounterAnalysisCandidate> Candidates,
    IReadOnlyList<EncounterAnalysisEvent> Events,
    IReadOnlyList<EncounterUnresolvedEntry> Unresolved)
{
    /// <summary>分析包 schema 标识。</summary>
    public const string SchemaId = "aeassist4-encounter-analysis-v1";

    /// <summary>是否基于含玩家防御施法的 v2 日志生成了 4 信号玩家响应遥测。</summary>
    public bool HasPlayerResponseTelemetry { get; init; }
}

/// <summary>
/// 阶段规格中的阶段起点：按技能首次出现（<c>actionId</c> + <c>occurrence</c>），按效果/状态锚定（<c>eventKind</c>），
/// 或按绝对时间吸附到最近的一条已观测事件（<c>atMs</c> + <c>toleranceMs</c>）。
/// 阶段锚点必须与进入该阶段的转移触发时刻重合，因为运行时会重置阶段时钟。
/// </summary>
public sealed record EncounterPhaseAnchor(
    uint? ActionId = null,
    int? Occurrence = null,
    long? AtMs = null,
    long? ToleranceMs = null,
    long? RetirementGameId = null,
    string? EventKind = null,
    uint? StatusId = null,
    uint? EntityDataId = null,
    bool Optional = false);

/// <summary>阶段规格中的一条转移边（<c>kind</c> 决定使用哪些字段）。</summary>
public sealed record EncounterTriggerSpec(
    string Kind,
    long? AtMs = null,
    double? HpPercent = null,
    uint? ActionId = null,
    bool? Targetable = null,
    string? VariableName = null,
    string? VariableValue = null,
    uint? BnpcNameId = null,
    IReadOnlyList<EncounterTriggerSpec>? Children = null,
    int? Occurrence = null,
    uint? EntityDataId = null)
{
    public string? Stage { get; init; }
    public uint? NameId { get; init; }
    public bool? AllCleared { get; init; }
    public string? Text { get; init; }
    public uint? YellId { get; init; }
    public uint? StatusId { get; init; }
    public bool? Gained { get; init; }
    public uint? MinStacks { get; init; }
    public uint? IconId { get; init; }
    public uint? TetherId { get; init; }
    public bool? Active { get; init; }
    public byte? Index { get; init; }
    public uint? State { get; init; }
    public uint? UpdateId { get; init; }
    public uint? Param1 { get; init; }
    public ushort? TimelineId { get; init; }
    public byte? WeatherId { get; init; }
}

/// <summary>
/// 阶段规格中的一条转移边。备用锚点迟到时，EntryOffsetMs 表示目标阶段已经过去的时间。
/// </summary>
public sealed record EncounterPhaseTransitionSpec(
    string To,
    EncounterTriggerSpec Trigger,
    int Priority = 0,
    long EntryOffsetMs = 0);

/// <summary>阶段规格中的单个阶段：ID、显示名、起点、作者理由、乱序池分组、显式保留技能与转移边。</summary>
public sealed record EncounterPhaseSpecPhase(
    string Id,
    string? Name = null,
    string? Rationale = null,
    EncounterPhaseAnchor? Start = null,
    IReadOnlyList<EncounterPhaseTransitionSpec>? Transitions = null,
    bool? Reentrant = null,
    long? WindowGameId = null,
    IReadOnlyList<long>? WindowGameIds = null,
    string? Pool = null,
    uint[]? KeepActions = null,
    bool Optional = false,
    uint[]? ExcludeActions = null);

/// <summary>
/// 作者（人或 AI）编写的阶段规格：只声明阶段边界与跳转条件，事件、同步点与停手窗由脚本机械推导。
/// </summary>
public sealed record EncounterPhaseSpecDocument(
    int SchemaVersion,
    string EncounterId,
    IReadOnlyList<EncounterPhaseSpecPhase> Phases,
    string? Title = null,
    string? Author = null,
    string? Notes = null,
    uint[]? ExcludeActions = null);

/// <summary>分析包与阶段规格共用的 JSON 序列化设置（camelCase、省略 null、中文不转义）。</summary>
public static class EncounterAuthoringJson
{
    /// <summary>写入用设置。</summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>把对象序列化为 JSON 文本。</summary>
    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    /// <summary>
    /// 读取机制名覆盖表（<c>{"11475": "家长会·风"}</c>）：只取“数字键 → 非空字符串”的条目，
    /// <c>_source</c> 之类的说明键忽略。
    /// </summary>
    public static IReadOnlyDictionary<uint, string> LoadNameOverrides(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new FormatException($"name override file '{path}' must be a JSON object.");

        var result = new Dictionary<uint, string>();
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (!uint.TryParse(property.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var actionId))
                continue;

            var name = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
            if (!string.IsNullOrWhiteSpace(name))
                result[actionId] = name.Trim();
        }

        return result;
    }

    /// <summary>从 JSON 文本反序列化；空文档或格式错误抛出 <see cref="JsonException"/>。</summary>
    public static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Options)
        ?? throw new JsonException($"Empty or invalid JSON for {typeof(T).Name}.");
}
