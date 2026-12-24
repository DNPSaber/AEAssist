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
    private readonly DutyFlowValidationOptions _validationOptions;

    private string? _directoryPath;

    /// <summary>构造副本流程目录。</summary>
    public DutyFlowCatalog(DutyFlowValidationOptions? validationOptions = null)
    {
        _validationOptions = validationOptions ?? DutyFlowValidationOptions.Default;
    }

    /// <summary>当前已绑定的流程 JSON 目录路径。</summary>
    public string? DirectoryPath => _directoryPath;

    /// <summary>已成功通过校验并装载的全部副本流程文档。</summary>
    public IReadOnlyList<DutyFlowDocument> Documents => _documents;

    /// <summary>最近一次加载/重载期间收集到的错误列表。</summary>
    public IReadOnlyList<DutyFlowLoadError> LastErrors => _lastErrors;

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

    /// <summary>按 <c>DutyKey</c> 查询已装载文档的文件元数据（路径与 SHA-256）。</summary>
    public bool TryGetMetadataByDutyKey(string dutyKey, out DutyFlowDocumentMeta meta) =>
        _metaByDutyKey.TryGetValue(dutyKey, out meta);

    /// <summary>按 <c>ContentFinderConditionId</c> 查询已装载文档的文件元数据（路径与 SHA-256）。</summary>
    public bool TryGetMetadataByConditionId(uint conditionId, out DutyFlowDocumentMeta meta) =>
        _metaByConditionId.TryGetValue(conditionId, out meta);

    /// <summary>从指定目录扫描并全量加载所有 <c>*.flow.json</c> 文件，返回成功加载的文档数。</summary>
    public int LoadFromDirectory(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
            throw new ArgumentException("Directory path must not be empty.", nameof(directoryPath));

        _directoryPath = directoryPath;
        return Reload();
    }

    /// <summary>全量重新扫描当前绑定目录并更新索引与内容哈希快照。</summary>
    public int Reload()
    {
        Clear();

        if (string.IsNullOrWhiteSpace(_directoryPath) || !Directory.Exists(_directoryPath))
            return 0;

        var files = Directory.GetFiles(_directoryPath, FileSearchPattern, SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < files.Length; i++)
        {
            var path = files[i];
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

            RegisterDocument(path, doc!, meta);
        }

        return _documents.Count;
    }

    /// <summary>
    /// 原子重载当前绑定目录：先在临时集合内完成扫描、读取、哈希计算与严格校验，绝不预清空旧文档。
    /// 当 <paramref name="keepLastValidOnError"/> 为 <c>true</c> 时，I/O 占用或校验失败的文件保留其上一份合法版本。
    /// </summary>
    public bool TryReloadAtomic(out DutyFlowReloadResult result, bool keepLastValidOnError = true)
    {
        if (string.IsNullOrWhiteSpace(_directoryPath) || !Directory.Exists(_directoryPath))
        {
            var hadContent = _documents.Count > 0 || _fileHashes.Count > 0;
            if (!keepLastValidOnError)
                Clear();
            result = new DutyFlowReloadResult(hadContent && !keepLastValidOnError, _documents.Count, 0, []);
            return false;
        }

        var files = Directory.GetFiles(_directoryPath, FileSearchPattern, SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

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
        var nextErrors = new List<DutyFlowLoadError>();
        var keptFallbackList = new List<(string Path, DutyFlowDocument Doc, DutyFlowDocumentMeta Meta, byte[]? Hash)>();

        for (var i = 0; i < files.Length; i++)
        {
            var path = files[i];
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
                    keptFallbackList.Add((path, oldDoc, oldMeta, prevHash));
                }
                continue;
            }

            var hash = SHA256.HashData(bytes);
            _fileHashes.TryGetValue(path, out var oldHash);

            if (!TryParseAndValidate(path, bytes, _validationOptions, out var doc, out var err))
            {
                nextErrors.Add(err!);
                if (keepLastValidOnError && _lastDocByPath.TryGetValue(path, out var oldDoc) && _lastMetaByPath.TryGetValue(path, out var oldMeta))
                {
                    keptFallbackList.Add((path, oldDoc, oldMeta, oldHash));
                }
                else
                {
                    nextHashes[path] = hash;
                }
                continue;
            }

            var meta = new DutyFlowDocumentMeta(path, Convert.ToHexString(hash), bytes.LongLength);
            if (TryRegisterInto(
                path,
                doc!,
                meta,
                nextByTerritory,
                nextByDutyKey,
                nextByConditionId,
                nextMetaByTerritory,
                nextMetaByDutyKey,
                nextMetaByConditionId,
                nextDocByPath,
                nextMetaByPath,
                nextDocs,
                nextErrors))
            {
                nextHashes[path] = hash;
            }
            else if (keepLastValidOnError && _lastDocByPath.TryGetValue(path, out var oldDoc) && _lastMetaByPath.TryGetValue(path, out var oldMeta))
            {
                keptFallbackList.Add((path, oldDoc, oldMeta, oldHash));
            }
        }

        for (var i = 0; i < keptFallbackList.Count; i++)
        {
            var kept = keptFallbackList[i];
            if (TryRegisterInto(
                kept.Path,
                kept.Doc,
                kept.Meta,
                nextByTerritory,
                nextByDutyKey,
                nextByConditionId,
                nextMetaByTerritory,
                nextMetaByDutyKey,
                nextMetaByConditionId,
                nextDocByPath,
                nextMetaByPath,
                nextDocs,
                nextErrors))
            {
                if (kept.Hash is not null)
                    nextHashes[kept.Path] = kept.Hash;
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
        if (string.IsNullOrWhiteSpace(_directoryPath) || !Directory.Exists(_directoryPath))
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

    /// <summary>从指定文件路径读取、解析并校验单个流程文档。</summary>
    public bool TryLoadFile(string filePath, out DutyFlowDocument? document, out DutyFlowLoadError? error)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            document = null;
            error = new DutyFlowLoadError(filePath, ex.Message, []);
            return false;
        }

        return TryParseAndValidate(filePath, bytes, _validationOptions, out document, out error);
    }

    /// <summary>直接清空当前已装载文档与错误缓存。</summary>
    public void Clear()
    {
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
    }

    private void RegisterDocument(string path, DutyFlowDocument doc, DutyFlowDocumentMeta meta) =>
        TryRegisterInto(
            path,
            doc,
            meta,
            _byTerritory,
            _byDutyKey,
            _byConditionId,
            _metaByTerritory,
            _metaByDutyKey,
            _metaByConditionId,
            _lastDocByPath,
            _lastMetaByPath,
            _documents,
            _lastErrors);

    private static bool TryRegisterInto(
        string path,
        DutyFlowDocument doc,
        DutyFlowDocumentMeta meta,
        Dictionary<uint, DutyFlowDocument> byTerritory,
        Dictionary<string, DutyFlowDocument> byDutyKey,
        Dictionary<uint, DutyFlowDocument> byConditionId,
        Dictionary<uint, DutyFlowDocumentMeta> metaByTerritory,
        Dictionary<string, DutyFlowDocumentMeta> metaByDutyKey,
        Dictionary<uint, DutyFlowDocumentMeta> metaByConditionId,
        Dictionary<string, DutyFlowDocument> docByPath,
        Dictionary<string, DutyFlowDocumentMeta> metaByPath,
        List<DutyFlowDocument> documents,
        List<DutyFlowLoadError> errors)
    {
        if (byTerritory.ContainsKey(doc.TerritoryId))
        {
            errors.Add(new DutyFlowLoadError(
                path,
                $"Duplicate TerritoryId {doc.TerritoryId} already loaded.",
                []));
            return false;
        }

        if (byDutyKey.ContainsKey(doc.DutyKey))
        {
            errors.Add(new DutyFlowLoadError(
                path,
                $"Duplicate DutyKey '{doc.DutyKey}' already loaded.",
                []));
            return false;
        }

        byTerritory[doc.TerritoryId] = doc;
        byDutyKey[doc.DutyKey] = doc;
        metaByTerritory[doc.TerritoryId] = meta;
        metaByDutyKey[doc.DutyKey] = meta;
        if (doc.ContentFinderConditionId != 0u && !byConditionId.ContainsKey(doc.ContentFinderConditionId))
        {
            byConditionId[doc.ContentFinderConditionId] = doc;
            metaByConditionId[doc.ContentFinderConditionId] = meta;
        }

        docByPath[path] = doc;
        metaByPath[path] = meta;
        documents.Add(doc);
        return true;
    }

    private static void ReplaceDictionary<TKey, TValue>(Dictionary<TKey, TValue> target, Dictionary<TKey, TValue> source)
        where TKey : notnull
    {
        target.Clear();
        foreach (var kv in source)
            target[kv.Key] = kv.Value;
    }
}
