using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.WhiteMage.WhiteMageActionTable;
using static AEAssist4.Jobs.WhiteMage.WhiteMageJobFacts;

namespace AEAssist4.Jobs.WhiteMage;

/// <summary>把客户端已充能时间转换成战斗帧和时间轴使用的百合剩余时间。</summary>
internal sealed class WhiteMageJobClient : IJobClient
{
    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } =
        [new(HealingLilyField.Id, HealingLilyField.Name, LilyCap), new(BloodLilyField.Id, BloodLilyField.Name, LilyCap), new(LilyRemainingField.Id, LilyRemainingField.Name, (int)LilyIntervalMs)];

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
    [
        new(HealingLilyField.Name, gauge => gauge.WhiteMage?.Lily),
        new(BloodLilyField.Name, gauge => gauge.WhiteMage?.BloodLily),
        new(LilyRemainingField.Name, gauge => gauge.WhiteMage?.LilyRemainingMs)
    ];

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
        [HealingLilyField.Name, BloodLilyField.Name, LilyRemainingField.Name];

    public uint? RaiseActionId => 125u;

    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        var raw = source.WhiteMage;
        var remaining = raw.Lily >= LilyCap ? 0 : LilyIntervalMs - Math.Clamp(raw.LilyRemainingMs, 0, LilyIntervalMs);
        payload = new(JobGaugeKind.WhiteMage, 1, null)
        {
            WhiteMage = raw with { LilyRemainingMs = remaining }
        };
        return true;
    }

    public IJobProbeTracker CreateProbeTracker() => new WhiteMageProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        var fieldId = field switch
        {
            _ when field == HealingLilyField.Name => HealingLilyField.Id,
            _ when field == BloodLilyField.Name => BloodLilyField.Id,
            _ when field == LilyRemainingField.Name => LilyRemainingField.Id,
            _ => SimulatedGaugeFieldId.None
        };
        var found = WhiteMageGaugeModel.TryReadFieldOf(gauge.Kind == JobGaugeKind.WhiteMage ? gauge.WhiteMage : null, fieldId, out var reading);
        value = reading;
        return found;
    }
}
