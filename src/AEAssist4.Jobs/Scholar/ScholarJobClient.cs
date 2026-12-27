using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Scholar.ScholarGaugeModel;

namespace AEAssist4.Jobs.Scholar;

/// <summary>转发宿主采样的学者量谱，并提供探针与时间轴字段读数。</summary>
internal sealed class ScholarJobClient : IJobClient
{
    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(SnapshotFields);

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
    [
        new("aetherflow", payload => payload.Scholar?.Aetherflow),
        new("fairyGauge", payload => payload.Scholar?.FairyGauge),
        new("seraphTimerMs", payload => payload.Scholar?.SeraphRemainingMs)
    ];

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
        ["aetherflow", "fairyGauge", "seraphTimerMs", "hasPet"];

    public uint? RaiseActionId => 173u;

    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Scholar, 1, null) { Scholar = source.Scholar };
        return true;
    }

    public IJobProbeTracker CreateProbeTracker() => new ScholarProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.Scholar || gauge.Scholar is not { } reading)
            return false;

        for (var index = 0; index < SnapshotFields.Count; index++)
        {
            var metadata = SnapshotFields[index];
            if (!string.Equals(field, metadata.Name, StringComparison.Ordinal))
                continue;
            value = Read(reading, metadata.Slot);
            return true;
        }

        return false;
    }
}
