using System.Globalization;
using System.Text;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Studio;

/// <summary>
/// Timeline Studio 路径安全守卫与临时目录/备份文件辅助器：
/// 负责白名单根目录维护、路径穿越（<c>..</c>）与扩展名校验、草稿脚本落盘以及 <c>.bak</c> 备份生成。
/// </summary>
internal sealed class StudioPathGuard
{
    public static readonly string[] AllowedTimelineExtensions = ["encounter.json", ".encounter.json", ".job.json"];
    public static readonly string[] AllowedEncounterExtensions = ["encounter.json", ".encounter.json"];
    public static readonly string[] AllowedJobExtensions = [".job.json"];
    public static readonly string[] AllowedScriptExtensions = [".cs"];

    private readonly string _packsDir;
    private readonly object _rootsLock = new();
    private readonly HashSet<string> _allowedRoots = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _readOnlyRoots = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>使用 <paramref name="packsDir"/>（只读）、可选 <paramref name="bundledPacksDir"/>（只读）与可选 <paramref name="workspaceDir"/>（可写）初始化路径守卫。</summary>
    public StudioPathGuard(string packsDir, string? bundledPacksDir = null, string? workspaceDir = null)
    {
        _packsDir = packsDir;
        var packsRoot = EnsureTrailingSeparator(packsDir);
        _allowedRoots.Add(packsRoot);
        // 所有内容包（_official、受管包、local 草稿与内置 Packs）均为只读；仅 StudioWorkspace 允许原位编辑与备份。
        _readOnlyRoots.Add(packsRoot);
        if (!string.IsNullOrWhiteSpace(bundledPacksDir))
        {
            var bundledWithSep = EnsureTrailingSeparator(bundledPacksDir);
            if (!string.Equals(bundledWithSep, packsRoot, StringComparison.OrdinalIgnoreCase))
            {
                _allowedRoots.Add(bundledWithSep);
                _readOnlyRoots.Add(bundledWithSep);
            }
        }

        if (!string.IsNullOrWhiteSpace(workspaceDir))
        {
            var workspaceWithSep = EnsureTrailingSeparator(workspaceDir);
            _allowedRoots.Add(workspaceWithSep);
            _readOnlyRoots.Remove(workspaceWithSep);
        }
    }

    /// <summary>判断目标路径是否位于只读内置 Packs 或用户 <c>_official</c> 包内（允许加载，禁止原位覆写）。</summary>
    public bool IsInReadOnlyRoot(string fullFilePath)
    {
        if (string.IsNullOrWhiteSpace(fullFilePath))
            return false;

        var normalized = Path.GetFullPath(fullFilePath);
        lock (_rootsLock)
        {
            foreach (var root in _readOnlyRoots)
            {
                if (normalized.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    /// <summary>将指定文件所在目录纳入允许覆盖保存的白名单根目录。</summary>
    public void AddAllowedDirectoryForFile(string fullFilePath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(fullFilePath));
        if (string.IsNullOrEmpty(dir))
            return;

        lock (_rootsLock)
        {
            _allowedRoots.Add(EnsureTrailingSeparator(dir));
        }
    }

    /// <summary>校验路径安全性：拒绝 <c>..</c> 越界段、非法字符、不允许的扩展名以及白名单根目录外的写入目标。</summary>
    public bool TryResolveSafePath(
        string? rawPath,
        IReadOnlyList<string> allowedExtensions,
        bool requireInAllowedRoots,
        string? relativeBaseDir,
        out string fullPath,
        out string error)
        => TryResolveSafePath(rawPath, allowedExtensions, requireInAllowedRoots, relativeBaseDir, out fullPath, out error, out _, out _);

    /// <summary>校验路径安全性并返回结构化错误码与模板参数。</summary>
    public bool TryResolveSafePath(
        string? rawPath,
        IReadOnlyList<string> allowedExtensions,
        bool requireInAllowedRoots,
        string? relativeBaseDir,
        out string fullPath,
        out string error,
        out string? errorCode,
        out IReadOnlyDictionary<string, string>? errorArgs)
    {
        fullPath = string.Empty;
        error = string.Empty;
        errorCode = null;
        errorArgs = null;

        if (string.IsNullOrWhiteSpace(rawPath))
        {
            error = "Path cannot be empty.";
            errorCode = "STUDIO-PATH-EMPTY";
            return false;
        }

        var trimmed = rawPath.Trim();
        if (trimmed.IndexOf('\0') >= 0 || trimmed.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            error = $"Path '{rawPath}' contains invalid characters.";
            errorCode = "STUDIO-PATH-INVALID-CHARS";
            errorArgs = new Dictionary<string, string>(StringComparer.Ordinal) { ["path"] = rawPath };
            return false;
        }

        var segments = trimmed.Split(['/', '\\'], StringSplitOptions.None);
        foreach (var seg in segments)
        {
            if (seg == "..")
            {
                error = $"Path '{rawPath}' must not contain '..' traversal segments.";
                errorCode = "STUDIO-PATH-TRAVERSAL";
                errorArgs = new Dictionary<string, string>(StringComparer.Ordinal) { ["path"] = rawPath };
                return false;
            }
        }

        string candidate;
        if (Path.IsPathRooted(trimmed))
        {
            candidate = Path.GetFullPath(trimmed);
        }
        else if (!string.IsNullOrWhiteSpace(relativeBaseDir))
        {
            candidate = Path.GetFullPath(Path.Combine(relativeBaseDir, trimmed));
        }
        else
        {
            candidate = Path.GetFullPath(Path.Combine(_packsDir, trimmed));
        }

        var fileName = Path.GetFileName(candidate);
        var hasAllowedExt = false;
        for (var i = 0; i < allowedExtensions.Count; i++)
        {
            var rule = allowedExtensions[i];
            if (rule.StartsWith('.'))
            {
                if (fileName.EndsWith(rule, StringComparison.OrdinalIgnoreCase) && fileName.Length > rule.Length)
                {
                    hasAllowedExt = true;
                    break;
                }
            }
            else if (string.Equals(fileName, rule, StringComparison.OrdinalIgnoreCase))
            {
                hasAllowedExt = true;
                break;
            }
        }

        if (!hasAllowedExt)
        {
            var expected = string.Join(", ", allowedExtensions);
            error = $"Path '{rawPath}' has disallowed extension (expected {expected}).";
            errorCode = "STUDIO-PATH-DISALLOWED-EXT";
            errorArgs = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["path"] = rawPath,
                ["expected"] = expected,
            };
            return false;
        }

        if (requireInAllowedRoots)
        {
            lock (_rootsLock)
            {
                var allowed = false;
                foreach (var root in _allowedRoots)
                {
                    if (candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    {
                        allowed = true;
                        break;
                    }
                }

                if (!allowed)
                {
                    error = $"Path '{rawPath}' is outside allowed session directories.";
                    errorCode = "STUDIO-PATH-OUTSIDE-ROOT";
                    errorArgs = new Dictionary<string, string>(StringComparer.Ordinal) { ["path"] = rawPath };
                    return false;
                }
            }
        }

        fullPath = candidate;
        return true;
    }

    /// <summary>校验并标准化草稿随附的相对脚本路径列表（拒绝空路径、非法路径与重复项）。</summary>
    public static bool TryValidateDraftScripts(
        IReadOnlyList<ScriptDraftItem>? scripts,
        out List<(string RelativePath, string Content)> normalized,
        out string error)
        => TryValidateDraftScripts(scripts, out normalized, out error, out _, out _);

    /// <summary>校验并标准化草稿随附的相对脚本路径列表，同时返回结构化错误码与模板参数。</summary>
    public static bool TryValidateDraftScripts(
        IReadOnlyList<ScriptDraftItem>? scripts,
        out List<(string RelativePath, string Content)> normalized,
        out string error,
        out string? errorCode,
        out IReadOnlyDictionary<string, string>? errorArgs)
    {
        normalized = [];
        error = string.Empty;
        errorCode = null;
        errorArgs = null;
        if (scripts is null || scripts.Count == 0)
            return true;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in scripts)
        {
            if (string.IsNullOrWhiteSpace(item.RelativePath))
            {
                error = "Script relativePath cannot be empty.";
                errorCode = "STUDIO-SCRIPT-PATH-EMPTY";
                return false;
            }

            if (!TimelineDocumentValidator.TryValidateRelativeScriptPath(item.RelativePath, out var cleanPath, out var reason))
            {
                error = $"Invalid script path '{item.RelativePath}': {reason}.";
                errorCode = "STUDIO-SCRIPT-PATH-INVALID";
                errorArgs = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["path"] = item.RelativePath,
                    ["reason"] = reason,
                };
                return false;
            }

            if (!seen.Add(cleanPath))
            {
                error = $"Duplicate script path '{cleanPath}'.";
                errorCode = "STUDIO-SCRIPT-PATH-DUPLICATE";
                errorArgs = new Dictionary<string, string>(StringComparer.Ordinal) { ["path"] = cleanPath };
                return false;
            }

            normalized.Add((cleanPath, item.Content ?? string.Empty));
        }

        return true;
    }

    /// <summary>将草稿脚本安全写入隔离临时目录。</summary>
    public static async Task WriteScriptsToDirectoryAsync(string baseDir, List<(string RelativePath, string Content)> scripts)
    {
        var baseWithSep = EnsureTrailingSeparator(Path.GetFullPath(baseDir));
        foreach (var (rel, content) in scripts)
        {
            var dest = Path.GetFullPath(Path.Combine(baseDir, rel));
            if (!dest.StartsWith(baseWithSep, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Script path '{rel}' escapes target directory.");

            EnsureParentDir(dest);
            await File.WriteAllTextAsync(dest, content, Encoding.UTF8).ConfigureAwait(false);
        }
    }

    /// <summary>规范化目录路径并以目录分隔符结尾。</summary>
    public static string EnsureTrailingSeparator(string path)
    {
        var full = Path.GetFullPath(path);
        return full.EndsWith(Path.DirectorySeparatorChar) ? full : full + Path.DirectorySeparatorChar;
    }

    /// <summary>确保目标文件路径的父目录已创建。</summary>
    public static void EnsureParentDir(string filePath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
    }

    /// <summary>当开启备份且原文件存在时创建时间戳 <c>.bak</c> 副本。</summary>
    public static string? CreateBackupIfExists(string targetPath, bool backup)
    {
        if (!backup || !File.Exists(targetPath))
            return null;

        var timestamp = DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var candidate = $"{targetPath}.bak.{timestamp}";
        var suffix = 1;
        while (File.Exists(candidate))
        {
            candidate = $"{targetPath}.bak.{timestamp}.{suffix}";
            suffix++;
        }

        File.Copy(targetPath, candidate, overwrite: false);
        return candidate;
    }

    /// <summary>创建用于单次校验或部署的隔离临时目录。</summary>
    public static string CreateIsolatedTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ae4-studio-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>静默清理隔离临时目录。</summary>
    public static void DeleteDirectoryQuietly(string dir)
    {
        if (!Directory.Exists(dir))
            return;

        try
        {
            Directory.Delete(dir, recursive: true);
        }
        catch
        {
        }
    }
}
