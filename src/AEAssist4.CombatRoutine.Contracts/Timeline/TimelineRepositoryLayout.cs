using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 时间轴仓库布局与命名契约：运行时 <c>Timelines/</c> 下每个直接子目录是一个仓库，
/// 官方发布包固定写入 <c>_baseline</c>，第三方仓库不得占用该名。
/// 仅依赖 BCL，供宿主加载器、离线校验器与部署器共享同一套判定。
/// </summary>
public static class TimelineRepositoryLayout
{
    /// <summary>官方基线仓库的固定目录名与 id，只由 AEAssist4 发布流程使用。</summary>
    public const string BaselineRepositoryId = "_baseline";

    /// <summary>仓库清单文件名。</summary>
    public const string ManifestFileName = "timeline-repo.json";

    /// <summary>仓库清单 schema 标识。</summary>
    public const string ManifestSchema = "aeassist4-timeline-repo-v1";

    /// <summary>仓库 id 最大长度。</summary>
    public const int MaxRepositoryIdLength = 64;

    /// <summary>副本轴子目录名。</summary>
    public const string EncountersFolderName = "encounters";

    /// <summary>职业对策轴子目录名。</summary>
    public const string JobsFolderName = "jobs";

    /// <summary>与旧式扁平布局或工具目录冲突、不允许作为仓库 id 的名称（大小写不敏感）。</summary>
    public static readonly IReadOnlySet<string> ReservedRepositoryIds =
        new HashSet<string>(["encounters", "jobs", "default", "tools"], StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// 校验仓库 id 的字符集、长度与保留名；<c>_baseline</c> 本身合法，但只允许出现在官方仓库清单里。
    /// </summary>
    public static bool TryValidateRepositoryId(string? id, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(id))
        {
            error = "repository id is empty";
            return false;
        }

        if (id.Length > MaxRepositoryIdLength)
        {
            error = $"repository id is longer than {MaxRepositoryIdLength} characters";
            return false;
        }

        if (IsBaselineRepositoryId(id))
            return true;

        var first = id[0];
        if (!IsAsciiLetterOrDigit(first))
        {
            error = $"repository id '{id}' must start with an ASCII letter or digit";
            return false;
        }

        for (var i = 0; i < id.Length; i++)
        {
            var c = id[i];
            if (IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')
                continue;

            error = $"repository id '{id}' contains an invalid character at index {i}";
            return false;
        }

        if (id[^1] is '.' or ' ')
        {
            error = $"repository id '{id}' must not end with '.' or space";
            return false;
        }

        if (id is "." or "..")
        {
            error = $"repository id '{id}' is not allowed";
            return false;
        }

        if (DeviceNames.Contains(id))
        {
            error = $"repository id '{id}' is a reserved device name";
            return false;
        }

        if (ReservedRepositoryIds.Contains(id))
        {
            error = $"repository id '{id}' is reserved for the legacy timeline layout";
            return false;
        }

        return true;
    }

    /// <summary>比较仓库 id 是否命中官方保留名（大小写不敏感）。</summary>
    public static bool IsBaselineRepositoryId(string? id)
        => string.Equals(id, BaselineRepositoryId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 解析并校验仓库清单字节：<c>schema</c> 必须匹配、<c>id</c> 必须合法，
    /// <c>_baseline</c> 必须声明 <c>official: true</c>，其他仓库不得声明官方。
    /// </summary>
    public static bool TryParseManifest(ReadOnlySpan<byte> utf8Json, out TimelineRepositoryManifest? manifest, out string? error)
    {
        manifest = null;
        error = null;

        TimelineRepositoryManifest? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize(utf8Json, TimelineRepositoryJsonContext.Default.TimelineRepositoryManifest);
        }
        catch (JsonException ex)
        {
            error = $"manifest schema error: {ex.Message}";
            return false;
        }

        if (parsed is null)
        {
            error = "manifest is empty";
            return false;
        }

        if (!string.Equals(parsed.Schema, ManifestSchema, StringComparison.Ordinal))
        {
            error = $"manifest schema must be '{ManifestSchema}'";
            return false;
        }

        if (!TryValidateRepositoryId(parsed.Id, out var idError))
        {
            error = idError;
            return false;
        }

        var isBaseline = IsBaselineRepositoryId(parsed.Id);
        if (isBaseline && !parsed.Official)
        {
            error = $"'{BaselineRepositoryId}' is reserved for the official repository (requires \"official\": true)";
            return false;
        }

        if (!isBaseline && parsed.Official)
        {
            error = "only the official baseline repository may declare \"official\": true";
            return false;
        }

        manifest = parsed with
        {
            Id = parsed.Id!.Trim(),
            DisplayName = string.IsNullOrWhiteSpace(parsed.DisplayName) ? parsed.Id.Trim() : parsed.DisplayName.Trim(),
            DisplayNameI18n = TimelineLocale.NormalizeOptionalMap(parsed.DisplayNameI18n),
        };
        return true;
    }

    /// <summary>解析并校验 UTF-8 文本形式的仓库清单。</summary>
    public static bool TryParseManifest(string json, out TimelineRepositoryManifest? manifest, out string? error)
    {
        ArgumentNullException.ThrowIfNull(json);
        return TryParseManifest(System.Text.Encoding.UTF8.GetBytes(json), out manifest, out error);
    }

    /// <summary>
    /// 读取并校验仓库目录：目录名必须合法、清单（若有）的 <c>schema</c> 必须匹配、<c>id</c> 必须与目录名一致；
    /// <c>_baseline</c> 必须带 <c>official: true</c> 的清单，非 <c>_baseline</c> 仓库不得声明 <c>official: true</c>。
    /// 清单缺失时返回以目录名兜底的清单（<see cref="TimelineRepositoryInfo.HasManifest"/> 为 false）。
    /// </summary>
    public static TimelineRepositoryInfo ReadRepository(string repositoryDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryDirectory);

        var fullPath = Path.GetFullPath(repositoryDirectory);
        var directoryName = Path.GetFileName(Path.TrimEndingDirectorySeparator(fullPath));
        if (!TryValidateRepositoryId(directoryName, out var idError))
            return TimelineRepositoryInfo.Invalid(fullPath, directoryName, idError!);

        var manifestPath = Path.Combine(fullPath, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            if (IsBaselineRepositoryId(directoryName))
                return TimelineRepositoryInfo.Invalid(
                    fullPath, directoryName, $"official baseline repository requires '{ManifestFileName}' with \"official\": true");
            return new TimelineRepositoryInfo(fullPath, directoryName, directoryName, Official: false, HasManifest: false, Error: null);
        }

        string json;
        try
        {
            json = File.ReadAllText(manifestPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return TimelineRepositoryInfo.Invalid(fullPath, directoryName, $"manifest read failed: {ex.Message}");
        }

        TimelineRepositoryManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize(json, TimelineRepositoryJsonContext.Default.TimelineRepositoryManifest);
        }
        catch (JsonException ex)
        {
            return TimelineRepositoryInfo.Invalid(fullPath, directoryName, $"manifest schema error: {ex.Message}");
        }

        if (manifest is null)
            return TimelineRepositoryInfo.Invalid(fullPath, directoryName, "manifest is empty");

        if (!string.Equals(manifest.Schema, ManifestSchema, StringComparison.Ordinal))
            return TimelineRepositoryInfo.Invalid(fullPath, directoryName, $"manifest schema must be '{ManifestSchema}'");

        if (!string.Equals(manifest.Id, directoryName, StringComparison.OrdinalIgnoreCase))
            return TimelineRepositoryInfo.Invalid(
                fullPath, directoryName, $"manifest id '{manifest.Id}' does not match directory '{directoryName}'");

        var isBaseline = IsBaselineRepositoryId(directoryName);
        if (isBaseline && !manifest.Official)
            return TimelineRepositoryInfo.Invalid(
                fullPath, directoryName, $"'{BaselineRepositoryId}' is reserved for the official repository (requires \"official\": true)");

        if (!isBaseline && manifest.Official)
            return TimelineRepositoryInfo.Invalid(
                fullPath, directoryName, "only the official baseline repository may declare \"official\": true");

        var displayName = string.IsNullOrWhiteSpace(manifest.DisplayName) ? directoryName : manifest.DisplayName.Trim();
        var displayNameI18n = TimelineLocale.NormalizeOptionalMap(manifest.DisplayNameI18n);
        return new TimelineRepositoryInfo(fullPath, directoryName, displayName, manifest.Official, HasManifest: true, Error: null)
        {
            DisplayNameI18n = displayNameI18n,
        };
    }

    /// <summary>
    /// 列出 <paramref name="timelinesRoot"/> 下可识别的仓库目录（合法仓库与非法仓库都返回，非法项带 <c>Error</c>）。
    /// 只枚举直接子目录，目录中没有 <c>encounters/</c> 或 <c>jobs/</c> 且无清单的空目录会被判为非法仓库。
    /// </summary>
    public static IReadOnlyList<TimelineRepositoryInfo> EnumerateRepositories(string timelinesRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(timelinesRoot);

        var repositories = new List<TimelineRepositoryInfo>();
        if (!Directory.Exists(timelinesRoot))
            return repositories;

        IEnumerable<string> directories;
        try
        {
            directories = Directory.EnumerateDirectories(timelinesRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return repositories;
        }

        foreach (var directory in directories.Order(StringComparer.Ordinal))
        {
            var info = ReadRepository(directory);
            if (!info.IsValid)
            {
                repositories.Add(info);
                continue;
            }

            var hasContent = Directory.Exists(Path.Combine(directory, EncountersFolderName))
                || Directory.Exists(Path.Combine(directory, JobsFolderName));
            if (!hasContent && !info.HasManifest)
            {
                repositories.Add(TimelineRepositoryInfo.Invalid(
                    info.DirectoryPath, info.Id, "repository has neither timeline-repo.json nor encounters/ or jobs/"));
                continue;
            }

            repositories.Add(info);
        }

        return repositories;
    }

    private static bool IsAsciiLetterOrDigit(char c)
        => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9';
}

/// <summary>单个时间轴仓库的识别结果。</summary>
/// <param name="DirectoryPath">仓库目录的完整路径。</param>
/// <param name="Id">仓库 id（等于目录名）。</param>
/// <param name="DisplayName">界面显示名；清单缺失时等于 <paramref name="Id"/>。</param>
/// <param name="Official">是否为官方发布包写入的 <c>_baseline</c> 仓库。</param>
/// <param name="HasManifest">是否存在 <c>timeline-repo.json</c>。</param>
/// <param name="Error">非法仓库的拒绝原因；合法仓库为 <c>null</c>。</param>
public sealed record TimelineRepositoryInfo(
    string DirectoryPath,
    string Id,
    string DisplayName,
    bool Official,
    bool HasManifest,
    string? Error)
{
    /// <summary>是否可用（未命中任何拒绝规则）。</summary>
    [JsonIgnore]
    public bool IsValid => Error is null;

    /// <summary>可选多语言界面显示名映射（键为语言标识，如 <c>zh-CN</c>、<c>en</c>）。</summary>
    public IReadOnlyDictionary<string, string>? DisplayNameI18n { get; init; }

    /// <summary>按指定语言解析仓库展示名，缺失时依次回退 <c>en</c>、<c>zh-CN</c> 与 <see cref="DisplayName"/>。</summary>
    public string GetDisplayName(string? lang)
        => TimelineLocale.Resolve(DisplayNameI18n, DisplayName, lang);

    /// <summary>构造一个非法仓库结果。</summary>
    public static TimelineRepositoryInfo Invalid(string directoryPath, string id, string error)
        => new(directoryPath, id, id, Official: false, HasManifest: false, Error: error);
}

/// <summary>时间轴仓库清单 <c>timeline-repo.json</c>（schema v1）。</summary>
public sealed record TimelineRepositoryManifest
{
    /// <summary>清单 schema，固定 <c>aeassist4-timeline-repo-v1</c>。</summary>
    [JsonPropertyName("schema")]
    public string? Schema { get; init; }

    /// <summary>仓库 id，必须与目录名一致。</summary>
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    /// <summary>界面显示名。</summary>
    [JsonPropertyName("displayName")]
    public string? DisplayName { get; init; }

    /// <summary>可选多语言界面显示名映射（键为语言标识，如 <c>zh-CN</c>、<c>en</c>）。</summary>
    [JsonPropertyName("displayNameI18n")]
    public IReadOnlyDictionary<string, string>? DisplayNameI18n { get; init; }

    /// <summary>按指定语言解析仓库展示名，缺失时依次回退 <c>en</c>、<c>zh-CN</c>、<see cref="DisplayName"/> 与 <see cref="Id"/>。</summary>
    public string GetDisplayName(string? lang)
        => TimelineLocale.Resolve(DisplayNameI18n, string.IsNullOrWhiteSpace(DisplayName) ? Id : DisplayName.Trim(), lang);

    /// <summary>是否官方仓库；只有 <c>_baseline</c> 可为 <c>true</c>。</summary>
    [JsonPropertyName("official")]
    public bool Official { get; init; }

    /// <summary>仓库内容版本（自由格式，供发布流程与界面展示）。</summary>
    [JsonPropertyName("version")]
    public string? Version { get; init; }

    /// <summary>最近更新时间（ISO 日期或时间戳字符串）。</summary>
    [JsonPropertyName("updatedAt")]
    public string? UpdatedAt { get; init; }
}

/// <summary>仓库清单的源生成序列化上下文。</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(TimelineRepositoryManifest))]
public partial class TimelineRepositoryJsonContext : JsonSerializerContext;
