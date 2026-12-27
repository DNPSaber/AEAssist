using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Astrologian.AstrologianGaugeModel;

namespace AEAssist4.Jobs.Astrologian;

/// <summary>转发宿主已采样的占星术士量谱，并提供探针、调试指标与时间轴字段读数。</summary>
internal sealed class AstrologianJobClient : IJobClient
{
    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(Fields);

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
    [
        new("card1", payload => payload.Astrologian?.Card1),
        new("card2", payload => payload.Astrologian?.Card2),
        new("card3", payload => payload.Astrologian?.Card3),
        new("crownCard", payload => payload.Astrologian?.CrownCard),
        new("activeDraw", payload => payload.Astrologian?.ActiveDraw)
    ];

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
        ["card1", "card2", "card3", "crownCard", "activeDraw"];

    public uint? RaiseActionId => 3603u;

    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Astrologian, 1, null) { Astrologian = source.Astrologian };
        return true;
    }

    public IJobProbeTracker CreateProbeTracker() => new AstrologianProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.Astrologian || gauge.Astrologian is not { } reading)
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
