using System.Text.Json;
using AEAssist4.CombatReplay;

namespace AEAssist4.Studio;

/// <summary>Correlates combat incidents with the most recent recorded solver intent.</summary>
public static partial class StudioCombatLogParser
{
    private sealed class ReviewBuilder
    {
        private long? _lastGcd;
        private long _sampledGcd;
        private long _longestGcd;
        private bool _enabled = true;
        private bool _paused;
        private bool _stopped;
        private bool _inCombat = true;
        private readonly CombatLogInterruptionTracker _interruptions = new();

        public List<CombatLogReviewItem> Items { get; } = [];
        public List<CombatLogSolverDecision> Decisions { get; } = [];

        public void Observe(string name, long time, JsonElement data, long? selfActorId)
        {
            switch (name)
            {
                case "combat.heartbeat":
                case "combat.toggle":
                    var toggle = GetString(data, "toggle");
                    _enabled = GetBool(data, toggle == "enabled" ? "value" : "enabled", _enabled);
                    _paused = GetBool(data, toggle == "paused" ? "value" : "paused", _paused);
                    _stopped = GetBool(data, toggle == "stopped" ? "value" : "stopped", _stopped);
                    _inCombat = GetBool(data, "inCombat", _inCombat);
                    if (!_enabled || _paused || _stopped || !_inCombat)
                        _lastGcd = null;
                    break;
                case "log.dropped":
                    _lastGcd = null;
                    break;
                case "sched.no_decision":
                    var duration = GetInt64(data, "gcdDurMs", 0L);
                    if (duration > 0 && duration <= 120_000)
                    {
                        _sampledGcd = duration;
                        _longestGcd = Math.Max(duration, _longestGcd);
                    }
                    break;
                case "sched.submit.ok":
                    if (!_enabled || _paused || _stopped || !_inCombat || !IsGcd(data))
                        break;
                    var gcd = _longestGcd > 0 ? _longestGcd : _sampledGcd;
                    if (_lastGcd is { } previous && time - previous > Math.Max(3000L, gcd + 1500L))
                    {
                        var gapStart = previous + (gcd > 0 ? gcd : 2500L);
                        Add(gapStart, "gcd-gap", GetUInt32(data, "actionId", 0u), null, time - previous, time);
                    }
                    _lastGcd = time;
                    _longestGcd = 0;
                    break;
                case "enc.event":
                case "cast_interrupted":
                case "sched.cast.cancel":
                    var action = GetUInt32(data, "actionId", 0u);
                    if (_interruptions.TryRecord(name, time, action, GetString(data, "kind"),
                        ReadCasterId(data), selfActorId))
                        Add(time, "interruption", action, GetString(data, "cause") ?? GetString(data, "reason"));
                    break;
                case "trust.hit.unplanned":
                    Add(time, "unplanned-hit", GetUInt32(data, "actionId", 0u),
                        GetString(data, "mechanicHint") ?? GetString(data, "actionName"));
                    break;
                case "trust.move.plan":
                case "trust.guard.fallback":
                    Decisions.Add(new CombatLogSolverDecision(time,
                        GetString(data, "kind") ?? GetString(data, "fallbackLevel") ?? name,
                        GetString(data, "reason"), GetNullableFloat(data, "x"), GetNullableFloat(data, "z")));
                    break;
            }
        }

        private void Add(long time, string kind, uint action, string? reason, long? gapMs = null, long? endMs = null)
        {
            var decision = Decisions.FindLast(d => d.AtMs <= time);
            Items.Add(new CombatLogReviewItem(time, kind, action, reason, gapMs, decision, endMs));
        }

        private static bool IsGcd(JsonElement data)
        {
            var kind = GetString(data, "kind") ?? GetString(data, "actionKind") ?? GetString(data, "slot");
            return string.IsNullOrWhiteSpace(kind)
                ? GetBool(data, "isGcd", !GetBool(data, "isOgcd", false))
                : string.Equals(kind, "gcd", StringComparison.OrdinalIgnoreCase);
        }
    }
}
