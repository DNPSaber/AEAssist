using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Viper.ViperGaugeModel;

namespace AEAssist4.Jobs.Viper;

/// <summary>转发宿主已采样的蝰蛇剑士量谱，并提供探针、调试字段与时间轴字段读数。</summary>
internal sealed class ViperJobClient : IJobClient
{
    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Viper, 1, null) { Viper = source.Viper };
        return true;
    }

    public IReadOnlyList<JobGaugeBound> GaugeBounds { get; } = JobGaugeBounds.FromCustomFields(SnapshotFields);

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields { get; } =
    [
        new("rattlingCoil", payload => payload.Viper?.RattlingCoilStacks),
        new("serpentOffering", payload => payload.Viper?.SerpentOffering),
        new("anguineTribute", payload => payload.Viper?.AnguineTribute),
        new("dreadCombo", payload => payload.Viper?.DreadCombo),
        new("serpentCombo", payload => payload.Viper?.SerpentCombo)
    ];

    public IReadOnlyList<string> TimelineGaugeFields { get; } =
    [
        "rattlingCoil",
        "serpentOffering",
        "anguineTribute",
        "dreadCombo",
        "serpentCombo"
    ];

    public IJobProbeTracker CreateProbeTracker() => new ViperProbeTracker();

    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.Viper || gauge.Viper is not { } reading)
            return false;

        for (var index = 0; index < SnapshotFields.Count; index++)
        {
            var metadata = SnapshotFields[index];
            if (!string.Equals(field, metadata.Name, StringComparison.Ordinal))
                continue;
            value = Read(reading, metadata.Slot);
            return true;
        }

        return false;
    }
}
