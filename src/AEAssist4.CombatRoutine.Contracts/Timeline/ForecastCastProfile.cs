using System.Collections.Frozen;
using System.Text.Json;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>Script-bound action classification. Timing comes from live hostile casts.</summary>
public sealed class ForecastCastProfile
{
    private readonly FrozenDictionary<uint, ForecastWindowKind> _actions;

    private ForecastCastProfile(string scriptHash, Dictionary<uint, ForecastWindowKind> actions)
    {
        ScriptHash = scriptHash;
        _actions = actions.ToFrozenDictionary();
    }

    /// <summary>Digest of the encounter script group in the same pack.</summary>
    public string ScriptHash { get; }

    /// <summary>Count of distinct script or timeline action IDs.</summary>
    public int Count => _actions.Count;

    /// <summary>Unclassified casts provide timing only.</summary>
    public ForecastWindowKind Classify(uint actionId) =>
        _actions.GetValueOrDefault(actionId, ForecastWindowKind.ObservedCast);

    internal static ForecastCastProfile? Parse(JsonElement root, string origin, List<ForecastAnnotationIssue> errors)
    {
        if (!root.TryGetProperty("liveCasts", out var element))
            return null;

        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty("scriptHash", out var hash)
            || hash.ValueKind != JsonValueKind.String
            || hash.GetString() is not { Length: 64 } digest || !digest.All(Uri.IsHexDigit))
        {
            errors.Add(new("FORECAST-SCHEMA", $"{origin}: liveCasts requires a 64-hex scriptHash."));
            return null;
        }

        var actions = new Dictionary<uint, ForecastWindowKind>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in element.EnumerateObject())
        {
            if (!names.Add(field.Name))
            {
                errors.Add(new("FORECAST-SCHEMA", $"{origin}: duplicate liveCasts.{field.Name}."));
                continue;
            }

            if (field.Name == "scriptHash")
                continue;

            var kind = field.Name switch
            {
                "damage" => ForecastWindowKind.Damage,
                "area" => ForecastWindowKind.Hazard,
                "knockback" => ForecastWindowKind.Move,
                "cast" => ForecastWindowKind.ObservedCast,
                _ => (ForecastWindowKind?)null,
            };
            if (kind is null)
            {
                errors.Add(new("FORECAST-UNKNOWN-FIELD", $"{origin}: unknown liveCasts field '{field.Name}'."));
                continue;
            }

            if (field.Value.ValueKind != JsonValueKind.Array)
            {
                errors.Add(new("FORECAST-SCHEMA", $"{origin}: liveCasts.{field.Name} must be an array of action IDs."));
                continue;
            }

            foreach (var id in field.Value.EnumerateArray())
            {
                if (id.ValueKind != JsonValueKind.Number || !id.TryGetUInt32(out var value) || value == 0
                    || !actions.TryAdd(value, kind.Value))
                {
                    errors.Add(new("FORECAST-RANGE", $"{origin}: liveCasts.{field.Name} contains an invalid or duplicate action ID."));
                    break;
                }
            }
        }

        return new ForecastCastProfile(digest, actions);
    }
}
