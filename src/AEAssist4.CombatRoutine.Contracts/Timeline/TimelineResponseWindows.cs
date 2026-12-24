using System.Text.Json;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>将应对轴通用信封（校验哈希后的爆发时段与原始载荷）绑定到副本轴快照（职业无关）。</summary>
public static class TimelineResponseWindows
{
    /// <summary>唯一接受的应对轴信封版本。</summary>
    public const int SchemaVersion = 1;

    /// <summary>解析应对轴 JSON 信封并绑定到副本轴：核对副本轴哈希，写入 <c>burstWindows</c> 与 <see cref="TimelineSchedule.ResponsePayload"/>。</summary>
    /// <param name="schedule">从副本轴文件读出的快照；爆发时段由本次调用写入。</param>
    /// <param name="json">应对轴文件的全文。</param>
    /// <param name="origin">错误信息里的来源（文件路径或 `&lt;inline&gt;`）。</param>
    public static TimelineSchedule Bind(TimelineSchedule schedule, string json, string origin)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(json);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new FormatException($"Response {origin} is not valid JSON: {exception.Message}", exception);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Response {origin} must be a JSON object.");

            EnsureNoDuplicateProperties(root, origin);

            var version = RequiredInt(root, "schemaVersion", origin);
            if (version != SchemaVersion)
                throw new FormatException($"Response {origin} declares schemaVersion={version}; only {SchemaVersion} is read.");

            var scheduleHash = RequiredString(root, "scheduleHash", origin);
            var lengthMs = RequiredLong(root, "lengthMs", origin);
            if (lengthMs <= 0)
                throw new FormatException($"Response {origin} has lengthMs={lengthMs}; it must be positive.");

            var expected = TimelineScheduleHash.Of(schedule);
            if (!string.Equals(scheduleHash, expected, StringComparison.Ordinal))
            {
                throw new FormatException(
                    $"Response {origin} was solved for schedule {scheduleHash}, but this timeline hashes to {expected}. Re-run `solve response` for it.");
            }

            if (lengthMs != schedule.LengthMs)
            {
                throw new FormatException(
                    $"Response {origin} declares lengthMs={lengthMs}, but the schedule has lengthMs={schedule.LengthMs}.");
            }

            var windows = ReadBurstWindows(root, schedule.LengthMs, origin);
            var payload = new TimelineResponsePayload(json, scheduleHash, origin);
            return schedule.WithBurstWindows(windows).WithResponsePayload(payload);
        }
    }

    private static TimelineBurstWindow[] ReadBurstWindows(JsonElement root, long lengthMs, string origin)
    {
        if (!root.TryGetProperty("burstWindows", out var element))
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Response {origin} field 'burstWindows' must be an array.");

        var windows = new TimelineBurstWindow[element.GetArrayLength()];
        var index = 0;
        var previousEnd = 0L;
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Response {origin} has a non-object 'burstWindows' entry.");
            EnsureNoDuplicateProperties(entry, origin);

            var startMs = RequiredLong(entry, "startMs", origin);
            var endMs = RequiredLong(entry, "endMs", origin);
            if (startMs < 0)
                throw new FormatException($"Response {origin} has a 'burstWindows' entry starting at {startMs}ms (negative).");
            if (endMs <= startMs)
                throw new FormatException($"Response {origin} has an empty or inverted 'burstWindows' interval [{startMs},{endMs}).");
            if (startMs < previousEnd)
                throw new FormatException($"Response {origin} has overlapping or unsorted 'burstWindows' entries at {startMs}ms.");
            if (endMs > lengthMs)
                throw new FormatException($"Response {origin} has a 'burstWindows' interval ending at {endMs}ms past lengthMs={lengthMs}.");

            previousEnd = endMs;
            windows[index++] = new TimelineBurstWindow(startMs, endMs, TimelineBurstMode.Allowed);
        }

        return windows;
    }

    private static string RequiredString(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            throw new FormatException($"Response {origin} field '{name}' must be a string.");
        var text = value.GetString();
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException($"Response {origin} field '{name}' must not be empty.");
        return text;
    }

    private static long RequiredLong(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var parsed))
            throw new FormatException($"Response {origin} field '{name}' must be an integer.");
        return parsed;
    }

    private static int RequiredInt(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var parsed))
            throw new FormatException($"Response {origin} field '{name}' must be an integer.");
        return parsed;
    }

    private static void EnsureNoDuplicateProperties(JsonElement element, string origin)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!seen.Add(property.Name))
                throw new FormatException($"Response {origin} declares duplicate field '{property.Name}'.");
        }
    }
}
