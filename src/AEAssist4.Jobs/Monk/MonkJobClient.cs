using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Monk.MonkGaugeModel;

namespace AEAssist4.Jobs.Monk;

/// <summary>转发宿主已采样的武僧量谱，并提供探针、调试指标与时间轴字段读数。</summary>
public sealed class MonkJobClient : IJobClient
{
    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(
        Fields,
        static name => name == "nadi" ? SimulatedGaugeFieldId.MonkNadi : SimulatedGaugeFieldId.None);

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
    [
        new("chakra", payload => payload.Monk?.Chakra),
        new("beastChakra1", payload => payload.Monk is { } m ? (byte)m.BeastChakra1 : null),
        new("beastChakra2", payload => payload.Monk is { } m ? (byte)m.BeastChakra2 : null),
        new("beastChakra3", payload => payload.Monk is { } m ? (byte)m.BeastChakra3 : null),
        new("nadi", payload => payload.Monk is { } m ? (byte)((byte)m.Nadi & 0x3) : null),
        new("opoOpoFury", payload => payload.Monk?.OpoOpoFury),
        new("raptorFury", payload => payload.Monk?.RaptorFury),
        new("coeurlFury", payload => payload.Monk?.CoeurlFury),
        new("blitzRemainingMs", payload => payload.Monk?.BlitzRemainingMs)
    ];

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
    [
        "chakra",
        "beastChakra1",
        "beastChakra2",
        "beastChakra3",
        "nadi",
        "opoOpoFury",
        "raptorFury",
        "coeurlFury",
        "blitzRemainingMs"
    ];

    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Monk, 1, null) { Monk = source.Monk };
        return true;
    }

    public IJobProbeTracker CreateProbeTracker() => new MonkProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.Monk || gauge.Monk is not { } reading)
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
