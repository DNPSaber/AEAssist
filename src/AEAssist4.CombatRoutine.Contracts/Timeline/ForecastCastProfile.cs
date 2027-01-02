using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>Script-bound action classification. Timing comes from live hostile casts.</summary>
public sealed class ForecastCastProfile
{
    private readonly FrozenDictionary<uint, ForecastWindowKind> _actions;

    private ForecastCastProfile(string contentHash, Dictionary<uint, ForecastWindowKind> actions)
    {
        ContentHash = contentHash;
        _actions = actions.ToFrozenDictionary();
    }

    /// <summary>Semantic SHA-256 digest of the classified action sets (cast/area/damage/knockback).</summary>
    public string ContentHash { get; }

    /// <summary>Count of distinct script or timeline action IDs.</summary>
    public int Count => _actions.Count;

    /// <summary>Unclassified casts provide timing only.</summary>
    public ForecastWindowKind Classify(uint actionId) =>
        _actions.GetValueOrDefault(actionId, ForecastWindowKind.ObservedCast);

    /// <summary>Compute the canonical lowercase SHA-256 hex digest over the four sorted, deduplicated, non-zero action ID sets.</summary>
    public static string ComputeContentHash(
        IEnumerable<uint> cast,
        IEnumerable<uint> area,
        IEnumerable<uint> damage,
        IEnumerable<uint> knockback)
    {
        ArgumentNullException.ThrowIfNull(cast);
        ArgumentNullException.ThrowIfNull(area);
        ArgumentNullException.ThrowIfNull(damage);
        ArgumentNullException.ThrowIfNull(knockback);

        var sb = new StringBuilder(128);
        sb.Append("{\"cast\":[");
        AppendSortedIds(sb, cast);
        sb.Append("],\"area\":[");
        AppendSortedIds(sb, area);
        sb.Append("],\"damage\":[");
        AppendSortedIds(sb, damage);
        sb.Append("],\"knockback\":[");
        AppendSortedIds(sb, knockback);
        sb.Append("]}");

        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static void AppendSortedIds(StringBuilder sb, IEnumerable<uint> source)
    {
        var sorted = new SortedSet<uint>();
        foreach (var id in source)
        {
            if (id != 0)
                sorted.Add(id);
        }

        var first = true;
        foreach (var id in sorted)
        {
            if (!first)
                sb.Append(',');
            first = false;
            sb.Append(id);
        }
    }

    internal static ForecastCastProfile? Parse(JsonElement root, string origin, List<ForecastAnnotationIssue> errors)
    {
        if (!root.TryGetProperty("liveCasts", out var element))
            return null;

        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty("contentHash", out var hash)
            || hash.ValueKind != JsonValueKind.String
            || hash.GetString() is not { Length: 64 } digest || !digest.All(Uri.IsHexDigit))
        {
            errors.Add(new("FORECAST-SCHEMA", $"{origin}: liveCasts requires a 64-hex contentHash."));
            return null;
        }

        var actions = new Dictionary<uint, ForecastWindowKind>();
        var castIds = new List<uint>();
        var areaIds = new List<uint>();
        var damageIds = new List<uint>();
        var knockbackIds = new List<uint>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var hasError = false;
        foreach (var field in element.EnumerateObject())
        {
            if (!names.Add(field.Name))
            {
                errors.Add(new("FORECAST-SCHEMA", $"{origin}: duplicate liveCasts.{field.Name}."));
                hasError = true;
                continue;
            }

            if (field.Name == "contentHash")
                continue;

            var (kind, targetList) = field.Name switch
            {
                "damage" => ((ForecastWindowKind?)ForecastWindowKind.Damage, damageIds),
                "area" => ((ForecastWindowKind?)ForecastWindowKind.Hazard, areaIds),
                "knockback" => ((ForecastWindowKind?)ForecastWindowKind.Move, knockbackIds),
                "cast" => ((ForecastWindowKind?)ForecastWindowKind.ObservedCast, castIds),
                _ => ((ForecastWindowKind?)null, null),
            };
            if (kind is null || targetList is null)
            {
                errors.Add(new("FORECAST-UNKNOWN-FIELD", $"{origin}: unknown liveCasts field '{field.Name}'."));
                hasError = true;
                continue;
            }

            if (field.Value.ValueKind != JsonValueKind.Array)
            {
                errors.Add(new("FORECAST-SCHEMA", $"{origin}: liveCasts.{field.Name} must be an array of action IDs."));
                hasError = true;
                continue;
            }

            foreach (var id in field.Value.EnumerateArray())
            {
                if (id.ValueKind != JsonValueKind.Number || !id.TryGetUInt32(out var value) || value == 0
                    || !actions.TryAdd(value, kind.Value))
                {
                    errors.Add(new("FORECAST-RANGE", $"{origin}: liveCasts.{field.Name} contains an invalid or duplicate action ID."));
                    hasError = true;
                    break;
                }
                targetList.Add(value);
            }
        }

        if (hasError)
            return null;

        var computed = ComputeContentHash(castIds, areaIds, damageIds, knockbackIds);
        if (!string.Equals(digest, computed, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(new("FORECAST-HASH", $"{origin}: liveCasts.contentHash mismatch (expected {computed}, actual {digest})."));
            return null;
        }

        return new ForecastCastProfile(computed, actions);
    }
}
