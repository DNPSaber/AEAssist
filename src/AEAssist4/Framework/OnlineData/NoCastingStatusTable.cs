using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.Framework.OnlineData;

/// <summary>不可变的停手状态规则表，支持结构化 JSON 与旧版纯 ID 数组。</summary>
[JsonConverter(typeof(NoCastingStatusTableJsonConverter))]
public sealed class NoCastingStatusTable
{
    private readonly FrozenDictionary<uint, NoCastingStatusRule> _rules;
    private readonly FrozenSet<uint> _statusIds;
    private readonly FrozenSet<uint> _holdMovementStatusIds;

    private NoCastingStatusTable(
        FrozenDictionary<uint, NoCastingStatusRule> rules,
        FrozenSet<uint> statusIds,
        FrozenSet<uint> holdMovementStatusIds)
    {
        _rules = rules;
        _statusIds = statusIds;
        _holdMovementStatusIds = holdMovementStatusIds;
    }

    /// <summary>已收录规则总数。</summary>
    public int Count => _rules.Count;

    /// <summary>表中所有停手状态 ID 集合。</summary>
    public IReadOnlySet<uint> StatusIds => _statusIds;

    /// <summary>按状态 ID 索引的全部规则。</summary>
    public IReadOnlyDictionary<uint, NoCastingStatusRule> Rules => _rules;

    /// <summary>存在期间禁止 ACR 突进/位移技能的状态 ID 集合。</summary>
    public IReadOnlySet<uint> HoldMovementStatusIds => _holdMovementStatusIds;

    /// <summary>零分配按状态 ID 查询对应停手规则。</summary>
    public bool TryGetRule(uint statusId, out NoCastingStatusRule rule) => _rules.TryGetValue(statusId, out rule);

    /// <summary>校验并冻结停手规则表。</summary>
    public static NoCastingStatusTable Create(
        IEnumerable<NoCastingStatusRule> rules,
        IEnumerable<uint>? holdMovementStatusIds = null)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var map = new Dictionary<uint, NoCastingStatusRule>();
        foreach (var rule in rules)
        {
            ValidateRule(rule);
            if (map.TryGetValue(rule.StatusId, out var existing))
            {
                if (existing != rule)
                    throw new InvalidDataException($"Conflicting stop rules for status ID {rule.StatusId}.");
                continue;
            }

            map.Add(rule.StatusId, rule);
        }

        var holdMovement = new HashSet<uint>();
        if (holdMovementStatusIds is not null)
        {
            foreach (var statusId in holdMovementStatusIds)
            {
                if (statusId == 0)
                    throw new InvalidDataException("Hold-movement status ID cannot be 0.");
                holdMovement.Add(statusId);
            }
        }

        if (map.Count == 0 && holdMovement.Count == 0)
            throw new InvalidDataException("Stop-action status rule table cannot be empty.");

        var frozenRules = map.ToFrozenDictionary();
        var frozenIds = map.Keys.ToFrozenSet();
        return new NoCastingStatusTable(frozenRules, frozenIds, holdMovement.ToFrozenSet());
    }

    internal static void ValidateRule(NoCastingStatusRule rule)
    {
        if (rule.StatusId == 0)
            throw new InvalidDataException("Status ID cannot be 0.");
        if (!Enum.IsDefined(rule.Mode))
            throw new InvalidDataException($"Invalid stop mode for status ID {rule.StatusId}.");
        if (rule.Mode == NoCastingStopMode.FullDuration && rule.LeadMs is not null)
            throw new InvalidDataException($"Full-duration status ID {rule.StatusId} cannot specify leadMs.");
        if (rule.LeadMs is < 0 or > NoCastingStatusRule.MaxLeadMs)
            throw new InvalidDataException($"leadMs for status ID {rule.StatusId} must be between 0 and {NoCastingStatusRule.MaxLeadMs}.");
        if (rule.HazardKind != NoCastingHazardKind.None)
        {
            if (!Enum.IsDefined(rule.HazardKind))
                throw new InvalidDataException($"Invalid hazard kind for status ID {rule.StatusId}.");
            if (rule.Mode != NoCastingStopMode.OnExpire)
                throw new InvalidDataException($"Hazard rules require onExpire mode for status ID {rule.StatusId}.");
            if (!float.IsFinite(rule.HazardRange) || rule.HazardRange <= 0f
                || rule.HazardRange > NoCastingStatusRule.MaxHazardRange)
                throw new InvalidDataException($"Hazard range for status ID {rule.StatusId} must be in (0, {NoCastingStatusRule.MaxHazardRange}].");
            if (rule.HazardKind == NoCastingHazardKind.FacingCone
                && (!float.IsFinite(rule.HazardHalfAngleDegrees)
                    || rule.HazardHalfAngleDegrees <= 0f
                    || rule.HazardHalfAngleDegrees >= 180f))
                throw new InvalidDataException($"Hazard half-angle for status ID {rule.StatusId} must be in (0, 180).");
        }
        else if (rule.HazardRange != 0f || rule.HazardHalfAngleDegrees != 0f)
        {
            throw new InvalidDataException($"Hazard geometry for status ID {rule.StatusId} requires a hazard kind.");
        }
    }
}

/// <summary>解析结构化停手规则 JSON（支持对象分类格式与旧版数组/混合数组格式）。</summary>
internal sealed class NoCastingStatusTableJsonConverter : JsonConverter<NoCastingStatusTable>
{
    public override NoCastingStatusTable Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        List<NoCastingStatusRule> rules;
        List<uint> holdMovement;
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            (rules, holdMovement) = ReadStructuredObject(ref reader);
        }
        else if (reader.TokenType == JsonTokenType.StartArray)
        {
            rules = ReadArray(ref reader, defaultMode: NoCastingStopMode.FullDuration, allowExplicitMode: true);
            holdMovement = [];
        }
        else
        {
            throw new JsonException("Expected JSON object or array for NoCastingStatusTable.");
        }

        return NoCastingStatusTable.Create(rules, holdMovement);
    }

    public override void Write(Utf8JsonWriter writer, NoCastingStatusTable value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();

        writer.WritePropertyName("fullDuration");
        writer.WriteStartArray();
        foreach (var rule in value.Rules.Values.Where(static r => r.Mode == NoCastingStopMode.FullDuration).OrderBy(static r => r.StatusId))
        {
            if (!rule.HoldMovement)
            {
                writer.WriteNumberValue(rule.StatusId);
                continue;
            }

            writer.WriteStartObject();
            writer.WriteNumber("id", rule.StatusId);
            writer.WriteBoolean("holdMovement", true);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WritePropertyName("onExpire");
        writer.WriteStartArray();
        foreach (var rule in value.Rules.Values.Where(static r => r.Mode == NoCastingStopMode.OnExpire).OrderBy(static r => r.StatusId))
        {
            if (rule.LeadMs is null && !rule.HasHazard && !rule.HoldMovement)
            {
                writer.WriteNumberValue(rule.StatusId);
                continue;
            }

            writer.WriteStartObject();
            writer.WriteNumber("id", rule.StatusId);
            if (rule.LeadMs is { } leadMs)
                writer.WriteNumber("leadMs", leadMs);
            if (rule.HoldMovement)
                writer.WriteBoolean("holdMovement", true);
            if (rule.HasHazard)
            {
                writer.WritePropertyName("hazard");
                writer.WriteStartObject();
                writer.WriteString("kind",
                    rule.HazardKind == NoCastingHazardKind.FacingCone ? "facingCone" : "selfCircle");
                writer.WriteNumber("range", rule.HazardRange);
                if (rule.HazardKind == NoCastingHazardKind.FacingCone)
                    writer.WriteNumber("halfAngleDegrees", rule.HazardHalfAngleDegrees);
                writer.WriteEndObject();
            }
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        if (value.HoldMovementStatusIds.Count > 0)
        {
            writer.WritePropertyName("holdMovement");
            writer.WriteStartArray();
            foreach (var statusId in value.HoldMovementStatusIds.Order())
                writer.WriteNumberValue(statusId);
            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    private static (List<NoCastingStatusRule> Rules, List<uint> HoldMovementStatusIds) ReadStructuredObject(ref Utf8JsonReader reader)
    {
        var rules = new List<NoCastingStatusRule>();
        var holdMovement = new List<uint>();
        var sawFullDuration = false;
        var sawOnExpire = false;
        var sawHoldMovement = false;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
                return (rules, holdMovement);

            if (reader.TokenType != JsonTokenType.PropertyName)
                throw new JsonException("Expected property name in NoCastingStatusTable object.");

            var propertyName = reader.GetString();
            if (!reader.Read())
                throw new JsonException("Unexpected end of JSON in NoCastingStatusTable object.");

            if (string.Equals(propertyName, "fullDuration", StringComparison.OrdinalIgnoreCase))
            {
                if (sawFullDuration)
                    throw new JsonException("Duplicate fullDuration property.");
                sawFullDuration = true;
                if (reader.TokenType != JsonTokenType.StartArray)
                    throw new JsonException("Expected array for fullDuration.");
                rules.AddRange(ReadArray(ref reader, NoCastingStopMode.FullDuration, allowExplicitMode: false));
            }
            else if (string.Equals(propertyName, "onExpire", StringComparison.OrdinalIgnoreCase))
            {
                if (sawOnExpire)
                    throw new JsonException("Duplicate onExpire property.");
                sawOnExpire = true;
                if (reader.TokenType != JsonTokenType.StartArray)
                    throw new JsonException("Expected array for onExpire.");
                rules.AddRange(ReadArray(ref reader, NoCastingStopMode.OnExpire, allowExplicitMode: false));
            }
            else if (string.Equals(propertyName, "holdMovement", StringComparison.OrdinalIgnoreCase))
            {
                if (sawHoldMovement)
                    throw new JsonException("Duplicate holdMovement property.");
                sawHoldMovement = true;
                if (reader.TokenType != JsonTokenType.StartArray)
                    throw new JsonException("Expected array for holdMovement.");
                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.EndArray)
                        break;
                    if (reader.TokenType != JsonTokenType.Number || !reader.TryGetUInt32(out var statusId))
                        throw new JsonException("Expected uint status ID in holdMovement array.");
                    holdMovement.Add(statusId);
                }
            }
            else
            {
                throw new JsonException($"Unknown NoCastingStatusTable property: {propertyName}.");
            }
        }

        throw new JsonException("Unterminated NoCastingStatusTable object.");
    }

    private static List<NoCastingStatusRule> ReadArray(ref Utf8JsonReader reader, NoCastingStopMode defaultMode, bool allowExplicitMode)
    {
        var rules = new List<NoCastingStatusRule>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
                return rules;

            if (reader.TokenType == JsonTokenType.Number)
            {
                if (!reader.TryGetUInt32(out var id))
                    throw new JsonException("Invalid uint status ID.");
                rules.Add(new NoCastingStatusRule(id, defaultMode));
            }
            else if (reader.TokenType == JsonTokenType.StartObject)
            {
                rules.Add(ReadRuleObject(ref reader, defaultMode, allowExplicitMode));
            }
            else
            {
                throw new JsonException("Expected uint or rule object in NoCastingStatusTable array.");
            }
        }

        throw new JsonException("Unterminated NoCastingStatusTable array.");
    }

    private static NoCastingStatusRule ReadRuleObject(ref Utf8JsonReader reader, NoCastingStopMode defaultMode, bool allowExplicitMode)
    {
        uint? id = null;
        NoCastingStopMode? explicitMode = null;
        int? leadMs = null;
        NoCastingHazardKind hazardKind = NoCastingHazardKind.None;
        var hazardRange = 0f;
        var hazardHalfAngle = 0f;
        var hazardSeen = false;
        var holdMovement = false;
        var holdMovementSeen = false;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (id is null)
                    throw new JsonException("Rule object is missing required 'id' property.");

                var mode = explicitMode ?? defaultMode;
                var rule = new NoCastingStatusRule(id.Value, mode, leadMs)
                {
                    HazardKind = hazardKind,
                    HazardRange = hazardRange,
                    HazardHalfAngleDegrees = hazardHalfAngle,
                    HoldMovement = holdMovement
                };
                NoCastingStatusTable.ValidateRule(rule);
                return rule;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
                throw new JsonException("Expected property name in rule object.");

            var propertyName = reader.GetString();
            if (!reader.Read())
                throw new JsonException("Unexpected end of JSON in rule object.");

            if (string.Equals(propertyName, "id", StringComparison.OrdinalIgnoreCase))
            {
                if (id is not null || reader.TokenType != JsonTokenType.Number || !reader.TryGetUInt32(out var parsedId))
                    throw new JsonException("Invalid 'id' property in rule object.");
                id = parsedId;
            }
            else if (string.Equals(propertyName, "leadMs", StringComparison.OrdinalIgnoreCase))
            {
                if (leadMs is not null)
                    throw new JsonException("Duplicate 'leadMs' property in rule object.");
                if (reader.TokenType == JsonTokenType.Null)
                    continue;
                if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out var parsedLeadMs))
                    throw new JsonException("Invalid 'leadMs' property in rule object.");
                leadMs = parsedLeadMs;
            }
            else if (string.Equals(propertyName, "mode", StringComparison.OrdinalIgnoreCase))
            {
                if (!allowExplicitMode)
                    throw new JsonException("Rule objects inside grouped arrays cannot override 'mode'.");
                if (explicitMode is not null || reader.TokenType != JsonTokenType.String)
                    throw new JsonException("Invalid 'mode' property in rule object.");
                var modeText = reader.GetString();
                explicitMode = ParseStopMode(modeText);
            }
            else if (string.Equals(propertyName, "note", StringComparison.OrdinalIgnoreCase))
            {
                if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.Null))
                    throw new JsonException("Invalid 'note' property in rule object.");
            }
            else if (string.Equals(propertyName, "hazard", StringComparison.OrdinalIgnoreCase))
            {
                if (hazardSeen || reader.TokenType != JsonTokenType.StartObject)
                    throw new JsonException("Invalid 'hazard' property in rule object.");
                hazardSeen = true;
                ReadHazard(ref reader, out hazardKind, out hazardRange, out hazardHalfAngle);
            }
            else if (string.Equals(propertyName, "holdMovement", StringComparison.OrdinalIgnoreCase))
            {
                if (holdMovementSeen || reader.TokenType is not (JsonTokenType.True or JsonTokenType.False))
                    throw new JsonException("Invalid 'holdMovement' property in rule object.");
                holdMovement = reader.GetBoolean();
                holdMovementSeen = true;
            }
            else
            {
                throw new JsonException($"Unknown rule object property: {propertyName}.");
            }
        }

        throw new JsonException("Unterminated rule object.");
    }

    private static NoCastingStopMode ParseStopMode(string? modeText)
    {
        if (string.Equals(modeText, "fullDuration", StringComparison.OrdinalIgnoreCase))
            return NoCastingStopMode.FullDuration;
        if (string.Equals(modeText, "onExpire", StringComparison.OrdinalIgnoreCase))
            return NoCastingStopMode.OnExpire;
        throw new JsonException($"Unknown stop mode: {modeText}.");
    }

    private static void ReadHazard(
        ref Utf8JsonReader reader,
        out NoCastingHazardKind kind,
        out float range,
        out float halfAngleDegrees)
    {
        kind = NoCastingHazardKind.None;
        range = 0f;
        halfAngleDegrees = 0f;
        var kindSeen = false;
        var rangeSeen = false;
        var halfAngleSeen = false;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (!kindSeen || !rangeSeen)
                    throw new JsonException("Hazard object requires 'kind' and 'range'.");
                return;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
                throw new JsonException("Expected property name in hazard object.");

            var propertyName = reader.GetString();
            if (!reader.Read())
                throw new JsonException("Unexpected end of JSON in hazard object.");

            if (string.Equals(propertyName, "kind", StringComparison.OrdinalIgnoreCase))
            {
                if (kindSeen || reader.TokenType != JsonTokenType.String)
                    throw new JsonException("Invalid 'kind' property in hazard object.");
                kind = ParseHazardKind(reader.GetString());
                kindSeen = true;
            }
            else if (string.Equals(propertyName, "range", StringComparison.OrdinalIgnoreCase))
            {
                if (rangeSeen || reader.TokenType != JsonTokenType.Number || !reader.TryGetSingle(out var parsedRange))
                    throw new JsonException("Invalid 'range' property in hazard object.");
                range = parsedRange;
                rangeSeen = true;
            }
            else if (string.Equals(propertyName, "halfAngleDegrees", StringComparison.OrdinalIgnoreCase))
            {
                if (halfAngleSeen || reader.TokenType != JsonTokenType.Number || !reader.TryGetSingle(out var parsedHalfAngle))
                    throw new JsonException("Invalid 'halfAngleDegrees' property in hazard object.");
                halfAngleDegrees = parsedHalfAngle;
                halfAngleSeen = true;
            }
            else
            {
                throw new JsonException($"Unknown hazard object property: {propertyName}.");
            }
        }

        throw new JsonException("Unterminated hazard object.");
    }

    private static NoCastingHazardKind ParseHazardKind(string? kindText)
    {
        if (string.Equals(kindText, "facingCone", StringComparison.OrdinalIgnoreCase))
            return NoCastingHazardKind.FacingCone;
        if (string.Equals(kindText, "selfCircle", StringComparison.OrdinalIgnoreCase))
            return NoCastingHazardKind.SelfCircle;
        throw new JsonException($"Unknown hazard kind: {kindText}.");
    }
}
