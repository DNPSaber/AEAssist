using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace AEAssist4.Studio;

/// <summary>
/// Trust Studio 路径安全守卫与原子落盘辅助器：
/// 严格拦截路径穿越（<c>..</c>）、非法字符、根目录越界读写以及不允许的扩展名，确保仅向白名单目录写入。
/// </summary>
[SuppressMessage(
    "AEAssist4",
    "AEAS0011",
    Justification = "Offline local HTTP studio tool maintains thread-safe allowed root whitelist across concurrent local requests.")]
public sealed class StudioPathGuard
{
    /// <summary>允许的 C# 脚本扩展名列表。</summary>
    public static readonly string[] AllowedScriptExtensions = [".cs"];

    /// <summary>允许的战斗日志与回放数据扩展名列表。</summary>
    public static readonly string[] AllowedLogAndReplayExtensions = [".jsonl", ".json"];

    /// <summary>允许的副本流程定义扩展名列表。</summary>
    public static readonly string[] AllowedFlowExtensions = [".flow.json"];

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly HashSet<string> ReservedWindowsDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private readonly string _overridesRoot;
    private readonly string _overridesRootWithSep;
    private readonly object _rootsLock = new();
    private readonly HashSet<string> _allowedReadRoots = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>使用用户覆写根目录与可选附加可读目录初始化路径守卫。</summary>
    public StudioPathGuard(string overridesRoot, IEnumerable<string>? additionalReadRoots = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(overridesRoot);
        _overridesRoot = Path.GetFullPath(overridesRoot);
        _overridesRootWithSep = EnsureTrailingSeparator(_overridesRoot);
        _allowedReadRoots.Add(_overridesRootWithSep);

        if (additionalReadRoots is not null)
        {
            foreach (var root in additionalReadRoots)
            {
                if (!string.IsNullOrWhiteSpace(root))
                    _allowedReadRoots.Add(EnsureTrailingSeparator(root));
            }
        }
    }

    /// <summary>用户覆写根目录规范化全路径。</summary>
    public string OverridesRoot => _overridesRoot;

    /// <summary>注册额外的可读白名单根目录。</summary>
    public void AddAllowedReadRoot(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
            return;

        lock (_rootsLock)
        {
            _allowedReadRoots.Add(EnsureTrailingSeparator(directoryPath));
        }
    }

    /// <summary>
    /// 校验并解析覆写目标文件路径：<c>&lt;OverridesRoot&gt;/&lt;DutyKey&gt;/&lt;FileName&gt;.cs</c>。
    /// 严禁 <paramref name="dutyKey"/> 或 <paramref name="fileName"/> 包含路径分隔符、<c>..</c> 或越界段。
    /// </summary>
    public bool TryResolveOverridePath(
        string? dutyKey,
        string? fileName,
        out string fullPath,
        out string error,
        out string errorCode)
    {
        fullPath = string.Empty;
        error = string.Empty;
        errorCode = string.Empty;

        if (!TryValidateSingleSegment(dutyKey, "dutyKey", out var cleanDutyKey, out error, out errorCode))
            return false;

        if (!TryValidateSingleSegment(fileName, "fileName", out var cleanFileName, out error, out errorCode))
            return false;

        if (!cleanFileName.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            error = $"Override file '{cleanFileName}' must use the .cs extension.";
            errorCode = "STUDIO-PATH-DISALLOWED-EXT";
            return false;
        }

        var dutyDir = Path.GetFullPath(Path.Combine(_overridesRoot, cleanDutyKey));
        var dutyDirWithSep = EnsureTrailingSeparator(dutyDir);
        if (!dutyDirWithSep.StartsWith(_overridesRootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            error = $"Duty directory for '{cleanDutyKey}' escapes overrides root.";
            errorCode = "STUDIO-PATH-OUTSIDE-ROOT";
            return false;
        }

        var candidate = Path.GetFullPath(Path.Combine(dutyDir, cleanFileName));
        if (!candidate.StartsWith(dutyDirWithSep, StringComparison.OrdinalIgnoreCase)
            || !candidate.StartsWith(_overridesRootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            error = $"Override path '{cleanDutyKey}/{cleanFileName}' escapes overrides root.";
            errorCode = "STUDIO-PATH-OUTSIDE-ROOT";
            return false;
        }

        fullPath = candidate;
        return true;
    }

    /// <summary>
    /// 校验并解析副本流程文件路径：<c>&lt;scriptsRoot&gt;/flows/&lt;territoryId&gt;.flow.json</c>。
    /// 严格限定 <paramref name="territoryId"/> &gt; 0 并拦截任何路径穿越或根目录越界。
    /// </summary>
    public static bool TryResolveFlowFilePath(
        string? scriptsRoot,
        uint territoryId,
        out string fullPath,
        out string error,
        out string errorCode)
    {
        fullPath = string.Empty;
        error = string.Empty;
        errorCode = string.Empty;

        if (string.IsNullOrWhiteSpace(scriptsRoot))
        {
            error = "Scripts root directory cannot be empty.";
            errorCode = "STUDIO-PATH-EMPTY";
            return false;
        }

        if (territoryId == 0u)
        {
            error = "Flow territoryId must be greater than zero.";
            errorCode = "STUDIO-FLOW-INVALID-TERRITORY";
            return false;
        }

        var rootFull = Path.GetFullPath(scriptsRoot);
        var rootWithSep = EnsureTrailingSeparator(rootFull);
        var flowsDir = Path.GetFullPath(Path.Combine(rootFull, "flows"));
        var flowsDirWithSep = EnsureTrailingSeparator(flowsDir);
        if (!flowsDirWithSep.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            error = "Flows directory escapes scripts root.";
            errorCode = "STUDIO-PATH-OUTSIDE-ROOT";
            return false;
        }

        var fileName = $"{territoryId}.flow.json";
        var candidate = Path.GetFullPath(Path.Combine(flowsDir, fileName));
        var parentDir = Path.GetDirectoryName(candidate);
        if (string.IsNullOrEmpty(parentDir)
            || !string.Equals(EnsureTrailingSeparator(parentDir), flowsDirWithSep, StringComparison.OrdinalIgnoreCase)
            || !candidate.StartsWith(flowsDirWithSep, StringComparison.OrdinalIgnoreCase)
            || !candidate.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            error = $"Flow path '{fileName}' escapes flows directory.";
            errorCode = "STUDIO-PATH-OUTSIDE-ROOT";
            return false;
        }

        fullPath = candidate;
        return true;
    }

    /// <summary>
    /// 校验本地读取文件路径（拒绝 <c>..</c> 穿越、非法字符、禁止扩展名与白名单根目录外路径）。
    /// </summary>
    public bool TryResolveSafeReadPath(
        string? rawPath,
        IReadOnlyList<string> allowedExtensions,
        string? relativeBaseDir,
        out string fullPath,
        out string error,
        out string errorCode)
    {
        fullPath = string.Empty;
        error = string.Empty;
        errorCode = string.Empty;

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
            return false;
        }

        var segments = trimmed.Split(['/', '\\'], StringSplitOptions.None);
        for (var i = 0; i < segments.Length; i++)
        {
            if (segments[i] == "..")
            {
                error = $"Path '{rawPath}' must not contain '..' traversal segments.";
                errorCode = "STUDIO-PATH-TRAVERSAL";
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
            candidate = Path.GetFullPath(Path.Combine(_overridesRoot, trimmed));
        }

        var hasExt = false;
        for (var i = 0; i < allowedExtensions.Count; i++)
        {
            if (candidate.EndsWith(allowedExtensions[i], StringComparison.OrdinalIgnoreCase))
            {
                hasExt = true;
                break;
            }
        }

        if (!hasExt)
        {
            error = $"Path '{rawPath}' has disallowed extension (expected {string.Join(", ", allowedExtensions)}).";
            errorCode = "STUDIO-PATH-DISALLOWED-EXT";
            return false;
        }

        var resolvedCandidate = ResolveLinkTargetIfPresent(candidate);
        lock (_rootsLock)
        {
            var inRoot = false;
            foreach (var root in _allowedReadRoots)
            {
                if (resolvedCandidate.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                    && candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    inRoot = true;
                    break;
                }
            }

            if (!inRoot)
            {
                error = $"Path '{rawPath}' is outside allowed studio directories.";
                errorCode = "STUDIO-PATH-OUTSIDE-ROOT";
                return false;
            }
        }

        fullPath = resolvedCandidate;
        return true;
    }

    /// <summary>校验相对于根目录的清单相对路径（禁止 rooted、<c>..</c>、非法字符与越界）。</summary>
    public static bool TryResolveContainedRelativePath(string rootDir, string? relativePath, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(relativePath))
            return false;

        var trimmed = relativePath.Trim();
        if (Path.IsPathRooted(trimmed)
            || trimmed.IndexOf('\0') >= 0
            || trimmed.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            return false;
        }

        var segments = trimmed.Split(['/', '\\'], StringSplitOptions.None);
        for (var i = 0; i < segments.Length; i++)
        {
            if (segments[i] == "..")
                return false;
        }

        var rootWithSep = EnsureTrailingSeparator(rootDir);
        var candidate = Path.GetFullPath(Path.Combine(rootWithSep, trimmed.Replace('/', Path.DirectorySeparatorChar)));
        var resolved = ResolveLinkTargetIfPresent(candidate);
        if (!candidate.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase)
            || !resolved.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        fullPath = resolved;
        return true;
    }

    private static string ResolveLinkTargetIfPresent(string fullPath)
    {
        try
        {
            if (File.Exists(fullPath))
            {
                var fi = new FileInfo(fullPath);
                if (fi.LinkTarget is not null)
                    return Path.GetFullPath(fi.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? fullPath);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return fullPath;
    }

    /// <summary>原子写入 UTF-8（无 BOM）文本文件并刷盘，避免中途崩溃留下半截源码。</summary>
    public static void WriteTextAtomic(string fullPath, string content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        var full = Path.GetFullPath(fullPath);
        var parent = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);

        var tempPath = full + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            var bytes = Utf8NoBom.GetBytes(content ?? string.Empty);
            using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tempPath, full, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
        }
    }

    /// <summary>规范化目录路径并以系统分隔符结尾。</summary>
    public static string EnsureTrailingSeparator(string path)
    {
        var full = Path.GetFullPath(path);
        return full.EndsWith(Path.DirectorySeparatorChar) ? full : full + Path.DirectorySeparatorChar;
    }

    /// <summary>校验单个路径段（不含分隔符、<c>..</c>、非法字符或驱动器冒号）。</summary>
    private static bool TryValidateSingleSegment(
        string? raw,
        string paramLabel,
        out string clean,
        out string error,
        out string errorCode)
    {
        clean = string.Empty;
        error = string.Empty;
        errorCode = string.Empty;

        if (string.IsNullOrWhiteSpace(raw))
        {
            error = $"Parameter '{paramLabel}' cannot be empty.";
            errorCode = "STUDIO-PATH-EMPTY";
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed is "." or ".."
            || trimmed.EndsWith('.')
            || trimmed.EndsWith(' ')
            || trimmed.Contains("..", StringComparison.Ordinal)
            || trimmed.IndexOf('/') >= 0
            || trimmed.IndexOf('\\') >= 0
            || trimmed.IndexOf(':') >= 0
            || trimmed.IndexOf('\0') >= 0
            || trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = $"Parameter '{paramLabel}' contains illegal path traversal or separator characters.";
            errorCode = "STUDIO-PATH-TRAVERSAL";
            return false;
        }

        var stem = trimmed;
        var dotIdx = stem.IndexOf('.');
        if (dotIdx >= 0)
            stem = stem[..dotIdx];
        if (ReservedWindowsDeviceNames.Contains(stem.TrimEnd()))
        {
            error = $"Parameter '{paramLabel}' uses a reserved Windows device name.";
            errorCode = "STUDIO-PATH-RESERVED-NAME";
            return false;
        }

        clean = trimmed;
        return true;
    }
}
