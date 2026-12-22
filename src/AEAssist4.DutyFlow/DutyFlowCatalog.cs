using System.Security.Cryptography;
using System.Text.Json;

namespace AEAssist4.DutyFlow;

/// <summary>单个 <c>*.flow.json</c> 加载或校验失败详情。</summary>
public sealed record DutyFlowLoadError(
    string FilePath,
    string Message,
    IReadOnlyList<DutyFlowValidationIssue> ValidationIssues);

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

            _fileHashes[path] = SHA256.HashData(bytes);

            if (!TryParseAndValidate(path, bytes, _validationOptions, out var doc, out var err))
            {
                _lastErrors.Add(err!);
                continue;
            }

            RegisterDocument(path, doc!);
        }

        return _documents.Count;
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

        var files = Directory.GetFiles(_directoryPath, FileSearchPattern, SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        var changed = files.Length != _fileHashes.Count;
        if (!changed)
        {
            for (var i = 0; i < files.Length; i++)
            {
                var path = files[i];
                if (!_fileHashes.TryGetValue(path, out var oldHash))
                {
                    changed = true;
                    break;
                }

                byte[] bytes;
                try
                {
                    bytes = File.ReadAllBytes(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    changed = true;
                    break;
                }

                var newHash = SHA256.HashData(bytes);
                if (!oldHash.AsSpan().SequenceEqual(newHash))
                {
                    changed = true;
                    break;
                }
            }
        }

        if (!changed)
            return false;

        Reload();
        return true;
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
        _fileHashes.Clear();
        _documents.Clear();
        _lastErrors.Clear();
    }

    private void RegisterDocument(string path, DutyFlowDocument doc)
    {
        if (_byTerritory.ContainsKey(doc.TerritoryId))
        {
            _lastErrors.Add(new DutyFlowLoadError(
                path,
                $"Duplicate TerritoryId {doc.TerritoryId} already loaded.",
                []));
            return;
        }

        if (_byDutyKey.ContainsKey(doc.DutyKey))
        {
            _lastErrors.Add(new DutyFlowLoadError(
                path,
                $"Duplicate DutyKey '{doc.DutyKey}' already loaded.",
                []));
            return;
        }

        _byTerritory[doc.TerritoryId] = doc;
        _byDutyKey[doc.DutyKey] = doc;
        if (doc.ContentFinderConditionId != 0u && !_byConditionId.ContainsKey(doc.ContentFinderConditionId))
            _byConditionId[doc.ContentFinderConditionId] = doc;
        _documents.Add(doc);
    }
}
