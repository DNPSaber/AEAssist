using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Ninja.NinjaGaugeModel;

namespace AEAssist4.Jobs.Ninja;

/// <summary>转发宿主已采样的忍者量谱，并提供探针、调试字段与时间轴读数。</summary>
public sealed class NinjaJobClient : IJobClient
{
    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Ninja, 1, null) { Ninja = source.Ninja };
        return true;
    }

    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(Fields);

    public IJobProbeTracker CreateProbeTracker() => new NinjaProbeTracker();

    public IReadOnlyList<string> TimelineGaugeFields { get; } = ["ninki", "kazematoi"];

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.Ninja || gauge.Ninja is not { } reading)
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
        new("ninki", payload => payload.Ninja?.Ninki),
        new("kazematoi", payload => payload.Ninja?.Kazematoi)
    ];
}
