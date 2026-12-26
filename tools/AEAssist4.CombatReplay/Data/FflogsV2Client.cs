using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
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
    private const int DefaultMaxRateLimitRetries = 5;
    private const int DefaultMaxTransientRetries = 3;
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly TimeSpan DefaultBaseRetryDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan DefaultMaxRetryDelay = TimeSpan.FromSeconds(60);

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
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
    private string? _cachedToken;
    private DateTimeOffset _tokenExpiresAt;

    /// <summary>最近一次 GraphQL 响应携带的速率限制配额快照。</summary>
    public FflogsRateLimitSnapshot? LastRateLimit { get; private set; }

    /// <summary>构造默认 HttpClient 实例。</summary>
    public FflogsV2Client()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        _ownsHttp = true;
        _delayAsync = Task.Delay;
    }

    /// <summary>构造注入自定义 <see cref="HttpMessageHandler"/> 的离线测试实例。</summary>
    public FflogsV2Client(
        HttpMessageHandler handler,
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _http = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(60) };
        _ownsHttp = true;
        _delayAsync = delayAsync ?? Task.Delay;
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
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // 跳过格式损坏或不可读的候选文件（绝不打印任何凭据内容），继续探测下一顺位。
                Console.Error.WriteLine($"[FFLogs] Warning: skipped unreadable credentials file '{path}': {ex.GetType().Name}");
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
            ValidateReportCode(code);
            if (!TryExtractFightId(uri.Query, out var fightId) && !TryExtractFightId(uri.Fragment, out fightId))
                throw new FormatException($"Invalid FFLogs report URL '{raw}': missing numeric fight=<id>.");

            var realm = uri.Host.StartsWith("cn.", StringComparison.OrdinalIgnoreCase)
                ? FflogsRealm.Cn
                : FflogsRealm.Global;
            return new FflogsFightRef(code, fightId, realm);
        }

        var colon = trimmed.LastIndexOf(':');
        if (colon <= 0 || colon == trimmed.Length - 1)
            throw new FormatException($"Invalid report ref '{raw}'; expected code:fightId or FFLogs URL.");

        var reportCode = trimmed[..colon].Trim();
        ValidateReportCode(reportCode);
        if (!int.TryParse(trimmed[(colon + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var fId) || fId <= 0)
            throw new FormatException($"Invalid fightId in '{raw}'.");

        return new FflogsFightRef(reportCode, fId, defaultRealm);
    }

    /// <summary>校验 FFLogs 报告代码仅包含可选匿名 <c>a:</c> 前缀及 ASCII 字母、数字、连字符与下划线（防止路径穿越）。</summary>
    public static void ValidateReportCode(string? reportCode)
    {
        if (string.IsNullOrWhiteSpace(reportCode))
            throw new FormatException($"Invalid FFLogs report code '{reportCode}': expected 1..64 ASCII alphanumeric, '-' or '_' characters.");

        var body = reportCode.AsSpan();
        var maxBodyLen = 64;
        if (body.StartsWith("a:", StringComparison.Ordinal))
        {
            body = body[2..];
            maxBodyLen = 62;
        }

        if (body.Length == 0 || body.Length > maxBodyLen)
            throw new FormatException($"Invalid FFLogs report code '{reportCode}': expected optional 'a:' prefix followed by 1..{maxBodyLen} ASCII alphanumeric, '-' or '_' characters.");

        for (var i = 0; i < body.Length; i++)
        {
            var ch = body[i];
            if (!((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch is '-' or '_'))
                throw new FormatException($"Invalid FFLogs report code '{reportCode}': disallowed character.");
        }
    }

    /// <summary>构造经路径包含校验的本地 FFLogs 缓存文件路径。</summary>
    public static string BuildCachePath(string cacheDir, FflogsFightRef fightRef)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheDir);
        ArgumentNullException.ThrowIfNull(fightRef);
        ValidateReportCode(fightRef.ReportCode);
        if (fightRef.FightId <= 0)
            throw new ArgumentOutOfRangeException(nameof(fightRef), "FightId must be positive.");

        var rootFull = Path.GetFullPath(cacheDir);
        var rootWithSep = rootFull.EndsWith(Path.DirectorySeparatorChar)
            ? rootFull
            : rootFull + Path.DirectorySeparatorChar;
        var safeReportCode = fightRef.ReportCode.Replace(':', '_');
        var fileName = $"{fightRef.Realm.ToString().ToLowerInvariant()}_{safeReportCode}_{fightRef.FightId}.fflogs.json";
        var candidate = Path.GetFullPath(Path.Combine(rootFull, fileName));
        if (!candidate.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Resolved FFLogs cache path escapes cache directory '{cacheDir}'.");

        return candidate;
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

    /// <summary>
    /// 分页查询排行榜击杀记录，按 P05–P95 裁剪后分为 Q1..Q4 四分位时长桶并执行分层抽样（限制同报告最多 <paramref name="maxPerReport"/> 场）。
    /// 返回选中的分层样本清单与每桶候补池（供 0 死亡职能筛选时同桶递补）。
    /// </summary>
    public async Task<(IReadOnlyList<FflogsRankedFightCandidate> Selected, IReadOnlyDictionary<string, IReadOnlyList<FflogsRankedFightCandidate>> BackfillPool)>
        QueryStratifiedKillFightsAsync(
            int encounterId,
            FflogsRealm realm,
            FflogsCredentials credentials,
            int count = 20,
            double trainRatio = 0.70,
            int maxPerReport = 2,
            int maxPages = 10,
            string? requireRoleFilter = null,
            CancellationToken cancellationToken = default)
    {
        if (count < 20)
            throw new ArgumentOutOfRangeException(nameof(count), "Cohort count must be at least 20.");
        if (maxPerReport is < 1 or > 2)
            throw new ArgumentOutOfRangeException(nameof(maxPerReport), "maxPerReport must be 1 or 2.");
        if (trainRatio is <= 0.0 or >= 1.0)
            throw new ArgumentOutOfRangeException(nameof(trainRatio), "trainRatio must be between 0 and 1.");

        var token = await GetAccessTokenAsync(credentials, cancellationToken).ConfigureAwait(false);
        var endpoint = GetGraphQlEndpoint(realm);
        var query = """
            query($enc: Int!, $page: Int!) {
              rateLimitData {
                limitPerHour
                pointsSpentThisHour
                pointsResetIn
              }
              worldData {
                encounter(id: $enc) {
                  characterRankings(metric: dps, leaderboard: LogsOnly, page: $page)
                }
              }
            }
            """;

        var pool = new List<FflogsRankedFightCandidate>(count * 4);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pagesToFetch = Math.Max(1, maxPages);
        var targetPoolSize = Math.Max(count * 3, 120);

        for (var page = 1; page <= pagesToFetch; page++)
        {
            using var doc = await PostGraphQlAsync(endpoint, token, query, new { enc = encounterId, page }, cancellationToken).ConfigureAwait(false);

            var hasMore = false;
            var addedThisPage = 0;

            if (doc.RootElement.TryGetProperty("data", out var data)
                && data.TryGetProperty("worldData", out var wd)
                && wd.TryGetProperty("encounter", out var enc)
                && enc.ValueKind == JsonValueKind.Object
                && enc.TryGetProperty("characterRankings", out var rankings)
                && rankings.ValueKind == JsonValueKind.Object)
            {
                if (rankings.TryGetProperty("hasMorePages", out var moreEl) && moreEl.ValueKind == JsonValueKind.True)
                    hasMore = true;

                if (rankings.TryGetProperty("rankings", out var arr) && arr.ValueKind == JsonValueKind.Array)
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

                        var durMs = item.TryGetProperty("duration", out var durEl) && durEl.TryGetInt64(out var d) ? d : 0L;
                        var jobClass = TryGetString(item, "class");

                        pool.Add(new FflogsRankedFightCandidate
                        {
                            ReportCode = code,
                            FightId = fid,
                            Realm = realm,
                            DurationMs = durMs,
                            JobClass = jobClass,
                        });
                        addedThisPage++;
                    }
                }
            }

            if (!hasMore || addedThisPage == 0 || pool.Count >= targetPoolSize)
                break;
        }

        return StratifyKillCandidates(pool, count, trainRatio, maxPerReport, requireRoleFilter);
    }

    /// <summary>
    /// 纯算法：对候选击杀记录执行 P05–P95 裁剪、Q1..Q4 四分位分桶、同报告上限（<paramref name="maxPerReport"/>）约束与 train/holdout 切分。
    /// </summary>
    public static (IReadOnlyList<FflogsRankedFightCandidate> Selected, IReadOnlyDictionary<string, IReadOnlyList<FflogsRankedFightCandidate>> BackfillPool)
        StratifyKillCandidates(
            IReadOnlyList<FflogsRankedFightCandidate> rawCandidates,
            int count,
            double trainRatio = 0.70,
            int maxPerReport = 2,
            string? requireRoleFilter = null)
    {
        ArgumentNullException.ThrowIfNull(rawCandidates);
        if (count < 1)
            throw new ArgumentOutOfRangeException(nameof(count), "count must be positive.");
        if (maxPerReport is < 1 or > 2)
            throw new ArgumentOutOfRangeException(nameof(maxPerReport), "maxPerReport must be 1 or 2.");

        // 1. 去重并优先过滤可选职业/职能提示（仅在过滤后样本仍充足时硬筛，避免误清空候选池）。
        var dedup = new List<FflogsRankedFightCandidate>(rawCandidates.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in rawCandidates)
        {
            if (string.IsNullOrWhiteSpace(c.ReportCode) || c.FightId <= 0)
                continue;
            if (!seen.Add($"{c.ReportCode}_{c.FightId}"))
                continue;
            dedup.Add(c);
        }

        if (!string.IsNullOrWhiteSpace(requireRoleFilter))
        {
            var matched = dedup.Where(c => string.IsNullOrWhiteSpace(c.JobClass) || MatchesRoleFilter(c.JobClass, requireRoleFilter)).ToList();
            if (matched.Count >= count)
                dedup = matched;
        }

        if (dedup.Count == 0)
            return ([], new Dictionary<string, IReadOnlyList<FflogsRankedFightCandidate>>());

        // 2. 按时长升序排列并裁剪至 P05–P95。
        var sorted = dedup.OrderBy(static c => c.DurationMs).ThenBy(static c => c.ReportCode, StringComparer.Ordinal).ThenBy(static c => c.FightId).ToList();
        List<FflogsRankedFightCandidate> trimmed;
        if (sorted.Count >= 20)
        {
            var p05Idx = (int)Math.Floor(0.05 * (sorted.Count - 1));
            var p95Idx = (int)Math.Ceiling(0.95 * (sorted.Count - 1));
            trimmed = sorted.GetRange(p05Idx, Math.Max(1, p95Idx - p05Idx + 1));
        }
        else
        {
            trimmed = sorted;
        }

        // 3. 划分 Q1..Q4 四分位桶。
        var bucketNames = new[] { "Q1", "Q2", "Q3", "Q4" };
        var buckets = new Dictionary<string, List<FflogsRankedFightCandidate>>(4)
        {
            ["Q1"] = [],
            ["Q2"] = [],
            ["Q3"] = [],
            ["Q4"] = [],
        };

        for (var i = 0; i < trimmed.Count; i++)
        {
            var bIdx = Math.Min(3, (int)((long)i * 4 / trimmed.Count));
            var bName = bucketNames[bIdx];
            buckets[bName].Add(trimmed[i] with { Bucket = bName });
        }

        // 4. 计算每桶目标配额（匹配文档：N=20 -> 5/5/5/5，N=30 -> 7/8/8/7）。
        var quotas = ComputeBucketQuotas(count);
        var targetTrainTotal = (int)Math.Round(count * Math.Clamp(trainRatio, 0.05, 0.95), MidpointRounding.AwayFromZero);
        var targetHoldoutTotal = Math.Max(1, count - targetTrainTotal);
        var holdoutQuotas = ComputeHoldoutQuotas(quotas, targetHoldoutTotal);

        var reportCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var selected = new List<FflogsRankedFightCandidate>(count);
        var backfillPool = new Dictionary<string, IReadOnlyList<FflogsRankedFightCandidate>>(4);

        for (var b = 0; b < 4; b++)
        {
            var bName = bucketNames[b];
            var quota = quotas[b];
            var bHoldout = holdoutQuotas[b];
            var bTrain = Math.Max(0, quota - bHoldout);
            var candidatesInBucket = buckets[bName];
            var poolRemainder = new List<FflogsRankedFightCandidate>();
            var picked = 0;

            foreach (var c in candidatesInBucket)
            {
                if (picked < quota && reportCounts.GetValueOrDefault(c.ReportCode) < maxPerReport)
                {
                    var split = picked < bTrain ? "train" : "holdout";
                    selected.Add(c with { Split = split });
                    reportCounts[c.ReportCode] = reportCounts.GetValueOrDefault(c.ReportCode) + 1;
                    picked++;
                }
                else
                {
                    poolRemainder.Add(c);
                }
            }

            backfillPool[bName] = poolRemainder;
        }

        return (selected, backfillPool);
    }

    /// <summary>原子写入 JSON 文件（先写 <c>*.tmp</c> 再 <c>File.Move(..., overwrite: true)</c>）。</summary>
    public static void WriteJsonAtomic<T>(string path, T value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tmpPath = $"{fullPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            var bytes = Utf8NoBom.GetBytes(JsonSerializer.Serialize(value, JsonOptions));
            using (var fs = new FileStream(tmpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tmpPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmpPath))
            {
                try { File.Delete(tmpPath); }
                catch { }
            }
        }
    }

    /// <summary>异步原子写入 JSON 文件（先写 <c>*.tmp</c> 再 <c>File.Move(..., overwrite: true)</c>，UTF-8 无 BOM 并刷盘）。</summary>
    public static async Task WriteJsonAtomicAsync<T>(string path, T value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tmpPath = $"{fullPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            var bytes = Utf8NoBom.GetBytes(JsonSerializer.Serialize(value, JsonOptions));
            await using (var fs = new FileStream(tmpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 16 * 1024, useAsync: true))
            {
                await fs.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tmpPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmpPath))
            {
                try { File.Delete(tmpPath); }
                catch { }
            }
        }
    }

    /// <summary>判断 FFLogs 职业名是否匹配职能过滤条件（如 magic / melee / ranged / healer / tank）。</summary>
    public static bool MatchesRoleFilter(string? jobName, string roleFilter)
    {
        if (string.IsNullOrWhiteSpace(jobName) || string.IsNullOrWhiteSpace(roleFilter))
            return false;

        var normJob = jobName.Trim().Replace(" ", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        var normFilter = roleFilter.Trim().ToLowerInvariant();

        return normFilter switch
        {
            "magic" or "caster" or "magicdps" => normJob is "blackmage" or "blm" or "summoner" or "smn" or "redmage" or "rdm" or "pictomancer" or "pct" or "bluemage" or "blu",
            "melee" or "meleedps" => normJob is "monk" or "mnk" or "dragoon" or "drg" or "ninja" or "nin" or "samurai" or "sam" or "reaper" or "rpr" or "viper" or "vpr" or "beastmaster" or "bst",
            "ranged" or "physranged" or "rangeddps" => normJob is "bard" or "brd" or "machinist" or "mch" or "dancer" or "dnc",
            "healer" => normJob is "whitemage" or "whm" or "scholar" or "sch" or "astrologian" or "ast" or "sage" or "sge",
            "tank" => normJob is "paladin" or "pld" or "warrior" or "war" or "darkknight" or "drk" or "gunbreaker" or "gnb",
            _ => string.Equals(normJob, normFilter, StringComparison.OrdinalIgnoreCase),
        };
    }

    /// <summary>拉取单场战斗完整数据包（含敌友事件、坐标资源、Actor 表），自动读写本地缓存并校验 <c>CacheSchemaVersion &gt;= 2</c>。</summary>
    public async Task<FflogsCachedFightBundle> FetchFightBundleAsync(
        FflogsFightRef fightRef,
        FflogsCredentials credentials,
        string? cacheDir = null,
        bool forceRefresh = false,
        int maxRequestsPerFight = 120,
        CancellationToken cancellationToken = default,
        long? windowStartMs = null,
        long? windowEndMs = null,
        string? explicitOutFile = null)
    {
        ArgumentNullException.ThrowIfNull(fightRef);
        ValidateReportCode(fightRef.ReportCode);

        var cachePath = !string.IsNullOrWhiteSpace(explicitOutFile)
            ? Path.GetFullPath(explicitOutFile)
            : string.IsNullOrWhiteSpace(cacheDir)
                ? null
                : BuildCachePath(cacheDir, fightRef);

        if (!forceRefresh && cachePath is not null && File.Exists(cachePath))
        {
            try
            {
                var cached = JsonSerializer.Deserialize<FflogsCachedFightBundle>(
                    await File.ReadAllTextAsync(cachePath, cancellationToken).ConfigureAwait(false),
                    JsonOptions);
                if (cached is not null && cached.CacheSchemaVersion >= FflogsCachedFightBundle.CurrentCacheSchemaVersion)
                    return cached;
            }
            catch (JsonException)
            {
                // 缓存文件损坏时自动回退重新拉取。
            }
        }

        var token = await GetAccessTokenAsync(credentials, cancellationToken).ConfigureAwait(false);
        var endpoint = GetGraphQlEndpoint(fightRef.Realm);

        // 1. 拉取战斗元数据与报告级 Actors 表。
        var metaQuery = """
            query($code: String!, $fightIDs: [Int!]) {
              rateLimitData {
                limitPerHour
                pointsSpentThisHour
                pointsResetIn
              }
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
                    gameZone {
                      id
                      name
                    }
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

        if (!metaDoc.RootElement.TryGetProperty("data", out var dataEl)
            || dataEl.ValueKind != JsonValueKind.Object
            || !dataEl.TryGetProperty("reportData", out var reportDataEl)
            || reportDataEl.ValueKind != JsonValueKind.Object
            || !reportDataEl.TryGetProperty("report", out var reportEl)
            || reportEl.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException($"FFLogs report '{fightRef.ReportCode}' not found or returned unexpected GraphQL shape.");
        }

        if (!reportEl.TryGetProperty("fights", out var fightsEl)
            || fightsEl.ValueKind != JsonValueKind.Array
            || fightsEl.GetArrayLength() == 0)
        {
            throw new InvalidOperationException($"Fight {fightRef.FightId} not found in report '{fightRef.ReportCode}'.");
        }

        var fightEl = fightsEl[0];
        var encounterId = fightEl.TryGetProperty("encounterID", out var encEl) && encEl.TryGetInt32(out var eid) ? eid : 0;
        var fightName = TryGetString(fightEl, "name");
        var gameZoneId = fightEl.TryGetProperty("gameZone", out var gzEl)
            && gzEl.ValueKind == JsonValueKind.Object
            && gzEl.TryGetProperty("id", out var gzIdEl)
            && gzIdEl.TryGetInt32(out var gzId)
            && gzId > 0
            ? gzId
            : 0;
        if (!fightEl.TryGetProperty("startTime", out var startTimeEl) || !startTimeEl.TryGetInt64(out var startTime)
            || !fightEl.TryGetProperty("endTime", out var endTimeEl) || !endTimeEl.TryGetInt64(out var endTime))
        {
            throw new InvalidOperationException($"Fight {fightRef.FightId} in report '{fightRef.ReportCode}' is missing startTime/endTime.");
        }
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
        var effStart = windowStartMs.HasValue ? Math.Max(startTime, windowStartMs.Value) : startTime;
        var effEnd = windowEndMs.HasValue ? Math.Min(endTime, windowEndMs.Value) : endTime;
        if (effEnd <= effStart)
        {
            throw new ArgumentException(
                $"Invalid fetch time window [{effStart}, {effEnd}] clamped to fight [{startTime}, {endTime}]: end must be greater than start.");
        }

        var reqBudget = maxRequestsPerFight;
        var events = new List<FflogsEncounterEvent>(4096);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        var enemiesTruncated = await FetchEventsWindowedAsync(endpoint, token, fightRef, effStart, effEnd, "Enemies", RetainedEnemyTypes, events, seen, () => --reqBudget >= 0, cancellationToken).ConfigureAwait(false);
        var friendliesTruncated = await FetchEventsWindowedAsync(endpoint, token, fightRef, effStart, effEnd, "Friendlies", RetainedFriendlyTypes, events, seen, () => --reqBudget >= 0, cancellationToken).ConfigureAwait(false);
        if (enemiesTruncated || friendliesTruncated)
        {
            throw new InvalidOperationException(
                $"FFLogs event fetch truncated for {fightRef.ReportCode}:{fightRef.FightId} " +
                $"(enemiesTruncated={enemiesTruncated}, friendliesTruncated={friendliesTruncated}, maxRequestsPerFight={maxRequestsPerFight}); refusing to cache incomplete fight.");
        }

        events.Sort(static (a, b) => a.Timestamp.CompareTo(b.Timestamp));

        var bundle = new FflogsCachedFightBundle
        {
            EncounterId = encounterId,
            EncounterName = string.IsNullOrWhiteSpace(fightName) ? null : fightName,
            ZoneId = gameZoneId > 0 ? gameZoneId : null,
            TerritoryId = gameZoneId > 0 ? (uint)gameZoneId : null,
            ReportCode = fightRef.ReportCode,
            FightId = fightRef.FightId,
            StartTime = effStart,
            EndTime = effEnd,
            Kill = kill,
            Actors = actors,
            Events = events,
            PhaseTransitions = phaseTransitions,
        };

        if (cachePath is not null)
            await WriteJsonAtomicAsync(cachePath, bundle, cancellationToken).ConfigureAwait(false);

        return bundle;
    }

    private async Task<bool> FetchEventsWindowedAsync(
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
              rateLimitData {
                limitPerHour
                pointsSpentThisHour
                pointsResetIn
              }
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

        var truncated = false;
        for (var winStart = startTime; winStart < endTime; winStart += ChunkWindowMs)
        {
            var winEnd = Math.Min(endTime, winStart + ChunkWindowMs);
            var cursor = winStart;
            while (cursor < winEnd)
            {
                if (!consumeBudget())
                {
                    truncated = true;
                    return true;
                }

                using var doc = await PostGraphQlAsync(endpoint, token, query, new
                {
                    code = fightRef.ReportCode,
                    fightIDs = new[] { fightRef.FightId },
                    start = (double)cursor,
                    end = (double)winEnd,
                    hostility = hostilityType,
                }, cancellationToken).ConfigureAwait(false);

                if (!doc.RootElement.TryGetProperty("data", out var dataEl)
                    || dataEl.ValueKind != JsonValueKind.Object
                    || !dataEl.TryGetProperty("reportData", out var reportDataEl)
                    || reportDataEl.ValueKind != JsonValueKind.Object
                    || !reportDataEl.TryGetProperty("report", out var reportEl)
                    || reportEl.ValueKind != JsonValueKind.Object
                    || !reportEl.TryGetProperty("events", out var eventsObj)
                    || eventsObj.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidOperationException(
                        $"FFLogs events query returned unexpected GraphQL shape for {fightRef.ReportCode}:{fightRef.FightId} ({hostilityType}).");
                }

                var pageCount = 0;
                if (eventsObj.TryGetProperty("data", out var dataArr) && dataArr.ValueKind == JsonValueKind.Array)
                {
                    pageCount = dataArr.GetArrayLength();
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
                    && nextEl.ValueKind == JsonValueKind.Number
                    && nextEl.TryGetInt64(out var nextTs))
                {
                    if (nextTs <= cursor)
                    {
                        if (pageCount > 0)
                            truncated = true;
                        break;
                    }
                    cursor = nextTs;
                }
                else
                {
                    break;
                }
            }
        }

        return truncated;
    }

    private async Task<string> GetAccessTokenAsync(FflogsCredentials credentials, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(_cachedToken) && DateTimeOffset.UtcNow < _tokenExpiresAt)
            return _cachedToken;

        using var resp = await SendWithResilienceAsync(() =>
        {
            var req = new HttpRequestMessage(HttpMethod.Post, TokenUrl);
            var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.ClientId}:{credentials.ClientSecret}"));
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
            req.Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("grant_type", "client_credentials")]);
            return req;
        }, "OAuth", cancellationToken).ConfigureAwait(false);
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
        await ApplyDynamicThrottleAsync(cancellationToken).ConfigureAwait(false);

        var payload = JsonSerializer.Serialize(new { query, variables });
        using var resp = await SendWithResilienceAsync(() =>
        {
            var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Content = new StringContent(payload, Encoding.UTF8, "application/json");
            return req;
        }, "GraphQL", cancellationToken).ConfigureAwait(false);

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

        UpdateRateLimit(doc.RootElement);
        return doc;
    }

    private async Task<HttpResponseMessage> SendWithResilienceAsync(
        Func<HttpRequestMessage> requestFactory,
        string operationName,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var req = requestFactory();
            var resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);

            // HTTP 503 维护页立即熔断，禁止长时间重试循环。
            if (resp.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                var retryAfter = ParseRetryAfter(resp);
                resp.Dispose();
                throw new FflogsMaintenanceException(
                    $"FFLogs {operationName} returned HTTP 503 (maintenance). Circuit breaker tripped; checkpoint and exit.",
                    retryAfter);
            }

            // HTTP 429 按 Retry-After 或指数退避重试。
            if (resp.StatusCode == HttpStatusCode.TooManyRequests && attempt < DefaultMaxRateLimitRetries)
            {
                var delay = ComputeBackoffDelay(resp, attempt);
                resp.Dispose();
                await _delayAsync(delay, cancellationToken).ConfigureAwait(false);
                continue;
            }

            // HTTP 500/502/504 临时网关错误有限次指数退避重试。
            if (resp.StatusCode is HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout
                && attempt < DefaultMaxTransientRetries)
            {
                var delay = ComputeBackoffDelay(resp, attempt);
                resp.Dispose();
                await _delayAsync(delay, cancellationToken).ConfigureAwait(false);
                continue;
            }

            return resp;
        }
    }

    private void UpdateRateLimit(JsonElement root)
    {
        if (!root.TryGetProperty("data", out var data)
            || !data.TryGetProperty("rateLimitData", out var rl)
            || rl.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var limit = rl.TryGetProperty("limitPerHour", out var lEl) && lEl.TryGetDouble(out var l) ? l : 0.0;
        var spent = rl.TryGetProperty("pointsSpentThisHour", out var sEl) && sEl.TryGetDouble(out var s) ? s : 0.0;
        var reset = rl.TryGetProperty("pointsResetIn", out var rEl) && rEl.TryGetInt32(out var r) ? r : 0;

        if (limit > 0)
            LastRateLimit = new FflogsRateLimitSnapshot(limit, spent, reset);
    }

    private async Task ApplyDynamicThrottleAsync(CancellationToken cancellationToken)
    {
        var rl = LastRateLimit;
        if (rl is null || rl.LimitPerHour <= 0)
            return;

        var ratio = rl.UsageRatio;
        TimeSpan delay;
        if (ratio >= 0.99)
        {
            delay = TimeSpan.FromSeconds(Math.Clamp(rl.PointsResetInSec > 0 ? rl.PointsResetInSec : 30, 5, 60));
        }
        else if (ratio >= 0.95)
        {
            delay = TimeSpan.FromSeconds(5);
        }
        else if (ratio >= 0.80)
        {
            var pressure = (ratio - 0.80) / 0.15;
            delay = TimeSpan.FromMilliseconds(500 + pressure * 2500);
        }
        else
        {
            return;
        }

        await _delayAsync(delay, cancellationToken).ConfigureAwait(false);
    }

    private static TimeSpan ComputeBackoffDelay(HttpResponseMessage resp, int attempt)
    {
        var retryAfter = ParseRetryAfter(resp);
        if (retryAfter.HasValue && retryAfter.Value > TimeSpan.Zero)
            return retryAfter.Value > DefaultMaxRetryDelay ? DefaultMaxRetryDelay : retryAfter.Value;

        var expSeconds = DefaultBaseRetryDelay.TotalSeconds * Math.Pow(2, attempt);
        return TimeSpan.FromSeconds(Math.Min(DefaultMaxRetryDelay.TotalSeconds, expSeconds));
    }

    private static TimeSpan? ParseRetryAfter(HttpResponseMessage resp)
    {
        var ra = resp.Headers.RetryAfter;
        if (ra is null)
            return null;
        if (ra.Delta.HasValue)
            return ra.Delta.Value;
        if (ra.Date.HasValue)
        {
            var delta = ra.Date.Value - DateTimeOffset.UtcNow;
            return delta > TimeSpan.Zero ? delta : TimeSpan.Zero;
        }

        return null;
    }

    private static int[] ComputeBucketQuotas(int total)
    {
        var q = total / 4;
        var rem = total % 4;
        var quotas = new[] { q, q, q, q };
        // 按 Q2, Q3, Q1, Q4 顺序分配余数（N=30 -> 7, 8, 8, 7）。
        int[] order = [1, 2, 0, 3];
        for (var i = 0; i < rem; i++)
            quotas[order[i]]++;
        return quotas;
    }

    private static int[] ComputeHoldoutQuotas(int[] bucketQuotas, int targetHoldoutTotal)
    {
        var holdout = new int[4];
        var remaining = Math.Min(targetHoldoutTotal, bucketQuotas.Sum());
        // 优先每桶至少留 1 场，再按 Q1, Q4, Q3, Q2 顺序确定性分配剩余 Holdout 配额（N=20 -> 2/1/1/2，N=30 -> 2/2/3/2）。
        int[] order = [0, 3, 2, 1];
        for (var i = 0; i < 4 && remaining > 0; i++)
        {
            var b = order[i];
            if (bucketQuotas[b] > 1)
            {
                holdout[b]++;
                remaining--;
            }
        }

        while (remaining > 0)
        {
            var allocated = false;
            for (var i = 0; i < 4 && remaining > 0; i++)
            {
                var b = order[i];
                var cap = remaining == 1 ? bucketQuotas[b] : Math.Max(0, bucketQuotas[b] - 1);
                if (holdout[b] < cap)
                {
                    holdout[b]++;
                    remaining--;
                    allocated = true;
                }
            }

            if (!allocated)
            {
                for (var i = 0; i < 4 && remaining > 0; i++)
                {
                    var b = order[i];
                    if (holdout[b] < bucketQuotas[b])
                    {
                        holdout[b]++;
                        remaining--;
                        allocated = true;
                    }
                }
            }

            if (!allocated)
                break;
        }

        return holdout;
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
