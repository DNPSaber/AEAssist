using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Summoner.SummonerGaugeModel;

namespace AEAssist4.Jobs.Summoner;

/// <summary>转发宿主采样的召唤师量谱，并提供探针与时间轴字段读数。</summary>
public sealed class SummonerJobClient : IJobClient
{
    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Summoner, 1, null) { Summoner = source.Summoner };
        return true;
    }

    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(Fields);

    public IJobProbeTracker CreateProbeTracker() => new SummonerProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.Summoner || gauge.Summoner is not { } reading)
            return false;

        for (var index = 0; index < Fields.Count; index++)
        {
            var metadata = Fields[index];
            if (!string.Equals(field, metadata.Name, StringComparison.Ordinal))
                continue;
            value = Read(reading, metadata.Slot);
            return true;
        }

        return false;
    }

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
    [
        new("attunement", payload => payload.Summoner?.Attunement),
        new("attunementType", payload => payload.Summoner?.AttunementType),
        new("aetherflow", payload => payload.Summoner?.AetherflowStacks),
        new("summonRemainingMs", payload => payload.Summoner?.SummonRemainingMs),
        new("readyMask", payload => payload.Summoner is { } s ? EncodeReadyMask(s) : null)
    ];

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
        ["attunement", "attunementType", "aetherflow", "summonRemainingMs", "readyMask"];

    public uint? RaiseActionId => 173u;
}
