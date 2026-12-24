using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine.Repository;

/// <summary>外部 ACR 仓库清单（<c>acr-repo.json</c> schema v1）。</summary>
public sealed record AcrRepositoryManifest
{
    public const int CurrentSchemaVersion = 1;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("author")]
    public string? Author { get; init; }

    [JsonPropertyName("homepage")]
    public string? Homepage { get; init; }

    [JsonPropertyName("packages")]
    public IReadOnlyList<AcrRepositoryPackage> Packages { get; init; } = [];

    /// <summary>反序列化并校验 <c>acr-repo.json</c> 契约字段。</summary>
    public static bool TryParse(ReadOnlySpan<byte> utf8Json, out AcrRepositoryManifest? manifest, out string? error)
    {
        manifest = null;
        AcrRepositoryManifest? raw;
        try
        {
            raw = JsonSerializer.Deserialize<AcrRepositoryManifest>(utf8Json, JsonOptions);
        }
        catch (JsonException ex)
        {
            error = $"Invalid acr-repo.json: {ex.Message}";
            return false;
        }

        if (raw is null)
        {
            error = "Empty acr-repo.json payload.";
            return false;
        }

        if (raw.SchemaVersion != CurrentSchemaVersion)
        {
            error = $"Unsupported acr-repo.json schemaVersion {raw.SchemaVersion} (expected {CurrentSchemaVersion}).";
            return false;
        }

        if (raw.Packages is null)
        {
            error = "Missing required 'packages' array in acr-repo.json.";
            return false;
        }

        var seenFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalized = new List<AcrRepositoryPackage>(raw.Packages.Count);
        foreach (var pkg in raw.Packages)
        {
            if (pkg is null || !IsValidFolderName(pkg.FolderName))
            {
                error = $"Invalid package folderName '{pkg?.FolderName}'. Must be 1..64 ASCII [A-Za-z0-9._-] characters.";
                return false;
            }

            if (!seenFolders.Add(pkg.FolderName))
            {
                error = $"Duplicate package folderName '{pkg.FolderName}' in acr-repo.json.";
                return false;
            }

            var hasRelease = pkg.Release is { } rel
                && !string.IsNullOrWhiteSpace(rel.Tag)
                && !string.IsNullOrWhiteSpace(rel.Asset);
            var hasDownloadUrl = !string.IsNullOrWhiteSpace(pkg.DownloadUrl);
            var hasFiles = pkg.Files is { Count: > 0 };
            if (!hasRelease && !hasDownloadUrl && !hasFiles)
            {
                error = $"Package '{pkg.FolderName}' must declare 'release', 'downloadUrl', or non-empty 'files'.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(pkg.Sha256) && !IsValidSha256Hex(pkg.Sha256))
            {
                error = $"Package '{pkg.FolderName}' has invalid sha256 checksum.";
                return false;
            }

            if (pkg.Files is not null)
            {
                foreach (var file in pkg.Files)
                {
                    if (file is null || string.IsNullOrWhiteSpace(file.Path))
                    {
                        error = $"Package '{pkg.FolderName}' contains a file entry with empty path.";
                        return false;
                    }
                    if (!string.IsNullOrWhiteSpace(file.Sha256) && !IsValidSha256Hex(file.Sha256))
                    {
                        error = $"Package '{pkg.FolderName}' file '{file.Path}' has invalid sha256 checksum.";
                        return false;
                    }
                }
            }

            if (pkg.ContractVersion <= 0)
            {
                error = $"Package '{pkg.FolderName}' must declare a positive contractVersion.";
                return false;
            }

            normalized.Add(pkg with
            {
                DisplayName = string.IsNullOrWhiteSpace(pkg.DisplayName) ? pkg.FolderName : pkg.DisplayName.Trim(),
                ContractVersion = pkg.ContractVersion,
                Jobs = pkg.Jobs ?? [],
                Files = pkg.Files ?? [],
            });
        }

        manifest = raw with { Packages = normalized };
        error = null;
        return true;
    }

    /// <summary>判断包声明的契约 ABI 版本是否与当前宿主兼容。</summary>
    public static bool IsContractCompatible(int contractVersion) =>
        contractVersion >= CombatRoutineContractVersion.MinSupported
        && contractVersion <= CombatRoutineContractVersion.Current;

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

        var coreText = span.ToString();
        var parts = coreText.Split('.');
        if (parts.Length is < 1 or > 4)
            return false;

        Span<int> nums = stackalloc int[4];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var val))
                return false;
            nums[i] = val;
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
            var lIsNum = int.TryParse(leftIds[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var lNum);
            var rIsNum = int.TryParse(rightIds[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var rNum);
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

    /// <summary>校验包目录名：1..64 位 ASCII 标识符，禁止路径分隔与保留段。</summary>
    public static bool IsValidFolderName(string? folderName)
    {
        if (string.IsNullOrWhiteSpace(folderName))
            return false;

        if (folderName.Length > 64 || folderName is "." or "..")
            return false;

        foreach (var ch in folderName)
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

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
}

/// <summary>外部 ACR 仓库清单中的单包描述。</summary>
public sealed record AcrRepositoryPackage
{
    [JsonPropertyName("folderName")]
    public string FolderName { get; init; } = string.Empty;

    [JsonPropertyName("packageId")]
    public string? PackageId { get; init; }

    [JsonPropertyName("displayName")]
    public string? DisplayName { get; init; }

    [JsonPropertyName("author")]
    public string? Author { get; init; }

    [JsonPropertyName("version")]
    public string? Version { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("jobs")]
    public IReadOnlyList<string> Jobs { get; init; } = [];

    [JsonPropertyName("contractVersion")]
    public int ContractVersion { get; init; } = CombatRoutineContractVersion.Current;

    [JsonPropertyName("minContractVersion")]
    public int MinContractVersion { get; init; }

    [JsonPropertyName("release")]
    public AcrReleaseReference? Release { get; init; }

    [JsonPropertyName("downloadUrl")]
    public string? DownloadUrl { get; init; }

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; init; }

    [JsonPropertyName("files")]
    public IReadOnlyList<AcrPackageFile> Files { get; init; } = [];
}

/// <summary>GitHub / Gitee Release 资产引用。</summary>
public sealed record AcrReleaseReference
{
    [JsonPropertyName("tag")]
    public string Tag { get; init; } = string.Empty;

    [JsonPropertyName("asset")]
    public string Asset { get; init; } = string.Empty;
}

/// <summary>散文件回退下载清单项。</summary>
public sealed record AcrPackageFile
{
    [JsonPropertyName("path")]
    public string Path { get; init; } = string.Empty;

    [JsonPropertyName("url")]
    public string? Url { get; init; }

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; init; }
}

/// <summary>随下载落盘在 <c>ACR/&lt;folderName&gt;/.acr-source.json</c> 的安装来源元数据。</summary>
public sealed record AcrInstalledMetadata(
    string FolderName,
    string? PackageId,
    string? Version,
    string? SourceUrl,
    string? ZipSha256,
    int ContractVersion,
    DateTimeOffset InstalledAtUtc);
