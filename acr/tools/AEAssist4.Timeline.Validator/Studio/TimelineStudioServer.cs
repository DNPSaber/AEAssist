using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ContentPacks;
using AEAssist4.Scripting;
using AEAssist4.Timeline.Validator.Generation.Job;
using AEAssist4.Timeline.Validator.Validation;

namespace AEAssist4.Timeline.Validator.Studio;

/// <summary>
/// 本地时间轴可视化编辑器（Timeline Studio）嵌入式 HTTP 服务：
/// 严格绑定 <c>127.0.0.1</c> 回环地址，投递模块化静态前端资源（<c>/</c>、<c>/assets/*</c>）与
/// <c>/api/state</c>、<c>/api/load</c>、<c>/api/compute-hash</c>、<c>/api/validate</c>（L1–L5）、<c>/api/save</c> 接口，
/// 并委托 <see cref="StudioPathGuard"/> 与 <see cref="StudioWorkspaceDiscovery"/> 执行安全校验与工作区管理。
/// </summary>
public sealed class TimelineStudioServer : IAsyncDisposable, IDisposable
{
    private const int MaxRequestBodyBytes = 8 * 1024 * 1024;
    private const string AuthHeaderName = "X-Studio-Token";

    private static readonly JsonSerializerOptions ApiJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly JsonSerializerOptions ReportJsonOptions = ValidationReportSerializer.JsonOptions;

    private readonly TimelineStudioOptions _options;
    private readonly StudioWorkspaceDiscovery _discovery;
    private readonly StudioPathGuard _pathGuard;
    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _validatorGate = new(1, 1);
    private readonly ConcurrentDictionary<int, Task> _inFlightRequests = new();
    private readonly object _stateLock = new();

    private string? _currentEncounterPath;
    private string? _currentJobPath;
    private Task? _acceptLoopTask;
    private int _nextRequestId;
    private int _disposed;

    /// <summary>Studio 实际绑定的本地回环根 URI（始终为 <c>http://127.0.0.1:&lt;port&gt;/</c>）。</summary>
    public Uri BaseUri { get; }

    /// <summary>本次 Studio 会话随机生成的 CSRF / Bearer 鉴权令牌。</summary>
    public string AuthToken { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    /// <summary>服务端解析后的默认界面语言（<c>zh-CN</c> / <c>en</c>）。</summary>
    public string DefaultLang { get; }

    /// <summary>默认语言来源（<c>cli</c> 为显式 <c>--lang</c> 传入，<c>os</c> 为系统 UI 文化自动识别）。</summary>
    public string LangSource { get; }

    /// <summary>创建并启动回环 HTTP 监听的 Studio 服务实例。</summary>
    public TimelineStudioServer(TimelineStudioOptions? options = null)
    {
        _options = options ?? new TimelineStudioOptions();
        if (!string.IsNullOrWhiteSpace(_options.Lang)
            && !string.Equals(_options.Lang.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
        {
            DefaultLang = TimelineLocale.Normalize(_options.Lang);
            LangSource = "cli";
        }
        else
        {
            DefaultLang = TimelineLocale.Normalize(CultureInfo.CurrentUICulture.Name);
            LangSource = "os";
        }

        _discovery = new StudioWorkspaceDiscovery(_options);
        _pathGuard = new StudioPathGuard(_discovery.PacksDir, _discovery.BundledPacksDir, _discovery.WorkspaceDir);

        if (!string.IsNullOrWhiteSpace(_options.EncounterPath))
        {
            var fullEnc = Path.GetFullPath(_options.EncounterPath);
            if (!File.Exists(fullEnc))
                throw new FileNotFoundException($"Encounter file not found: {fullEnc}", fullEnc);
            _currentEncounterPath = fullEnc;
            _pathGuard.AddAllowedDirectoryForFile(fullEnc);
        }

        if (!string.IsNullOrWhiteSpace(_options.JobPath))
        {
            var fullJob = Path.GetFullPath(_options.JobPath);
            if (!File.Exists(fullJob))
                throw new FileNotFoundException($"Job file not found: {fullJob}", fullJob);
            _currentJobPath = fullJob;
            _pathGuard.AddAllowedDirectoryForFile(fullJob);

            if (_currentEncounterPath is null)
            {
                var paired = _discovery.TryAutoPairEncounter(fullJob);
                if (paired is not null)
                {
                    _currentEncounterPath = paired;
                    _pathGuard.AddAllowedDirectoryForFile(paired);
                }
            }
        }

        (_listener, BaseUri) = StartLoopbackListener(_options.Port);
    }

    /// <summary>在后台启动请求接收循环（主要供测试使用；随后通过 <see cref="DisposeAsync"/> 停止）。</summary>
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

    /// <summary>校验路径安全性：拒绝 <c>..</c> 越界段、非法字符、不允许的扩展名以及白名单根目录外的写入目标。</summary>
    public bool TryResolveSafePath(
        string? rawPath,
        IReadOnlyList<string> allowedExtensions,
        bool requireInAllowedRoots,
        string? relativeBaseDir,
        out string fullPath,
        out string error)
        => _pathGuard.TryResolveSafePath(rawPath, allowedExtensions, requireInAllowedRoots, relativeBaseDir, out fullPath, out error);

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
            try
            {
                await loop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (HttpListenerException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }

        if (!_inFlightRequests.IsEmpty)
        {
            try
            {
                await Task.WhenAll(_inFlightRequests.Values).ConfigureAwait(false);
            }
            catch
            {
            }
        }

        _validatorGate.Dispose();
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
                    new ApiErrorResponse(false, ex.Message, "STUDIO-INTERNAL-ERROR", SingleArg("detail", ex.Message)))
                    .ConfigureAwait(false);
            }
            catch
            {
                // 忽略客户端已断开的异常。
            }
        }
        finally
        {
            _inFlightRequests.TryRemove(requestId, out _);
            try
            {
                ctx.Response.Close();
            }
            catch
            {
            }
        }
    }

    private async Task DispatchRequestAsync(HttpListenerContext ctx)
    {
        if (!IsAllowedLoopbackHost(ctx.Request))
        {
            await WriteJsonAsync(ctx.Response, HttpStatusCode.Forbidden, new ApiErrorResponse(false, "Forbidden Host header.", "STUDIO-FORBIDDEN-HOST"))
                .ConfigureAwait(false);
            return;
        }

        var method = ctx.Request.HttpMethod?.ToUpperInvariant() ?? "GET";
        var path = ctx.Request.Url?.AbsolutePath ?? "/";
        if (path.Length > 1 && path.EndsWith('/'))
            path = path.TrimEnd('/');

        if (method == "GET" && await StudioStaticAssets.TryServeAsync(ctx.Request, ctx.Response, path, AuthToken, DefaultLang, LangSource).ConfigureAwait(false))
            return;

        if (!IsAllowedOrigin(ctx.Request))
        {
            await WriteJsonAsync(ctx.Response, HttpStatusCode.Forbidden, new ApiErrorResponse(false, "Forbidden cross-origin request.", "STUDIO-FORBIDDEN-ORIGIN"))
                .ConfigureAwait(false);
            return;
        }

        if (!HasValidAuthToken(ctx.Request))
        {
            await WriteJsonAsync(ctx.Response, HttpStatusCode.Unauthorized, new ApiErrorResponse(false, "Missing or invalid Studio session token.", "STUDIO-UNAUTHORIZED"))
                .ConfigureAwait(false);
            return;
        }

        _ = ResolveRequestLang(ctx.Request);

        if (method == "GET" && path == "/api/state")
        {
            var skipParse = string.Equals(ctx.Request.QueryString["skipParse"], "1", StringComparison.Ordinal);
            await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, BuildCurrentSnapshot(skipParse)).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/load")
        {
            await HandleLoadAsync(ctx.Request, ctx.Response).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/compute-hash")
        {
            await HandleComputeHashAsync(ctx.Request, ctx.Response, _cts.Token).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/validate")
        {
            await HandleValidateAsync(ctx.Request, ctx.Response).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/parse-job")
        {
            await HandleParseJobAsync(ctx.Request, ctx.Response).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/save")
        {
            await HandleSaveAsync(ctx.Request, ctx.Response).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/publish-draft")
        {
            await HandlePublishDraftAsync(ctx.Request, ctx.Response).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/export-pack")
        {
            await HandleExportPackAsync(ctx.Request, ctx.Response).ConfigureAwait(false);
            return;
        }

        await WriteJsonAsync(
            ctx.Response,
            HttpStatusCode.NotFound,
            new ApiErrorResponse(
                false,
                $"Unknown endpoint: {method} {path}",
                "STUDIO-NOT-FOUND",
                new Dictionary<string, string>(StringComparer.Ordinal) { ["method"] = method, ["path"] = path }))
            .ConfigureAwait(false);
    }

    /// <summary>按优先级（<c>X-Studio-Lang</c> → <c>?lang=</c> → <c>Accept-Language</c> → <see cref="DefaultLang"/>）解析单次请求语言。</summary>
    internal string ResolveRequestLang(HttpListenerRequest request)
    {
        var headerLang = request.Headers["X-Studio-Lang"];
        if (!string.IsNullOrWhiteSpace(headerLang))
            return TimelineLocale.Normalize(headerLang);

        var queryLang = request.QueryString["lang"];
        if (!string.IsNullOrWhiteSpace(queryLang))
            return TimelineLocale.Normalize(queryLang);

        var acceptLang = request.Headers["Accept-Language"];
        if (!string.IsNullOrWhiteSpace(acceptLang))
        {
            var primary = acceptLang.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(static part => part.Split(';')[0].Trim())
                .FirstOrDefault(static p => !string.IsNullOrWhiteSpace(p));
            if (!string.IsNullOrWhiteSpace(primary))
                return TimelineLocale.Normalize(primary);
        }

        return DefaultLang;
    }

    private StudioStateResponse BuildCurrentSnapshot(bool skipParse = false)
    {
        string? encPath;
        string? jobPath;
        lock (_stateLock)
        {
            encPath = _currentEncounterPath;
            jobPath = _currentJobPath;
        }

        return _discovery.BuildStateSnapshot(encPath, jobPath, skipParse, DefaultLang, LangSource);
    }

    private async Task HandleLoadAsync(HttpListenerRequest request, HttpListenerResponse response)
    {
        var (body, bodyStatus, bodyError, bodyErrCode, bodyErrArgs) = await ReadJsonBodyAsync<LoadRequest>(request, _cts.Token).ConfigureAwait(false);
        if (body is null)
        {
            await WriteJsonAsync(response, bodyStatus, new ApiErrorResponse(false, bodyError ?? "Invalid JSON request body.", bodyErrCode ?? "STUDIO-INVALID-JSON", bodyErrArgs))
                .ConfigureAwait(false);
            return;
        }

        var hasEncounter = !string.IsNullOrWhiteSpace(body.EncounterPath);
        var hasJob = !string.IsNullOrWhiteSpace(body.JobPath);
        var clearJob = body.ClearJob == true && !hasJob;
        if (!hasEncounter && !hasJob && !clearJob)
        {
            await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, "Provide encounterPath and/or jobPath.", "STUDIO-LOAD-NO-TARGET"))
                .ConfigureAwait(false);
            return;
        }

        string? resolvedEnc = null;
        if (hasEncounter)
        {
            if (!_pathGuard.TryResolveSafePath(body.EncounterPath, StudioPathGuard.AllowedEncounterExtensions, requireInAllowedRoots: true, null, out var encFull, out var encErr, out var encErrCode, out var encErrArgs))
            {
                await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, encErr, encErrCode, encErrArgs))
                    .ConfigureAwait(false);
                return;
            }

            if (!File.Exists(encFull))
            {
                await WriteJsonAsync(response, HttpStatusCode.NotFound, new ApiErrorResponse(false, $"Encounter file not found: {encFull}", "STUDIO-ENCOUNTER-NOT-FOUND", SingleArg("path", encFull)))
                    .ConfigureAwait(false);
                return;
            }

            resolvedEnc = encFull;
        }

        string? resolvedJob = null;
        if (hasJob)
        {
            if (!_pathGuard.TryResolveSafePath(body.JobPath, StudioPathGuard.AllowedJobExtensions, requireInAllowedRoots: true, null, out var jobFull, out var jobErr, out var jobErrCode, out var jobErrArgs))
            {
                await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, jobErr, jobErrCode, jobErrArgs))
                    .ConfigureAwait(false);
                return;
            }

            if (!File.Exists(jobFull))
            {
                await WriteJsonAsync(response, HttpStatusCode.NotFound, new ApiErrorResponse(false, $"Job file not found: {jobFull}", "STUDIO-JOB-NOT-FOUND", SingleArg("path", jobFull)))
                    .ConfigureAwait(false);
                return;
            }

            resolvedJob = jobFull;
        }

        if (clearJob && !hasEncounter)
        {
            bool hasCurrentEnc;
            lock (_stateLock)
            {
                hasCurrentEnc = _currentEncounterPath is not null;
            }

            if (!hasCurrentEnc)
            {
                await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, "Cannot clear job when no encounter is loaded.", "STUDIO-CLEAR-JOB-NO-ENCOUNTER"))
                    .ConfigureAwait(false);
                return;
            }
        }

        if (resolvedJob is not null && resolvedEnc is null)
        {
            var paired = _discovery.TryAutoPairEncounter(resolvedJob);
            if (paired is not null
                && _pathGuard.TryResolveSafePath(paired, StudioPathGuard.AllowedEncounterExtensions, requireInAllowedRoots: true, null, out var safePaired, out _))
            {
                resolvedEnc = safePaired;
            }
        }

        lock (_stateLock)
        {
            if (resolvedEnc is not null)
            {
                _currentEncounterPath = resolvedEnc;
            }
            else if (hasJob && resolvedJob is not null)
            {
                if (_currentEncounterPath is not null && !StudioWorkspaceDiscovery.EncounterMatchesJob(_currentEncounterPath, resolvedJob))
                    _currentEncounterPath = null;
            }

            if (clearJob)
            {
                _currentJobPath = null;
            }
            else if (resolvedJob is not null)
            {
                _currentJobPath = resolvedJob;
            }
            else if (hasEncounter && resolvedEnc is not null)
            {
                if (_currentJobPath is not null && !StudioWorkspaceDiscovery.EncounterMatchesJob(resolvedEnc, _currentJobPath))
                    _currentJobPath = null;
            }
        }

        await WriteJsonAsync(response, HttpStatusCode.OK, BuildCurrentSnapshot()).ConfigureAwait(false);
    }

    private static async Task HandleComputeHashAsync(HttpListenerRequest request, HttpListenerResponse response, CancellationToken cancellationToken)
    {
        var (body, bodyStatus, bodyError, bodyErrCode, bodyErrArgs) = await ReadJsonBodyAsync<ComputeHashRequest>(request, cancellationToken).ConfigureAwait(false);
        if (body is null)
        {
            await WriteJsonAsync(response, bodyStatus, new ApiErrorResponse(false, bodyError ?? "Invalid JSON request body.", bodyErrCode ?? "STUDIO-INVALID-JSON", bodyErrArgs))
                .ConfigureAwait(false);
            return;
        }

        if (string.IsNullOrWhiteSpace(body.EncounterJson))
        {
            await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, "Provide encounterJson.", "STUDIO-MISSING-ENCOUNTER-JSON"))
                .ConfigureAwait(false);
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(body.EncounterJson);
            if (!doc.RootElement.TryGetProperty("schedule", out var scheduleEl))
            {
                await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, "Encounter JSON is missing 'schedule'.", "STUDIO-MISSING-SCHEDULE"))
                    .ConfigureAwait(false);
                return;
            }

            var schedule = TimelineScheduleReader.Read(scheduleEl, "<studio-draft>");
            var hash = TimelineScheduleHash.Of(schedule);
            await WriteJsonAsync(response, HttpStatusCode.OK, new ComputeHashResponse(true, hash)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, ex.Message, "STUDIO-INVALID-JSON", SingleArg("detail", ex.Message)))
                .ConfigureAwait(false);
        }
    }

    private async Task HandleValidateAsync(HttpListenerRequest request, HttpListenerResponse response)
    {
        var (body, bodyStatus, bodyError, bodyErrCode, bodyErrArgs) = await ReadJsonBodyAsync<ValidateRequest>(request, _cts.Token).ConfigureAwait(false);
        if (body is null)
        {
            await WriteJsonAsync(response, bodyStatus, new ApiErrorResponse(false, bodyError ?? "Invalid JSON request body.", bodyErrCode ?? "STUDIO-INVALID-JSON", bodyErrArgs))
                .ConfigureAwait(false);
            return;
        }

        if (body.EncounterJson is null && body.JobJson is null)
        {
            await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, "Provide encounterJson and/or jobJson.", "STUDIO-MISSING-VALIDATE-TARGET"))
                .ConfigureAwait(false);
            return;
        }

        var level = string.IsNullOrWhiteSpace(body.Levels) ? "all" : body.Levels.Trim();
        if (!TimelineValidatorRunner.TryParseLevels(level, out _, out var levelErr))
        {
            await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, levelErr, "STUDIO-INVALID-LEVELS", SingleArg("levels", level)))
                .ConfigureAwait(false);
            return;
        }

        if (!StudioPathGuard.TryValidateDraftScripts(body.Scripts, out var normalizedScripts, out var scriptErr, out var scriptErrCode, out var scriptErrArgs))
        {
            await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, scriptErr, scriptErrCode, scriptErrArgs))
                .ConfigureAwait(false);
            return;
        }

        string? currentEnc;
        string? currentJob;
        lock (_stateLock)
        {
            currentEnc = _currentEncounterPath;
            currentJob = _currentJobPath;
        }

        var scriptOverrides = body.Scripts is not null
            ? normalizedScripts.Select(static s => (s.RelativePath, s.Content)).ToArray()
            : null;

        var matchedProfile = _discovery.TryMatchProfilePathForJobJson(body.JobJson);
        var fastSimulation = body.Fast ?? false;
        ValidationReport report;
        await _validatorGate.WaitAsync(_cts.Token).ConfigureAwait(false);
        try
        {
            report = await Task.Run(() => TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = body.EncounterJson is not null ? currentEnc : null,
                JobPath = body.JobJson is not null ? currentJob : null,
                EncounterJson = body.EncounterJson,
                JobJson = body.JobJson,
                ScriptOverrides = scriptOverrides,
                Level = level,
                CapabilitiesPath = _discovery.CapabilitiesDir,
                AcrDirectory = _discovery.ResolveAcrDirForJobJson(body.JobJson),
                ProfileNameOrPath = matchedProfile,
                FastSimulation = fastSimulation,
            }), _cts.Token).ConfigureAwait(false);
        }
        finally
        {
            _validatorGate.Release();
        }

        var json = JsonSerializer.Serialize(report, ReportJsonOptions);
        await WriteRawJsonAsync(response, HttpStatusCode.OK, json).ConfigureAwait(false);
    }

    private async Task HandleParseJobAsync(HttpListenerRequest request, HttpListenerResponse response)
    {
        var (body, bodyStatus, bodyError, bodyErrCode, bodyErrArgs) = await ReadJsonBodyAsync<ParseJobRequest>(request, _cts.Token).ConfigureAwait(false);
        if (body is null)
        {
            await WriteJsonAsync(response, bodyStatus, new ApiErrorResponse(false, bodyError ?? "Invalid JSON request body.", bodyErrCode ?? "STUDIO-INVALID-JSON", bodyErrArgs))
                .ConfigureAwait(false);
            return;
        }

        string? currentEnc;
        string? currentJob;
        lock (_stateLock)
        {
            currentEnc = _currentEncounterPath;
            currentJob = _currentJobPath;
        }

        var effectiveEncJson = body.EncounterJson;
        if (effectiveEncJson is null && currentEnc is not null && File.Exists(currentEnc))
            effectiveEncJson = await File.ReadAllTextAsync(currentEnc, _cts.Token).ConfigureAwait(false);

        string? effectiveJobPath = null;
        string? effectiveJobJson = body.JobJson;
        IReadOnlyList<LoadedScriptState>? refreshedScripts = null;
        IReadOnlyList<(string RelativePath, string Content)>? scriptOverrides = null;

        if (body.ReloadFromDisk == true)
        {
            var rawJob = !string.IsNullOrWhiteSpace(body.JobPath) ? body.JobPath : currentJob;
            if (!_pathGuard.TryResolveSafePath(rawJob, StudioPathGuard.AllowedJobExtensions, requireInAllowedRoots: true, null, out var safeJobPath, out var jobErr, out var jobErrCode, out var jobErrArgs))
            {
                await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, jobErr, jobErrCode, jobErrArgs))
                    .ConfigureAwait(false);
                return;
            }

            if (!File.Exists(safeJobPath))
            {
                await WriteJsonAsync(response, HttpStatusCode.NotFound, new ApiErrorResponse(false, $"Job file not found: {safeJobPath}", "STUDIO-JOB-NOT-FOUND", SingleArg("path", safeJobPath)))
                    .ConfigureAwait(false);
                return;
            }

            effectiveJobPath = safeJobPath;
            effectiveJobJson = await File.ReadAllTextAsync(safeJobPath, _cts.Token).ConfigureAwait(false);

            var (_, _, diskScriptPaths) = StudioWorkspaceDiscovery.TryInspectJob(effectiveJobJson);
            var jobDir = Path.GetDirectoryName(safeJobPath)!;
            var loadedList = new List<LoadedScriptState>();
            var overrideList = new List<(string RelativePath, string Content)>();

            foreach (var rawScript in diskScriptPaths)
            {
                if (!TimelineDocumentValidator.TryValidateRelativeScriptPath(rawScript, out var cleanRel, out var scReason))
                {
                    await WriteJsonAsync(
                        response,
                        HttpStatusCode.BadRequest,
                        new ApiErrorResponse(
                            false,
                            $"Invalid script path '{rawScript}': {scReason}.",
                            "STUDIO-SCRIPT-PATH-INVALID",
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["path"] = rawScript, ["reason"] = scReason }))
                        .ConfigureAwait(false);
                    return;
                }

                if (!_pathGuard.TryResolveSafePath(cleanRel, StudioPathGuard.AllowedScriptExtensions, requireInAllowedRoots: true, jobDir, out var safeScriptPath, out var scErr, out var scErrCode, out var scErrArgs))
                {
                    await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, scErr, scErrCode, scErrArgs))
                        .ConfigureAwait(false);
                    return;
                }

                var content = File.Exists(safeScriptPath)
                    ? await File.ReadAllTextAsync(safeScriptPath, _cts.Token).ConfigureAwait(false)
                    : string.Empty;
                loadedList.Add(new LoadedScriptState(safeScriptPath, cleanRel, content));
                overrideList.Add((cleanRel, content));
            }

            refreshedScripts = loadedList;
            scriptOverrides = overrideList;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(effectiveJobJson))
            {
                await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, "Provide jobJson (or reloadFromDisk with a loaded jobPath).", "STUDIO-MISSING-JOB-JSON"))
                    .ConfigureAwait(false);
                return;
            }

            if (!string.IsNullOrWhiteSpace(body.JobPath))
            {
                if (!_pathGuard.TryResolveSafePath(body.JobPath, StudioPathGuard.AllowedJobExtensions, requireInAllowedRoots: true, null, out var safeJobPath, out var jobErr, out var jobErrCode, out var jobErrArgs))
                {
                    await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, jobErr, jobErrCode, jobErrArgs))
                        .ConfigureAwait(false);
                    return;
                }
                effectiveJobPath = safeJobPath;
            }
            else
            {
                effectiveJobPath = currentJob;
            }

            if (body.Scripts is not null)
            {
                if (!StudioPathGuard.TryValidateDraftScripts(body.Scripts, out var normalizedScripts, out var scriptErr, out var scriptErrCode, out var scriptErrArgs))
                {
                    await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, scriptErr, scriptErrCode, scriptErrArgs))
                        .ConfigureAwait(false);
                    return;
                }
                scriptOverrides = normalizedScripts.Select(static s => (s.RelativePath, s.Content)).ToArray();
            }
        }

        (bool ok, JobPlanProjection? projection, IReadOnlyList<ParseJobDiagnosticProjection> diagnostics) parseResult;
        await _validatorGate.WaitAsync(_cts.Token).ConfigureAwait(false);
        try
        {
            parseResult = await Task.Run(
                () => _discovery.ParseJobDraft(effectiveEncJson, currentEnc, effectiveJobJson, effectiveJobPath, scriptOverrides),
                _cts.Token).ConfigureAwait(false);
        }
        finally
        {
            _validatorGate.Release();
        }

        var payload = new ParseJobResponse
        {
            Ok = parseResult.ok,
            Projection = parseResult.projection,
            Scripts = refreshedScripts,
            Diagnostics = parseResult.diagnostics,
            JobJson = body.ReloadFromDisk == true ? effectiveJobJson : null,
        };
        await WriteJsonAsync(response, HttpStatusCode.OK, payload).ConfigureAwait(false);
    }

    private async Task HandleSaveAsync(HttpListenerRequest request, HttpListenerResponse response)
    {
        var (body, bodyStatus, bodyError, bodyErrCode, bodyErrArgs) = await ReadJsonBodyAsync<SaveRequest>(request, _cts.Token).ConfigureAwait(false);
        if (body is null)
        {
            await WriteJsonAsync(response, bodyStatus, new ApiErrorResponse(false, bodyError ?? "Invalid JSON request body.", bodyErrCode ?? "STUDIO-INVALID-JSON", bodyErrArgs))
                .ConfigureAwait(false);
            return;
        }

        var mode = body.Mode?.Trim().ToLowerInvariant();
        if (mode is not ("inplace" or "deploy"))
        {
            await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, "Save mode must be 'inplace' or 'deploy'.", "STUDIO-INVALID-SAVE-MODE"))
                .ConfigureAwait(false);
            return;
        }

        if (!StudioPathGuard.TryValidateDraftScripts(body.Scripts, out var normalizedScripts, out var scriptErr, out var scriptErrCode, out var scriptErrArgs))
        {
            await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, scriptErr, scriptErrCode, scriptErrArgs))
                .ConfigureAwait(false);
            return;
        }

        string? currentEnc;
        string? currentJob;
        lock (_stateLock)
        {
            currentEnc = _currentEncounterPath;
            currentJob = _currentJobPath;
        }

        var effectiveJobJson = body.JobJson;
        if (effectiveJobJson is null && body.EncounterJson is null)
        {
            if (normalizedScripts.Count > 0 && currentJob is not null && File.Exists(currentJob))
            {
                effectiveJobJson = await File.ReadAllTextAsync(currentJob, _cts.Token).ConfigureAwait(false);
            }
            else
            {
                await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, "Provide encounterJson and/or jobJson to save.", "STUDIO-MISSING-SAVE-TARGET"))
                    .ConfigureAwait(false);
                return;
            }
        }

        string? targetEncPath = null;
        string? targetJobPath = null;
        if (mode == "inplace")
        {
            if (body.EncounterJson is not null)
            {
                var rawEnc = !string.IsNullOrWhiteSpace(body.EncounterPath) ? body.EncounterPath : currentEnc;
                if (!_pathGuard.TryResolveSafePath(rawEnc, StudioPathGuard.AllowedEncounterExtensions, requireInAllowedRoots: true, null, out var safeEnc, out var encErr, out var encErrCode, out var encErrArgs))
                {
                    await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, encErr, encErrCode, encErrArgs))
                        .ConfigureAwait(false);
                    return;
                }

                targetEncPath = safeEnc;
                if (_pathGuard.IsInReadOnlyRoot(targetEncPath))
                {
                    await WriteJsonAsync(response, HttpStatusCode.Forbidden, new ApiErrorResponse(false, "Cannot overwrite read-only content pack timeline in place. Deploy to a user pack instead.", "STUDIO-READONLY-PACK", SingleArg("path", targetEncPath)))
                        .ConfigureAwait(false);
                    return;
                }
            }

            if (body.JobJson is not null)
            {
                var rawJob = !string.IsNullOrWhiteSpace(body.JobPath) ? body.JobPath : currentJob;
                if (!_pathGuard.TryResolveSafePath(rawJob, StudioPathGuard.AllowedJobExtensions, requireInAllowedRoots: true, null, out var safeJob, out var jobErr, out var jobErrCode, out var jobErrArgs))
                {
                    await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, jobErr, jobErrCode, jobErrArgs))
                        .ConfigureAwait(false);
                    return;
                }

                targetJobPath = safeJob;
                if (_pathGuard.IsInReadOnlyRoot(targetJobPath))
                {
                    await WriteJsonAsync(response, HttpStatusCode.Forbidden, new ApiErrorResponse(false, "Cannot overwrite read-only content pack timeline in place. Deploy to a user pack instead.", "STUDIO-READONLY-PACK", SingleArg("path", targetJobPath)))
                        .ConfigureAwait(false);
                    return;
                }
            }

            if (normalizedScripts.Count > 0)
            {
                var jobDir = targetJobPath is not null
                    ? Path.GetDirectoryName(targetJobPath)!
                    : currentJob is not null
                        ? Path.GetDirectoryName(currentJob)!
                        : null;

                if (string.IsNullOrWhiteSpace(jobDir))
                {
                    await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, "Cannot save scripts without a target jobPath.", "STUDIO-SCRIPT-NO-JOB-PATH"))
                        .ConfigureAwait(false);
                    return;
                }

                var jobDirWithSep = StudioPathGuard.EnsureTrailingSeparator(jobDir);
                foreach (var (rel, _) in normalizedScripts)
                {
                    if (!_pathGuard.TryResolveSafePath(rel, StudioPathGuard.AllowedScriptExtensions, requireInAllowedRoots: true, jobDir, out var safeScript, out var scErr, out var scErrCode, out var scErrArgs))
                    {
                        await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, scErr, scErrCode, scErrArgs))
                            .ConfigureAwait(false);
                        return;
                    }

                    if (!safeScript.StartsWith(jobDirWithSep, StringComparison.OrdinalIgnoreCase))
                    {
                        await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, $"Script '{rel}' must reside inside the job directory.", "STUDIO-SCRIPT-OUTSIDE-DIR", SingleArg("path", rel)))
                            .ConfigureAwait(false);
                        return;
                    }

                    if (_pathGuard.IsInReadOnlyRoot(safeScript))
                    {
                        await WriteJsonAsync(response, HttpStatusCode.Forbidden, new ApiErrorResponse(false, "Cannot overwrite read-only content pack timeline script in place. Deploy to a user pack instead.", "STUDIO-READONLY-PACK", SingleArg("path", safeScript)))
                            .ConfigureAwait(false);
                        return;
                    }
                }
            }
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(body.EncounterPath)
                && !_pathGuard.TryResolveSafePath(body.EncounterPath, StudioPathGuard.AllowedEncounterExtensions, requireInAllowedRoots: true, null, out _, out var encErr, out var encErrCode, out var encErrArgs))
            {
                await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, encErr, encErrCode, encErrArgs))
                    .ConfigureAwait(false);
                return;
            }

            if (!string.IsNullOrWhiteSpace(body.JobPath)
                && !_pathGuard.TryResolveSafePath(body.JobPath, StudioPathGuard.AllowedJobExtensions, requireInAllowedRoots: true, null, out _, out var jobErr, out var jobErrCode, out var jobErrArgs))
            {
                await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, jobErr, jobErrCode, jobErrArgs))
                    .ConfigureAwait(false);
                return;
            }
        }

        if (normalizedScripts.Count > 0)
        {
            var securityErrors = AnalyzeDraftScriptsSecurity(normalizedScripts);
            if (securityErrors.Count > 0)
            {
                var joined = string.Join("; ", securityErrors);
                await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, joined, "STUDIO-SCRIPT-SECURITY-ERROR", SingleArg("detail", joined)))
                    .ConfigureAwait(false);
                return;
            }
        }

        var scriptOverrides = body.Scripts is not null
            ? normalizedScripts.Select(static s => (s.RelativePath, s.Content)).ToArray()
            : null;
        var hasReferencedScripts = normalizedScripts.Count > 0 || JobJsonDeclaresScripts(effectiveJobJson);
        var saveValidationLevels = hasReferencedScripts ? "L1,L2,L4" : "L1,L2";

        ValidationReport l1Report;
        var savedPaths = new List<string>();
        var backupPaths = new List<string>();
        var doBackup = body.Backup ?? true;
        string? deployTempDir = null;
        JobPlanProjection? savedProjection = null;
        IReadOnlyList<ParseJobDiagnosticProjection>? savedParseDiagnostics = null;
        IReadOnlyList<LoadedScriptState>? reloadedScripts = null;
        string? reloadedJobJson = null;

        try
        {
            await _validatorGate.WaitAsync(_cts.Token).ConfigureAwait(false);
            try
            {
                l1Report = await Task.Run(() => TimelineValidatorRunner.Run(new ValidationRequest
                {
                    EncounterPath = body.EncounterJson is not null ? (targetEncPath ?? currentEnc) : null,
                    JobPath = effectiveJobJson is not null ? (targetJobPath ?? currentJob) : null,
                    EncounterJson = body.EncounterJson,
                    JobJson = effectiveJobJson,
                    ScriptOverrides = scriptOverrides,
                    Level = saveValidationLevels,
                    CapabilitiesPath = _discovery.CapabilitiesDir,
                    AcrDirectory = _discovery.ResolveAcrDirForJobJson(effectiveJobJson),
                    ProfileNameOrPath = _discovery.TryMatchProfilePathForJobJson(effectiveJobJson),
                }), _cts.Token).ConfigureAwait(false);

                if (!l1Report.Passed)
                {
                    var errMsg = string.Join("; ", l1Report.Findings.Where(static f => f.Severity == ValidationSeverity.Error).Select(static f => f.Message));
                    var failPayload = new SaveErrorResponse(false, string.IsNullOrWhiteSpace(errMsg) ? l1Report.Summary : errMsg, l1Report);
                    await WriteRawJsonAsync(response, HttpStatusCode.BadRequest, JsonSerializer.Serialize(failPayload, ReportJsonOptions))
                        .ConfigureAwait(false);
                    return;
                }

                if (mode == "inplace")
                {
                    if (targetEncPath is not null && body.EncounterJson is not null)
                    {
                        StudioPathGuard.EnsureParentDir(targetEncPath);
                        if (StudioPathGuard.CreateBackupIfExists(targetEncPath, doBackup) is { } bak)
                            backupPaths.Add(bak);
                        await File.WriteAllTextAsync(targetEncPath, body.EncounterJson, Encoding.UTF8).ConfigureAwait(false);
                        savedPaths.Add(targetEncPath);
                    }

                    if (targetJobPath is not null && body.JobJson is not null)
                    {
                        StudioPathGuard.EnsureParentDir(targetJobPath);
                        if (StudioPathGuard.CreateBackupIfExists(targetJobPath, doBackup) is { } bak)
                            backupPaths.Add(bak);
                        await File.WriteAllTextAsync(targetJobPath, body.JobJson, Encoding.UTF8).ConfigureAwait(false);
                        savedPaths.Add(targetJobPath);
                    }

                    if (normalizedScripts.Count > 0)
                    {
                        var jobDir = Path.GetDirectoryName(targetJobPath ?? currentJob!)!;
                        foreach (var (rel, content) in normalizedScripts)
                        {
                            var fullScript = Path.GetFullPath(Path.Combine(jobDir, rel));
                            StudioPathGuard.EnsureParentDir(fullScript);
                            if (StudioPathGuard.CreateBackupIfExists(fullScript, doBackup) is { } bak)
                                backupPaths.Add(bak);
                            await File.WriteAllTextAsync(fullScript, content, Encoding.UTF8).ConfigureAwait(false);
                            savedPaths.Add(fullScript);
                        }
                    }

                    lock (_stateLock)
                    {
                        if (targetEncPath is not null)
                            _currentEncounterPath = targetEncPath;

                        if (targetJobPath is not null)
                            _currentJobPath = targetJobPath;
                    }
                }
                else
                {
                    deployTempDir = StudioPathGuard.CreateIsolatedTempDir();

                    // 显式部署/发布：通过宿主 ContentPackWorkspacePublisher 写合法 local 草稿或带 Pack v2 pack.json 的受管包。
                    if (!string.IsNullOrWhiteSpace(body.DraftId))
                    {
                        var draftFiles = BuildPackV2TimelineFilesForPublish(body.EncounterJson, effectiveJobJson, normalizedScripts);
                        var basePackId = string.IsNullOrWhiteSpace(body.BasePackId) ? StudioPackLayout.OfficialPackId : body.BasePackId.Trim();
                        var officialPackDir = ResolveOfficialPackDirectory();
                        var allowDevOfficial = !string.IsNullOrWhiteSpace(officialPackDir)
                            && string.Equals(
                                Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(officialPackDir) ?? string.Empty),
                                Path.TrimEndingDirectorySeparator(_discovery.PacksDir),
                                StringComparison.OrdinalIgnoreCase);

                        using var lifecycle = new ContentPackLifecycleService(
                            _discovery.PacksDir,
                            officialPackDir,
                            allowDevLayoutOfficialInsidePacksRoot: allowDevOfficial);
                        var draftResult = ContentPackWorkspacePublisher.PublishWorkspaceToDraft(lifecycle, basePackId, body.DraftId.Trim(), draftFiles);
                        if (!draftResult.Succeeded)
                            throw new InvalidDataException(draftResult.Error ?? "Failed to publish draft.");
                        if (draftResult.DraftDirectory is not null)
                            savedPaths.Add(Path.Combine(draftResult.DraftDirectory, "draft.json"));
                    }
                    else
                    {
                        if (string.IsNullOrWhiteSpace(body.PackId))
                            throw new ArgumentException("Explicit non-reserved packId or draftId is required for deploy (cannot default to 'local').");

                        var packId = body.PackId.Trim();
                        if (!StudioPackLayout.TryValidateUserPackId(packId, out var packIdError))
                            throw new ArgumentException(packIdError);

                        var packFiles = BuildPackV2TimelineFilesForPublish(body.EncounterJson, effectiveJobJson, normalizedScripts);
                        foreach (var (_, relPath, content) in packFiles)
                        {
                            var fullFile = Path.Combine(deployTempDir, relPath.Replace('/', Path.DirectorySeparatorChar));
                            StudioPathGuard.EnsureParentDir(fullFile);
                            await File.WriteAllTextAsync(fullFile, content, Encoding.UTF8).ConfigureAwait(false);
                        }

                        var exportAsZip = body.ExportAsZip ?? false;
                        var version = string.IsNullOrWhiteSpace(body.Version) ? "1.0.0" : body.Version.Trim();
                        var outputPath = !string.IsNullOrWhiteSpace(body.OutputPath)
                            ? Path.GetFullPath(body.OutputPath.Trim())
                            : exportAsZip
                                ? Path.Combine(_discovery.WorkspaceDir, "exports", $"{packId}-{version}.zip")
                                : Path.Combine(_discovery.PacksDir, packId);

                        var exportResult = ContentPackWorkspacePublisher.ExportWorkspaceToPackBundle(
                            deployTempDir,
                            packId,
                            version,
                            packId,
                            displayName: null,
                            outputPath,
                            exportAsZip);
                        if (!exportResult.Succeeded)
                            throw new InvalidDataException(exportResult.Error ?? "Failed to export pack bundle.");
                        if (exportResult.OutputPath is not null)
                            savedPaths.Add(exportResult.OutputPath);
                    }
                }

                // 保存/部署落盘后立即自动重载并确定性解析最新脚本与投影，省去用户再手动点重载/重新解析。
                if (effectiveJobJson is not null)
                {
                    var resolvedEncPath = targetEncPath ?? currentEnc;
                    var resolvedJobPath = targetJobPath ?? currentJob;
                    var effectiveEncText = body.EncounterJson;
                    if (effectiveEncText is null && resolvedEncPath is not null && File.Exists(resolvedEncPath))
                        effectiveEncText = await File.ReadAllTextAsync(resolvedEncPath, _cts.Token).ConfigureAwait(false);

                    IReadOnlyList<(string RelativePath, string Content)>? parseOverrides = scriptOverrides;
                    if (mode == "inplace" && resolvedJobPath is not null && File.Exists(resolvedJobPath))
                    {
                        reloadedJobJson = await File.ReadAllTextAsync(resolvedJobPath, _cts.Token).ConfigureAwait(false);
                        var (_, _, diskScriptPaths) = StudioWorkspaceDiscovery.TryInspectJob(reloadedJobJson);
                        if (diskScriptPaths.Count > 0)
                        {
                            var jobDir = Path.GetDirectoryName(resolvedJobPath)!;
                            var loadedList = new List<LoadedScriptState>(diskScriptPaths.Count);
                            var diskOverrides = new List<(string RelativePath, string Content)>(diskScriptPaths.Count);
                            foreach (var rawScript in diskScriptPaths)
                            {
                                if (TimelineDocumentValidator.TryValidateRelativeScriptPath(rawScript, out var cleanRel, out _)
                                    && _pathGuard.TryResolveSafePath(cleanRel, StudioPathGuard.AllowedScriptExtensions, requireInAllowedRoots: true, jobDir, out var safeScriptPath, out _))
                                {
                                    var content = File.Exists(safeScriptPath)
                                        ? await File.ReadAllTextAsync(safeScriptPath, _cts.Token).ConfigureAwait(false)
                                        : string.Empty;
                                    loadedList.Add(new LoadedScriptState(safeScriptPath, cleanRel, content));
                                    diskOverrides.Add((cleanRel, content));
                                }
                            }
                            reloadedScripts = loadedList;
                            parseOverrides = diskOverrides;
                        }
                    }

                    var jobTextToParse = reloadedJobJson ?? effectiveJobJson;
                    var parseRes = await Task.Run(
                        () => _discovery.ParseJobDraft(effectiveEncText, resolvedEncPath, jobTextToParse, resolvedJobPath, parseOverrides),
                        _cts.Token).ConfigureAwait(false);
                    savedProjection = parseRes.Projection;
                    savedParseDiagnostics = parseRes.Diagnostics;
                }
            }
            finally
            {
                _validatorGate.Release();
            }

            var okPayload = new SaveSuccessResponse(
                true,
                savedPaths,
                backupPaths,
                l1Report,
                savedProjection,
                savedParseDiagnostics,
                reloadedScripts,
                reloadedJobJson);
            await WriteRawJsonAsync(response, HttpStatusCode.OK, JsonSerializer.Serialize(okPayload, ReportJsonOptions))
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or FileNotFoundException or DirectoryNotFoundException or InvalidDataException or IOException or JsonException)
        {
            await WriteJsonAsync(response, HttpStatusCode.BadRequest, new ApiErrorResponse(false, ex.Message, "STUDIO-SAVE-VALIDATION-FAILED", SingleArg("detail", ex.Message)))
                .ConfigureAwait(false);
        }
        finally
        {
            if (deployTempDir is not null)
                StudioPathGuard.DeleteDirectoryQuietly(deployTempDir);
        }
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

        throw new InvalidOperationException($"Failed to start Studio HttpListener on 127.0.0.1: {lastError?.Message}", lastError);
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

    private static List<string> AnalyzeDraftScriptsSecurity(List<(string RelativePath, string Content)> scripts)
    {
        var errors = new List<string>();
        var sources = scripts
            .Select(static s => new TimelineScriptSource(s.RelativePath, s.RelativePath, s.Content))
            .ToList();
        var tempCacheDir = Path.Combine(Path.GetTempPath(), "ae-studio-sec-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = TimelineScriptCompiler.CompileOrLoadFromCache(sources, tempCacheDir, bypassCache: true);
            foreach (var diag in result.Diagnostics)
            {
                if (diag.Severity == TimelineScriptDiagnosticSeverity.Error)
                    errors.Add(diag.ToString());
            }

            result.Compiled?.Dispose();
        }
        finally
        {
            StudioPathGuard.DeleteDirectoryQuietly(tempCacheDir);
        }

        return errors;
    }

    private static bool JobJsonDeclaresScripts(string? jobJson)
    {
        if (string.IsNullOrWhiteSpace(jobJson))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(jobJson);
            return doc.RootElement.TryGetProperty("scripts", out var scriptsEl)
                && scriptsEl.ValueKind == JsonValueKind.Array
                && scriptsEl.GetArrayLength() > 0;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static void StageExistingReferencedScripts(string jobJson, string? existingJobPath, string tempDir)
    {
        if (string.IsNullOrWhiteSpace(existingJobPath))
            return;

        var jobDir = Path.GetDirectoryName(Path.GetFullPath(existingJobPath));
        if (string.IsNullOrEmpty(jobDir) || !Directory.Exists(jobDir))
            return;

        var jobDirWithSep = StudioPathGuard.EnsureTrailingSeparator(jobDir);
        var tempWithSep = StudioPathGuard.EnsureTrailingSeparator(tempDir);
        try
        {
            using var doc = JsonDocument.Parse(jobJson);
            if (!doc.RootElement.TryGetProperty("scripts", out var scriptsEl) || scriptsEl.ValueKind != JsonValueKind.Array)
                return;

            foreach (var item in scriptsEl.EnumerateArray())
            {
                var raw = item.ValueKind switch
                {
                    JsonValueKind.String => item.GetString(),
                    JsonValueKind.Object when item.TryGetProperty("path", out var pathEl)
                        && pathEl.ValueKind == JsonValueKind.String => pathEl.GetString(),
                    _ => null,
                };
                if (string.IsNullOrWhiteSpace(raw)
                    || !TimelineDocumentValidator.TryValidateRelativeScriptPath(raw, out var clean, out _))
                {
                    continue;
                }

                var src = Path.GetFullPath(Path.Combine(jobDir, clean));
                var dst = Path.GetFullPath(Path.Combine(tempDir, clean));
                if (!src.StartsWith(jobDirWithSep, StringComparison.OrdinalIgnoreCase)
                    || !dst.StartsWith(tempWithSep, StringComparison.OrdinalIgnoreCase)
                    || !File.Exists(src)
                    || File.Exists(dst))
                {
                    continue;
                }

                StudioPathGuard.EnsureParentDir(dst);
                File.Copy(src, dst, overwrite: false);
            }
        }
        catch (JsonException)
        {
        }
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

    private static IReadOnlyDictionary<string, string> SingleArg(string key, string value)
        => new Dictionary<string, string>(StringComparer.Ordinal) { [key] = value };

    private static async Task<(T? Value, HttpStatusCode Status, string? Error, string? ErrorCode, IReadOnlyDictionary<string, string>? ErrorArgs)> ReadJsonBodyAsync<T>(
        HttpListenerRequest request,
        CancellationToken serverToken)
    {
        if (!HasJsonContentType(request))
            return (default, HttpStatusCode.UnsupportedMediaType, "Content-Type must be application/json.", "STUDIO-UNSUPPORTED-MEDIA-TYPE", null);

        if (request.ContentLength64 > MaxRequestBodyBytes)
            return (default, HttpStatusCode.RequestEntityTooLarge, $"Request body exceeds {MaxRequestBodyBytes} bytes.", "STUDIO-BODY-TOO-LARGE", SingleArg("maxBytes", MaxRequestBodyBytes.ToString(CultureInfo.InvariantCulture)));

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
                    return (default, HttpStatusCode.RequestEntityTooLarge, $"Request body exceeds {MaxRequestBodyBytes} bytes.", "STUDIO-BODY-TOO-LARGE", SingleArg("maxBytes", MaxRequestBodyBytes.ToString(CultureInfo.InvariantCulture)));
                ms.Write(buffer, 0, read);
            }

            if (total == 0)
                return (default, HttpStatusCode.BadRequest, "Empty JSON request body.", "STUDIO-EMPTY-BODY", null);

            var encoding = request.ContentEncoding ?? Encoding.UTF8;
            var text = encoding.GetString(ms.GetBuffer(), 0, total);
            if (string.IsNullOrWhiteSpace(text))
                return (default, HttpStatusCode.BadRequest, "Empty JSON request body.", "STUDIO-EMPTY-BODY", null);

            var parsed = JsonSerializer.Deserialize<T>(text, ApiJsonOptions);
            return parsed is null
                ? (default, HttpStatusCode.BadRequest, "Invalid JSON request body.", "STUDIO-INVALID-JSON", null)
                : (parsed, HttpStatusCode.OK, null, null, null);
        }
        catch (JsonException)
        {
            return (default, HttpStatusCode.BadRequest, "Invalid JSON request body.", "STUDIO-INVALID-JSON", null);
        }
    }

    private static async Task WriteJsonAsync<T>(HttpListenerResponse response, HttpStatusCode status, T payload)
    {
        var json = JsonSerializer.Serialize(payload, ApiJsonOptions);
        await WriteRawJsonAsync(response, status, json).ConfigureAwait(false);
    }

    private async Task HandlePublishDraftAsync(HttpListenerRequest request, HttpListenerResponse response)
    {
        var (body, status, err, errCode, errArgs) = await ReadJsonBodyAsync<TimelinePublishDraftRequest>(request, _cts.Token).ConfigureAwait(false);
        if (body is null)
        {
            await WriteJsonAsync(response, status, new ApiErrorResponse(false, err ?? "Invalid JSON request body.", errCode ?? "STUDIO-INVALID-JSON", errArgs))
                .ConfigureAwait(false);
            return;
        }

        var normalizedScripts = new List<(string RelativePath, string Content)>();
        if (body.Scripts is { Count: > 0 })
        {
            foreach (var s in body.Scripts)
            {
                if (!string.IsNullOrWhiteSpace(s.RelativePath))
                    normalizedScripts.Add((s.RelativePath.Replace('\\', '/'), s.Content ?? string.Empty));
            }
        }

        var draftFiles = BuildPackV2TimelineFilesForPublish(body.EncounterJson, body.JobJson, normalizedScripts);
        var basePackId = string.IsNullOrWhiteSpace(body.BasePackId) ? StudioPackLayout.OfficialPackId : body.BasePackId.Trim();
        var officialPackDir = ResolveOfficialPackDirectory();
        var allowDevOfficial = !string.IsNullOrWhiteSpace(officialPackDir)
            && string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(officialPackDir) ?? string.Empty),
                Path.TrimEndingDirectorySeparator(_discovery.PacksDir),
                StringComparison.OrdinalIgnoreCase);

        using var lifecycle = new ContentPackLifecycleService(
            _discovery.PacksDir,
            officialPackDir,
            allowDevLayoutOfficialInsidePacksRoot: allowDevOfficial);
        var result = ContentPackWorkspacePublisher.PublishWorkspaceToDraft(lifecycle, basePackId, body.DraftId?.Trim() ?? string.Empty, draftFiles);

        var respStatus = result.Succeeded ? HttpStatusCode.OK : HttpStatusCode.BadRequest;
        await WriteJsonAsync(response, respStatus, new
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

    private async Task HandleExportPackAsync(HttpListenerRequest request, HttpListenerResponse response)
    {
        var (body, status, err, errCode, errArgs) = await ReadJsonBodyAsync<TimelineExportPackRequest>(request, _cts.Token).ConfigureAwait(false);
        if (body is null)
        {
            await WriteJsonAsync(response, status, new ApiErrorResponse(false, err ?? "Invalid JSON request body.", errCode ?? "STUDIO-INVALID-JSON", errArgs))
                .ConfigureAwait(false);
            return;
        }

        var packId = body.PackId?.Trim() ?? string.Empty;
        var version = string.IsNullOrWhiteSpace(body.Version) ? "1.0.0" : body.Version.Trim();
        var sourceId = string.IsNullOrWhiteSpace(body.SourceId) ? packId : body.SourceId.Trim();
        var exportAsZip = body.ExportAsZip ?? false;
        var outputPath = !string.IsNullOrWhiteSpace(body.OutputPath)
            ? Path.GetFullPath(body.OutputPath.Trim())
            : Path.Combine(_discovery.WorkspaceDir, "exports", exportAsZip ? $"{packId}-{version}.zip" : packId);

        var result = ContentPackWorkspacePublisher.ExportWorkspaceToPackBundle(
            _discovery.WorkspaceDir,
            packId,
            version,
            sourceId,
            body.DisplayName,
            outputPath,
            exportAsZip);

        var respStatus = result.Succeeded ? HttpStatusCode.OK : HttpStatusCode.BadRequest;
        await WriteJsonAsync(response, respStatus, new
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

    private string? ResolveOfficialPackDirectory()
    {
        if (!string.IsNullOrWhiteSpace(_discovery.BundledPacksDir))
        {
            var bundledOfficial = Path.Combine(_discovery.BundledPacksDir, StudioPackLayout.OfficialPackId);
            if (File.Exists(Path.Combine(bundledOfficial, StudioPackLayout.PackManifestFileName)))
                return bundledOfficial;
        }

        var userOfficial = Path.Combine(_discovery.PacksDir, StudioPackLayout.OfficialPackId);
        return File.Exists(Path.Combine(userOfficial, StudioPackLayout.PackManifestFileName))
            ? userOfficial
            : null;
    }

    private static List<(string RootAlias, string RelativePath, string Content)> BuildPackV2TimelineFilesForPublish(
        string? encounterJson,
        string? jobJson,
        IReadOnlyList<(string RelativePath, string Content)> scripts)
    {
        var files = new List<(string RootAlias, string RelativePath, string Content)>();
        if (encounterJson is not null)
        {
            var encMeta = ReadTimelineIdentityForPublish(encounterJson, isJob: false);
            files.Add(("bundle", $"duties/{encMeta.DutyKey}/timeline/encounter.json", encounterJson));
        }

        if (jobJson is not null)
        {
            var jobMeta = ReadTimelineIdentityForPublish(jobJson, isJob: true);
            var jobDirRel = $"duties/{jobMeta.DutyKey}/timeline/jobs/{jobMeta.AcrId}";
            files.Add(("bundle", $"{jobDirRel}/{jobMeta.DutyKey}.job.json", jobJson));
            foreach (var (rel, content) in scripts)
                files.Add(("bundle", $"{jobDirRel}/{rel.Replace('\\', '/')}", content));
        }

        return files;
    }

    private static (string DutyKey, string AcrId) ReadTimelineIdentityForPublish(string json, bool isJob)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var acrId = isJob && root.TryGetProperty("acrId", out var acrEl) && acrEl.ValueKind == JsonValueKind.String
            ? acrEl.GetString()?.Trim() ?? "unknown"
            : "unknown";
        var rawDutyKey = isJob
            ? (root.TryGetProperty("encounterId", out var jeEl) && jeEl.ValueKind == JsonValueKind.String ? jeEl.GetString()?.Trim() : null)
            : (root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String ? idEl.GetString()?.Trim() : null);

        var dutyKey = string.IsNullOrWhiteSpace(rawDutyKey) ? "timeline" : rawDutyKey.ToLowerInvariant();
        return (dutyKey, acrId);
    }

    private static async Task WriteRawJsonAsync(HttpListenerResponse response, HttpStatusCode status, string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        response.StatusCode = (int)status;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
    }
}
