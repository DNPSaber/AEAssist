using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dragoon.DragoonGaugeModel;

namespace AEAssist4.Jobs.Dragoon;

/// <summary>转发宿主已采样的龙骑士量谱，并提供探针、调试指标与时间轴字段读数。</summary>
internal sealed class DragoonJobClient : IJobClient
{
    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(Fields);

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
    [
        new("eyeCount", payload => payload.Dragoon?.EyeCount),
        new("firstmindsFocus", payload => payload.Dragoon?.FirstmindsFocus),
        new("lifeActive", payload => payload.Dragoon is { } d ? (d.IsLifeOfTheDragonActive ? 1 : 0) : null),
        new("lifeRemainingMs", payload => payload.Dragoon?.LifeOfTheDragonRemainingMs)
    ];

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
        ["eyeCount", "firstmindsFocus", "lifeActive", "lifeRemainingMs"];

    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Dragoon, 1, null) { Dragoon = source.Dragoon };
        return true;
    }

    public IJobProbeTracker CreateProbeTracker() => new DragoonProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.Dragoon || gauge.Dragoon is not { } reading)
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
