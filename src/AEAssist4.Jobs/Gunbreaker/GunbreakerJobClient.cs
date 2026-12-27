using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerGaugeModel;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts;

namespace AEAssist4.Jobs.Gunbreaker;

/// <summary>职业定义通过帧快照向时间轴和诊断提供晶壤与续剑连击阶段。</summary>
internal sealed class GunbreakerJobClient : IJobClient
{
    public (uint ActionId, uint StatusId)? TankStance =>
        (GunbreakerActions.RoyalGuard.CanonicalId, RoyalGuardStatus);

    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(Fields);

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
    [
        new("ammo", payload => payload.Gunbreaker?.Ammo),
        new("ammoComboStep", payload => payload.Gunbreaker?.AmmoComboStep)
    ];

    public IReadOnlyList<string> TimelineGaugeFields { get; } = ["ammo", "ammoComboStep"];

    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = source.Gunbreaker };
        return true;
    }

    public IJobProbeTracker CreateProbeTracker() => new GunbreakerProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.Gunbreaker || gauge.Gunbreaker is not { } reading)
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
