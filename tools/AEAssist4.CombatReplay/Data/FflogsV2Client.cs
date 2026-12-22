using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.CombatReplay.Data;

/// <summary>FFLogs 站点区域。</summary>
public enum FflogsRealm : byte
{
    /// <summary>国际服（www.fflogs.com）。</summary>
    Global = 0,

    /// <summary>国服（cn.fflogs.com）。</summary>
    Cn = 1,
}

/// <summary>报告战斗引用（<c>code:fightId</c>）。</summary>
public sealed record FflogsFightRef(string ReportCode, int FightId, FflogsRealm Realm = FflogsRealm.Cn);

/// <summary>FFLogs 凭据对（绝不写入日志或标准输出）。</summary>
public sealed record FflogsCredentials(string ClientId, string ClientSecret);

/// <summary>
/// 全仓统一的 FFLogs v2 OAuth GraphQL 采集客户端：
/// 抓取 <c>phaseTransitions</c>、完整 <c>actors</c>、敌方事件流及带 <c>includeResources: true</c> 的友方事件流
/// （坐标/血量/施法/团辅/点名/死亡），按 2 分钟窗口分页并去重，缓存为标准 <see cref="FflogsCachedFightBundle"/>。
/// </summary>
[SuppressMessage(
    "AEAssist4",
    "AEAS0010",
    Justification = "Offline standalone FFLogs v2 CLI collector runs async HTTP requests outside Dalamud framework thread.")]
public sealed class FflogsV2Client : IDisposable
{
    private const string TokenUrl = "https://www.fflogs.com/oauth/token";
    private const long ChunkWindowMs = 120_000L;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly HashSet<string> RetainedEnemyTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "begincast",
        "cast",
        "applybuff",
        "removebuff",
        "applydebuff",
        "removedebuff",
        "targetabilityupdate",
        "death",
        "tether",
    };

    private static readonly HashSet<string> RetainedFriendlyTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "cast",
        "damage",
        "calculateddamage",
        "applybuff",
        "removebuff",
        "applydebuff",
        "removedebuff",
        "death",
        "combatantinfo",
    };

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private string? _cachedToken;
    private DateTimeOffset _tokenExpiresAt;

    /// <summary>构造默认 HttpClient 实例。</summary>
    public FflogsV2Client()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        _ownsHttp = true;
    }

    /// <summary>构造注入自定义 <see cref="HttpMessageHandler"/> 的离线测试实例。</summary>
    public FflogsV2Client(HttpMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _http = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(60) };
        _ownsHttp = true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_ownsHttp)
            _http.Dispose();
    }

    /// <summary>
    /// 解析凭据，优先级：<c>环境变量 FFLOGS_CLIENT_ID/SECRET &gt; explicitCredentialsPath (或 config/local/fflogs.json) &gt; %LocalAppData%\AEAssist4\timeline-cli.json</c>。
    /// </summary>
    public static FflogsCredentials ResolveCredentials(string? explicitCredentialsPath = null)
    {
        var envId = Environment.GetEnvironmentVariable("FFLOGS_CLIENT_ID");
        var envSecret = Environment.GetEnvironmentVariable("FFLOGS_CLIENT_SECRET");
        if (!string.IsNullOrWhiteSpace(envId) && !string.IsNullOrWhiteSpace(envSecret))
            return new FflogsCredentials(envId.Trim(), envSecret.Trim());

        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(explicitCredentialsPath))
            candidates.Add(explicitCredentialsPath);

        var repoCreds = TryFindRepoRelativeFile(Path.Combine("config", "local", "fflogs.json"));
        if (!string.IsNullOrWhiteSpace(repoCreds))
            candidates.Add(repoCreds);

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(appData))
            candidates.Add(Path.Combine(appData, "AEAssist4", "timeline-cli.json"));

        foreach (var path in candidates)
        {
            if (!File.Exists(path))
                continue;

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var root = doc.RootElement;
                var id = TryGetString(root, "clientId") ?? TryGetString(root, "fflogsClientId");
                var secret = TryGetString(root, "clientSecret") ?? TryGetString(root, "fflogsClientSecret");
                if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(secret))
                    return new FflogsCredentials(id.Trim(), secret.Trim());
            }
            catch
            {
                // 跳过格式损坏的候选文件，继续探测下一顺位。
            }
        }

        throw new InvalidOperationException("FFLogs v2 credentials not found. Set FFLOGS_CLIENT_ID/FFLOGS_CLIENT_SECRET or provide config/local/fflogs.json.");
    }

    /// <summary>解析 <c>code:fightId</c> 或完整 FFLogs 报告 URL。</summary>
    public static FflogsFightRef ParseFightRef(string raw, FflogsRealm defaultRealm = FflogsRealm.Cn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(raw);
        var trimmed = raw.Trim();

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https")
        {
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var idx = Array.FindIndex(segments, static s => string.Equals(s, "reports", StringComparison.OrdinalIgnoreCase));
            if (idx < 0 || idx + 1 >= segments.Length)
                throw new FormatException($"Invalid FFLogs report URL '{raw}': missing /reports/<code>.");

            var code = Uri.UnescapeDataString(segments[idx + 1]);
            if (!TryExtractFightId(uri.Query, out var fightId) && !TryExtractFightId(uri.Fragment, out fightId))
                throw new FormatException($"Invalid FFLogs report URL '{raw}': missing numeric fight=<id>.");

            var realm = uri.Host.StartsWith("cn.", StringComparison.OrdinalIgnoreCase)
                ? FflogsRealm.Cn
                : FflogsRealm.Global;
            return new FflogsFightRef(code, fightId, realm);
        }

        var colon = trimmed.IndexOf(':');
        if (colon <= 0 || colon == trimmed.Length - 1)
            throw new FormatException($"Invalid report ref '{raw}'; expected code:fightId or FFLogs URL.");

        var reportCode = trimmed[..colon].Trim();
        if (!int.TryParse(trimmed[(colon + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var fId) || fId <= 0)
            throw new FormatException($"Invalid fightId in '{raw}'.");

        return new FflogsFightRef(reportCode, fId, defaultRealm);
    }

    /// <summary>查询指定 Encounter 的排行榜前 N 场击杀战斗引用。</summary>
    public async Task<IReadOnlyList<FflogsFightRef>> QueryTopKillFightsAsync(
        int encounterId,
        FflogsRealm realm,
        FflogsCredentials credentials,
        int limit = 5,
        CancellationToken cancellationToken = default)
    {
        var token = await GetAccessTokenAsync(credentials, cancellationToken).ConfigureAwait(false);
        var endpoint = GetGraphQlEndpoint(realm);
        var query = """
            query($enc: Int!) {
              worldData {
                encounter(id: $enc) {
                  characterRankings(metric: dps, leaderboard: LogsOnly, page: 1)
                }
              }
            }
            """;

        using var doc = await PostGraphQlAsync(endpoint, token, query, new { enc = encounterId }, cancellationToken).ConfigureAwait(false);
        var refs = new List<FflogsFightRef>(limit);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (doc.RootElement.TryGetProperty("data", out var data)
            && data.TryGetProperty("worldData", out var wd)
            && wd.TryGetProperty("encounter", out var enc)
            && enc.ValueKind == JsonValueKind.Object
            && enc.TryGetProperty("characterRankings", out var rankings)
            && rankings.ValueKind == JsonValueKind.Object
            && rankings.TryGetProperty("rankings", out var arr)
            && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                if (!item.TryGetProperty("report", out var rep) || rep.ValueKind != JsonValueKind.Object)
                    continue;
                var code = TryGetString(rep, "code");
                if (string.IsNullOrWhiteSpace(code) || !rep.TryGetProperty("fightID", out var fidEl) || !fidEl.TryGetInt32(out var fid) || fid <= 0)
                    continue;
                var key = $"{code}_{fid}";
                if (!seen.Add(key))
                    continue;
                refs.Add(new FflogsFightRef(code, fid, realm));
                if (refs.Count >= limit)
                    break;
            }
        }

        return refs;
    }

    /// <summary>拉取单场战斗完整数据包（含敌友事件、坐标资源、Actor 表），自动读写本地缓存。</summary>
    public async Task<FflogsCachedFightBundle> FetchFightBundleAsync(
        FflogsFightRef fightRef,
        FflogsCredentials credentials,
        string? cacheDir = null,
        bool forceRefresh = false,
        int maxRequestsPerFight = 120,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fightRef);

        var cachePath = string.IsNullOrWhiteSpace(cacheDir)
            ? null
            : Path.Combine(cacheDir, $"{fightRef.Realm.ToString().ToLowerInvariant()}_{fightRef.ReportCode}_{fightRef.FightId}.fflogs.json");

        if (!forceRefresh && cachePath is not null && File.Exists(cachePath))
        {
            var cached = JsonSerializer.Deserialize<FflogsCachedFightBundle>(
                await File.ReadAllTextAsync(cachePath, cancellationToken).ConfigureAwait(false),
                JsonOptions);
            if (cached is not null)
                return cached;
        }

        var token = await GetAccessTokenAsync(credentials, cancellationToken).ConfigureAwait(false);
        var endpoint = GetGraphQlEndpoint(fightRef.Realm);

        // 1. 拉取战斗元数据与报告级 Actors 表。
        var metaQuery = """
            query($code: String!, $fightIDs: [Int!]) {
              reportData {
                report(code: $code) {
                  masterData(translate: false) {
                    actors {
                      id
                      gameID
                      name
                      type
                      subType
                    }
                  }
                  fights(fightIDs: $fightIDs) {
                    id
                    encounterID
                    name
                    startTime
                    endTime
                    kill
                    phaseTransitions {
                      id
                      startTime
                    }
                  }
                }
              }
            }
            """;

        using var metaDoc = await PostGraphQlAsync(endpoint, token, metaQuery, new
        {
            code = fightRef.ReportCode,
            fightIDs = new[] { fightRef.FightId },
        }, cancellationToken).ConfigureAwait(false);

        var reportEl = metaDoc.RootElement.GetProperty("data").GetProperty("reportData").GetProperty("report");
        if (reportEl.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException($"FFLogs report '{fightRef.ReportCode}' not found.");

        var fightsEl = reportEl.GetProperty("fights");
        if (fightsEl.ValueKind != JsonValueKind.Array || fightsEl.GetArrayLength() == 0)
            throw new InvalidOperationException($"Fight {fightRef.FightId} not found in report '{fightRef.ReportCode}'.");

        var fightEl = fightsEl[0];
        var encounterId = fightEl.TryGetProperty("encounterID", out var encEl) && encEl.TryGetInt32(out var eid) ? eid : 0;
        var startTime = fightEl.GetProperty("startTime").GetInt64();
        var endTime = fightEl.GetProperty("endTime").GetInt64();
        var kill = fightEl.TryGetProperty("kill", out var killEl) && killEl.ValueKind == JsonValueKind.True;

        var actors = new List<FflogsEncounterActor>();
        if (reportEl.TryGetProperty("masterData", out var md)
            && md.ValueKind == JsonValueKind.Object
            && md.TryGetProperty("actors", out var actorsEl)
            && actorsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in actorsEl.EnumerateArray())
            {
                actors.Add(new FflogsEncounterActor(
                    Id: a.TryGetProperty("id", out var idEl) ? idEl.GetInt64() : 0L,
                    GameId: a.TryGetProperty("gameID", out var gidEl) ? gidEl.GetInt64() : 0L,
                    Name: TryGetString(a, "name"),
                    Type: TryGetString(a, "type"),
                    SubType: TryGetString(a, "subType")));
            }
        }

        var phaseTransitions = new List<FflogsPhaseTransition>();
        if (fightEl.TryGetProperty("phaseTransitions", out var ptEl)
            && ptEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var pt in ptEl.EnumerateArray())
            {
                var ptId = pt.TryGetProperty("id", out var ptIdEl) && ptIdEl.TryGetInt32(out var pid) ? pid : 0;
                var ptStart = pt.TryGetProperty("startTime", out var ptStartEl) && ptStartEl.TryGetInt64(out var pstart) ? pstart : 0L;
                if (ptId > 0)
                    phaseTransitions.Add(new FflogsPhaseTransition(ptId, ptStart));
            }
        }

        // 2. 分窗拉取敌方事件 + 友方事件（includeResources: true 含坐标）。
        var reqBudget = maxRequestsPerFight;
        var events = new List<FflogsEncounterEvent>(4096);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        await FetchEventsWindowedAsync(endpoint, token, fightRef, startTime, endTime, "Enemies", RetainedEnemyTypes, events, seen, () => --reqBudget >= 0, cancellationToken).ConfigureAwait(false);
        await FetchEventsWindowedAsync(endpoint, token, fightRef, startTime, endTime, "Friendlies", RetainedFriendlyTypes, events, seen, () => --reqBudget >= 0, cancellationToken).ConfigureAwait(false);

        events.Sort(static (a, b) => a.Timestamp.CompareTo(b.Timestamp));

        var bundle = new FflogsCachedFightBundle
        {
            EncounterId = encounterId,
            ReportCode = fightRef.ReportCode,
            FightId = fightRef.FightId,
            StartTime = startTime,
            EndTime = endTime,
            Kill = kill,
            Actors = actors,
            Events = events,
            PhaseTransitions = phaseTransitions,
        };

        if (cachePath is not null)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(cachePath));
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(cachePath, JsonSerializer.Serialize(bundle, JsonOptions), cancellationToken).ConfigureAwait(false);
        }

        return bundle;
    }

    private async Task FetchEventsWindowedAsync(
        string endpoint,
        string token,
        FflogsFightRef fightRef,
        long startTime,
        long endTime,
        string hostilityType,
        HashSet<string> retainedTypes,
        List<FflogsEncounterEvent> output,
        HashSet<string> seenKeys,
        Func<bool> consumeBudget,
        CancellationToken cancellationToken)
    {
        var query = """
            query($code: String!, $fightIDs: [Int!], $start: Float!, $end: Float!, $hostility: HostilityType!) {
              reportData {
                report(code: $code) {
                  events(fightIDs: $fightIDs, startTime: $start, endTime: $end, limit: 10000, includeResources: true, useAbilityIDs: true, hostilityType: $hostility) {
                    data
                    nextPageTimestamp
                  }
                }
              }
            }
            """;

        for (var winStart = startTime; winStart < endTime; winStart += ChunkWindowMs)
        {
            var winEnd = Math.Min(endTime, winStart + ChunkWindowMs);
            var cursor = winStart;
            while (cursor < winEnd && consumeBudget())
            {
                using var doc = await PostGraphQlAsync(endpoint, token, query, new
                {
                    code = fightRef.ReportCode,
                    fightIDs = new[] { fightRef.FightId },
                    start = (double)cursor,
                    end = (double)winEnd,
                    hostility = hostilityType,
                }, cancellationToken).ConfigureAwait(false);

                var eventsObj = doc.RootElement
                    .GetProperty("data")
                    .GetProperty("reportData")
                    .GetProperty("report")
                    .GetProperty("events");

                if (eventsObj.TryGetProperty("data", out var dataArr) && dataArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in dataArr.EnumerateArray())
                    {
                        var ev = el.Deserialize<FflogsEncounterEvent>(JsonOptions);
                        if (ev is null || !retainedTypes.Contains(ev.Type))
                            continue;

                        var dedupKey = $"{hostilityType[0]}|{ev.Timestamp}|{ev.Type}|{ev.SourceId}|{ev.TargetId}|{ev.ResolvedAbilityId}|{ev.PacketId}";
                        if (!seenKeys.Add(dedupKey))
                            continue;

                        output.Add(ev);
                    }
                }

                if (eventsObj.TryGetProperty("nextPageTimestamp", out var nextEl)
                    && nextEl.ValueKind == JsonValueKind.Number)
                {
                    var nextTs = nextEl.GetInt64();
                    if (nextTs <= cursor)
                        break;
                    cursor = nextTs;
                }
                else
                {
                    break;
                }
            }
        }
    }

    private async Task<string> GetAccessTokenAsync(FflogsCredentials credentials, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(_cachedToken) && DateTimeOffset.UtcNow < _tokenExpiresAt)
            return _cachedToken;

        using var req = new HttpRequestMessage(HttpMethod.Post, TokenUrl);
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.ClientId}:{credentials.ClientSecret}"));
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        req.Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("grant_type", "client_credentials")]);

        using var resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
        var body = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"FFLogs OAuth failed: HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}", inner: null, statusCode: resp.StatusCode);

        using var doc = JsonDocument.Parse(body);
        _cachedToken = doc.RootElement.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("OAuth response missing access_token.");
        var expiresIn = doc.RootElement.TryGetProperty("expires_in", out var expEl) && expEl.TryGetInt32(out var secs) ? secs : 3600;
        _tokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expiresIn - 60));
        return _cachedToken;
    }

    private async Task<JsonDocument> PostGraphQlAsync(
        string endpoint,
        string token,
        string query,
        object variables,
        CancellationToken cancellationToken)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var payload = JsonSerializer.Serialize(new { query, variables });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
        var body = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"FFLogs GraphQL failed: HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}", inner: null, statusCode: resp.StatusCode);

        var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
        {
            var msg = errors[0].TryGetProperty("message", out var m) ? m.GetString() : "GraphQL error";
            doc.Dispose();
            throw new InvalidOperationException($"FFLogs GraphQL error: {msg}");
        }

        return doc;
    }

    private static string GetGraphQlEndpoint(FflogsRealm realm) => realm == FflogsRealm.Cn
        ? "https://cn.fflogs.com/api/v2/client"
        : "https://www.fflogs.com/api/v2/client";

    private static bool TryExtractFightId(string raw, out int fightId)
    {
        fightId = 0;
        if (string.IsNullOrEmpty(raw))
            return false;

        var trimmed = raw.TrimStart('?', '#');
        foreach (var pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            if (eq <= 0)
                continue;
            var key = pair[..eq];
            if (!string.Equals(key, "fight", StringComparison.OrdinalIgnoreCase))
                continue;
            return int.TryParse(pair[(eq + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out fightId) && fightId > 0;
        }

        return false;
    }

    private static string? TryGetString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static string? TryFindRepoRelativeFile(string relativePath)
    {
        string[] starts = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
        foreach (var start in starts)
        {
            var cursor = new DirectoryInfo(start);
            for (var depth = 0; depth < 8 && cursor is not null; depth++, cursor = cursor.Parent)
            {
                var candidate = Path.Combine(cursor.FullName, relativePath);
                if (File.Exists(candidate))
                    return candidate;
            }
        }

        return null;
    }
}
