using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Paladin.PaladinGaugeModel;

namespace AEAssist4.Jobs.Paladin;

/// <summary>职业定义通过帧快照向时间轴和诊断提供忠义与钢铁信念姿态。</summary>
internal sealed class PaladinJobClient : IJobClient
{
    public (uint ActionId, uint StatusId)? TankStance => (PaladinActions.IronWill.CanonicalId, PaladinJobFacts.IronWillStatus);

    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(Fields);

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
        [new(OathFieldName, gauge => gauge.Paladin?.Oath)];

    public IReadOnlyList<string> TimelineGaugeFields { get; } = [OathFieldName];

    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Paladin, 1, null) { Paladin = source.Paladin };
        return true;
    }

    public IJobProbeTracker CreateProbeTracker() => new PaladinProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (!string.Equals(field, OathFieldName, StringComparison.Ordinal)
            || gauge.Kind != JobGaugeKind.Paladin
            || gauge.Paladin is not { } paladin)
            return false;
        value = paladin.Oath;
        return true;
    }
}
