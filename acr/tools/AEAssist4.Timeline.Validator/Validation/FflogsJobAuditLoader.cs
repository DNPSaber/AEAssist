using System.Globalization;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Simulation;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// 第 1 层跨职业 FFLogs 数据预言机加载器：
/// 从 <c>&lt;fflogsDir&gt;/&lt;job&gt;-enc101/raw-r*.json</c> 解析国服前排玩家的施法序列，
/// 提取前 12 技能起手共识、计算 Levenshtein 编辑距离，并核对职业关键结构不变量。
/// </summary>
public static class FflogsJobAuditLoader
{
    private const int OpenerSequenceLength = 12;

    private static readonly HashSet<uint> IgnoredActionIds = [0u, 3u, 7u, 8u];

    private static readonly HashSet<string> MonkBlitzKeys = new(StringComparer.Ordinal)
    {
        "elixir-field", "elixir-burst", "flint-strike", "rising-phoenix",
        "celestial-revolution", "tornado-kick", "phantom-rush",
    };

    private sealed record CastEvent(long TimestampMs, uint ActionId, string ActionKey);

    private sealed record ParsedLog(int Rank, long DurationMs, List<CastEvent> Casts);

    /// <summary>定位默认或显式指定的 FFLogs 数据目录。</summary>
    public static string? ResolveFflogsDirectory(string? explicitDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
        {
            var full = Path.GetFullPath(explicitDir);
            return Directory.Exists(full) ? full : null;
        }

        var starts = new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
        foreach (var start in starts)
        {
            var cursor = start;
            for (var i = 0; i < 8 && !string.IsNullOrEmpty(cursor); i++)
            {
                var candidate = Path.Combine(cursor, "artifacts", "fflogs", "rotation-diff");
                if (Directory.Exists(candidate))
                    return Path.GetFullPath(candidate);
                cursor = Path.GetDirectoryName(cursor);
            }
        }

        return null;
    }

    /// <summary>加载指定职业的 FFLogs 样本并与 ACR 实测序列对比，无可用目录或样本时返回 null。</summary>
    public static FflogsStructuralAudit? Analyze(
        string? fflogsDir,
        JobId jobId,
        IReadOnlyList<(long AtMs, uint ActionId, string ActionKey)> acrSequence,
        long horizonMs,
        ActionCatalog? acrCatalog = null)
    {
        var resolvedDir = ResolveFflogsDirectory(fflogsDir);
        if (resolvedDir is null)
            return null;

        var jobFolder = Path.Combine(resolvedDir, $"{jobId.ToString().ToLowerInvariant()}-enc101");
        if (!Directory.Exists(jobFolder))
            return null;

        var files = Directory.GetFiles(jobFolder, "raw-r*.json")
            .OrderBy(ParseRankFromFileName)
            .ThenBy(static p => p, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (files.Length == 0)
            return null;

        var keyMap = AcrOracleSolver.BuildActionKeyMap(jobId, acrCatalog);
        var jobDef = JobCatalog.For(jobId);
        var gcdKeys = BuildGcdKeySet(jobDef, keyMap);

        var logs = new List<ParsedLog>(files.Length);
        foreach (var file in files)
        {
            var parsed = ParseRawLog(file, keyMap);
            if (parsed is not null && parsed.Casts.Count > 0)
                logs.Add(parsed);
        }

        if (logs.Count == 0)
            return null;

        var consensusOpener = BuildConsensusOpener(logs);
        var acrOpener = acrSequence
            .Where(static s => !string.IsNullOrWhiteSpace(s.ActionKey))
            .Take(OpenerSequenceLength)
            .Select(static s => s.ActionKey)
            .ToArray();
        var editDistance = ComputeLevenshtein(consensusOpener, acrOpener);

        var acrCasts = acrSequence
            .Select(static s => new CastEvent(s.AtMs, s.ActionId, s.ActionKey))
            .ToList();

        var invariants = EvaluateInvariants(jobId, logs, acrCasts, gcdKeys, horizonMs, editDistance);

        return new FflogsStructuralAudit(
            SampleCount: logs.Count,
            ConsensusOpener: consensusOpener,
            AcrOpener: acrOpener,
            OpenerEditDistance: editDistance,
            Invariants: invariants);
    }

    private static int ParseRankFromFileName(string filePath)
    {
        var name = Path.GetFileNameWithoutExtension(filePath);
        if (!name.StartsWith("raw-r", StringComparison.OrdinalIgnoreCase))
            return int.MaxValue;
        var dash = name.IndexOf('-', 5);
        var numSpan = dash > 5 ? name.AsSpan(5, dash - 5) : name.AsSpan(5);
        return int.TryParse(numSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rank)
            ? rank
            : int.MaxValue;
    }

    private static ParsedLog? ParseRawLog(string filePath, Dictionary<uint, string> keyMap)
    {
        using var stream = File.OpenRead(filePath);
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return null;

        if (!root.TryGetProperty("playerActor", out var actorEl)
            || !actorEl.TryGetProperty("id", out var actorIdEl)
            || !actorIdEl.TryGetInt64(out var playerId))
        {
            return null;
        }

        var rank = root.TryGetProperty("rank", out var rankEl) && rankEl.TryGetInt32(out var r) ? r : int.MaxValue;
        var fightStart = root.TryGetProperty("fightStartTime", out var startEl) && startEl.TryGetInt64(out var st) ? st : 0L;
        var durationMs = root.TryGetProperty("durationMs", out var durEl) && durEl.TryGetInt64(out var dur) ? dur : 0L;

        var potionIds = new HashSet<uint>();
        var foodOrIgnoredIds = new HashSet<uint>(IgnoredActionIds);
        if (root.TryGetProperty("abilities", out var abilitiesEl) && abilitiesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var ab in abilitiesEl.EnumerateArray())
            {
                if (!ab.TryGetProperty("gameID", out var gidEl) || !gidEl.TryGetUInt32(out var gid))
                    continue;
                var abName = ab.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? string.Empty : string.Empty;
                if (IsPotionAbilityName(abName))
                    potionIds.Add(gid);
                else if (gid >= 1_000_000 && !keyMap.ContainsKey(gid))
                    foodOrIgnoredIds.Add(gid);
            }
        }

        if (!root.TryGetProperty("events", out var eventsEl) || eventsEl.ValueKind != JsonValueKind.Array)
            return null;

        var casts = new List<CastEvent>(256);
        foreach (var ev in eventsEl.EnumerateArray())
        {
            if (!ev.TryGetProperty("type", out var typeEl) || !string.Equals(typeEl.GetString(), "cast", StringComparison.Ordinal))
                continue;
            if (!ev.TryGetProperty("sourceID", out var srcEl) || !srcEl.TryGetInt64(out var srcId) || srcId != playerId)
                continue;
            if (!ev.TryGetProperty("abilityGameID", out var abEl) || !abEl.TryGetUInt32(out var abId))
                continue;
            if (foodOrIgnoredIds.Contains(abId))
                continue;

            var ts = ev.TryGetProperty("timestamp", out var tsEl) && tsEl.TryGetInt64(out var t) ? t - fightStart : 0L;
            if (ts < -5_000)
                continue;

            string actionKey;
            if (potionIds.Contains(abId))
                actionKey = "potion";
            else if (keyMap.TryGetValue(abId, out var mapped))
                actionKey = mapped;
            else
                continue;

            casts.Add(new CastEvent(Math.Max(0L, ts), abId, actionKey));
        }

        casts.Sort(static (a, b) => a.TimestampMs.CompareTo(b.TimestampMs));
        return new ParsedLog(rank, durationMs, casts);
    }

    private static bool IsPotionAbilityName(string name) =>
        name.Contains("Gemdraught", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Tincture", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Potion", StringComparison.OrdinalIgnoreCase);

    private static HashSet<string> BuildGcdKeySet(IJobDefinition? jobDef, Dictionary<uint, string> keyMap)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (jobDef is null)
            return set;

        foreach (var spec in jobDef.World.ActionsForLevel(100))
        {
            if (spec.Kind == SimulatedActionKind.Gcd && keyMap.TryGetValue(spec.ActionId, out var key))
                set.Add(key);
        }

        return set;
    }

    private static string[] BuildConsensusOpener(List<ParsedLog> logs)
    {
        var result = new List<string>(OpenerSequenceLength);
        for (var pos = 0; pos < OpenerSequenceLength; pos++)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            string? rank1Pick = null;
            foreach (var log in logs)
            {
                if (pos >= log.Casts.Count)
                    continue;
                var key = log.Casts[pos].ActionKey;
                rank1Pick ??= key;
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }

            if (counts.Count == 0)
                break;

            var bestKey = rank1Pick!;
            var bestCount = -1;
            foreach (var (key, count) in counts)
            {
                if (count > bestCount || (count == bestCount && string.Equals(key, rank1Pick, StringComparison.Ordinal)))
                {
                    bestCount = count;
                    bestKey = key;
                }
            }

            result.Add(bestKey);
        }

        return [.. result];
    }

    private static int ComputeLevenshtein(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        var n = a.Count;
        var m = b.Count;
        var prev = new int[m + 1];
        var curr = new int[m + 1];
        for (var j = 0; j <= m; j++)
            prev[j] = j;

        for (var i = 1; i <= n; i++)
        {
            curr[0] = i;
            for (var j = 1; j <= m; j++)
            {
                var cost = string.Equals(a[i - 1], b[j - 1], StringComparison.Ordinal) ? 0 : 1;
                curr[j] = Math.Min(
                    Math.Min(prev[j] + 1, curr[j - 1] + 1),
                    prev[j - 1] + cost);
            }
            (prev, curr) = (curr, prev);
        }

        return prev[m];
    }

    private static IReadOnlyList<FflogsInvariantResult> EvaluateInvariants(
        JobId jobId,
        List<ParsedLog> logs,
        List<CastEvent> acrCasts,
        HashSet<string> gcdKeys,
        long horizonMs,
        int openerEditDistance)
    {
        var results = new List<FflogsInvariantResult>();

        if (jobId == JobId.Monk)
        {
            var ffMaxPb = logs.Select(static l => MaxPbPerRofWindow(l.Casts)).ToArray();
            var acrMaxPb = MaxPbPerRofWindow(acrCasts);
            var medMaxPb = Median(ffMaxPb);
            results.Add(new FflogsInvariantResult(
                "MaxPbPerRofWindow",
                medMaxPb,
                acrMaxPb,
                "<= 1.0 (never double-PB inside single RoF)",
                acrMaxPb <= 1.0));

            var ffMeanPb = logs.Select(static l => MeanPbPerRofWindow(l.Casts)).ToArray();
            var acrMeanPb = MeanPbPerRofWindow(acrCasts);
            results.Add(new FflogsInvariantResult(
                "MeanPbPerRofWindow",
                Median(ffMeanPb),
                acrMeanPb,
                "<= 1.35 (single PB per RoF cadence)",
                acrMeanPb <= 1.35));

            var ffOpenerPb = logs.Select(l => OpenerPbBeforeGcd3(l.Casts, gcdKeys)).ToArray();
            var acrOpenerPb = OpenerPbBeforeGcd3(acrCasts, gcdKeys);
            results.Add(new FflogsInvariantResult(
                "OpenerPbBeforeGcd3Rate",
                Median(ffOpenerPb),
                acrOpenerPb,
                ">= 1.0 (first PB before 3rd GCD)",
                acrOpenerPb >= 1.0));

            var ffBlitz150 = logs.Select(l => (double)l.Casts.Count(c => c.TimestampMs <= horizonMs && MonkBlitzKeys.Contains(c.ActionKey))).ToArray();
            var acrBlitz150 = (double)acrCasts.Count(c => c.TimestampMs <= horizonMs && MonkBlitzKeys.Contains(c.ActionKey));
            var medBlitz = Median(ffBlitz150);
            results.Add(new FflogsInvariantResult(
                $"BlitzCasts{horizonMs / 1000}s",
                medBlitz,
                acrBlitz150,
                $">= {Math.Max(1.0, medBlitz - 1.0):F1} (median - 1)",
                acrBlitz150 >= Math.Max(1.0, medBlitz - 1.0)));
        }
        else if (jobId == JobId.BlackMage)
        {
            var ffFs42 = logs.Select(static l => (double)l.Casts.Count(c => c.TimestampMs <= 42_000 && c.ActionKey == "flare-star")).ToArray();
            var acrFs42 = (double)acrCasts.Count(c => c.TimestampMs <= 42_000 && c.ActionKey == "flare-star");
            var medFs42 = Median(ffFs42);
            results.Add(new FflogsInvariantResult(
                "OpenerFlareStarCount42s",
                medFs42,
                acrFs42,
                $">= {medFs42:F1} (double Flare Star opener)",
                acrFs42 >= medFs42));

            var ffLl = logs.Select(static l => FirstActionTimeMs(l.Casts, "ley-lines")).Where(static t => t >= 0).ToArray();
            var acrLl = FirstActionTimeMs(acrCasts, "ley-lines");
            results.Add(new FflogsInvariantResult(
                "OpenerLeyLinesTimeMs",
                Median(ffLl),
                acrLl,
                "<= 8000ms (opener Ley Lines landing)",
                acrLl is >= 0 and <= 8_000));

            var ffAmp = logs.Select(static l => FirstActionTimeMs(l.Casts, "amplifier")).Where(static t => t >= 0).ToArray();
            var acrAmp = FirstActionTimeMs(acrCasts, "amplifier");
            results.Add(new FflogsInvariantResult(
                "OpenerAmplifierTimeMs",
                Median(ffAmp),
                acrAmp,
                "<= 6000ms (opener Amplifier landing)",
                acrAmp is >= 0 and <= 6_000));

            var ffTriple = logs.Select(static l => FirstActionTimeMs(l.Casts, "triplecast")).Where(static t => t >= 0).ToArray();
            var acrTriple = FirstActionTimeMs(acrCasts, "triplecast");
            results.Add(new FflogsInvariantResult(
                "OpenerTriplecastTimeMs",
                Median(ffTriple),
                acrTriple,
                "<= 8000ms (opener Triplecast weave)",
                acrTriple is >= 0 and <= 8_000));

            var ffXeno2m = logs.Select(static l => XenoglossyInSupportShare(l.Casts)).ToArray();
            var acrXeno2m = XenoglossyInSupportShare(acrCasts);
            results.Add(new FflogsInvariantResult(
                "XenoglossyIn2mShare",
                Median(ffXeno2m),
                acrXeno2m,
                ">= 0.25 (burst Polyglot alignment)",
                acrXeno2m >= 0.25));
        }

        // 通用不变量：起手编辑距离与 horizon 内 GCD 频率
        results.Add(new FflogsInvariantResult(
            "OpenerEditDistance",
            0.0,
            openerEditDistance,
            "<= 6 (Levenshtein distance vs FFLogs consensus)",
            openerEditDistance <= 6));

        var ffGcdCpm = logs.Select(l => GcdCpmWithin(l.Casts, gcdKeys, horizonMs)).ToArray();
        var acrGcdCpm = GcdCpmWithin(acrCasts, gcdKeys, horizonMs);
        var medGcdCpm = Median(ffGcdCpm);
        results.Add(new FflogsInvariantResult(
            "GcdCastsPerMin",
            medGcdCpm,
            acrGcdCpm,
            $">= {medGcdCpm * 0.85:F2} (85% of FFLogs median)",
            acrGcdCpm >= medGcdCpm * 0.85));

        if (jobId == JobId.Monk)
        {
            var coreEditDistance = ComputeMonkCoreOpenerEditDistance(logs, acrCasts);
            results.Add(new FflogsInvariantResult(
                "CoreOpenerEditDistance",
                0.0,
                coreEditDistance,
                "<= 5 (core opener without thunderclap/potion)",
                coreEditDistance <= 5));
        }

        return results;
    }

    private static int ComputeMonkCoreOpenerEditDistance(List<ParsedLog> logs, List<CastEvent> acrCasts)
    {
        var filteredLogs = new List<ParsedLog>(logs.Count);
        foreach (var log in logs)
        {
            var coreCasts = log.Casts
                .Where(static c => c.ActionKey is not ("thunderclap" or "potion"))
                .ToList();
            if (coreCasts.Count > 0)
                filteredLogs.Add(new ParsedLog(log.Rank, log.DurationMs, coreCasts));
        }

        if (filteredLogs.Count == 0)
            return 0;

        var coreConsensus = BuildConsensusOpener(filteredLogs);
        var acrCoreOpener = acrCasts
            .Where(static c => !string.IsNullOrWhiteSpace(c.ActionKey) && c.ActionKey is not ("thunderclap" or "potion"))
            .Take(OpenerSequenceLength)
            .Select(static c => c.ActionKey)
            .ToArray();
        return ComputeLevenshtein(coreConsensus, acrCoreOpener);
    }

    private static double MaxPbPerRofWindow(List<CastEvent> casts)
    {
        var rofs = casts.Where(static c => c.ActionKey == "riddle-of-fire").Select(static c => c.TimestampMs).ToArray();
        if (rofs.Length == 0)
            return 0;
        var max = 0;
        foreach (var r in rofs)
        {
            var cnt = casts.Count(c => c.ActionKey == "perfect-balance" && c.TimestampMs >= r - 500 && c.TimestampMs <= r + 20_500);
            if (cnt > max)
                max = cnt;
        }

        return max;
    }

    private static double MeanPbPerRofWindow(List<CastEvent> casts)
    {
        var rofs = casts.Where(static c => c.ActionKey == "riddle-of-fire").Select(static c => c.TimestampMs).ToArray();
        if (rofs.Length == 0)
            return 0;
        var total = 0;
        foreach (var r in rofs)
            total += casts.Count(c => c.ActionKey == "perfect-balance" && c.TimestampMs >= r - 500 && c.TimestampMs <= r + 20_500);

        return Math.Round((double)total / rofs.Length, 3);
    }

    private static double OpenerPbBeforeGcd3(List<CastEvent> casts, HashSet<string> gcdKeys)
    {
        var firstPb = casts.FirstOrDefault(static c => c.ActionKey == "perfect-balance");
        if (firstPb is null)
            return 0;
        var gcdsBefore = casts.Count(c => c.TimestampMs <= firstPb.TimestampMs && gcdKeys.Contains(c.ActionKey));
        return gcdsBefore <= 3 ? 1.0 : 0.0;
    }

    private static double FirstActionTimeMs(List<CastEvent> casts, string actionKey)
    {
        foreach (var c in casts)
        {
            if (c.ActionKey == actionKey)
                return c.TimestampMs;
        }

        return -1;
    }

    private static double XenoglossyInSupportShare(List<CastEvent> casts)
    {
        var xenos = casts.Where(static c => c.ActionKey == "xenoglossy").ToArray();
        if (xenos.Length == 0)
            return 0;
        var spec = SimulatedPartySpec.Default;
        var inWindow = xenos.Count(c =>
        {
            var phase = c.TimestampMs % spec.CycleMs;
            return phase >= spec.SupportStartMs && phase <= spec.SupportStartMs + spec.SupportDurationMs + 1_000;
        });
        return Math.Round((double)inWindow / xenos.Length, 3);
    }

    private static double GcdCpmWithin(List<CastEvent> casts, HashSet<string> gcdKeys, long horizonMs)
    {
        var count = casts.Count(c => c.TimestampMs <= horizonMs && gcdKeys.Contains(c.ActionKey));
        var mins = Math.Max(0.1, horizonMs / 60_000.0);
        return Math.Round(count / mins, 2);
    }

    private static double Median(IEnumerable<double> values)
    {
        var arr = values.Where(static v => !double.IsNaN(v)).OrderBy(static v => v).ToArray();
        if (arr.Length == 0)
            return 0;
        var mid = arr.Length / 2;
        var med = arr.Length % 2 == 1 ? arr[mid] : (arr[mid - 1] + arr[mid]) * 0.5;
        return Math.Round(med, 3);
    }
}
