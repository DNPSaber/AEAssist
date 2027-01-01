using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;

namespace AEAssist4.Framework.Diagnostics;

// Retain only call sites and exception types. Never log payloads, credentials or stack traces here.
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Bounded counters shared by native, HTTP and framework callbacks.")]
internal sealed class BoundaryDiagnostics(IClock clock)
{
    private const int MaxSites = 512;
    private const long IntervalMs = 60_000;
    private static readonly BoundaryDiagnostics Shared = new(new Clock());
    private readonly Dictionary<Site, Counter> _counters = [];
    private readonly object _gate = new();
    private long _overflow;
    private long _sequence;

    private readonly record struct Site(string File, string Member, int Line);

    private sealed class Counter
    {
        public long Count;
        public long NextSample;
        public long LastSeen;
        public long Sequence;
        public string Error = string.Empty;
    }

    internal static void Record(Exception error, [CallerFilePath] string file = "",
        [CallerMemberName] string member = "", [CallerLineNumber] int line = 0)
    {
        if (error is OperationCanceledException)
            return;
        Shared.Observe(error, file, member, line);
    }

    internal bool Observe(Exception error, string file, string member, int line)
    {
        var site = new Site(file, member, line);
        var type = error.GetType().Name;
        long count;
        lock (_gate)
        {
            if (!_counters.TryGetValue(site, out var counter))
            {
                if (_counters.Count == MaxSites)
                {
                    _overflow++;
                    return false;
                }
                _counters.Add(site, counter = new Counter());
            }
            count = ++counter.Count;
            counter.Error = type;
            counter.LastSeen = clock.ElapsedMs;
            counter.Sequence = ++_sequence;
            if (counter.LastSeen < counter.NextSample)
                return false;
            counter.NextSample = counter.LastSeen + IntervalMs;
        }

        var source = $"{Path.GetFileNameWithoutExtension(file)}.{member}:{line}";
        // A failing sink must never turn a native fallback into an escaping exception.
        try { CoreLogger.Warning($"Boundary fallback {source} ({type}, count={count})"); }
        catch (Exception) { }
        try
        {
            CombatLog.Warning(CombatLogCategory.Combat, "combat.boundary_fallback", source, type,
                CombatLogField.Int("count", count));
        }
        catch (Exception) { }
        return true;
    }

    internal static JsonObject Snapshot(int maxItems = MaxSites) => Shared.Project(maxItems);

    internal JsonObject Project() => Project(DebugProjectionLimits.Default.MaxCollectionItems);

    internal JsonObject Project(int maxItems)
    {
        var rows = new JsonArray();
        lock (_gate)
        {
            var now = clock.ElapsedMs;
            var recent = _counters.OrderByDescending(pair => pair.Value.LastSeen)
                .ThenByDescending(pair => pair.Value.Count)
                .ThenByDescending(pair => pair.Value.Sequence)
                .Take(Math.Clamp(maxItems, 0, MaxSites));
            foreach (var (site, count) in recent)
            {
                rows.Add(new JsonObject
                {
                    ["source"] = Path.GetFileNameWithoutExtension(site.File),
                    ["member"] = site.Member,
                    ["line"] = site.Line,
                    ["exception"] = count.Error,
                    ["count"] = count.Count,
                    ["ageMs"] = Math.Max(0, now - count.LastSeen),
                });
            }
            var result = new JsonObject
            {
                ["sites"] = rows,
                ["totalSites"] = _counters.Count,
                ["overflow"] = _overflow,
            };
            if (rows.Count < _counters.Count)
                result["sitesTruncated"] = true;
            return result;
        }
    }
}
