using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageGaugeModel;

namespace AEAssist4.Jobs.RedMage;

/// <summary>转发宿主已采样的赤魔法师量谱，并提供探针、调试字段与时间轴读数。</summary>
public sealed class RedMageJobClient : IJobClient
{
    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.RedMage, 1, null) { RedMage = source.RedMage };
        return true;
    }

    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(Fields);

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
    [
        "whiteMana",
        "blackMana",
        "manaStacks"
    ];

    public uint? RaiseActionId => 7523u;

    public IJobProbeTracker CreateProbeTracker() => new RedMageProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.RedMage || gauge.RedMage is not { } reading)
            return false;

        for (var i = 0; i < Fields.Count; i++)
        {
            var metadata = Fields[i];
            if (!string.Equals(field, metadata.Name, StringComparison.Ordinal))
                continue;
            value = Read(reading, metadata.Slot);
            return true;
        }

        return false;
    }

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
    [
        new("whiteMana", payload => payload.RedMage?.WhiteMana),
        new("blackMana", payload => payload.RedMage?.BlackMana),
        new("manaStacks", payload => payload.RedMage?.ManaStacks)
    ];
}
