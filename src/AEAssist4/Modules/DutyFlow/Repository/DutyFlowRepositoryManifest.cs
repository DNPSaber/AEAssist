using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.DutyFlow.Repository;

/// <summary>第三方亲信/副本流程配置仓库清单（<c>trust-repo.json</c> schema v1）。</summary>
public sealed record DutyFlowRepositoryManifest
{
    /// <summary>当前支持的清单架构版本。</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>当前宿主支持的流程文档架构版本。</summary>
    public const int CurrentFlowSchemaVersion = DutyFlowDocument.CurrentSchemaVersion;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("author")]
    public string? Author { get; init; }

    [JsonPropertyName("homepage")]
    public string? Homepage { get; init; }

    [JsonPropertyName("packages")]
    public IReadOnlyList<DutyFlowRepositoryPackage> Packages { get; init; } = [];

    /// <summary>反序列化并校验 <c>trust-repo.json</c> 契约字段。</summary>
    public static bool TryParse(ReadOnlySpan<byte> utf8Json, out DutyFlowRepositoryManifest? manifest, out string? error)
    {
        manifest = null;
        DutyFlowRepositoryManifest? raw;
        try
        {
            raw = JsonSerializer.Deserialize<DutyFlowRepositoryManifest>(utf8Json, JsonOptions);
        }
        catch (JsonException ex)
        {
            error = $"Invalid trust-repo.json: {ex.Message}";
            return false;
        }

        if (raw is null)
        {
            error = "Empty trust-repo.json payload.";
            return false;
        }

        if (raw.SchemaVersion != CurrentSchemaVersion)
        {
            error = $"Unsupported trust-repo.json schemaVersion {raw.SchemaVersion} (expected {CurrentSchemaVersion}).";
            return false;
        }

        if (raw.Packages is null)
        {
            error = "Missing required 'packages' array in trust-repo.json.";
            return false;
        }

        var seenPackageIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalized = new List<DutyFlowRepositoryPackage>(raw.Packages.Count);
        foreach (var pkg in raw.Packages)
        {
            if (pkg is null || !IsValidPackageId(pkg.PackageId))
            {
                error = $"Invalid packageId '{pkg?.PackageId}'. Must be 1..64 ASCII [A-Za-z0-9._-] characters and not reserved.";
                return false;
            }

            if (!seenPackageIds.Add(pkg.PackageId))
            {
                error = $"Duplicate packageId '{pkg.PackageId}' in trust-repo.json.";
                return false;
            }

            var hasRelease = pkg.Release is { } rel
                && !string.IsNullOrWhiteSpace(rel.Tag)
                && !string.IsNullOrWhiteSpace(rel.Asset);
            var hasDownloadUrl = !string.IsNullOrWhiteSpace(pkg.DownloadUrl);
            var hasFiles = pkg.Files is { Count: > 0 };
            if (!hasRelease && !hasDownloadUrl && !hasFiles)
            {
                error = $"Package '{pkg.PackageId}' must declare 'release', 'downloadUrl', or non-empty 'files'.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(pkg.Sha256) && !IsValidSha256Hex(pkg.Sha256))
            {
                error = $"Package '{pkg.PackageId}' has invalid sha256 checksum.";
                return false;
            }

            if (pkg.Files is not null)
            {
                foreach (var file in pkg.Files)
                {
                    if (file is null || string.IsNullOrWhiteSpace(file.Path))
                    {
                        error = $"Package '{pkg.PackageId}' contains a file entry with empty path.";
                        return false;
                    }

                    if (!string.IsNullOrWhiteSpace(file.Sha256) && !IsValidSha256Hex(file.Sha256))
                    {
                        error = $"Package '{pkg.PackageId}' file '{file.Path}' has invalid sha256 checksum.";
                        return false;
                    }
                }
            }

            if (pkg.FlowSchemaVersion <= 0)
            {
                error = $"Package '{pkg.PackageId}' must declare a positive flowSchemaVersion.";
                return false;
            }

            if (pkg.MinFlowSchemaVersion < 0)
            {
                error = $"Package '{pkg.PackageId}' must not declare a negative minFlowSchemaVersion.";
                return false;
            }

            normalized.Add(pkg with
            {
                DisplayName = string.IsNullOrWhiteSpace(pkg.DisplayName) ? pkg.PackageId : pkg.DisplayName.Trim(),
                Duties = pkg.Duties ?? [],
                Files = pkg.Files ?? [],
            });
        }

        manifest = raw with { Packages = normalized };
        error = null;
        return true;
    }

    /// <summary>判断包声明的流程文档架构版本是否与当前宿主兼容。</summary>
    public static bool IsFlowSchemaCompatible(DutyFlowRepositoryPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        var minVer = package.MinFlowSchemaVersion > 0 ? package.MinFlowSchemaVersion : 1;
        return package.FlowSchemaVersion >= 1
            && package.FlowSchemaVersion <= CurrentFlowSchemaVersion
            && minVer <= CurrentFlowSchemaVersion;
    }

    /// <summary>比较远端版本是否新于本地版本（支持 SemVer 预发布与构建元数据，缺失位补 0；不可解析时按字典序稳定比较）。</summary>
    public static bool IsNewerVersion(string? remote, string? local)
    {
        if (string.IsNullOrWhiteSpace(remote))
            return false;

        if (string.IsNullOrWhiteSpace(local))
            return true;

        var remoteTrimmed = remote.Trim();
        var localTrimmed = local.Trim();
        if (string.Equals(remoteTrimmed, localTrimmed, StringComparison.OrdinalIgnoreCase))
            return false;

        if (TryParseSemVer(remoteTrimmed, out var remoteSemVer)
            && TryParseSemVer(localTrimmed, out var localSemVer))
        {
            return CompareSemVer(remoteSemVer, localSemVer) > 0;
        }

        return string.Compare(remoteTrimmed, localTrimmed, StringComparison.OrdinalIgnoreCase) > 0;
    }

    /// <summary>校验配置包 ID：1..64 位 ASCII 标识符，禁止隐藏目录名及系统保留名。</summary>
    public static bool IsValidPackageId(string? packageId)
    {
        if (string.IsNullOrWhiteSpace(packageId))
            return false;

        if (packageId.Length > 64 || packageId is "." or "..")
            return false;

        if (packageId[0] == '.')
            return false;

        if (string.Equals(packageId, "_official", StringComparison.OrdinalIgnoreCase)
            || string.Equals(packageId, "local", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (var ch in packageId)
        {
            if (!(char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or '-'))
                return false;
        }

        return true;
    }

    /// <summary>校验 64 位十六进制 SHA-256 字符串。</summary>
    public static bool IsValidSha256Hex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex) || hex.Length != 64)
            return false;

        foreach (var ch in hex)
        {
            if (!Uri.IsHexDigit(ch))
                return false;
        }

        return true;
    }

    private readonly record struct ParsedSemVer(
        int Major,
        int Minor,
        int Patch,
        int Revision,
        string? Prerelease);

    private static bool TryParseSemVer(string raw, out ParsedSemVer parsed)
    {
        parsed = default;
        var span = raw.AsSpan().Trim();
        if (span.Length == 0)
            return false;

        if (span[0] is 'v' or 'V')
            span = span[1..];

        var plusIdx = span.IndexOf('+');
        if (plusIdx >= 0)
            span = span[..plusIdx];

        string? prerelease = null;
        var dashIdx = span.IndexOf('-');
        if (dashIdx >= 0)
        {
            prerelease = span[(dashIdx + 1)..].ToString();
            if (prerelease.Length == 0)
                return false;
            span = span[..dashIdx];
        }

        if (span.Length == 0)
            return false;

        var parts = span.ToString().Split('.');
        if (parts.Length is < 1 or > 4)
            return false;

        Span<int> nums = stackalloc int[4];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var num))
                return false;
            nums[i] = num;
        }

        parsed = new ParsedSemVer(nums[0], nums[1], nums[2], nums[3], prerelease);
        return true;
    }

    private static int CompareSemVer(ParsedSemVer left, ParsedSemVer right)
    {
        var cmp = left.Major.CompareTo(right.Major);
        if (cmp != 0) return cmp;
        cmp = left.Minor.CompareTo(right.Minor);
        if (cmp != 0) return cmp;
        cmp = left.Patch.CompareTo(right.Patch);
        if (cmp != 0) return cmp;
        cmp = left.Revision.CompareTo(right.Revision);
        if (cmp != 0) return cmp;

        if (left.Prerelease is null && right.Prerelease is null)
            return 0;
        if (left.Prerelease is null)
            return 1;
        if (right.Prerelease is null)
            return -1;

        var leftIds = left.Prerelease.Split('.');
        var rightIds = right.Prerelease.Split('.');
        var count = Math.Min(leftIds.Length, rightIds.Length);
        for (var i = 0; i < count; i++)
        {
            var lIsNum = int.TryParse(leftIds[i], NumberStyles.None, CultureInfo.InvariantCulture, out var lNum);
            var rIsNum = int.TryParse(rightIds[i], NumberStyles.None, CultureInfo.InvariantCulture, out var rNum);
            if (lIsNum && rIsNum)
            {
                cmp = lNum.CompareTo(rNum);
                if (cmp != 0) return cmp;
            }
            else if (lIsNum != rIsNum)
            {
                return lIsNum ? -1 : 1;
            }
            else
            {
                cmp = string.Compare(leftIds[i], rightIds[i], StringComparison.OrdinalIgnoreCase);
                if (cmp != 0) return cmp;
            }
        }

        return leftIds.Length.CompareTo(rightIds.Length);
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
}

/// <summary>第三方亲信/副本流程配置仓库清单中的单个配置包描述。</summary>
public sealed record DutyFlowRepositoryPackage
{
    [JsonPropertyName("packageId")]
    public string PackageId { get; init; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string? DisplayName { get; init; }

    [JsonPropertyName("author")]
    public string? Author { get; init; }

    [JsonPropertyName("version")]
    public string? Version { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("duties")]
    public IReadOnlyList<string> Duties { get; init; } = [];

    [JsonPropertyName("expansion")]
    public string? Expansion { get; init; }

    [JsonPropertyName("minFlowSchemaVersion")]
    public int MinFlowSchemaVersion { get; init; } = 1;

    [JsonPropertyName("flowSchemaVersion")]
    public int FlowSchemaVersion { get; init; } = DutyFlowRepositoryManifest.CurrentFlowSchemaVersion;

    [JsonPropertyName("containsScripts")]
    public bool ContainsScripts { get; init; }

    [JsonPropertyName("release")]
    public DutyFlowReleaseReference? Release { get; init; }

    [JsonPropertyName("downloadUrl")]
    public string? DownloadUrl { get; init; }

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; init; }

    [JsonPropertyName("files")]
    public IReadOnlyList<DutyFlowPackageFile> Files { get; init; } = [];
}

/// <summary>GitHub / Gitee Release 资产引用。</summary>
public sealed record DutyFlowReleaseReference
{
    [JsonPropertyName("tag")]
    public string Tag { get; init; } = string.Empty;

    [JsonPropertyName("asset")]
    public string Asset { get; init; } = string.Empty;
}

/// <summary>散文件下载清单项。</summary>
public sealed record DutyFlowPackageFile
{
    [JsonPropertyName("path")]
    public string Path { get; init; } = string.Empty;

    [JsonPropertyName("url")]
    public string? Url { get; init; }

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; init; }
}
