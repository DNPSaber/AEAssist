using System.Security.Cryptography;
using System.Text.Json;

namespace AEAssist4.DutyFlow;

/// <summary>单个 <c>*.flow.json</c> 加载或校验失败详情。</summary>
public sealed record DutyFlowLoadError(
    string FilePath,
    string Message,
    IReadOnlyList<DutyFlowValidationIssue> ValidationIssues);

/// <summary>已装载流程文档的文件元数据（路径、SHA-256 十六进制哈希与字节长度）。</summary>
public readonly record struct DutyFlowDocumentMeta(
    string FilePath,
    string Sha256Hex,
    long ByteLength);

/// <summary>原子热重载执行结果摘要。</summary>
public sealed record DutyFlowReloadResult(
    bool Changed,
    int LoadedCount,
    int ErrorCount,
    IReadOnlyList<DutyFlowLoadError> Errors);

/// <summary>
/// 目录驱动的纯 JSON 副本流程目录（加载、严格校验与基于内容哈希的热重载，零硬编码目录、零后台线程）。
/// </summary>
public sealed class DutyFlowCatalog
{
    /// <summary>流程文件匹配模式。</summary>
    public const string FileSearchPattern = "*.flow.json";

    private readonly Dictionary<uint, DutyFlowDocument> _byTerritory = [];
    private readonly Dictionary<string, DutyFlowDocument> _byDutyKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, DutyFlowDocument> _byConditionId = [];
    private readonly Dictionary<uint, DutyFlowDocumentMeta> _metaByTerritory = [];
    private readonly Dictionary<string, DutyFlowDocumentMeta> _metaByDutyKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, DutyFlowDocumentMeta> _metaByConditionId = [];
    private readonly Dictionary<string, DutyFlowDocument> _lastDocByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DutyFlowDocumentMeta> _lastMetaByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]> _fileHashes = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<DutyFlowDocument> _documents = [];
    private readonly List<DutyFlowLoadError> _lastErrors = [];
    private readonly IReadOnlyList<DutyFlowDocument> _documentsReadOnly;
    private readonly IReadOnlyList<DutyFlowLoadError> _lastErrorsReadOnly;
    private readonly DutyFlowValidationOptions _validationOptions;

    private string? _directoryPath;
    private string? _bundledDirectoryPath;
    private string? _userDirectoryPath;
    private string[]? _bundledFilePaths;
    private int _version;

    /// <summary>构造副本流程目录。</summary>
    public DutyFlowCatalog(DutyFlowValidationOptions? validationOptions = null)
    {
        _validationOptions = validationOptions ?? DutyFlowValidationOptions.Default;
        _documentsReadOnly = _documents.AsReadOnly();
        _lastErrorsReadOnly = _lastErrors.AsReadOnly();
    }

    /// <summary>当前目录有效内容版本号（每次有效集合变化时单调递增）。</summary>
    public int Version => _version;

    /// <summary>当前已绑定的流程 JSON 主目录路径（双目录模式下为用户目录）。</summary>
    public string? DirectoryPath => _directoryPath;

    /// <summary>当前已绑定的只读内置流程 JSON 目录路径（单目录模式下为 null）。</summary>
    public string? BundledDirectoryPath => _bundledDirectoryPath;

    /// <summary>当前已绑定的可写用户流程 JSON 目录路径。</summary>
    public string? UserDirectoryPath => _userDirectoryPath;

    /// <summary>已成功通过校验并装载的全部副本流程文档（只读包装）。</summary>
    public IReadOnlyList<DutyFlowDocument> Documents => _documentsReadOnly;

    /// <summary>最近一次加载/重载期间收集到的错误列表（只读包装）。</summary>
    public IReadOnlyList<DutyFlowLoadError> LastErrors => _lastErrorsReadOnly;

    /// <summary>按 <c>TerritoryId</c> 查找流程文档。</summary>
    public bool TryGetByTerritory(uint territoryId, out DutyFlowDocument document) =>
        _byTerritory.TryGetValue(territoryId, out document!);

    /// <summary>按 <c>DutyKey</c> 查找流程文档。</summary>
    public bool TryGetByDutyKey(string dutyKey, out DutyFlowDocument document) =>
        _byDutyKey.TryGetValue(dutyKey, out document!);

    /// <summary>按 <c>ContentFinderConditionId</c> 查找流程文档。</summary>
    public bool TryGetByConditionId(uint conditionId, out DutyFlowDocument document) =>
        _byConditionId.TryGetValue(conditionId, out document!);

    /// <summary>按 <c>TerritoryId</c> 查询已装载文档的文件元数据（路径与 SHA-256）。</summary>
    public bool TryGetMetadata(uint territoryId, out DutyFlowDocumentMeta meta) =>
        _metaByTerritory.TryGetValue(territoryId, out meta);

    /// <summary>从指定目录扫描并全量加载所有 <c>*.flow.json</c> 文件，返回成功加载的文档数。</summary>
    public int LoadFromDirectory(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
            throw new ArgumentException("Directory path must not be empty.", nameof(directoryPath));

        return LoadFromDirectories(bundledDirectoryPath: null, userDirectoryPath: directoryPath);
    }

    /// <summary>
    /// 从只读内置目录与可写用户目录合并加载 <c>*.flow.json</c>：先载内置基线，再以用户目录同
    /// <c>TerritoryId</c> / <c>DutyKey</c> 的合法文档覆盖或追加，确保列表零重复。
    /// </summary>
    public int LoadFromDirectories(string? bundledDirectoryPath, string? userDirectoryPath)
    {
        var normalizedBundled = NormalizeOptionalDirectory(bundledDirectoryPath);
        var normalizedUser = NormalizeOptionalDirectory(userDirectoryPath);
        if (normalizedBundled is not null
            && normalizedUser is not null
            && string.Equals(normalizedBundled, normalizedUser, StringComparison.OrdinalIgnoreCase))
        {
            normalizedBundled = null;
        }

        _bundledFilePaths = null;
        _bundledDirectoryPath = normalizedBundled;
        _userDirectoryPath = normalizedUser;
        _directoryPath = normalizedUser ?? normalizedBundled;
        return Reload();
    }

    /// <summary>
    /// 从显式内置物理文件列表与可选用户目录合并加载 <c>*.flow.json</c>：避免创建临时 overlay 目录或复制文件，
    /// 保留每个文档真实的源文件路径供元数据与哈希增量复用。
    /// </summary>
    public int LoadFromBundledFilesAndUserDirectory(
        IReadOnlyList<string> bundledFilePaths,
        string? userDirectoryPath,
        string? bundledDirectoryPath = null)
    {
        ArgumentNullException.ThrowIfNull(bundledFilePaths);
        _bundledFilePaths = NormalizeFilePaths(bundledFilePaths);
        _bundledDirectoryPath = NormalizeOptionalDirectory(bundledDirectoryPath);
        _userDirectoryPath = NormalizeOptionalDirectory(userDirectoryPath);
        _directoryPath = _userDirectoryPath ?? _bundledDirectoryPath;
        return Reload();
    }

    /// <summary>
    /// 原子同步流程源（显式内置物理文件列表或内置目录 + 用户目录）并执行基于内容哈希的增量重载。
    /// 不预先清空旧文档，确保未变更文件直接复用既有实例且不触发无效反序列化。
    /// </summary>
    public bool TrySyncSourcesAtomic(
        IReadOnlyList<string>? bundledFilePaths,
        string? bundledDirectoryPath,
        string? userDirectoryPath,
        out DutyFlowReloadResult result,
        bool keepLastValidOnError = true)
    {
        var normalizedBundledDir = NormalizeOptionalDirectory(bundledDirectoryPath);
        var normalizedUserDir = NormalizeOptionalDirectory(userDirectoryPath);
        if (bundledFilePaths is null
            && normalizedBundledDir is not null
            && normalizedUserDir is not null
            && string.Equals(normalizedBundledDir, normalizedUserDir, StringComparison.OrdinalIgnoreCase))
        {
            normalizedBundledDir = null;
        }

        _bundledFilePaths = bundledFilePaths is null ? null : NormalizeFilePaths(bundledFilePaths);
        _bundledDirectoryPath = normalizedBundledDir;
        _userDirectoryPath = normalizedUserDir;
        _directoryPath = normalizedUserDir ?? normalizedBundledDir;
        return TryReloadAtomic(out result, keepLastValidOnError);
    }

    /// <summary>全量重新扫描当前绑定目录并更新索引与内容哈希快照。</summary>
    public int Reload()
    {
        Clear();

        var sources = EnumerateSourceFiles(_lastErrors);
        var bundledPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < sources.Count; i++)
        {
            var (path, isUser) = sources[i];
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _lastErrors.Add(new DutyFlowLoadError(path, ex.Message, []));
                continue;
            }

            var hash = SHA256.HashData(bytes);
            _fileHashes[path] = hash;
            var meta = new DutyFlowDocumentMeta(path, Convert.ToHexString(hash), bytes.LongLength);

            if (!TryParseAndValidate(path, bytes, _validationOptions, out var doc, out var err))
            {
                _lastErrors.Add(err!);
                continue;
            }

            if (TryRegisterInto(
                path,
                doc!,
                meta,
                isUser,
                bundledPaths,
                _byTerritory,
                _byDutyKey,
                _byConditionId,
                _metaByTerritory,
                _metaByDutyKey,
                _metaByConditionId,
                _lastDocByPath,
                _lastMetaByPath,
                _fileHashes,
                _documents,
                _lastErrors) && !isUser)
            {
                bundledPaths.Add(path);
            }
        }

        if (_documents.Count > 0)
            _version++;
        return _documents.Count;
    }

    /// <summary>
    /// 原子重载当前绑定目录：先在临时集合内完成扫描、读取与哈希比对，仅对内容变化或新增的文件执行反序列化与严格校验，绝不预清空旧文档。
    /// 当 <paramref name="keepLastValidOnError"/> 为 <c>true</c> 时，I/O 占用或校验失败的文件保留其上一份合法版本。
    /// 当绑定目录不存在且 <paramref name="keepLastValidOnError"/> 为 <c>false</c> 时清空缓存并返回 <c>true</c>。
    /// </summary>
    public bool TryReloadAtomic(out DutyFlowReloadResult result, bool keepLastValidOnError = true)
    {
        if (!HasAnyConfiguredSource())
        {
            var hadContent = _documents.Count > 0 || _fileHashes.Count > 0;
            if (!keepLastValidOnError)
            {
                Clear();
                result = new DutyFlowReloadResult(hadContent, 0, 0, []);
                return true;
            }

            result = new DutyFlowReloadResult(false, _documents.Count, 0, []);
            return false;
        }

        var nextErrors = new List<DutyFlowLoadError>();
        var sources = EnumerateSourceFiles(nextErrors);
        var bundledPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var nextByTerritory = new Dictionary<uint, DutyFlowDocument>();
        var nextByDutyKey = new Dictionary<string, DutyFlowDocument>(StringComparer.OrdinalIgnoreCase);
        var nextByConditionId = new Dictionary<uint, DutyFlowDocument>();
        var nextMetaByTerritory = new Dictionary<uint, DutyFlowDocumentMeta>();
        var nextMetaByDutyKey = new Dictionary<string, DutyFlowDocumentMeta>(StringComparer.OrdinalIgnoreCase);
        var nextMetaByConditionId = new Dictionary<uint, DutyFlowDocumentMeta>();
        var nextDocByPath = new Dictionary<string, DutyFlowDocument>(StringComparer.OrdinalIgnoreCase);
        var nextMetaByPath = new Dictionary<string, DutyFlowDocumentMeta>(StringComparer.OrdinalIgnoreCase);
        var nextHashes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var nextDocs = new List<DutyFlowDocument>();
        var keptFallbackList = new List<(string Path, bool IsUser, DutyFlowDocument Doc, DutyFlowDocumentMeta Meta, byte[]? Hash)>();

        for (var i = 0; i < sources.Count; i++)
        {
            var (path, isUser) = sources[i];
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                nextErrors.Add(new DutyFlowLoadError(path, ex.Message, []));
                if (keepLastValidOnError && _lastDocByPath.TryGetValue(path, out var oldDoc) && _lastMetaByPath.TryGetValue(path, out var oldMeta))
                {
                    _fileHashes.TryGetValue(path, out var prevHash);
                    keptFallbackList.Add((path, isUser, oldDoc, oldMeta, prevHash));
                }
                continue;
            }

            var hash = SHA256.HashData(bytes);
            _fileHashes.TryGetValue(path, out var oldHash);

            DutyFlowDocument? doc;
            DutyFlowDocumentMeta meta;
            if (oldHash is not null
                && oldHash.AsSpan().SequenceEqual(hash)
                && _lastDocByPath.TryGetValue(path, out var cachedDoc)
                && _lastMetaByPath.TryGetValue(path, out var cachedMeta))
            {
                // 哈希未变化且存在已校验缓存：跳过 JSON 反序列化与静态校验，复用既有文档实例。
                doc = cachedDoc;
                meta = cachedMeta;
            }
            else
            {
                if (!TryParseAndValidate(path, bytes, _validationOptions, out doc, out var err))
                {
                    nextErrors.Add(err!);
                    if (keepLastValidOnError && _lastDocByPath.TryGetValue(path, out var oldDoc) && _lastMetaByPath.TryGetValue(path, out var oldMeta))
                    {
                        keptFallbackList.Add((path, isUser, oldDoc, oldMeta, oldHash));
                    }
                    else
                    {
                        nextHashes[path] = hash;
                    }
                    continue;
                }

                meta = new DutyFlowDocumentMeta(path, Convert.ToHexString(hash), bytes.LongLength);
            }

            if (TryRegisterInto(
                path,
                doc!,
                meta,
                isUser,
                bundledPaths,
                nextByTerritory,
                nextByDutyKey,
                nextByConditionId,
                nextMetaByTerritory,
                nextMetaByDutyKey,
                nextMetaByConditionId,
                nextDocByPath,
                nextMetaByPath,
                nextHashes,
                nextDocs,
                nextErrors))
            {
                nextHashes[path] = hash;
                if (!isUser)
                    bundledPaths.Add(path);
            }
            else if (keepLastValidOnError && _lastDocByPath.TryGetValue(path, out var oldDoc) && _lastMetaByPath.TryGetValue(path, out var oldMeta))
            {
                keptFallbackList.Add((path, isUser, oldDoc, oldMeta, oldHash));
            }
        }

        for (var i = 0; i < keptFallbackList.Count; i++)
        {
            var kept = keptFallbackList[i];
            if (TryRegisterInto(
                kept.Path,
                kept.Doc,
                kept.Meta,
                kept.IsUser,
                bundledPaths,
                nextByTerritory,
                nextByDutyKey,
                nextByConditionId,
                nextMetaByTerritory,
                nextMetaByDutyKey,
                nextMetaByConditionId,
                nextDocByPath,
                nextMetaByPath,
                nextHashes,
                nextDocs,
                nextErrors))
            {
                if (kept.Hash is not null)
                    nextHashes[kept.Path] = kept.Hash;
                if (!kept.IsUser)
                    bundledPaths.Add(kept.Path);
            }
        }

        var changed = HasEffectiveCatalogChanged(_lastMetaByPath, nextMetaByPath);

        // 无致命清表：将临时验证完成的全部集合原子替换到当前目录。
        ReplaceDictionary(_byTerritory, nextByTerritory);
        ReplaceDictionary(_byDutyKey, nextByDutyKey);
        ReplaceDictionary(_byConditionId, nextByConditionId);
        ReplaceDictionary(_metaByTerritory, nextMetaByTerritory);
        ReplaceDictionary(_metaByDutyKey, nextMetaByDutyKey);
        ReplaceDictionary(_metaByConditionId, nextMetaByConditionId);
        ReplaceDictionary(_lastDocByPath, nextDocByPath);
        ReplaceDictionary(_lastMetaByPath, nextMetaByPath);
        ReplaceDictionary(_fileHashes, nextHashes);
        _documents.Clear();
        _documents.AddRange(nextDocs);
        _lastErrors.Clear();
        _lastErrors.AddRange(nextErrors);
        if (changed)
            _version++;

        result = new DutyFlowReloadResult(changed, _documents.Count, _lastErrors.Count, _lastErrors.ToArray());
        return _lastErrors.Count == 0;
    }

    private static bool HasEffectiveCatalogChanged(
        Dictionary<string, DutyFlowDocumentMeta> previous,
        Dictionary<string, DutyFlowDocumentMeta> next)
    {
        if (previous.Count != next.Count)
            return true;

        foreach (var kv in next)
        {
            if (!previous.TryGetValue(kv.Key, out var oldMeta)
                || !string.Equals(oldMeta.Sha256Hex, kv.Value.Sha256Hex, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 检测绑定目录下 <c>*.flow.json</c> 文件集合或内容哈希是否变化；若有变化则执行原子重载并返回 <c>true</c>。
    /// </summary>
    public bool ReloadIfChanged()
    {
        if (!HasAnyConfiguredSource())
        {
            if (_documents.Count == 0 && _fileHashes.Count == 0)
                return false;

            Clear();
            return true;
        }

        TryReloadAtomic(out var result, keepLastValidOnError: true);
        return result.Changed;
    }

    /// <summary>解析并严格校验单个 JSON 字节缓冲区（不修改当前目录索引）。</summary>
    public static bool TryParseAndValidate(
        string sourceName,
        ReadOnlySpan<byte> utf8Json,
        in DutyFlowValidationOptions validationOptions,
        out DutyFlowDocument? document,
        out DutyFlowLoadError? error)
    {
        DutyFlowDocument? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize(utf8Json, DutyFlowJsonContext.Default.DutyFlowDocument);
        }
        catch (JsonException ex)
        {
            document = null;
            error = new DutyFlowLoadError(sourceName, ex.Message, []);
            return false;
        }

        var validation = DutyFlowValidator.Validate(parsed, validationOptions);
        if (!validation.IsValid)
        {
            document = null;
            error = new DutyFlowLoadError(
                sourceName,
                DescribeErrors(validation.Issues),
                validation.Issues);
            return false;
        }

        document = parsed;
        error = null;
        return true;
    }

    /// <summary>把错误级问题写成一行，日志里能直接看出是哪个节点、哪条规则。</summary>
    private static string DescribeErrors(IReadOnlyList<DutyFlowValidationIssue> issues) =>
        string.Join("; ", issues
            .Where(issue => issue.Severity == DutyFlowValidationSeverity.Error)
            .Select(issue => $"[{issue.Code}] {issue.NodeId}: {issue.Message}"));

    /// <summary>直接清空当前已装载文档与错误缓存。</summary>
    public void Clear()
    {
        var hadContent = _documents.Count > 0 || _lastMetaByPath.Count > 0;
        _byTerritory.Clear();
        _byDutyKey.Clear();
        _byConditionId.Clear();
        _metaByTerritory.Clear();
        _metaByDutyKey.Clear();
        _metaByConditionId.Clear();
        _lastDocByPath.Clear();
        _lastMetaByPath.Clear();
        _fileHashes.Clear();
        _documents.Clear();
        _lastErrors.Clear();
        if (hadContent)
            _version++;
    }

    /// <summary>
    /// 接管另一个已完成加载的 <see cref="DutyFlowCatalog"/> 快照（用于后台预热后的框架线程原子交接）。
    /// 当有效文档集合或错误列表发生变化时递增 <see cref="Version"/>。
    /// </summary>
    public bool AdoptFrom(DutyFlowCatalog source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(this, source))
            return false;

        var changed = HasEffectiveCatalogChanged(_lastMetaByPath, source._lastMetaByPath)
            || _documents.Count != source._documents.Count
            || _lastErrors.Count != source._lastErrors.Count;

        ReplaceDictionary(_byTerritory, source._byTerritory);
        ReplaceDictionary(_byDutyKey, source._byDutyKey);
        ReplaceDictionary(_byConditionId, source._byConditionId);
        ReplaceDictionary(_metaByTerritory, source._metaByTerritory);
        ReplaceDictionary(_metaByDutyKey, source._metaByDutyKey);
        ReplaceDictionary(_metaByConditionId, source._metaByConditionId);
        ReplaceDictionary(_lastDocByPath, source._lastDocByPath);
        ReplaceDictionary(_lastMetaByPath, source._lastMetaByPath);
        ReplaceDictionary(_fileHashes, source._fileHashes);

        _documents.Clear();
        _documents.AddRange(source._documents);
        _lastErrors.Clear();
        _lastErrors.AddRange(source._lastErrors);

        _directoryPath = source._directoryPath;
        _bundledDirectoryPath = source._bundledDirectoryPath;
        _userDirectoryPath = source._userDirectoryPath;
        _bundledFilePaths = source._bundledFilePaths is { } files ? [.. files] : null;

        if (changed || (_version == 0 && _documents.Count > 0))
            _version++;
        return changed;
    }

    private bool HasAnyConfiguredSource() =>
        _bundledFilePaths is { Length: > 0 }
        || (!string.IsNullOrWhiteSpace(_bundledDirectoryPath) && Directory.Exists(_bundledDirectoryPath))
        || (!string.IsNullOrWhiteSpace(_userDirectoryPath) && Directory.Exists(_userDirectoryPath));

    private List<(string Path, bool IsUser)> EnumerateSourceFiles(List<DutyFlowLoadError> errors)
    {
        var list = new List<(string Path, bool IsUser)>();
        if (_bundledFilePaths is { } explicitBundled)
        {
            for (var i = 0; i < explicitBundled.Length; i++)
                list.Add((explicitBundled[i], false));
        }
        else
        {
            EnumerateDirectory(_bundledDirectoryPath, isUser: false, list, errors);
        }

        EnumerateDirectory(_userDirectoryPath, isUser: true, list, errors);
        return list;
    }

    private static string[] NormalizeFilePaths(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
            return [];

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalized = new List<string>(paths.Count);
        for (var i = 0; i < paths.Count; i++)
        {
            var raw = paths[i];
            if (string.IsNullOrWhiteSpace(raw))
                continue;
            var full = Path.GetFullPath(raw.Trim());
            if (seen.Add(full))
                normalized.Add(full);
        }

        normalized.Sort(StringComparer.OrdinalIgnoreCase);
        return [.. normalized];
    }

    private static void EnumerateDirectory(
        string? directoryPath,
        bool isUser,
        List<(string Path, bool IsUser)> target,
        List<DutyFlowLoadError> errors)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
            return;

        string[] files;
        try
        {
            files = Directory.GetFiles(directoryPath, FileSearchPattern, SearchOption.AllDirectories);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add(new DutyFlowLoadError(directoryPath, ex.Message, []));
            return;
        }

        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < files.Length; i++)
            target.Add((files[i], isUser));
    }

    private static string? NormalizeOptionalDirectory(string? path)
        => string.IsNullOrWhiteSpace(path) ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim()));

    private static bool TryRegisterInto(
        string path,
        DutyFlowDocument doc,
        DutyFlowDocumentMeta meta,
        bool isUser,
        HashSet<string> bundledPaths,
        Dictionary<uint, DutyFlowDocument> byTerritory,
        Dictionary<string, DutyFlowDocument> byDutyKey,
        Dictionary<uint, DutyFlowDocument> byConditionId,
        Dictionary<uint, DutyFlowDocumentMeta> metaByTerritory,
        Dictionary<string, DutyFlowDocumentMeta> metaByDutyKey,
        Dictionary<uint, DutyFlowDocumentMeta> metaByConditionId,
        Dictionary<string, DutyFlowDocument> docByPath,
        Dictionary<string, DutyFlowDocumentMeta> metaByPath,
        Dictionary<string, byte[]> fileHashes,
        List<DutyFlowDocument> documents,
        List<DutyFlowLoadError> errors)
    {
        // 先校验全部索引冲突，确认可注册后再移除被用户文件覆盖的内置文档，避免半途失败损坏索引。
        string? removeTerrPath = null;
        if (metaByTerritory.TryGetValue(doc.TerritoryId, out var existingTerrMeta))
        {
            if (isUser && bundledPaths.Contains(existingTerrMeta.FilePath))
            {
                removeTerrPath = existingTerrMeta.FilePath;
            }
            else
            {
                errors.Add(new DutyFlowLoadError(
                    path,
                    $"Duplicate TerritoryId {doc.TerritoryId} already loaded.",
                    []));
                return false;
            }
        }

        string? removeKeyPath = null;
        if (metaByDutyKey.TryGetValue(doc.DutyKey, out var existingKeyMeta))
        {
            if (isUser && bundledPaths.Contains(existingKeyMeta.FilePath))
            {
                removeKeyPath = existingKeyMeta.FilePath;
            }
            else
            {
                errors.Add(new DutyFlowLoadError(
                    path,
                    $"Duplicate DutyKey '{doc.DutyKey}' already loaded.",
                    []));
                return false;
            }
        }

        string? removeCondPath = null;
        if (doc.ContentFinderConditionId != 0u
            && metaByConditionId.TryGetValue(doc.ContentFinderConditionId, out var existingCondMeta))
        {
            if (isUser && bundledPaths.Contains(existingCondMeta.FilePath))
            {
                removeCondPath = existingCondMeta.FilePath;
            }
            else
            {
                errors.Add(new DutyFlowLoadError(
                    path,
                    $"Duplicate ContentFinderConditionId {doc.ContentFinderConditionId} already loaded.",
                    []));
                return false;
            }
        }

        if (removeTerrPath is not null)
            RemoveRegisteredByPath(removeTerrPath, bundledPaths, byTerritory, byDutyKey, byConditionId, metaByTerritory, metaByDutyKey, metaByConditionId, docByPath, metaByPath, fileHashes, documents);
        if (removeKeyPath is not null)
            RemoveRegisteredByPath(removeKeyPath, bundledPaths, byTerritory, byDutyKey, byConditionId, metaByTerritory, metaByDutyKey, metaByConditionId, docByPath, metaByPath, fileHashes, documents);
        if (removeCondPath is not null)
            RemoveRegisteredByPath(removeCondPath, bundledPaths, byTerritory, byDutyKey, byConditionId, metaByTerritory, metaByDutyKey, metaByConditionId, docByPath, metaByPath, fileHashes, documents);

        byTerritory[doc.TerritoryId] = doc;
        byDutyKey[doc.DutyKey] = doc;
        metaByTerritory[doc.TerritoryId] = meta;
        metaByDutyKey[doc.DutyKey] = meta;
        if (doc.ContentFinderConditionId != 0u)
        {
            byConditionId[doc.ContentFinderConditionId] = doc;
            metaByConditionId[doc.ContentFinderConditionId] = meta;
        }

        docByPath[path] = doc;
        metaByPath[path] = meta;
        documents.Add(doc);
        return true;
    }

    private static void RemoveRegisteredByPath(
        string path,
        HashSet<string> bundledPaths,
        Dictionary<uint, DutyFlowDocument> byTerritory,
        Dictionary<string, DutyFlowDocument> byDutyKey,
        Dictionary<uint, DutyFlowDocument> byConditionId,
        Dictionary<uint, DutyFlowDocumentMeta> metaByTerritory,
        Dictionary<string, DutyFlowDocumentMeta> metaByDutyKey,
        Dictionary<uint, DutyFlowDocumentMeta> metaByConditionId,
        Dictionary<string, DutyFlowDocument> docByPath,
        Dictionary<string, DutyFlowDocumentMeta> metaByPath,
        Dictionary<string, byte[]> fileHashes,
        List<DutyFlowDocument> documents)
    {
        if (!docByPath.Remove(path, out var removed))
            return;

        metaByPath.Remove(path);
        fileHashes.Remove(path);
        bundledPaths.Remove(path);
        documents.Remove(removed);

        if (metaByTerritory.TryGetValue(removed.TerritoryId, out var tMeta)
            && string.Equals(tMeta.FilePath, path, StringComparison.OrdinalIgnoreCase))
        {
            byTerritory.Remove(removed.TerritoryId);
            metaByTerritory.Remove(removed.TerritoryId);
        }

        if (metaByDutyKey.TryGetValue(removed.DutyKey, out var kMeta)
            && string.Equals(kMeta.FilePath, path, StringComparison.OrdinalIgnoreCase))
        {
            byDutyKey.Remove(removed.DutyKey);
            metaByDutyKey.Remove(removed.DutyKey);
        }

        if (removed.ContentFinderConditionId != 0u
            && metaByConditionId.TryGetValue(removed.ContentFinderConditionId, out var cMeta)
            && string.Equals(cMeta.FilePath, path, StringComparison.OrdinalIgnoreCase))
        {
            byConditionId.Remove(removed.ContentFinderConditionId);
            metaByConditionId.Remove(removed.ContentFinderConditionId);
        }
    }

    private static void ReplaceDictionary<TKey, TValue>(Dictionary<TKey, TValue> target, Dictionary<TKey, TValue> source)
        where TKey : notnull
    {
        target.Clear();
        foreach (var kv in source)
            target[kv.Key] = kv.Value;
    }
}
