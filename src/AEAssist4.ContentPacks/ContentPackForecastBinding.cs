using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ContentPacks;

/// <summary>Identity of a live cast profile that has no companion encounter axis.</summary>
public static class ContentPackForecastBinding
{
    /// <summary>Namespace for script-only forecasts.</summary>
    public static string ScriptId(string dutyKey) => "ecs-" + dutyKey;

    /// <summary>Compact index key. The document also binds the complete digest.</summary>
    public static string ScriptRevision(string groupHash) => ContentPackPathPolicy.IsSha256Hex(groupHash)
        ? groupHash[..16] : throw new ArgumentException("Invalid script group digest.", nameof(groupHash));

    /// <summary>Script-only forecasts stay in their encounter script bucket.</summary>
    public static bool IsScriptOnly(ContentPackEntry entry) =>
        entry.Role == ContentPackRoles.Forecast && entry.EncounterId == ScriptId(entry.DutyKey);

    /// <summary>Read one bound document. Callers must resolve the path through the pack policy first.</summary>
    public static EncounterForecastAnnotation Read(string path, string dutyKey, string encounterId, string encounterHash,
        string? scriptGroupHash, TimelineSchedule? schedule = null)
    {
        if (new FileInfo(path).Length > 2 * 1024 * 1024)
            throw new InvalidDataException("Forecast exceeds 2 MiB.");

        if (!EncounterForecastDocument.TryParse(File.ReadAllText(path), out var document, out var issues, path)
            || document is null)
            throw new InvalidDataException(string.Join(", ", issues.Select(i => i.Message)));

        if (schedule is not null && !string.Equals(TimelineScheduleHash.Of(schedule), encounterHash, StringComparison.Ordinal))
            throw new InvalidDataException("Forecast does not match the encounter schedule.");
        if (document.LiveCasts is not null && schedule is null && encounterId != ScriptId(dutyKey))
            throw new InvalidDataException("A derived timeline forecast requires an encounter axis in the same pack.");

        var binding = EncounterForecastDocument.Bind(document, dutyKey, encounterId, encounterHash, schedule,
            document.StrategyId, out _);
        if (binding.Any(i => i.IsError))
            throw new InvalidDataException(string.Join(", ", binding.Select(i => i.Message)));

        if (document.LiveCasts is { } live && !string.Equals(live.ScriptHash, scriptGroupHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Forecast does not match the encounter script group.");

        if (encounterId == ScriptId(dutyKey)
            && (document.LiveCasts is null || !string.Equals(ScriptRevision(document.LiveCasts.ScriptHash), encounterHash, StringComparison.Ordinal)
                || document.Windows.Count != 0 || document.Coverage.Count != 0))
            throw new InvalidDataException("Script-only forecasts must bind live casts and cannot contain phase windows.");

        return document;
    }

    public static TimelineSchedule ReadSchedule(string path, string encounterId, uint? territoryId)
    {
        if (new FileInfo(path).Length > 8 * 1024 * 1024)
            throw new InvalidDataException("Encounter axis exceeds 8 MiB.");

        try
        {
            using var axis = JsonDocument.Parse(File.ReadAllText(path));
            var root = axis.RootElement;
            if (!root.TryGetProperty("id", out var id)
                || !string.Equals(id.GetString(), encounterId, StringComparison.OrdinalIgnoreCase)
                || territoryId is > 0 && (!root.TryGetProperty("territoryId", out var territory)
                    || !territory.TryGetUInt32(out var value) || value != territoryId)
                || !root.TryGetProperty("schedule", out var schedule))
                throw new InvalidDataException("Forecast does not match the indexed encounter axis.");

            return TimelineScheduleReader.Read(schedule, path);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or OverflowException)
        {
            throw new InvalidDataException($"Invalid encounter axis for forecast: {ex.Message}", ex);
        }
    }

    internal static void Validate(IReadOnlyList<ContentPackEntry> entries, List<ContentPackValidationIssue> issues,
        string root, bool verifyFiles)
    {
        if (!verifyFiles)
            return;

        HashSet<ContentPackEntry>? axes = null;
        foreach (var forecast in entries)
        {
            if (forecast.Role != ContentPackRoles.Forecast)
                continue;

            var script = entries.FirstOrDefault(e => e.Role == ContentPackRoles.EncounterScript
                && StringComparer.OrdinalIgnoreCase.Equals(e.DutyKey, forecast.DutyKey)
                && StringComparer.OrdinalIgnoreCase.Equals(e.SourceId, forecast.SourceId)
                && e.Variant == "main");
            try
            {
                if (IsScriptOnly(forecast) && (script is null
                    || forecast.Path != $"duties/{forecast.DutyKey}/timeline/forecast.json"
                    || forecast.EncounterHash != ScriptRevision(script.Sha256)
                    || forecast.TerritoryId != script.TerritoryId))
                    throw new InvalidDataException("Script-only forecast requires a matching script, path, territory and revision.");

                TimelineSchedule? schedule = null;
                if (!IsScriptOnly(forecast))
                {
                    axes ??= ContentPackValidator.IndexEncounterAxes(entries);
                    if (axes.TryGetValue(forecast, out var axis))
                    {
                        if (!ContentPackPathPolicy.TryResolveWithinRoot(root, axis.Path, out var axisPath, out _, out var axisError))
                            throw new InvalidDataException(axisError);
                        if (axis.TerritoryId is > 0 && forecast.TerritoryId is > 0 && axis.TerritoryId != forecast.TerritoryId)
                            throw new InvalidDataException("Forecast and encounter territories differ.");
                        schedule = ReadSchedule(axisPath, forecast.EncounterId!, axis.TerritoryId);
                    }
                }

                if (!ContentPackPathPolicy.TryResolveWithinRoot(root, forecast.Path, out var path, out _, out var error))
                    throw new InvalidDataException(error);
                Read(path, forecast.DutyKey, forecast.EncounterId!, forecast.EncounterHash!, script?.Sha256, schedule);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                issues.Add(new ContentPackValidationIssue("FORECAST_BINDING", ex.Message,
                    null, forecast.DutyKey, forecast.Role, forecast.Variant, forecast.Path, forecast.PackId));
            }
        }
    }
}
