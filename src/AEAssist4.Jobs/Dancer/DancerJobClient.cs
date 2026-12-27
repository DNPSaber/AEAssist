using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerGaugeModel;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist4.Jobs.Dancer;

/// <summary>转发宿主已采样的舞者量谱，并提供钳位边界、探针、调试指标与时间轴字段读数。</summary>
internal sealed class DancerJobClient : IJobClient
{
    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(Fields);

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
    [
        new("esprit", payload => payload.Dancer?.Esprit),
        new("feathers", payload => payload.Dancer?.Feathers),
        new("completedSteps", payload => payload.Dancer?.CompletedSteps),
        new("isDancing", payload => payload.Dancer is { } d ? (d.IsDancing ? 1 : 0) : null),
        new("nextStepActionId", payload => payload.Dancer?.NextStepActionId)
    ];

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
        ["esprit", "feathers", "completedSteps", "isDancing", "nextStepActionId"];

    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Dancer, 1, null) { Dancer = source.Dancer };
        return true;
    }

    public IJobProbeTracker CreateProbeTracker() => new DancerProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.Dancer || gauge.Dancer is not { } reading)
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
