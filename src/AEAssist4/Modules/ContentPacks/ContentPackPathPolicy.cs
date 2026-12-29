using System.Security.Cryptography;
using System.Text;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 内容包路径与哈希策略：包 id 命名、根内相对路径（拒绝绝对路径、<c>..</c>、Windows 设备名、
/// 反斜杠/ADS/控制字符）、根内边界与符号链接/重解析点逃逸、SHA-256 与多文件编译组聚合哈希。
/// </summary>
public static class ContentPackPathPolicy
{
    private static readonly HashSet<string> ReservedPackIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "_baseline", "encounters", "jobs", "default", "tools", "local",
    };

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static readonly HashSet<string> AllowedExpansionSlugSet = new(StringComparer.Ordinal)
    {
        "arr", "hw", "sb", "shb", "ew", "dt", "global", "overworld",
    };

    /// <summary>Pack v2 允许的资料片/专用分桶短名集合（<c>overworld</c> 仅限官方包 <c>_official</c>）。</summary>
    public static IReadOnlyList<string> AllowedExpansionSlugs { get; } =
        ["arr", "hw", "sb", "shb", "ew", "dt", "global", "overworld"];

    /// <summary>判断是否为官方包允许的野外静态注册表条目（<c>@global / static / overworld/registry / global/overworld/overworld.json</c>）。</summary>
    public static bool IsOfficialOverworldRegistryEntry(string? role, string? dutyKey, string? variant, string? path) =>
        string.Equals(role, ContentPackRoles.Static, StringComparison.Ordinal)
        && string.Equals(dutyKey, "@global", StringComparison.Ordinal)
        && string.Equals(variant, "overworld/registry", StringComparison.Ordinal)
        && string.Equals(path, "global/overworld/overworld.json", StringComparison.Ordinal);

    /// <summary>判断是否为官方包允许的野外脚本目录路径（<c>global/overworld/scripts/&lt;dutyKey&gt;</c>）。</summary>
    public static bool IsOfficialOverworldScriptPath(string? role, string? dutyKey, string? path) =>
        string.Equals(role, ContentPackRoles.OverworldScript, StringComparison.Ordinal)
        && !string.IsNullOrWhiteSpace(dutyKey)
        && string.Equals(path, $"global/overworld/scripts/{dutyKey}", StringComparison.Ordinal);

    /// <summary>判断资料片分桶短名是否在允许集合内（大小写敏感）。</summary>
    public static bool IsAllowedExpansionSlug(string? slug) =>
        slug is not null && AllowedExpansionSlugSet.Contains(slug);

    /// <summary>判断相对路径是否落入非索引野外目录（<c>global/overworld/</c> 或旧 <c>duties/overworld/</c>）。</summary>
    public static bool IsOverworldPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;
        return string.Equals(path, "global/overworld", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("global/overworld/", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "duties/overworld", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("duties/overworld/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>判断相对路径是否落在内容条目禁止使用的系统/遗留前缀下（<c>pack.json</c>、<c>index/</c>、<c>shards/</c>、<c>timeline/</c> 或野外目录）。</summary>
    public static bool IsForbiddenContentPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return true;
        if (IsOverworldPath(path))
            return true;
        return string.Equals(path, "pack.json", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "index", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("index/", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "shards", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("shards/", StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, "timeline", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("timeline/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 校验 Pack v2 内容条目的相对路径前缀策略：
    /// <c>static</c> 必须位于 <c>global/</c> 下（仅官方包允许 <c>global/overworld/overworld.json</c>）；
    /// <c>overworldScript</c> 仅官方包允许且必须位于 <c>global/overworld/scripts/&lt;dutyKey&gt;</c>；
    /// 其他角色必须位于 <c>duties/&lt;dutyKey&gt;/</c> 下；一律禁止 <c>index/</c>、<c>pack.json</c>、<c>shards/</c>、<c>timeline/</c>。
    /// </summary>
    public static bool TryValidateContentEntryPath(
        string role,
        string dutyKey,
        string? path,
        out string code,
        out string message,
        bool allowOfficialOverworld = false,
        string? variant = null)
    {
        if (!TryValidateRelativePath(path, out code, out message))
            return false;

        var nonNullPath = path!;
        if (IsOverworldPath(nonNullPath))
        {
            if (allowOfficialOverworld && IsOfficialOverworldRegistryEntry(role, dutyKey, variant, nonNullPath))
            {
                code = string.Empty;
                message = string.Empty;
                return true;
            }

            if (allowOfficialOverworld && IsOfficialOverworldScriptPath(role, dutyKey, nonNullPath))
            {
                code = string.Empty;
                message = string.Empty;
                return true;
            }

            code = "OVERWORLD_NOT_INDEXABLE";
            message = "overworld registry/scripts are only allowed in official '_official' pack at canonical global/overworld/ paths.";
            return false;
        }

        if (string.Equals(role, ContentPackRoles.OverworldScript, StringComparison.Ordinal))
        {
            code = "OVERWORLD_NOT_INDEXABLE";
            message = $"overworldScript entry path '{nonNullPath}' must equal 'global/overworld/scripts/{dutyKey}' inside official '_official' pack.";
            return false;
        }

        if (IsForbiddenContentPath(nonNullPath))
        {
            code = "PATH_INVALID";
            message = $"content entry path '{nonNullPath}' uses a forbidden root/index/legacy prefix.";
            return false;
        }

        if (string.Equals(role, ContentPackRoles.Static, StringComparison.Ordinal))
        {
            if (!nonNullPath.StartsWith("global/", StringComparison.Ordinal))
            {
                code = "PATH_INVALID";
                message = $"static entry path '{nonNullPath}' must start with 'global/'.";
                return false;
            }
        }
        else
        {
            if (!nonNullPath.StartsWith("duties/", StringComparison.Ordinal))
            {
                code = "PATH_INVALID";
                message = $"non-static entry path '{nonNullPath}' must start with 'duties/'.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(dutyKey)
                && !nonNullPath.StartsWith($"duties/{dutyKey}/", StringComparison.OrdinalIgnoreCase))
            {
                code = "PATH_INVALID";
                message = $"entry path '{nonNullPath}' must be located under 'duties/{dutyKey}/'.";
                return false;
            }
        }

        code = string.Empty;
        message = string.Empty;
        return true;
    }

    /// <summary>校验 L0 声明的高难副本 L1 索引路径（必须为 <c>index/duties/&lt;dutyKey&gt;.index.json</c>）。</summary>
    public static bool TryValidateDutyIndexPath(string dutyKey, string? path, out string code, out string message)
    {
        if (!TryValidateRelativePath(path, out code, out message))
            return false;
        var expected = $"index/duties/{dutyKey}.index.json";
        if (!string.Equals(path, expected, StringComparison.Ordinal))
        {
            code = "SHARD_INVALID";
            message = $"duty index path '{path}' must equal '{expected}'.";
            return false;
        }

        code = string.Empty;
        message = string.Empty;
        return true;
    }

    /// <summary>校验 L0 声明的资料片分桶 L1 索引路径（必须为 <c>index/duties/bucket-&lt;exp&gt;.index.json</c>）。</summary>
    public static bool TryValidateBucketIndexPath(string expansion, string? path, out string code, out string message)
    {
        if (!IsAllowedExpansionSlug(expansion))
        {
            code = "SHARD_INVALID";
            message = $"unknown bucket expansion '{expansion}'.";
            return false;
        }

        if (!TryValidateRelativePath(path, out code, out message))
            return false;
        var expected = $"index/duties/bucket-{expansion}.index.json";
        if (!string.Equals(path, expected, StringComparison.Ordinal))
        {
            code = "SHARD_INVALID";
            message = $"bucket index path '{path}' must equal '{expected}'.";
            return false;
        }

        code = string.Empty;
        message = string.Empty;
        return true;
    }

    /// <summary>校验 L1 声明的 L2 职业轴分片路径（必须为 <c>index/timeline/&lt;dutyKey&gt;/&lt;acrId&gt;.shard.json</c>）。</summary>
    public static bool TryValidateJobShardPath(string dutyKey, string acrId, string? path, out string code, out string message)
    {
        if (!TryValidateRelativePath(path, out code, out message))
            return false;
        var expected = $"index/timeline/{dutyKey}/{acrId}.shard.json";
        if (!string.Equals(path, expected, StringComparison.Ordinal))
        {
            code = "SHARD_INVALID";
            message = $"job shard path '{path}' must equal '{expected}'.";
            return false;
        }

        code = string.Empty;
        message = string.Empty;
        return true;
    }

    /// <summary>校验包 id：ASCII 字母数字起始、&lt;=64、仅 <c>[A-Za-z0-9._-]</c>，且不占用保留名（<c>_official</c> 除外）。</summary>
    public static bool IsValidPackId(string? packId, out string? reason)
    {
        if (string.IsNullOrEmpty(packId))
        {
            reason = "packId is empty";
            return false;
        }

        if (packId.Length > 64)
        {
            reason = "packId exceeds 64 characters";
            return false;
        }

        // `_official` 是官方只读包的保留 id（按 content-packs §3 明确允许），是唯一允许下划线开头的包 id。
        if (string.Equals(packId, "_official", StringComparison.Ordinal))
        {
            reason = null;
            return true;
        }

        var first = packId[0];
        if (!(first is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9'))
        {
            reason = "packId must start with an ASCII letter or digit";
            return false;
        }

        foreach (var ch in packId)
        {
            var ok = ch is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-';
            if (!ok)
            {
                reason = $"packId contains invalid character '{ch}'";
                return false;
            }
        }

        if (ReservedPackIds.Contains(packId))
        {
            reason = $"packId '{packId}' is reserved";
            return false;
        }

        reason = null;
        return true;
    }

    /// <summary>校验根内相对路径（统一 <c>/</c> 分隔、无空段/点段/上跳、无设备名与尾点空格）。</summary>
    public static bool TryValidateRelativePath(string? path, out string code, out string message)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            code = "PATH_INVALID";
            message = "path is empty";
            return false;
        }

        if (path.Any(char.IsControl))
        {
            code = "PATH_INVALID";
            message = "path contains a control character";
            return false;
        }

        if (path.Contains('\\'))
        {
            code = "PATH_INVALID";
            message = "path must use '/' separators (backslash is forbidden)";
            return false;
        }

        if (path.StartsWith('/') || (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':'))
        {
            code = "PATH_ABSOLUTE";
            message = "absolute or drive-qualified paths are forbidden in pack entries";
            return false;
        }

        if (path.Contains(':'))
        {
            code = "PATH_INVALID";
            message = "alternate data streams / ':' are forbidden in pack paths";
            return false;
        }

        var segments = path.Split('/');
        foreach (var segment in segments)
        {
            if (segment.Length == 0)
            {
                code = "PATH_INVALID";
                message = "path contains an empty segment (leading/trailing/double slash)";
                return false;
            }

            if (segment == ".")
            {
                code = "PATH_INVALID";
                message = "path contains a '.' segment";
                return false;
            }

            if (segment == "..")
            {
                code = "PATH_TRAVERSAL";
                message = "path contains a '..' traversal segment";
                return false;
            }

            if (segment.EndsWith('.') || segment.EndsWith(' '))
            {
                code = "PATH_INVALID";
                message = $"path segment '{segment}' ends with a dot or space";
                return false;
            }

            if (IsDeviceName(segment))
            {
                code = "DEVICE_NAME";
                message = $"path segment '{segment}' is a reserved Windows device name";
                return false;
            }

            if (segment.Length > 255)
            {
                code = "PATH_INVALID";
                message = $"path segment '{segment}' exceeds 255 characters";
                return false;
            }
        }

        code = string.Empty;
        message = string.Empty;
        return true;
    }

    /// <summary>判断单个路径段是否为 Windows 保留设备名（含扩展名与尾随空格/点变体）。</summary>
    public static bool IsDeviceName(string segment)
    {
        var trimmed = segment.TrimEnd(' ', '.');
        var dot = trimmed.IndexOf('.');
        var stem = dot >= 0 ? trimmed[..dot] : trimmed;
        return ReservedDeviceNames.Contains(stem.Trim());
    }

    /// <summary>仅做词法边界校验：把根内相对路径解析为绝对路径并确认不越出根目录（不做磁盘 IO，供运行期懒校验使用）。</summary>
    public static bool TryResolveWithinRootLexical(
        string rootDirectory,
        string relativePath,
        out string fullPath,
        out string code,
        out string message)
    {
        fullPath = string.Empty;
        if (!TryValidateRelativePath(relativePath, out code, out message))
            return false;

        if (string.IsNullOrWhiteSpace(rootDirectory))
        {
            code = "ROOT_ALIAS_INVALID";
            message = "root directory is not configured";
            return false;
        }

        string rootFull;
        try
        {
            rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDirectory));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            code = "ROOT_ALIAS_INVALID";
            message = $"root directory is invalid: {ex.Message}";
            return false;
        }

        string candidate;
        try
        {
            candidate = Path.GetFullPath(Path.Combine(rootFull, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            code = "PATH_INVALID";
            message = $"path cannot be normalized: {ex.Message}";
            return false;
        }

        if (!string.Equals(candidate, rootFull, StringComparison.OrdinalIgnoreCase)
            && !candidate.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            code = "PATH_TRAVERSAL";
            message = "resolved path escapes the configured root";
            return false;
        }

        fullPath = candidate;
        code = string.Empty;
        message = string.Empty;
        return true;
    }

    /// <summary>把根内相对路径解析为绝对路径，并检查根内边界与任一已存在路径段的重解析点（符号链接/联接）。</summary>
    public static bool TryResolveWithinRoot(
        string rootDirectory,
        string relativePath,
        out string fullPath,
        out string code,
        out string message)
    {
        if (!TryResolveWithinRootLexical(rootDirectory, relativePath, out var candidate, out code, out message))
        {
            fullPath = string.Empty;
            return false;
        }

        var rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDirectory));
        fullPath = string.Empty;

        // 逐段检查已存在的目录/文件是否带重解析点（symlink/junction），拒绝根内任何链接，防止指向根外。
        var segments = relativePath.Split('/');
        var cursor = rootFull;
        for (var i = 0; i < segments.Length; i++)
        {
            cursor = Path.Combine(cursor, segments[i]);
            if (!File.Exists(cursor) && !Directory.Exists(cursor))
                break;

            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(cursor);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                code = "PATH_INVALID";
                message = $"cannot inspect path segment '{segments[i]}': {ex.Message}";
                return false;
            }

            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                code = "SYMLINK_ESCAPE";
                message = $"path segment '{segments[i]}' is a symbolic link / reparse point inside the content root";
                return false;
            }
        }

        fullPath = candidate;
        code = string.Empty;
        message = string.Empty;
        return true;
    }

    /// <summary>计算文件 SHA-256（小写十六进制）。</summary>
    public static string Sha256File(string fullPath)
    {
        using var stream = File.OpenRead(fullPath);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    /// <summary>计算 UTF-8 文本 SHA-256（小写十六进制）。</summary>
    public static string Sha256Utf8(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    /// <summary>判断字符串是否为 64 位小写十六进制 SHA-256。</summary>
    public static bool IsSha256Hex(string? value)
    {
        if (value is null || value.Length != 64)
            return false;

        foreach (var ch in value)
        {
            if (!(ch is >= '0' and <= '9' or >= 'a' and <= 'f'))
                return false;
        }

        return true;
    }

    /// <summary>
    /// 多文件编译组聚合哈希：按路径序数排序后对每行 <c>path\0sha256\n</c> 的 UTF-8 字节求 SHA-256。
    /// 与生成端、校验端共用同一实现，保证条目哈希可复算。
    /// </summary>
    public static string ComputeScriptGroupHash(IEnumerable<ContentPackFile> files)
    {
        var builder = new StringBuilder();
        foreach (var file in files.OrderBy(f => f.Path, StringComparer.Ordinal))
            builder.Append(file.Path).Append('\0').Append(file.Sha256).Append('\n');
        return Sha256Utf8(builder.ToString());
    }
}
