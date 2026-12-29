using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ContentPacks;
using AEAssist4.Mechanics;
using AEAssist4.CombatReplay;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatReplay.Waymarks;

namespace AEAssist4.Studio;

/// <summary>
/// Trust Studio 嵌入式回环 HTTP 服务：
/// 严格绑定 <c>127.0.0.1</c> 本地回环地址，投递零依赖纯原生 SPA 前端与全套 Trust 索引、流程 DAG 投影、
/// Boss 机制/攻略投影、安全扫描+Roslyn 编译校验、原子覆写保存/还原、FFLogs/日志回放与 <c>combat-log-v1</c> 诊断解析接口。
/// </summary>
[SuppressMessage(
    "AEAssist4",
    "AEAS0010",
    Justification = "Offline standalone HTTP studio server tool runs async HttpListener accept loop and request dispatch outside Dalamud framework thread.")]
[SuppressMessage(
    "AEAssist4",
    "AEAS0011",
    Justification = "Offline standalone HTTP studio server manages concurrent HTTP requests using thread-safe collections and locks.")]
public sealed class StudioServer : IAsyncDisposable, IDisposable
{
    private const int MaxRequestBodyBytes = 16 * 1024 * 1024;
    private const long MaxLocalInputFileBytes = 64L * 1024 * 1024;
    private const string AuthHeaderName = "X-Studio-Token";

    private static readonly JsonSerializerOptions ApiJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly StudioOptions _options;
    private readonly StudioWorkspace _workspace;
    private readonly StudioPathGuard _pathGuard;
    private readonly StudioProjector _projector;
    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _compileGate = new(1, 1);
    private readonly SemaphoreSlim _waymarkLock = new(1, 1);
    private readonly ConcurrentDictionary<int, Task> _inFlightRequests = new();
    private readonly object _stateLock = new();

    private Task? _acceptLoopTask;
    private int _nextRequestId;
    private int _disposed;

    /// <summary>Studio 实际绑定的本地回环根 URI（始终为 <c>http://127.0.0.1:&lt;port&gt;/</c>）。</summary>
    public Uri BaseUri { get; }

    /// <summary>本次 Studio 会话随机生成的写操作 CSRF 鉴权令牌（需置于 <c>X-Studio-Token</c> 请求头）。</summary>
    public string AuthToken { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    /// <summary>默认界面语言（<c>zh-CN</c> 或 <c>en</c>）。</summary>
    public string DefaultLang { get; }

    /// <summary>当前工作区配置与索引管理器。</summary>
    public StudioWorkspace Workspace => _workspace;

    /// <summary>当前路径安全守卫。</summary>
    public StudioPathGuard PathGuard => _pathGuard;

    /// <summary>创建并立即启动绑定 <c>127.0.0.1</c> 回环端口的 Trust Studio 服务实例。</summary>
    public StudioServer(StudioOptions? options = null)
    {
        _options = options ?? new StudioOptions();
        DefaultLang = ResolveDefaultLang(_options.Lang);
        _workspace = new StudioWorkspace(_options);
        _pathGuard = new StudioPathGuard(
            _workspace.OverridesDirectory,
            [_workspace.CombatLogsDirectory, _workspace.OfficialPackDirectory, _workspace.UserPackDirectory]);
        _projector = new StudioProjector(_workspace);
        (_listener, BaseUri) = StartLoopbackListener(_options.Port);
    }

    /// <summary>在后台启动请求接收循环（主要供自动化测试使用；结束后通过 <see cref="DisposeAsync"/> 停止）。</summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        lock (_stateLock)
        {
            _acceptLoopTask ??= Task.Run(() => RunAcceptLoopAsync(_cts.Token), _cts.Token);
        }
    }

    /// <summary>运行请求接收循环直至收到取消信号或服务被释放。</summary>
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, cancellationToken);
        var task = Task.Run(() => RunAcceptLoopAsync(linked.Token), linked.Token);
        lock (_stateLock)
        {
            _acceptLoopTask = task;
        }

        await task.ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        try
        {
            await _cts.CancelAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
        }

        StopListenerQuietly();

        Task? loop;
        lock (_stateLock)
        {
            loop = _acceptLoopTask;
        }

        if (loop is not null)
        {
            try { await loop.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            catch (HttpListenerException) { }
            catch (ObjectDisposedException) { }
        }

        if (!_inFlightRequests.IsEmpty)
        {
            try { await Task.WhenAll(_inFlightRequests.Values).ConfigureAwait(false); }
            catch { }
        }

        _compileGate.Dispose();
        _waymarkLock.Dispose();
        _cts.Dispose();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private async Task RunAcceptLoopAsync(CancellationToken ct)
    {
        using var reg = ct.Register(StopListenerQuietly);

        while (!ct.IsCancellationRequested && _listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            if (ct.IsCancellationRequested)
                break;

            var reqId = Interlocked.Increment(ref _nextRequestId);
            _inFlightRequests[reqId] = HandleContextSafelyAsync(reqId, ctx);
        }
    }

    private async Task HandleContextSafelyAsync(int requestId, HttpListenerContext ctx)
    {
        try
        {
            await DispatchRequestAsync(ctx).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            try
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.InternalServerError,
                    new StudioErrorResponse(false, ex.Message, "STUDIO-INTERNAL-ERROR"))
                    .ConfigureAwait(false);
            }
            catch
            {
            }
        }
        finally
        {
            _inFlightRequests.TryRemove(requestId, out _);
            try { ctx.Response.Close(); } catch { }
        }
    }

    private async Task DispatchRequestAsync(HttpListenerContext ctx)
    {
        if (!IsAllowedLoopbackHost(ctx.Request))
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.Forbidden,
                new StudioErrorResponse(false, "Forbidden Host header.", "STUDIO-FORBIDDEN-HOST"))
                .ConfigureAwait(false);
            return;
        }

        if (!IsAllowedOrigin(ctx.Request))
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.Forbidden,
                new StudioErrorResponse(false, "Forbidden cross-origin request.", "STUDIO-FORBIDDEN-ORIGIN"))
                .ConfigureAwait(false);
            return;
        }

        var method = ctx.Request.HttpMethod?.ToUpperInvariant() ?? "GET";
        var path = ctx.Request.Url?.AbsolutePath ?? "/";
        if (path.Length > 1 && path.EndsWith('/'))
            path = path.TrimEnd('/');

        if (method == "GET" && await StudioStaticAssets.TryServeAsync(ctx.Request, ctx.Response, path, AuthToken, DefaultLang).ConfigureAwait(false))
            return;

        // 所有写操作与重型操作（POST/PUT/DELETE）必须强制校验 X-Studio-Token。
        if (method is not "GET" and not "HEAD" && !HasValidAuthToken(ctx.Request))
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.Unauthorized,
                new StudioErrorResponse(false, "Missing or invalid X-Studio-Token header.", "STUDIO-UNAUTHORIZED"))
                .ConfigureAwait(false);
            return;
        }

        switch (method)
        {
            case "GET" when path == "/api/health":
                await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, new
                {
                    ok = true,
                    baseUri = BaseUri.ToString(),
                    packsDirectory = _workspace.PacksDirectory,
                    bundledPacksDirectory = _workspace.BundledPacksDirectory,
                    workspaceDirectory = _workspace.WorkspaceDirectory,
                    projectDirectory = _workspace.ProjectDirectory,
                    projectId = _workspace.ProjectId,
                    officialPackDirectory = _workspace.OfficialPackDirectory,
                    userPackDirectory = _workspace.UserPackDirectory,
                    officialDutiesDirectory = _workspace.OfficialDutiesDirectory,
                    userDutiesDirectory = _workspace.UserDutiesDirectory,
                    overridesDirectory = _workspace.OverridesDirectory,
                }).ConfigureAwait(false);
                return;

            case "GET" when path == "/api/index":
                await HandleGetIndexAsync(ctx).ConfigureAwait(false);
                return;

            case "GET" when path is "/api/duty" or "/api/flow":
                await HandleGetFlowAsync(ctx).ConfigureAwait(false);
                return;

            case "POST" when path == "/api/flow/validate":
                await HandleValidateFlowAsync(ctx).ConfigureAwait(false);
                return;

            case "POST" when path == "/api/flow/save":
                await HandleSaveFlowAsync(ctx).ConfigureAwait(false);
                return;

            case "POST" when path == "/api/publish-draft":
                await HandlePublishDraftAsync(ctx).ConfigureAwait(false);
                return;

            case "POST" when path == "/api/export-pack":
                await HandleExportPackAsync(ctx).ConfigureAwait(false);
                return;

            case "GET" when path == "/api/encounter":
                await HandleGetEncounterAsync(ctx).ConfigureAwait(false);
                return;

            case "POST" when path == "/api/compile-check":
                await HandleCompileCheckAsync(ctx).ConfigureAwait(false);
                return;

            case "POST" when path == "/api/save-override":
                await HandleSaveOverrideAsync(ctx).ConfigureAwait(false);
                return;

            case "DELETE" when path == "/api/override":
                await HandleDeleteOverrideAsync(ctx).ConfigureAwait(false);
                return;

            case "POST" when path == "/api/replay":
                await HandleReplayAsync(ctx).ConfigureAwait(false);
                return;

            case "POST" when path == "/api/parse-combat-log":
                await HandleParseCombatLogAsync(ctx).ConfigureAwait(false);
                return;

            case "GET" when path == "/api/waymarks":
                await HandleGetWaymarksAsync(ctx).ConfigureAwait(false);
                return;

            case "POST" when path == "/api/waymarks/import":
                await HandleImportWaymarksAsync(ctx).ConfigureAwait(false);
                return;

            case "POST" when path == "/api/tape/inspect":
                await HandleInspectTapeAsync(ctx).ConfigureAwait(false);
                return;

            case "POST" when path == "/api/tri-replay":
                await HandleTriReplayAsync(ctx).ConfigureAwait(false);
                return;

            default:
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.NotFound,
                    new StudioErrorResponse(false, $"Route '{method} {path}' not found.", "STUDIO-NOT-FOUND"))
                    .ConfigureAwait(false);
                return;
        }
    }

    private async Task HandleGetIndexAsync(HttpListenerContext ctx)
    {
        var reload = string.Equals(ctx.Request.QueryString["reload"], "true", StringComparison.OrdinalIgnoreCase);
        if (reload)
            _workspace.ReloadIndex();

        var response = _projector.BuildIndexResponse();
        await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, response).ConfigureAwait(false);
    }

    private async Task HandleGetFlowAsync(HttpListenerContext ctx)
    {
        var dutyKey = ctx.Request.QueryString["dutyKey"];
        var territoryStr = ctx.Request.QueryString["territoryId"];
        _ = uint.TryParse(territoryStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var territoryId);

        if (string.IsNullOrWhiteSpace(dutyKey) && territoryId == 0u)
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, "Provide either dutyKey or territoryId query parameter.", "STUDIO-BAD-QUERY"))
                .ConfigureAwait(false);
            return;
        }

        if (!string.IsNullOrWhiteSpace(dutyKey) && ContainsPathTraversal(dutyKey))
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, "Invalid dutyKey containing path traversal characters.", "STUDIO-PATH-TRAVERSAL"))
                .ConfigureAwait(false);
            return;
        }

        var (result, error, code) = _projector.ProjectFlow(dutyKey, territoryId);
        if (result is null)
        {
            var status = code == "STUDIO-COMPILE-FAILED" ? HttpStatusCode.UnprocessableEntity : HttpStatusCode.NotFound;
            await WriteJsonAsync(
                ctx.Response,
                status,
                new StudioErrorResponse(false, error ?? "Flow projection failed.", code ?? "STUDIO-ERROR"))
                .ConfigureAwait(false);
            return;
        }

        await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, result).ConfigureAwait(false);
    }

    private async Task HandleValidateFlowAsync(HttpListenerContext ctx)
    {
        var (req, status, err, errCode) = await ReadJsonBodyAsync<FlowValidateRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
        if (req is null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, errCode!)).ConfigureAwait(false);
            return;
        }

        if (string.IsNullOrWhiteSpace(req.SourceText))
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, "sourceText cannot be empty.", "STUDIO-EMPTY-SOURCE"))
                .ConfigureAwait(false);
            return;
        }

        var response = _projector.ValidateFlowJson(req.SourceText);
        await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, response).ConfigureAwait(false);
    }

    private async Task HandleSaveFlowAsync(HttpListenerContext ctx)
    {
        var (req, status, err, errCode) = await ReadJsonBodyAsync<FlowSaveRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
        if (req is null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, errCode!)).ConfigureAwait(false);
            return;
        }

        if (string.IsNullOrWhiteSpace(req.SourceText))
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, "sourceText cannot be empty.", "STUDIO-EMPTY-SOURCE"))
                .ConfigureAwait(false);
            return;
        }

        await _compileGate.WaitAsync(_cts.Token).ConfigureAwait(false);
        try
        {
            var (doc, validation) = _projector.ParseAndValidateFlowJson(req.SourceText);
            if (!validation.IsValid || doc is null)
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.UnprocessableEntity,
                    new FlowSaveResponse
                    {
                        Ok = false,
                        TerritoryId = doc?.TerritoryId ?? req.TerritoryId ?? 0u,
                        DutyKey = doc?.DutyKey ?? string.Empty,
                        IsValid = false,
                        ErrorCount = validation.ErrorCount,
                        WarningCount = validation.WarningCount,
                        Issues = validation.Issues,
                        NormalizedJson = validation.NormalizedJson,
                        Error = validation.Error ?? "Flow validation failed.",
                        ErrorCode = validation.ErrorCode ?? "STUDIO-FLOW-VALIDATION-FAILED",
                    })
                    .ConfigureAwait(false);
                return;
            }

            if (req.TerritoryId.HasValue && req.TerritoryId.Value != 0u && req.TerritoryId.Value != doc.TerritoryId)
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.BadRequest,
                    new StudioErrorResponse(
                        false,
                        $"Request territoryId ({req.TerritoryId.Value}) does not match JSON territoryId ({doc.TerritoryId}).",
                        "STUDIO-FLOW-TERRITORY-MISMATCH"))
                    .ConfigureAwait(false);
                return;
            }

            if (!StudioPathGuard.TryResolveFlowFilePath(_workspace.WritableDutiesDirectory, doc.DutyKey, out var fullPath, out var pathError, out var pathErrCode))
            {
                await WriteJsonAsync(
                    ctx.Response,
                    pathErrCode == "STUDIO-PATH-OUTSIDE-ROOT" ? HttpStatusCode.Forbidden : HttpStatusCode.BadRequest,
                    new StudioErrorResponse(false, pathError, pathErrCode))
                    .ConfigureAwait(false);
                return;
            }

            var contentToWrite = validation.NormalizedJson ?? req.SourceText;
            StudioPathGuard.WriteTextAtomic(fullPath, contentToWrite);
            _workspace.ReloadIndex();

            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.OK,
                new FlowSaveResponse
                {
                    Ok = true,
                    TerritoryId = doc.TerritoryId,
                    DutyKey = doc.DutyKey,
                    FileName = "flow.json",
                    FilePath = fullPath,
                    IsValid = true,
                    ErrorCount = 0,
                    WarningCount = validation.WarningCount,
                    Issues = validation.Issues,
                    NormalizedJson = validation.NormalizedJson,
                })
                .ConfigureAwait(false);
        }
        finally
        {
            _compileGate.Release();
        }
    }

    private async Task HandlePublishDraftAsync(HttpListenerContext ctx)
    {
        var (req, status, err, errCode) = await ReadJsonBodyAsync<PublishDraftRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
        if (req is null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, errCode!)).ConfigureAwait(false);
            return;
        }

        var basePackId = string.IsNullOrWhiteSpace(req.BasePackId) ? OfficialPackTrustAnchor.OfficialPackId : req.BasePackId.Trim();
        var draftId = req.DraftId?.Trim() ?? string.Empty;

        var files = new List<(string RootAlias, string RelativePath, string Content)>();
        if (req.Files is { Count: > 0 })
        {
            foreach (var item in req.Files)
            {
                var rootAlias = string.IsNullOrWhiteSpace(item.RootAlias) ? "bundle" : item.RootAlias.Trim();
                var relPath = item.RelativePath?.Trim() ?? string.Empty;
                if (item.Content is not null)
                {
                    files.Add((rootAlias, relPath, item.Content));
                }
                else if (ContentPackPathPolicy.TryResolveWithinRoot(_workspace.ProjectDirectory, relPath, out var fullPath, out _, out _)
                    && File.Exists(fullPath))
                {
                    files.Add((rootAlias, relPath, await File.ReadAllTextAsync(fullPath, Encoding.UTF8, _cts.Token).ConfigureAwait(false)));
                }
                else
                {
                    files.Add((rootAlias, relPath, string.Empty));
                }
            }
        }
        else
        {
            files.AddRange(_workspace.CollectProjectFilesForDraft());
        }

        var officialPackDir = _workspace.OfficialPackDirectory;
        var allowDevOfficial = !string.IsNullOrWhiteSpace(officialPackDir)
            && string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(officialPackDir) ?? string.Empty),
                Path.TrimEndingDirectorySeparator(_workspace.PacksDirectory),
                StringComparison.OrdinalIgnoreCase);

        using var lifecycle = new ContentPackLifecycleService(
            _workspace.PacksDirectory,
            officialPackDir,
            allowDevLayoutOfficialInsidePacksRoot: allowDevOfficial);

        var result = ContentPackWorkspacePublisher.PublishWorkspaceToDraft(lifecycle, basePackId, draftId, files);
        var respStatus = result.Succeeded ? HttpStatusCode.OK : HttpStatusCode.BadRequest;
        await WriteJsonAsync(ctx.Response, respStatus, new
        {
            ok = result.Succeeded,
            draftId = result.DraftId,
            basePackId = result.BasePackId,
            baseVersion = result.BaseVersion,
            baseHash = result.BaseHash,
            draftDirectory = result.DraftDirectory,
            status = result.DraftState?.Status.ToString(),
            validationErrors = result.Succeeded || result.Error is null ? Array.Empty<string>() : new[] { result.Error },
            error = result.Error,
            notice = result.Succeeded
                ? "Draft published. Explicit per-character authorization in Host UI is required before runtime activation."
                : null,
        }).ConfigureAwait(false);
    }

    private async Task HandleExportPackAsync(HttpListenerContext ctx)
    {
        var (req, status, err, errCode) = await ReadJsonBodyAsync<ExportPackRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
        if (req is null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, errCode!)).ConfigureAwait(false);
            return;
        }

        var packId = req.PackId?.Trim() ?? string.Empty;
        var version = string.IsNullOrWhiteSpace(req.Version) ? "1.0.0" : req.Version.Trim();
        var sourceId = string.IsNullOrWhiteSpace(req.SourceId) ? packId : req.SourceId.Trim();
        var exportAsZip = req.ExportAsZip ?? false;
        var outputPath = req.OutputPath?.Trim();
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            var defaultName = exportAsZip ? $"{packId}-{version}.zip" : packId;
            outputPath = Path.Combine(_workspace.WorkspaceDirectory, "exports", defaultName);
        }

        var result = ContentPackWorkspacePublisher.ExportWorkspaceToPackBundle(
            _workspace.ProjectDirectory,
            packId,
            version,
            sourceId,
            req.DisplayName,
            outputPath,
            exportAsZip);

        var respStatus = result.Succeeded ? HttpStatusCode.OK : HttpStatusCode.BadRequest;
        await WriteJsonAsync(ctx.Response, respStatus, new
        {
            ok = result.Succeeded,
            packId = result.PackId,
            version = result.Version,
            outputPath = result.OutputPath,
            entryCount = result.EntryCount,
            packHash = result.PackHash,
            validationErrors = result.ValidationErrors,
            error = result.Error,
            notice = result.Succeeded
                ? "Pack bundle exported. Install and explicitly authorize per character in Host UI before runtime activation."
                : null,
        }).ConfigureAwait(false);
    }

    private sealed record PublishDraftRequest
    {
        public string? BasePackId { get; init; }
        public string? DraftId { get; init; }
        public IReadOnlyList<PublishDraftFileItem>? Files { get; init; }
    }

    private sealed record PublishDraftFileItem
    {
        public string? RootAlias { get; init; }
        public string? RelativePath { get; init; }
        public string? Content { get; init; }
    }

    private sealed record ExportPackRequest
    {
        public string? PackId { get; init; }
        public string? Version { get; init; }
        public string? SourceId { get; init; }
        public string? DisplayName { get; init; }
        public string? OutputPath { get; init; }
        public bool? ExportAsZip { get; init; }
    }

    private async Task HandleGetEncounterAsync(HttpListenerContext ctx)
    {
        var moduleKey = ctx.Request.QueryString["moduleKey"];
        var territoryStr = ctx.Request.QueryString["territoryId"];
        _ = uint.TryParse(territoryStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var territoryId);

        if (string.IsNullOrWhiteSpace(moduleKey) && territoryId == 0u)
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, "Provide either moduleKey or territoryId query parameter.", "STUDIO-BAD-QUERY"))
                .ConfigureAwait(false);
            return;
        }

        if (!string.IsNullOrWhiteSpace(moduleKey) && ContainsPathTraversal(moduleKey))
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, "Invalid moduleKey containing path traversal characters.", "STUDIO-PATH-TRAVERSAL"))
                .ConfigureAwait(false);
            return;
        }

        var (result, error, code) = _projector.ProjectEncounter(moduleKey, territoryId);
        if (result is null)
        {
            var status = code == "STUDIO-COMPILE-FAILED" ? HttpStatusCode.UnprocessableEntity : HttpStatusCode.NotFound;
            await WriteJsonAsync(
                ctx.Response,
                status,
                new StudioErrorResponse(false, error ?? "Encounter projection failed.", code ?? "STUDIO-ERROR"))
                .ConfigureAwait(false);
            return;
        }

        await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, result).ConfigureAwait(false);
    }

    private async Task HandleCompileCheckAsync(HttpListenerContext ctx)
    {
        var (req, status, err, errCode) = await ReadJsonBodyAsync<CompileCheckRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
        if (req is null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, errCode!)).ConfigureAwait(false);
            return;
        }

        if (string.IsNullOrWhiteSpace(req.SourceText))
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, "sourceText cannot be empty.", "STUDIO-EMPTY-SOURCE"))
                .ConfigureAwait(false);
            return;
        }

        if ((!string.IsNullOrWhiteSpace(req.DutyKey) && ContainsPathTraversal(req.DutyKey))
            || (!string.IsNullOrWhiteSpace(req.FileName) && ContainsPathTraversal(req.FileName)))
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, "Path traversal segment rejected.", "STUDIO-PATH-TRAVERSAL"))
                .ConfigureAwait(false);
            return;
        }

        await _compileGate.WaitAsync(_cts.Token).ConfigureAwait(false);
        try
        {
            var check = _projector.CompileCheck(req);
            await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, check).ConfigureAwait(false);
        }
        finally
        {
            _compileGate.Release();
        }
    }

    private async Task HandleSaveOverrideAsync(HttpListenerContext ctx)
    {
        var (req, status, err, errCode) = await ReadJsonBodyAsync<SaveOverrideRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
        if (req is null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, errCode!)).ConfigureAwait(false);
            return;
        }

        var dutyKey = req.DutyKey;
        if (string.IsNullOrWhiteSpace(dutyKey)
            && !string.IsNullOrWhiteSpace(req.ModuleKey)
            && _workspace.TryFindDuty(req.ModuleKey, 0u, out var foundDuty))
        {
            dutyKey = foundDuty.DutyKey;
        }

        if (!_pathGuard.TryResolveOverridePath(dutyKey, req.FileName, out var fullOverridePath, out var pathError, out var pathErrCode))
        {
            var pathStatus = pathErrCode == "STUDIO-PATH-OUTSIDE-ROOT"
                ? HttpStatusCode.Forbidden
                : HttpStatusCode.BadRequest;
            await WriteJsonAsync(
                ctx.Response,
                pathStatus,
                new StudioErrorResponse(false, pathError, pathErrCode))
                .ConfigureAwait(false);
            return;
        }

        if (string.IsNullOrWhiteSpace(req.SourceText))
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, "sourceText cannot be empty.", "STUDIO-EMPTY-SOURCE"))
                .ConfigureAwait(false);
            return;
        }

        await _compileGate.WaitAsync(_cts.Token).ConfigureAwait(false);
        try
        {
            // 保存任何 .cs 前强制执行安全扫描与 Roslyn 编译校验。
            var compile = _projector.CompileCheck(new CompileCheckRequest
            {
                DutyKey = dutyKey,
                ModuleKey = req.ModuleKey,
                FileName = req.FileName,
                SourceText = req.SourceText,
            });

            if (!compile.Passed)
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.UnprocessableEntity,
                    new SaveOverrideResponse
                    {
                        Ok = false,
                        DutyKey = dutyKey!,
                        FileName = req.FileName!,
                        Error = compile.ErrorSummary ?? "Script failed safety scan or Roslyn compilation.",
                        ErrorCode = compile.SafetyBlocked ? "STUDIO-SAFETY-BLOCKED" : "STUDIO-COMPILE-FAILED",
                        Compile = compile,
                    })
                    .ConfigureAwait(false);
                return;
            }

            StudioPathGuard.WriteTextAtomic(fullOverridePath, req.SourceText);

            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.OK,
                new SaveOverrideResponse
                {
                    Ok = true,
                    DutyKey = dutyKey!.Trim(),
                    FileName = req.FileName!.Trim(),
                    OverridePath = fullOverridePath,
                    Compile = compile,
                })
                .ConfigureAwait(false);
        }
        finally
        {
            _compileGate.Release();
        }
    }

    private async Task HandleDeleteOverrideAsync(HttpListenerContext ctx)
    {
        var dutyKey = ctx.Request.QueryString["dutyKey"];
        var fileName = ctx.Request.QueryString["fileName"];

        if (string.IsNullOrWhiteSpace(dutyKey) && string.IsNullOrWhiteSpace(fileName) && ctx.Request.HasEntityBody)
        {
            var (body, status, err, errCode) = await ReadJsonBodyAsync<DeleteOverrideRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
            if (body is null)
            {
                await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, errCode!)).ConfigureAwait(false);
                return;
            }
            dutyKey = body.DutyKey;
            fileName = body.FileName;
        }

        if (!_pathGuard.TryResolveOverridePath(dutyKey, fileName, out var fullOverridePath, out var pathError, out var pathErrCode))
        {
            var pathStatus = pathErrCode == "STUDIO-PATH-OUTSIDE-ROOT"
                ? HttpStatusCode.Forbidden
                : HttpStatusCode.BadRequest;
            await WriteJsonAsync(ctx.Response, pathStatus, new StudioErrorResponse(false, pathError, pathErrCode)).ConfigureAwait(false);
            return;
        }

        await _compileGate.WaitAsync(_cts.Token).ConfigureAwait(false);
        try
        {
            var deleted = false;
            if (File.Exists(fullOverridePath))
            {
                File.Delete(fullOverridePath);
                deleted = true;

                var parentDir = Path.GetDirectoryName(fullOverridePath);
                if (!string.IsNullOrEmpty(parentDir)
                    && Directory.Exists(parentDir)
                    && !Directory.EnumerateFileSystemEntries(parentDir).Any())
                {
                    try { Directory.Delete(parentDir, recursive: false); } catch { }
                }
            }

            string? restored = null;
            if (_workspace.TryFindDuty(dutyKey, 0u, out var duty))
            {
                var resolved = _workspace.CollectDutySources(duty);
                var matched = resolved.FirstOrDefault(s => string.Equals(s.FileName, fileName!.Trim(), StringComparison.OrdinalIgnoreCase));
                restored = matched?.SourceText;
            }

            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.OK,
                new DeleteOverrideResponse
                {
                    Ok = true,
                    Deleted = deleted,
                    DutyKey = dutyKey!.Trim(),
                    FileName = fileName!.Trim(),
                    RestoredSourceText = restored,
                })
                .ConfigureAwait(false);
        }
        finally
        {
            _compileGate.Release();
        }
    }

    private async Task HandleReplayAsync(HttpListenerContext ctx)
    {
        var (req, status, err, errCode) = await ReadJsonBodyAsync<ReplayRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
        if (req is null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, errCode!)).ConfigureAwait(false);
            return;
        }

        var inputText = req.InputContent;
        var inputKind = req.InputKind?.Trim().ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(inputText))
        {
            if (string.IsNullOrWhiteSpace(req.InputPath))
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.BadRequest,
                    new StudioErrorResponse(false, "Provide either inputContent or inputPath.", "STUDIO-REPLAY-INPUT-MISSING"))
                    .ConfigureAwait(false);
                return;
            }

            if (!_pathGuard.TryResolveSafeReadPath(
                    req.InputPath,
                    StudioPathGuard.AllowedLogAndReplayExtensions,
                    _workspace.CombatLogsDirectory,
                    out var safeInputPath,
                    out var pathErr,
                    out var pathCode))
            {
                var pathStatus = pathCode == "STUDIO-PATH-OUTSIDE-ROOT" ? HttpStatusCode.Forbidden : HttpStatusCode.BadRequest;
                await WriteJsonAsync(ctx.Response, pathStatus, new StudioErrorResponse(false, pathErr, pathCode)).ConfigureAwait(false);
                return;
            }

            if (!File.Exists(safeInputPath))
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.NotFound,
                    new StudioErrorResponse(false, $"Replay input file not found: {safeInputPath}", "STUDIO-FILE-NOT-FOUND"))
                    .ConfigureAwait(false);
                return;
            }

            var inputInfo = new FileInfo(safeInputPath);
            if (inputInfo.Length > MaxLocalInputFileBytes)
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.RequestEntityTooLarge,
                    new StudioErrorResponse(false, $"Replay input file exceeds {MaxLocalInputFileBytes} bytes.", "STUDIO-FILE-TOO-LARGE"))
                    .ConfigureAwait(false);
                return;
            }

            inputText = await File.ReadAllTextAsync(safeInputPath, Encoding.UTF8, _cts.Token).ConfigureAwait(false);
            if (string.IsNullOrEmpty(inputKind))
                inputKind = safeInputPath.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) ? "combatlog" : "fflogs";
        }

        ReplayFightTimeline timeline;
        try
        {
            if (string.IsNullOrEmpty(inputKind))
                inputKind = DetectIsCombatLogJsonl(inputText) ? "combatlog" : "fflogs";

            timeline = inputKind is "combatlog" or "combat-log" or "combat-log-v1" or "jsonl"
                ? ReplayInputLoader.LoadFromCombatLogJsonl(inputText)
                : ReplayInputLoader.LoadFromFflogsJson(inputText, req.AugmentJson);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidDataException or NullReferenceException)
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, $"Failed to parse replay input: {ex.Message}", "STUDIO-REPLAY-PARSE-FAILED"))
                .ConfigureAwait(false);
            return;
        }

        var moduleKey = !string.IsNullOrWhiteSpace(req.ModuleKey) ? req.ModuleKey : timeline.ModuleKeyHint;
        var territoryId = req.TerritoryId != 0u ? req.TerritoryId : timeline.TerritoryId;
        var posA = ParsePartyPosition(req.PartyPosition, PartyPosition.D1);
        var selectionA = BuildStrategySelection(req.StrategyPresetId, req.OptionOverrides);
        var isAb = !string.IsNullOrWhiteSpace(req.CompareStrategyPresetId)
            || !string.IsNullOrWhiteSpace(req.ComparePartyPosition)
            || (req.CompareOptionOverrides is not null && req.CompareOptionOverrides.Count > 0);

        await _compileGate.WaitAsync(_cts.Token).ConfigureAwait(false);
        try
        {
            StudioProjector.CompiledOverrideLease? lease = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(moduleKey) || territoryId != 0u)
                {
                    var (compiled, compileErr) = _projector.CompileEncounterForReplay(moduleKey, territoryId);
                    if (!string.IsNullOrWhiteSpace(compileErr))
                    {
                        await WriteJsonAsync(
                            ctx.Response,
                            HttpStatusCode.BadRequest,
                            new StudioErrorResponse(false, $"Override script compilation failed: {compileErr}", "STUDIO-OVERRIDE-COMPILE-FAILED"))
                            .ConfigureAwait(false);
                        return;
                    }
                    lease = compiled;
                }

                var optionsA = new CombatReplayOptions
                {
                    PerspectivePosition = posA,
                    ModuleKey = lease?.DutyKey ?? moduleKey,
                    DutiesDirectory = _workspace.OfficialPackDirectory,
                    CustomScriptPath = lease?.ScriptPath,
                    StrategySelection = selectionA,
                    StrategyPresetId = req.StrategyPresetId,
                    StepMs = Math.Clamp(req.StepMs, 20L, 500L),
                    CaptureFrameTrace = req.CaptureFrameTrace,
                    MeasureSteadyStateAllocations = false,
                };

                var runner = new FflogsCombatReplayRunner();
                if (!isAb)
                {
                    var report = runner.Run(timeline, optionsA);
                    var trace = BuildTraceDocument(report);
                    await WriteJsonAsync(
                        ctx.Response,
                        HttpStatusCode.OK,
                        new ReplayApiResponse
                        {
                            Ok = true,
                            Mode = "single",
                            Report = report,
                            Trace = trace,
                        })
                        .ConfigureAwait(false);
                    return;
                }

                var posB = ParsePartyPosition(req.ComparePartyPosition, posA);
                var selectionB = BuildStrategySelection(
                    req.CompareStrategyPresetId ?? req.StrategyPresetId,
                    req.CompareOptionOverrides ?? req.OptionOverrides);

                var optionsB = new CombatReplayOptions
                {
                    PerspectivePosition = posB,
                    ModuleKey = lease?.DutyKey ?? moduleKey,
                    DutiesDirectory = _workspace.OfficialPackDirectory,
                    CustomScriptPath = lease?.ScriptPath,
                    StrategySelection = selectionB,
                    StrategyPresetId = req.CompareStrategyPresetId ?? req.StrategyPresetId,
                    StepMs = Math.Clamp(req.StepMs, 20L, 500L),
                    CaptureFrameTrace = req.CaptureFrameTrace,
                    MeasureSteadyStateAllocations = false,
                };

                var comparator = new StrategyAbComparator(runner);
                var comparison = comparator.Compare(timeline, optionsA, optionsB);
                var traceA = BuildTraceDocument(comparison.ReportA);

                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.OK,
                    new ReplayApiResponse
                    {
                        Ok = true,
                        Mode = "ab",
                        Report = comparison.ReportA,
                        Comparison = comparison,
                        Trace = traceA,
                    })
                    .ConfigureAwait(false);
            }
            finally
            {
                lease?.Dispose();
            }
        }
        finally
        {
            _compileGate.Release();
        }
    }

    private async Task HandleParseCombatLogAsync(HttpListenerContext ctx)
    {
        var (req, status, err, errCode) = await ReadJsonBodyAsync<ParseCombatLogRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
        if (req is null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, errCode!)).ConfigureAwait(false);
            return;
        }

        var jsonl = req.JsonlContent;
        if (string.IsNullOrWhiteSpace(jsonl))
        {
            if (string.IsNullOrWhiteSpace(req.FilePath))
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.BadRequest,
                    new StudioErrorResponse(false, "Provide either jsonlContent or filePath.", "STUDIO-LOG-INPUT-MISSING"))
                    .ConfigureAwait(false);
                return;
            }

            if (!_pathGuard.TryResolveSafeReadPath(
                    req.FilePath,
                    StudioPathGuard.AllowedLogAndReplayExtensions,
                    _workspace.CombatLogsDirectory,
                    out var safeLogPath,
                    out var pathErr,
                    out var pathCode))
            {
                var pathStatus = pathCode == "STUDIO-PATH-OUTSIDE-ROOT" ? HttpStatusCode.Forbidden : HttpStatusCode.BadRequest;
                await WriteJsonAsync(ctx.Response, pathStatus, new StudioErrorResponse(false, pathErr, pathCode)).ConfigureAwait(false);
                return;
            }

            if (!File.Exists(safeLogPath))
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.NotFound,
                    new StudioErrorResponse(false, $"Combat log file not found: {safeLogPath}", "STUDIO-FILE-NOT-FOUND"))
                    .ConfigureAwait(false);
                return;
            }

            var logInfo = new FileInfo(safeLogPath);
            if (logInfo.Length > MaxLocalInputFileBytes)
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.RequestEntityTooLarge,
                    new StudioErrorResponse(false, $"Combat log file exceeds {MaxLocalInputFileBytes} bytes.", "STUDIO-FILE-TOO-LARGE"))
                    .ConfigureAwait(false);
                return;
            }

            jsonl = await File.ReadAllTextAsync(safeLogPath, Encoding.UTF8, _cts.Token).ConfigureAwait(false);
        }

        var parsed = StudioCombatLogParser.ParseJsonl(jsonl);
        await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, parsed).ConfigureAwait(false);
    }

    private WaymarkLibrary CreateWaymarkLibrary() =>
        new(
            builtInRoot: _workspace.OfficialDutiesDirectory,
            userOverrideRoot: Path.Combine(_workspace.OverridesDirectory, "Waymarks"));

    private async Task HandleGetWaymarksAsync(HttpListenerContext ctx)
    {
        var encKey = ctx.Request.QueryString["encounter"];
        var strategy = ctx.Request.QueryString["strategy"];
        var lib = CreateWaymarkLibrary();
        var canonical = lib.CanonicalizeEncounterKey(encKey) ?? encKey ?? string.Empty;
        var res = lib.Resolve(canonical, strategy);
        var strategies = lib.ListStrategies(canonical);

        await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, new WaymarksQueryResponse
        {
            EncounterKey = canonical,
            StrategyId = string.IsNullOrWhiteSpace(strategy) ? "default" : strategy,
            Source = res.Source,
            HasWaymarks = res.HasWaymarks,
            Preset = res.Preset,
            AvailableStrategies = strategies,
        }).ConfigureAwait(false);
    }

    private async Task HandleImportWaymarksAsync(HttpListenerContext ctx)
    {
        var (req, status, err, errCode) = await ReadJsonBodyAsync<ImportWaymarksRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
        if (req is null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, errCode!)).ConfigureAwait(false);
            return;
        }

        var lib = CreateWaymarkLibrary();
        await _waymarkLock.WaitAsync(_cts.Token).ConfigureAwait(false);
        try
        {
            if (req.Clear)
            {
                lib.DeleteUserOverride(req.EncounterKey, req.StrategyId);
                await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, new
                {
                    ok = true,
                    cleared = true,
                    encounterKey = req.EncounterKey,
                    strategyId = req.StrategyId,
                }).ConfigureAwait(false);
                return;
            }

            if (!WaymarkPresetCodec.TryParseMany(req.JsonText, out var presets, out var parseErr) || presets.Count == 0)
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.BadRequest,
                    new StudioErrorResponse(false, $"Invalid FFXIVWaymarkPresets JSON: {parseErr ?? "empty"}", "STUDIO-INVALID-WAYMARK"))
                    .ConfigureAwait(false);
                return;
            }

            var preset = presets[0];
            string? savedPath = null;
            if (req.Persist && !string.IsNullOrWhiteSpace(req.EncounterKey))
                savedPath = lib.SaveUserOverride(req.EncounterKey, req.StrategyId, preset);

            await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, new
            {
                ok = true,
                count = presets.Count,
                preset,
                hasWaymarks = preset.HasAnyActive,
                markers = preset.ToFieldMarkerStates(),
                savedPath,
            }).ConfigureAwait(false);
        }
        finally
        {
            _waymarkLock.Release();
        }
    }

    private async Task HandleInspectTapeAsync(HttpListenerContext ctx)
    {
        var (req, status, err, errCode) = await ReadJsonBodyAsync<InspectTapeRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
        if (req is null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, errCode!)).ConfigureAwait(false);
            return;
        }

        var (timeline, loadErr, loadStatus) = await LoadTimelineFromInputAsync(req.InputContent, req.InputPath, req.InputKind).ConfigureAwait(false);
        if (timeline is null)
        {
            await WriteJsonAsync(ctx.Response, loadStatus, new StudioErrorResponse(false, loadErr!, loadStatus == HttpStatusCode.RequestEntityTooLarge ? "STUDIO-FILE-TOO-LARGE" : "STUDIO-TAPE-LOAD-FAILED")).ConfigureAwait(false);
            return;
        }

        var tape = EncounterTapeBuilder.Build(timeline, req.EncounterKey, req.StrategyId, disableWaymarks: req.DisableWaymarks, waymarkLibrary: CreateWaymarkLibrary());
        await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, new
        {
            ok = true,
            encounterKey = tape.EncounterKey,
            fightKey = tape.Timeline.FightKey,
            durationMs = tape.Timeline.DurationMs,
            calibration = tape.Calibration,
            waymarkSource = tape.WaymarkSource,
            hasWaymarks = tape.Waymarks is { HasAnyActive: true },
            waymarks = tape.Waymarks,
            fidelity = tape.Fidelity,
            phaseTransitions = tape.PhaseTransitions,
            raidBuffCount = tape.PartyRaidBuffs.Count,
            eligibleTargets = tape.EligibleTargets,
        }).ConfigureAwait(false);
    }

    private async Task HandleTriReplayAsync(HttpListenerContext ctx)
    {
        var (req, status, err, errCode) = await ReadJsonBodyAsync<TriReplayRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
        if (req is null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, errCode!)).ConfigureAwait(false);
            return;
        }

        // Security fix: explicitWaymarksJson must be pure JSON text only (never a local file path).
        if (!string.IsNullOrWhiteSpace(req.ExplicitWaymarksJson))
        {
            var trimmedWm = req.ExplicitWaymarksJson.Trim();
            if (!trimmedWm.StartsWith('{') && !trimmedWm.StartsWith('['))
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.BadRequest,
                    new StudioErrorResponse(false, "explicitWaymarksJson must be raw JSON starting with '{' or '['.", "STUDIO-WAYMARK-PATH-FORBIDDEN"))
                    .ConfigureAwait(false);
                return;
            }
        }

        // Security fix: reject arbitrary frontend acrDirectory; only allow server-configured whitelist.
        if (!TryResolveAllowedAcrDirectories(req.AcrDirectory, out var resolvedUserAcrDir, out var resolvedBundledAcrDir, out var acrErr))
        {
            await WriteJsonAsync(
                ctx.Response,
                HttpStatusCode.Forbidden,
                new StudioErrorResponse(false, acrErr!, "STUDIO-ACR-DIR-FORBIDDEN"))
                .ConfigureAwait(false);
            return;
        }

        var (timeline, loadErr, loadStatus) = await LoadTimelineFromInputAsync(req.InputContent, req.InputPath, req.InputKind).ConfigureAwait(false);
        if (timeline is null)
        {
            await WriteJsonAsync(ctx.Response, loadStatus, new StudioErrorResponse(false, loadErr!, loadStatus == HttpStatusCode.RequestEntityTooLarge ? "STUDIO-FILE-TOO-LARGE" : "STUDIO-TRI-REPLAY-LOAD-FAILED")).ConfigureAwait(false);
            return;
        }

        var lib = CreateWaymarkLibrary();
        var tape = EncounterTapeBuilder.Build(
            timeline,
            req.EncounterKey,
            req.StrategyPresetId,
            explicitWaymarksJson: req.ExplicitWaymarksJson,
            disableWaymarks: req.DisableWaymarks,
            waymarkLibrary: lib);

        JobId? requestedJob = null;
        if (!string.IsNullOrWhiteSpace(req.RequestedJob) && Enum.TryParse<JobId>(req.RequestedJob, true, out var pj))
            requestedJob = pj;

        await _compileGate.WaitAsync(_cts.Token).ConfigureAwait(false);
        try
        {
            var moduleKey = req.EncounterKey ?? tape.EncounterKey;
            var (overrideLease, overrideErr) = _projector.CompileEncounterForReplay(moduleKey, timeline.TerritoryId);
            if (!string.IsNullOrWhiteSpace(overrideErr))
            {
                await WriteJsonAsync(
                    ctx.Response,
                    HttpStatusCode.BadRequest,
                    new StudioErrorResponse(false, $"Override script compilation failed: {overrideErr}", "STUDIO-OVERRIDE-COMPILE-FAILED"))
                    .ConfigureAwait(false);
                return;
            }

            using (overrideLease)
            {
                var options = new TriEngineReplayOptions
                {
                    RequestedJobId = requestedJob,
                    ExplicitTargetActorId = req.ExplicitTargetActorId,
                    ExplicitPartyPosition = ReplayInputLoader.ParsePartyPosition(req.ExplicitPartyPosition),
                    StrategyPresetId = req.StrategyPresetId,
                    ModuleKey = overrideLease?.DutyKey ?? moduleKey,
                    DutiesDirectory = _workspace.OfficialPackDirectory,
                    CustomScriptPath = overrideLease?.ScriptPath,
                    AcrDirectory = resolvedUserAcrDir,
                    BundledAcrDirectory = resolvedBundledAcrDir,
                    EnableAcr = !string.IsNullOrWhiteSpace(resolvedUserAcrDir) || !string.IsNullOrWhiteSpace(resolvedBundledAcrDir),
                    DisableWaymarks = req.DisableWaymarks,
                    MaxSimDurationMs = req.MaxSimDurationMs,
                    CaptureFrameTrace = true,
                };

                var runner = new TriEngineReplayRunner();
                var report = runner.Run(tape, options);

                await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, new TriReplayResponse
                {
                    Report = report,
                    Waymarks = req.DisableWaymarks ? WaymarkPresetDocument.Empty : tape.Waymarks,
                }).ConfigureAwait(false);
            }
        }
        finally
        {
            _compileGate.Release();
        }
    }

    private bool TryResolveAllowedAcrDirectories(
        string? requestedKeyOrPath,
        out string? userOrPrimaryDir,
        out string? bundledDir,
        out string? error)
    {
        error = null;
        userOrPrimaryDir = null;
        bundledDir = null;

        if (string.IsNullOrWhiteSpace(requestedKeyOrPath)
            || string.Equals(requestedKeyOrPath.Trim(), "default", StringComparison.OrdinalIgnoreCase))
        {
            var hasBundled = !string.IsNullOrWhiteSpace(_options.DefaultAcrDirectory) && Directory.Exists(_options.DefaultAcrDirectory);
            var hasUser = !string.IsNullOrWhiteSpace(_options.UserAcrDirectory) && Directory.Exists(_options.UserAcrDirectory);
            if (hasUser && hasBundled)
            {
                var fullUser = Path.GetFullPath(_options.UserAcrDirectory!);
                var fullBundled = Path.GetFullPath(_options.DefaultAcrDirectory!);
                userOrPrimaryDir = fullUser;
                bundledDir = string.Equals(
                    Path.TrimEndingDirectorySeparator(fullUser),
                    Path.TrimEndingDirectorySeparator(fullBundled),
                    StringComparison.OrdinalIgnoreCase)
                    ? null
                    : fullBundled;
            }
            else if (hasUser)
            {
                userOrPrimaryDir = Path.GetFullPath(_options.UserAcrDirectory!);
            }
            else if (hasBundled)
            {
                userOrPrimaryDir = Path.GetFullPath(_options.DefaultAcrDirectory!);
            }
            return true;
        }

        var trimmed = requestedKeyOrPath.Trim();
        if (_options.AllowedAcrDirectories is not null
            && _options.AllowedAcrDirectories.TryGetValue(trimmed, out var whitelisted)
            && !string.IsNullOrWhiteSpace(whitelisted)
            && Directory.Exists(whitelisted))
        {
            userOrPrimaryDir = Path.GetFullPath(whitelisted);
            return true;
        }

        error = "Arbitrary acrDirectory paths are forbidden; use a server-configured whitelist key.";
        return false;
    }

    private static bool DetectIsCombatLogJsonl(string raw)
    {
        var trimmed = raw.TrimStart();
        if (!trimmed.StartsWith('{'))
            return false;

        var nlIdx = trimmed.IndexOf('\n');
        var firstLine = nlIdx >= 0 ? trimmed[..nlIdx] : trimmed;
        return firstLine.Contains("\"ev\"", StringComparison.Ordinal)
            && firstLine.Contains("\"seq\"", StringComparison.Ordinal);
    }

    private async Task<(ReplayFightTimeline? Timeline, string? Error, HttpStatusCode Status)> LoadTimelineFromInputAsync(
        string? content,
        string? filePath,
        string inputKind)
    {
        var raw = content;
        if (string.IsNullOrWhiteSpace(raw))
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return (null, "Provide either inputContent or inputPath.", HttpStatusCode.BadRequest);

            if (!_pathGuard.TryResolveSafeReadPath(
                    filePath,
                    StudioPathGuard.AllowedLogAndReplayExtensions,
                    _workspace.CombatLogsDirectory,
                    out var safePath,
                    out var pathErr,
                    out var pathCode))
            {
                var status = pathCode == "STUDIO-PATH-OUTSIDE-ROOT" ? HttpStatusCode.Forbidden : HttpStatusCode.BadRequest;
                return (null, pathErr, status);
            }

            if (!File.Exists(safePath))
                return (null, $"Input file not found: {safePath}", HttpStatusCode.NotFound);

            var fileInfo = new FileInfo(safePath);
            if (fileInfo.Length > MaxLocalInputFileBytes)
                return (null, $"Input file exceeds {MaxLocalInputFileBytes} bytes.", HttpStatusCode.RequestEntityTooLarge);

            raw = await File.ReadAllTextAsync(safePath, Encoding.UTF8, _cts.Token).ConfigureAwait(false);
        }

        try
        {
            var isJsonl = string.Equals(inputKind, "combat-log", StringComparison.OrdinalIgnoreCase)
                || string.Equals(inputKind, "combatlog", StringComparison.OrdinalIgnoreCase)
                || string.Equals(inputKind, "jsonl", StringComparison.OrdinalIgnoreCase)
                || (string.Equals(inputKind, "auto", StringComparison.OrdinalIgnoreCase) && DetectIsCombatLogJsonl(raw));
            var timeline = isJsonl
                ? ReplayInputLoader.LoadFromCombatLogJsonl(raw)
                : ReplayInputLoader.LoadFromFflogsJson(raw);
            return (timeline, null, HttpStatusCode.OK);
        }
        catch (Exception ex)
        {
            return (null, ex.Message, HttpStatusCode.BadRequest);
        }
    }

    private static ReplayTraceDocument BuildTraceDocument(CombatReplayReport report) => new()
    {
        FightKey = report.FightKey,
        ModuleKey = report.ModuleKey,
        PerspectivePosition = report.PerspectivePosition,
        StrategyPresetId = report.StrategyPresetId,
        Metrics = report.Metrics,
        HitEvents = report.HitEvents,
        Frames = report.FrameTrace,
    };

    private static DutyStrategySelection? BuildStrategySelection(
        string? presetId,
        Dictionary<string, string>? optionOverrides)
    {
        if (string.IsNullOrWhiteSpace(presetId) && (optionOverrides is null || optionOverrides.Count == 0))
            return null;

        return new DutyStrategySelection
        {
            StrategyId = presetId?.Trim() ?? string.Empty,
            OptionOverrides = optionOverrides is not null
                ? new Dictionary<string, string>(optionOverrides, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
        };
    }

    private static PartyPosition ParsePartyPosition(string? raw, PartyPosition fallback)
    {
        if (!string.IsNullOrWhiteSpace(raw) && Enum.TryParse<PartyPosition>(raw.Trim(), ignoreCase: true, out var parsed)
            && parsed != PartyPosition.None)
        {
            return parsed;
        }
        return fallback;
    }

    private static bool ContainsPathTraversal(string value) =>
        value.Contains("..", StringComparison.Ordinal)
        || value.IndexOf('/') >= 0
        || value.IndexOf('\\') >= 0
        || value.IndexOf('\0') >= 0;

    private static string ResolveDefaultLang(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured) && !string.Equals(configured.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
            return configured.Trim().StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh-CN";

        return CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : "en";
    }

    private static (HttpListener Listener, Uri BaseUri) StartLoopbackListener(int requestedPort)
    {
        if (requestedPort is < 0 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(requestedPort), requestedPort, "Port must be 0..65535.");

        var attempts = requestedPort == 0 ? 5 : 1;
        Exception? lastError = null;

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            var port = requestedPort == 0 ? AllocateEphemeralLoopbackPort() : requestedPort;
            var prefix = $"http://127.0.0.1:{port}/";
            var listener = new HttpListener();
            listener.Prefixes.Add(prefix);
            try
            {
                listener.Start();
                return (listener, new Uri(prefix, UriKind.Absolute));
            }
            catch (HttpListenerException ex)
            {
                lastError = ex;
                try { listener.Close(); } catch { }
            }
        }

        throw new InvalidOperationException($"Failed to start Trust Studio HttpListener on 127.0.0.1: {lastError?.Message}", lastError);
    }

    private static int AllocateEphemeralLoopbackPort()
    {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        var port = ((IPEndPoint)tcp.LocalEndpoint).Port;
        tcp.Stop();
        return port;
    }

    private void StopListenerQuietly()
    {
        try
        {
            if (_listener.IsListening)
                _listener.Stop();
            _listener.Close();
        }
        catch
        {
        }
    }

    private bool IsAllowedLoopbackHost(HttpListenerRequest request)
    {
        var host = request.Headers["Host"]?.Trim();
        if (string.IsNullOrEmpty(host))
            return false;

        var port = BaseUri.Port;
        return string.Equals(host, $"127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, $"localhost:{port}", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, $"[::1]:{port}", StringComparison.OrdinalIgnoreCase);
    }

    private bool IsAllowedOrigin(HttpListenerRequest request)
    {
        var origin = request.Headers["Origin"]?.Trim();
        if (string.IsNullOrEmpty(origin))
            return true;

        var port = BaseUri.Port;
        return string.Equals(origin, $"http://127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase)
            || string.Equals(origin, $"http://localhost:{port}", StringComparison.OrdinalIgnoreCase)
            || string.Equals(origin, $"http://[::1]:{port}", StringComparison.OrdinalIgnoreCase);
    }

    private bool HasValidAuthToken(HttpListenerRequest request)
    {
        var candidate = request.Headers[AuthHeaderName]?.Trim();
        if (string.IsNullOrEmpty(candidate))
        {
            var auth = request.Headers["Authorization"]?.Trim();
            if (!string.IsNullOrEmpty(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                candidate = auth["Bearer ".Length..].Trim();
        }

        if (string.IsNullOrEmpty(candidate))
            return false;

        var expectedBytes = Encoding.UTF8.GetBytes(AuthToken);
        var actualBytes = Encoding.UTF8.GetBytes(candidate);
        return CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }

    private static bool HasJsonContentType(HttpListenerRequest request)
    {
        var raw = request.ContentType;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var semi = raw.IndexOf(';');
        var mediaType = (semi >= 0 ? raw[..semi] : raw).Trim();
        return string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<(T? Value, HttpStatusCode Status, string? Error, string? ErrorCode)> ReadJsonBodyAsync<T>(
        HttpListenerRequest request,
        CancellationToken serverToken)
    {
        if (!HasJsonContentType(request))
            return (default, HttpStatusCode.UnsupportedMediaType, "Content-Type must be application/json.", "STUDIO-UNSUPPORTED-MEDIA-TYPE");

        if (request.ContentLength64 > MaxRequestBodyBytes)
            return (default, HttpStatusCode.RequestEntityTooLarge, $"Request body exceeds {MaxRequestBodyBytes} bytes.", "STUDIO-BODY-TOO-LARGE");

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));
            using var ms = new MemoryStream();
            var buffer = new byte[16 * 1024];
            var total = 0;

            while (true)
            {
                var read = await request.InputStream.ReadAsync(buffer, timeoutCts.Token).ConfigureAwait(false);
                if (read <= 0)
                    break;
                total += read;
                if (total > MaxRequestBodyBytes)
                    return (default, HttpStatusCode.RequestEntityTooLarge, $"Request body exceeds {MaxRequestBodyBytes} bytes.", "STUDIO-BODY-TOO-LARGE");
                ms.Write(buffer, 0, read);
            }

            if (total == 0)
                return (default, HttpStatusCode.BadRequest, "Empty JSON request body.", "STUDIO-EMPTY-BODY");

            var encoding = request.ContentEncoding ?? Encoding.UTF8;
            var text = encoding.GetString(ms.GetBuffer(), 0, total);
            if (string.IsNullOrWhiteSpace(text))
                return (default, HttpStatusCode.BadRequest, "Empty JSON request body.", "STUDIO-EMPTY-BODY");

            var parsed = JsonSerializer.Deserialize<T>(text, ApiJsonOptions);
            return parsed is null
                ? (default, HttpStatusCode.BadRequest, "Invalid JSON request body.", "STUDIO-INVALID-JSON")
                : (parsed, HttpStatusCode.OK, null, null);
        }
        catch (OperationCanceledException) when (!serverToken.IsCancellationRequested)
        {
            return (default, HttpStatusCode.RequestTimeout, "Request body read timed out.", "STUDIO-REQUEST-TIMEOUT");
        }
        catch (JsonException)
        {
            return (default, HttpStatusCode.BadRequest, "Invalid JSON request body.", "STUDIO-INVALID-JSON");
        }
    }

    private static async Task WriteJsonAsync<T>(HttpListenerResponse response, HttpStatusCode status, T payload)
    {
        var json = JsonSerializer.Serialize(payload, ApiJsonOptions);
        var bytes = Encoding.UTF8.GetBytes(json);
        response.StatusCode = (int)status;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
    }
}
