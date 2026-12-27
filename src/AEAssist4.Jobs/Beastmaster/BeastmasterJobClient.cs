using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Beastmaster.BeastmasterGaugeModel;

namespace AEAssist4.Jobs.Beastmaster;

/// <summary>驯兽师真机侧读数面：转发宿主采样的量谱快照，并提供时间轴字段与调试读数。</summary>
public sealed class BeastmasterJobClient : IJobClient
{
    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Beastmaster, 1, null) { Beastmaster = source.Beastmaster };
        return true;
    }

    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(Fields);

    public IJobProbeTracker CreateProbeTracker() => new BeastmasterProbeTracker();

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
    [
        "tpGauge",
        "petTpGauge",
        "activeBattlehorn",
        "currentAffinity",
        "chainCount",
        "naturalInstinct",
        "masteredInstinct"
    ];

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.Beastmaster || gauge.Beastmaster is not { } reading)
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
        new("tpGauge", payload => payload.Beastmaster?.TpGauge),
        new("petTpGauge", payload => payload.Beastmaster?.PetTpGauge),
        new("activeBattlehorn", payload => payload.Beastmaster?.ActiveBattlehorn),
        new("currentAffinity", payload => payload.Beastmaster?.CurrentAffinity),
        new("chainCount", payload => payload.Beastmaster?.ChainCount),
        new("naturalInstinct", payload => payload.Beastmaster?.NaturalInstinct),
        new("masteredInstinct", payload => payload.Beastmaster?.MasteredInstinct)
    ];
}
