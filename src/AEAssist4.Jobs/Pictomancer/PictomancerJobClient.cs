using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Pictomancer.PictomancerGaugeModel;

namespace AEAssist4.Jobs.Pictomancer;

/// <summary>转发宿主已采样的绘灵量谱，并提供探针和时间轴读数。</summary>
public sealed class PictomancerJobClient : IJobClient
{
    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Pictomancer, 1, null) { Pictomancer = source.Pictomancer };
        return true;
    }

    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(Fields);
    public IReadOnlyList<string> TimelineGaugeFields { get; } =
        ["palette", "paint", "canvasFlags", "creatureFlags"];
    public IJobProbeTracker CreateProbeTracker() => new PictomancerProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Pictomancer is not { } reading)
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
        new("palette", payload => payload.Pictomancer?.Palette),
        new("paint", payload => payload.Pictomancer?.Paint),
        new("canvasFlags", payload => payload.Pictomancer?.CanvasFlags),
        new("creatureFlags", payload => payload.Pictomancer?.CreatureFlags)
    ];
}
