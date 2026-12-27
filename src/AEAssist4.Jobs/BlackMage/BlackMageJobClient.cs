using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageGaugeModel;

namespace AEAssist4.Jobs.BlackMage;

/// <summary>转发宿主已采样的黑魔法师量谱，并提供探针、调试字段与时间轴字段读数。</summary>
public sealed class BlackMageJobClient : IJobClient
{
    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.BlackMage, 1, null) { BlackMage = source.BlackMage };
        return true;
    }

    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(Fields);

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
        ["polyglot", "umbralIce", "astralFire", "umbralHearts", "astralSoul", "paradox"];

    public IJobProbeTracker CreateProbeTracker() => new BlackMageProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.BlackMage || gauge.BlackMage is not { } reading)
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
        new("polyglot", payload => payload.BlackMage?.PolyglotStacks),
        new("umbralIce", payload => payload.BlackMage?.UmbralIceStacks),
        new("astralFire", payload => payload.BlackMage?.AstralFireStacks),
        new("umbralHearts", payload => payload.BlackMage?.UmbralHearts),
        new("astralSoul", payload => payload.BlackMage?.AstralSoulStacks),
        new("paradox", payload => payload.BlackMage is { IsParadoxActive: true } ? 1 : 0),
        new("enochianRemainingMs", payload => payload.BlackMage?.EnochianRemainingMs)
    ];
}
