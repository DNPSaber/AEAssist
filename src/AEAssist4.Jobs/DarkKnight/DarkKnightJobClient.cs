using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.DarkKnight.DarkKnightGaugeModel;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;

namespace AEAssist4.Jobs.DarkKnight;

/// <summary>职业定义通过帧快照向时间轴和诊断提供暗黑骑士量谱。</summary>
internal sealed class DarkKnightJobClient : IJobClient
{
    public (uint ActionId, uint StatusId)? TankStance => (DarkKnightActions.Grit.CanonicalId, GritStatus);

    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(
        Fields,
        static name => name == "darksideRemainingMs" ? SimulatedGaugeFieldId.DarksideRemainingMs : SimulatedGaugeFieldId.None);

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
    [
        new("blood", gauge => gauge.DarkKnight?.Blood),
        new("hasDarkArts", gauge => gauge.DarkKnight?.HasDarkArts),
        new("darksideRemainingMs", gauge => gauge.DarkKnight?.DarksideRemainingMs),
        new("shadowRemainingMs", gauge => gauge.DarkKnight?.ShadowRemainingMs),
        new("deliriumStep", gauge => gauge.DarkKnight?.DeliriumStep)
    ];

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
        ["blood", "hasDarkArts", "darksideRemainingMs", "shadowRemainingMs", "deliriumStep"];

    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.DarkKnight, 1, null) { DarkKnight = source.DarkKnight };
        return true;
    }

    public IJobProbeTracker CreateProbeTracker() => new DarkKnightProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.DarkKnight || gauge.DarkKnight is not { } reading)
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
