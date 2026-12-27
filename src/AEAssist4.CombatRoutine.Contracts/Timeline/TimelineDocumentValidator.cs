using System.Buffers;
using System.Text.Json;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 外部副本轴与职业脚本清单 JSON（schema v4）的共享结构校验器。
/// 仅依赖纯 BCL <see cref="System.Text.Json"/>，零宿主 Core 依赖，供宿主与离线校验工具共享唯一真相：
/// 版本号、顶层字段白名单、副本 <c>schedule</c> 段语义，以及职业文档的 <c>acrId</c> /
/// <c>encounterId</c> / <c>encounterHash</c> / <c>scripts[]</c> / 可选 <c>territoryId</c> 约束。
/// </summary>
public static class TimelineDocumentValidator
{
    private static readonly SearchValues<char> InvalidPathChars = SearchValues.Create(Path.GetInvalidPathChars());

    /// <summary>唯一支持的统一时间轴文档 schema 版本。</summary>
    public const int SupportedSchemaVersion = 4;

    /// <summary>宿主外部职业脚本清单允许的顶层字段白名单。</summary>
    public static readonly IReadOnlyList<string> HostTopLevelProperties =
    [
        "schemaVersion",
        "kind",
        "id",
        "title",
        "titleI18n",
        "territoryId",
        "acrId",
        "encounterId",
        "encounterHash",
        "scripts",
        "evidence",
        "unresolved",
    ];

    /// <summary>副本轴（encounter）文档允许的顶层字段白名单。</summary>
    private static readonly IReadOnlyList<string> EncounterDocumentTopLevelProperties =
    [
        "schemaVersion",
        "kind",
        "id",
        "title",
        "titleI18n",
        "territoryId",
        "contentId",
        "encounter",
        "zone",
        "patch",
        "layout",
        "schedule",
        "scripts",
        "evidence",
        "unresolved",
    ];

    private static readonly string[] DocumentKinds = ["encounter", "job"];

    /// <summary>
    /// 校验一段外部副本轴或职业脚本清单 JSON 文本；语法或结构非法统一抛 <see cref="FormatException"/>。
    /// </summary>
    /// <param name="json">JSON 原文。</param>
    /// <param name="origin">诊断信息中的来源标识（文件路径或 <c>&lt;inline&gt;</c>）。</param>
    /// <param name="requireAcrId">
    /// 是否强制要求作为宿主职业时间轴清单校验（宿主职业时间轴加载传 true；离线校验工具兼容纯副本轴传 false）。
    /// </param>
    /// <param name="encounterHasPhaseGraph">保留参数位（供调用方传递配套副本轴阶段图可用性）。</param>
    public static void Validate(
        string json,
        string origin = "<inline>",
        bool requireAcrId = false,
        bool? encounterHasPhaseGraph = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(origin);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new FormatException($"{origin}: invalid JSON: {exception.Message}", exception);
        }

        using (document)
        {
            Validate(document.RootElement, origin, requireAcrId, encounterHasPhaseGraph);
        }
    }

    /// <summary>
    /// 校验已解析的根 <see cref="JsonElement"/>；任何不合法之处均抛 <see cref="FormatException"/>。
    /// </summary>
    /// <param name="root">已解析的根元素。</param>
    /// <param name="origin">诊断信息中的来源标识（文件路径或 <c>&lt;inline&gt;</c>）。</param>
    /// <param name="requireAcrId">是否强制要求作为宿主职业时间轴清单校验。</param>
    /// <param name="encounterHasPhaseGraph">保留参数位（供调用方传递配套副本轴阶段图可用性）。</param>
    public static void Validate(
        JsonElement root,
        string origin = "<inline>",
        bool requireAcrId = false,
        bool? encounterHasPhaseGraph = null)
    {
        ArgumentNullException.ThrowIfNull(origin);
        _ = encounterHasPhaseGraph;

        if (root.ValueKind != JsonValueKind.Object)
            throw new FormatException($"{origin}: top-level value must be a JSON object.");

        if (!root.TryGetProperty("schemaVersion", out var versionElement)
            || versionElement.ValueKind != JsonValueKind.Number
            || !versionElement.TryGetInt32(out var schemaVersion))
        {
            throw new FormatException($"{origin}: schemaVersion is required and must be an integer.");
        }

        if (schemaVersion != SupportedSchemaVersion)
        {
            throw new FormatException(
                $"{origin}: unsupported schemaVersion {schemaVersion} (expected {SupportedSchemaVersion}).");
        }

        string? docKind = null;
        if (root.TryGetProperty("kind", out var kindElement))
        {
            if (kindElement.ValueKind != JsonValueKind.String
                || kindElement.GetString() is not { Length: > 0 } parsedKind
                || !Contains(DocumentKinds, parsedKind))
            {
                throw new FormatException($"{origin}: kind must be 'encounter' or 'job'.");
            }
            docKind = parsedKind;
        }

        var hasAcrId = root.TryGetProperty("acrId", out _);
        var hasSchedule = root.TryGetProperty("schedule", out var scheduleElement);
        var hasScripts = root.TryGetProperty("scripts", out var scriptsElement);

        var isJobDocument = docKind == "job" || (docKind is null && (hasAcrId || (!hasSchedule && hasScripts)));
        var isEncounterDocument = docKind == "encounter" || (!isJobDocument && hasSchedule);

        if (!isJobDocument && !isEncounterDocument)
            throw new FormatException($"{origin}: top-level encounter schedule or job script manifest payload is required.");

        if (isEncounterDocument)
        {
            if (requireAcrId)
                throw new FormatException($"{origin}: job timeline requires acrId and scripts (encounter schedule is not allowed).");

            EnsureOnlyProperties(root, origin, EncounterDocumentTopLevelProperties);
            ValidateOptionalMetadata(root, origin);
            TimelineLocale.ReadOptionalJsonMap(root, "titleI18n", origin);
            if (!hasSchedule)
                throw new FormatException($"{origin}: encounter document requires top-level schedule.");
            TimelineScheduleReader.Read(scheduleElement, origin);
            if (hasScripts)
                ValidateScripts(scriptsElement, origin);
            return;
        }

        EnsureOnlyProperties(root, origin, HostTopLevelProperties);
        ValidateOptionalMetadata(root, origin);
        TimelineLocale.ReadOptionalJsonMap(root, "titleI18n", origin);
        ValidateNonBlankStringProperty(root, "acrId", origin);
        ValidateNonBlankStringProperty(root, "encounterId", origin);
        ValidateEncounterHash(root, origin);
        ValidateOptionalPositiveUInt32(root, "territoryId", origin);

        if (!hasScripts)
            throw new FormatException($"{origin}: job timeline requires non-empty scripts array.");
        ValidateScripts(scriptsElement, origin);
    }

    /// <summary>
    /// 校验时间轴文档 <c>scripts[]</c> 中的脚本路径：必须是相对路径、以 <c>.cs</c> 结尾且不含 <c>..</c> 越界段。
    /// </summary>
    public static bool TryValidateRelativeScriptPath(string rawPath, out string normalizedPath, out string reason)
    {
        normalizedPath = string.Empty;
        reason = string.Empty;

        if (string.IsNullOrWhiteSpace(rawPath))
        {
            reason = "script path cannot be empty";
            return false;
        }

        var trimmed = rawPath.Trim();
        if (trimmed.Contains('\0') || trimmed.AsSpan().ContainsAny(InvalidPathChars))
        {
            reason = "script path contains invalid characters";
            return false;
        }

        if (Path.IsPathRooted(trimmed)
            || trimmed.StartsWith('/')
            || trimmed.StartsWith('\\')
            || trimmed.Contains(':'))
        {
            reason = "script path must be a relative path";
            return false;
        }

        var rawSegments = trimmed.Split(['/', '\\']);
        var cleanSegments = new List<string>(rawSegments.Length);
        for (var i = 0; i < rawSegments.Length; i++)
        {
            var seg = rawSegments[i];
            if (seg.Length == 0 || seg == ".")
            {
                if (i == rawSegments.Length - 1)
                {
                    reason = "script path must point to a .cs file";
                    return false;
                }
                continue;
            }

            if (seg == "..")
            {
                reason = "script path must not contain '..' traversal";
                return false;
            }

            if (IsReservedDeviceName(seg))
            {
                reason = "script path contains a reserved device name";
                return false;
            }

            cleanSegments.Add(seg);
        }

        if (cleanSegments.Count == 0)
        {
            reason = "script path cannot be empty";
            return false;
        }

        var joined = string.Join('/', cleanSegments);
        if (!joined.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            reason = "script path must end with .cs";
            return false;
        }

        normalizedPath = joined;
        return true;
    }

    private static void ValidateScripts(JsonElement element, string origin)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() == 0)
            throw new FormatException($"{origin}: scripts must be a non-empty array.");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String
                || entry.GetString() is not { } rawPath
                || !TryValidateRelativeScriptPath(rawPath, out var normalized, out _))
            {
                var detail = entry.ValueKind == JsonValueKind.String ? entry.GetString() : entry.ValueKind.ToString();
                throw new FormatException($"{origin}: invalid scripts entry '{detail}': must be a valid relative .cs path without '..' traversal.");
            }

            if (!seen.Add(normalized))
                throw new FormatException($"{origin}: duplicate scripts entry '{rawPath}'.");
        }
    }

    private static void ValidateNonBlankStringProperty(JsonElement root, string propertyName, string origin)
    {
        if (!root.TryGetProperty(propertyName, out var element)
            || element.ValueKind != JsonValueKind.String
            || element.GetString() is not { Length: > 0 } text
            || string.IsNullOrWhiteSpace(text))
        {
            throw new FormatException($"{origin}: top-level {propertyName} must be a non-empty string.");
        }
    }

    private static void ValidateEncounterHash(JsonElement root, string origin)
    {
        if (!root.TryGetProperty("encounterHash", out var element)
            || element.ValueKind != JsonValueKind.String
            || element.GetString() is not { Length: 16 } hash
            || !IsLowercaseHex(hash))
        {
            throw new FormatException($"{origin}: top-level encounterHash must be a 16-character lowercase hex string.");
        }
    }

    private static void ValidateOptionalPositiveUInt32(JsonElement root, string propertyName, string origin)
    {
        if (!root.TryGetProperty(propertyName, out var element))
            return;

        if (element.ValueKind != JsonValueKind.Number
            || !element.TryGetUInt32(out var value)
            || value == 0)
        {
            throw new FormatException($"{origin}: top-level {propertyName} must be a positive unsigned 32-bit integer.");
        }
    }

    private static bool IsLowercaseHex(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
                return false;
        }
        return true;
    }

    private static void ValidateOptionalMetadata(JsonElement root, string origin)
    {
        ValidateOptionalStringOrNull(root, "id", origin);
        ValidateOptionalStringOrNull(root, "title", origin);
        ValidateOptionalStringOrNull(root, "patch", origin);
        ValidateOptionalNonNegativeInt32OrNull(root, "contentId", origin);
        ValidateOptionalNonNegativeInt32OrNull(root, "encounter", origin);
        ValidateOptionalNonNegativeInt32OrNull(root, "zone", origin);
        ValidateOptionalKindOrNull(root, "layout", JsonValueKind.Object, "object", origin);
        ValidateOptionalKindOrNull(root, "evidence", JsonValueKind.Array, "array", origin);
        ValidateOptionalKindOrNull(root, "unresolved", JsonValueKind.Array, "array", origin);
    }

    private static void ValidateOptionalStringOrNull(JsonElement root, string propertyName, string origin)
    {
        if (!root.TryGetProperty(propertyName, out var element) || element.ValueKind == JsonValueKind.Null)
            return;
        if (element.ValueKind != JsonValueKind.String)
            throw new FormatException($"{origin}: top-level {propertyName} must be a string or null.");
    }

    private static void ValidateOptionalNonNegativeInt32OrNull(JsonElement root, string propertyName, string origin)
    {
        if (!root.TryGetProperty(propertyName, out var element) || element.ValueKind == JsonValueKind.Null)
            return;
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var value) || value < 0)
            throw new FormatException($"{origin}: top-level {propertyName} must be a non-negative integer or null.");
    }

    private static void ValidateOptionalKindOrNull(
        JsonElement root,
        string propertyName,
        JsonValueKind expectedKind,
        string expectedLabel,
        string origin)
    {
        if (!root.TryGetProperty(propertyName, out var element) || element.ValueKind == JsonValueKind.Null)
            return;
        if (element.ValueKind != expectedKind)
            throw new FormatException($"{origin}: top-level {propertyName} must be an {expectedLabel} or null.");
    }

    private static void EnsureOnlyProperties(JsonElement element, string origin, IReadOnlyList<string> allowed)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            var known = false;
            for (var index = 0; index < allowed.Count; index++)
            {
                if (string.Equals(allowed[index], property.Name, StringComparison.Ordinal))
                {
                    known = true;
                    break;
                }
            }

            if (!known)
                throw new FormatException($"{origin}: unknown top-level field '{property.Name}'.");
            if (!seen.Add(property.Name))
                throw new FormatException($"{origin}: duplicate top-level field '{property.Name}'.");
        }
    }

    private static bool Contains(string[] values, string target)
    {
        for (var index = 0; index < values.Length; index++)
        {
            if (string.Equals(values[index], target, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    // 脚本路径段保留设备名检查（与 Windows 保留设备名一致，含带扩展名变体）；本校验器自持，不依赖已退役的 TimelineRepositoryLayout。
    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static bool IsReservedDeviceName(ReadOnlySpan<char> segment)
    {
        var dot = segment.IndexOf('.');
        var stem = dot >= 0 ? segment[..dot] : segment;
        return stem.Length > 0 && ReservedDeviceNames.Contains(stem.ToString());
    }
}
