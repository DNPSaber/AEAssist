using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.Timeline.Validator.Generation.Encounter;

namespace AEAssist4.Timeline.Validator;

/// <summary>
/// 时间轴 CLI 的用户级持久化配置（默认保存于 <c>%LocalAppData%\AEAssist4\timeline-cli.json</c>）：
/// 集中管理 FFLogs OAuth 凭据、默认区服、游戏 Timelines 目录以及技能包/工具路径。
/// </summary>
public sealed record TimelineCliConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>FFLogs v2 OAuth Client ID。</summary>
    [JsonPropertyName("fflogsClientId")]
    public string? FflogsClientId { get; init; }

    /// <summary>FFLogs v2 OAuth Client Secret。</summary>
    [JsonPropertyName("fflogsClientSecret")]
    public string? FflogsClientSecret { get; init; }

    /// <summary>默认 FFLogs 区服（<c>cn</c> 或 <c>global</c>）。</summary>
    [JsonPropertyName("fflogsRealm")]
    public string? FflogsRealm { get; init; }

    /// <summary>AEAssist4 插件 Timelines 部署根目录。</summary>
    [JsonPropertyName("timelinesDir")]
    public string? TimelinesDir { get; init; }

    /// <summary>离线校验与生成 CLI（<c>AEAssist4.Timeline.Validator.dll</c>）路径。</summary>
    [JsonPropertyName("cliDllPath")]
    public string? CliDllPath { get; init; }

    /// <summary>职业档案目录（<c>job-profiles</c>）。</summary>
    [JsonPropertyName("jobProfilesDir")]
    public string? JobProfilesDir { get; init; }

    /// <summary>ACR 能力清单目录（<c>capabilities</c>）。</summary>
    [JsonPropertyName("capabilitiesDir")]
    public string? CapabilitiesDir { get; init; }

    /// <summary>返回默认配置文件路径（优先 <c>%LocalAppData%\AEAssist4\timeline-cli.json</c>，空时回退 <c>~/.config/aeassist4/timeline-cli.json</c>）。</summary>
    public static string GetDefaultConfigPath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
            return Path.Combine(localAppData, "AEAssist4", "timeline-cli.json");

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(home))
            home = Environment.GetEnvironmentVariable("HOME") ?? ".";
        return Path.Combine(home, ".config", "aeassist4", "timeline-cli.json");
    }

    /// <summary>
    /// 基于插件 <c>cli/</c> 或工具目录向上探测 AEAssist4 运行时根目录（包含 <c>AEAssist4.dll</c>、
    /// <c>Core/AEAssist4.dll</c>、<c>AEAssist4/AEAssist4.dll</c> 或 <c>Timelines/</c> 的目录）。
    /// </summary>
    public static string? TryDetectRuntimeRootFromBaseDirectory(string? baseDir = null)
    {
        var start = string.IsNullOrWhiteSpace(baseDir) ? AppContext.BaseDirectory : baseDir;
        if (string.IsNullOrWhiteSpace(start))
            return null;

        string current;
        try
        {
            current = Path.GetFullPath(start);
        }
        catch (Exception)
        {
            return null;
        }

        // 检查自身（TimelineSkills/）、上一级（TimelineSkills/cli/ -> TimelineSkills/）与上两级（Loader 根目录）。
        var cursor = Path.TrimEndingDirectorySeparator(current);
        for (var depth = 0; depth < 3 && !string.IsNullOrEmpty(cursor); depth++)
        {
            if (IsRuntimeRootDirectory(cursor))
                return cursor;

            var parent = Path.GetDirectoryName(cursor);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, cursor, StringComparison.OrdinalIgnoreCase))
                break;
            cursor = parent;
        }

        return null;
    }

    private static bool IsRuntimeRootDirectory(string dir)
    {
        if (!Directory.Exists(dir))
            return false;

        return File.Exists(Path.Combine(dir, "AEAssist4.dll"))
            || File.Exists(Path.Combine(dir, "Core", "AEAssist4.dll"))
            || File.Exists(Path.Combine(dir, "AEAssist4", "AEAssist4.dll"))
            || File.Exists(Path.Combine(dir, "AEAssist4", "Core", "AEAssist4.dll"))
            || Directory.Exists(Path.Combine(dir, "Timelines"));
    }

    /// <summary>基于运行时根目录探测默认的同级 <c>ACR/</c> 目录（不存在时返回 null）。</summary>
    public static string? DetectDefaultAcrDir(string? baseDir = null)
    {
        var runtimeRoot = TryDetectRuntimeRootFromBaseDirectory(baseDir);
        if (runtimeRoot is null)
            return null;

        var acrDir = Path.Combine(runtimeRoot, "ACR");
        return Directory.Exists(acrDir) ? acrDir : null;
    }

    /// <summary>自动探测默认 Timelines 目录（优先取 Loader 运行时根目录下的 <c>Timelines/</c>，否则回退至 <c>XIVLauncherCN</c> / <c>XIVLauncher</c>）。</summary>
    public static string DetectDefaultTimelinesDir()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
            appData = Environment.GetEnvironmentVariable("APPDATA") ?? string.Empty;

        return DetectDefaultTimelinesDir(appData, AppContext.BaseDirectory);
    }

    /// <summary>基于指定 Roaming AppData 根目录探测默认 Timelines 目录（便于测试隔离）。</summary>
    public static string DetectDefaultTimelinesDir(string appDataDir)
        => DetectDefaultTimelinesDir(appDataDir, baseDir: null);

    /// <summary>
    /// 基于指定 Roaming AppData 根目录与工具基准目录探测默认 Timelines 目录：
    /// 优先命中与 Loader 同级的运行时 <c>Timelines/</c>，未命中时回退至 <c>XIVLauncherCN</c> / <c>XIVLauncher</c>。
    /// </summary>
    public static string DetectDefaultTimelinesDir(string appDataDir, string? baseDir)
    {
        if (!string.IsNullOrWhiteSpace(baseDir) && TryDetectRuntimeRootFromBaseDirectory(baseDir) is { } runtimeRoot)
            return Path.Combine(runtimeRoot, "Timelines");

        var cnPath = Path.Combine(appDataDir, "XIVLauncherCN", "pluginConfigs", "AEAssist4", "Timelines");
        if (Directory.Exists(cnPath))
            return cnPath;

        var globalPath = Path.Combine(appDataDir, "XIVLauncher", "pluginConfigs", "AEAssist4", "Timelines");
        if (Directory.Exists(globalPath))
            return globalPath;

        return cnPath;
    }

    /// <summary>从指定路径（缺省为默认用户配置路径）加载配置；文件不存在时返回空配置。</summary>
    public static TimelineCliConfig Load(string? configPath = null)
    {
        var resolvedPath = ResolveConfigPath(configPath);
        if (!File.Exists(resolvedPath))
            return new TimelineCliConfig();

        var json = File.ReadAllText(resolvedPath);
        if (string.IsNullOrWhiteSpace(json))
            return new TimelineCliConfig();

        return JsonSerializer.Deserialize<TimelineCliConfig>(json, JsonOptions) ?? new TimelineCliConfig();
    }

    /// <summary>将配置格式化写入 JSON 文件（自动创建父目录）。</summary>
    public static void Save(TimelineCliConfig config, string? configPath = null)
    {
        ArgumentNullException.ThrowIfNull(config);

        var resolvedPath = ResolveConfigPath(configPath);
        var parentDir = Path.GetDirectoryName(resolvedPath);
        if (!string.IsNullOrEmpty(parentDir))
            Directory.CreateDirectory(parentDir);

        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(resolvedPath, json + Environment.NewLine);
    }

    /// <summary>对密钥进行脱敏显示（空值返回 <c>(unset)</c>，长度 &lt;= 4 返回 <c>***</c>，否则返回 <c>***&lt;last4&gt;</c>）。</summary>
    public static string MaskSecret(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret))
            return "(unset)";

        var trimmed = secret.Trim();
        return trimmed.Length <= 4 ? "***" : "***" + trimmed[^4..];
    }

    /// <summary>
    /// 按优先级解析 FFLogs OAuth 凭据：
    /// 1. 显式命令行参数；2. 环境变量 <c>FFLOGS_CLIENT_ID</c> / <c>FFLOGS_CLIENT_SECRET</c>；
    /// 3. <c>--credentials</c> JSON 文件；4. 用户配置 <see cref="TimelineCliConfig"/>。
    /// </summary>
    public static (string? ClientId, string? ClientSecret) ResolveCredentials(
        string? explicitClientId,
        string? explicitClientSecret,
        string? credentialsJsonPath,
        string? configPath = null)
    {
        var id = NormalizeNonEmpty(explicitClientId);
        var secret = NormalizeNonEmpty(explicitClientSecret);

        if (id is null)
            id = NormalizeNonEmpty(Environment.GetEnvironmentVariable("FFLOGS_CLIENT_ID"));
        if (secret is null)
            secret = NormalizeNonEmpty(Environment.GetEnvironmentVariable("FFLOGS_CLIENT_SECRET"));

        if ((id is null || secret is null) && !string.IsNullOrWhiteSpace(credentialsJsonPath))
        {
            if (!File.Exists(credentialsJsonPath))
                throw new FileNotFoundException($"FFLogs credentials file not found: {credentialsJsonPath}", credentialsJsonPath);

            using var doc = JsonDocument.Parse(File.ReadAllText(credentialsJsonPath));
            if (id is null && TryGetStringPropertyCaseInsensitive(doc.RootElement, "clientId", out var fileId))
                id = NormalizeNonEmpty(fileId);
            if (secret is null && TryGetStringPropertyCaseInsensitive(doc.RootElement, "clientSecret", out var fileSecret))
                secret = NormalizeNonEmpty(fileSecret);
        }

        if (id is null || secret is null)
        {
            var cfg = Load(configPath);
            id ??= NormalizeNonEmpty(cfg.FflogsClientId);
            secret ??= NormalizeNonEmpty(cfg.FflogsClientSecret);
        }

        return (id, secret);
    }

    /// <summary>将配置中的区服字符串解析为 <see cref="FflogsSiteRealm"/>。</summary>
    public static FflogsSiteRealm? ParseRealm(string? realm)
    {
        if (string.IsNullOrWhiteSpace(realm))
            return null;

        return realm.Trim().ToLowerInvariant() switch
        {
            "cn" => FflogsSiteRealm.Cn,
            "global" => FflogsSiteRealm.Global,
            _ => null,
        };
    }

    /// <summary>将 <see cref="FflogsSiteRealm"/> 格式化为小写字符串。</summary>
    public static string FormatRealm(FflogsSiteRealm realm) =>
        realm == FflogsSiteRealm.Cn ? "cn" : "global";

    /// <summary>解析配置文件的完整路径。</summary>
    public static string ResolveConfigPath(string? configPath = null) =>
        string.IsNullOrWhiteSpace(configPath) ? GetDefaultConfigPath() : Path.GetFullPath(configPath);

    private static string? NormalizeNonEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool TryGetStringPropertyCaseInsensitive(JsonElement obj, string propertyName, out string? value)
    {
        value = null;
        if (obj.ValueKind != JsonValueKind.Object)
            return false;

        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, propertyName, StringComparison.OrdinalIgnoreCase)
                && prop.Value.ValueKind == JsonValueKind.String)
            {
                value = prop.Value.GetString();
                return true;
            }
        }

        return false;
    }
}
