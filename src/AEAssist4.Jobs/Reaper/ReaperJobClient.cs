using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Reaper.ReaperGaugeModel;

namespace AEAssist4.Jobs.Reaper;

/// <summary>转发宿主已采样的钐镰客量谱，并提供钳位边界、探针、调试指标与时间轴字段读数。</summary>
internal sealed class ReaperJobClient : IJobClient
{
    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(Fields);

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
    [
        new("soul", payload => payload.Reaper?.Soul),
        new("shroud", payload => payload.Reaper?.Shroud),
        new("voidShroud", payload => payload.Reaper?.VoidShroud),
        new("lemureShroud", payload => payload.Reaper?.LemureShroud),
        new("enshroudedRemainingMs", payload => payload.Reaper?.EnshroudedRemainingMs)
    ];

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
        ["soul", "shroud", "voidShroud", "lemureShroud", "enshroudedRemainingMs"];

    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Reaper, 1, null) { Reaper = source.Reaper };
        return true;
    }

    public IJobProbeTracker CreateProbeTracker() => new ReaperProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.Reaper || gauge.Reaper is not { } reading)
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
}
