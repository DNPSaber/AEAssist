using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Machinist;

/// <summary>机工真机读数面：从宿主给的量谱来源读取机工量谱，并提供钳位边界、探针、时间轴与调试字段。</summary>
public sealed class MachinistJobClient : IJobClient
{
    private static readonly IReadOnlyList<JobGaugeBound> Bounds = Array.AsReadOnly<JobGaugeBound>([
        new(SimulatedGaugeFieldId.Heat, "heat", MachinistJobFacts.GaugeMax),
        new(SimulatedGaugeFieldId.Battery, "battery", MachinistJobFacts.GaugeMax),
        new(SimulatedGaugeFieldId.Overheat, "overheat", 1),
        new(SimulatedGaugeFieldId.RobotActive, "robotActive", 1)
    ]);

    private static readonly IReadOnlyList<JobStatsDebugField> DebugFields = Array.AsReadOnly<JobStatsDebugField>([
        new("heat", payload => payload.Machinist?.Heat),
        new("battery", payload => payload.Machinist?.Battery),
        new("overheat", payload => payload.Machinist is { } m ? (m.IsOverheated ? 1 : 0) : null),
        new("overheatRemainingMs", payload => payload.Machinist?.OverheatRemainingMs),
        new("robotActive", payload => payload.Machinist is { } m ? (m.IsRobotActive ? 1 : 0) : null),
        new("robotRemainingMs", payload => payload.Machinist?.RobotRemainingMs)
    ]);

    private static readonly IReadOnlyList<string> GaugeFieldNames = Array.AsReadOnly<string>([
        "heat",
        "battery",
        "overheat",
        "overheatRemainingMs",
        "robotActive",
        "robotRemainingMs"
    ]);

    /// <summary>读机工量谱；装成 `JobGaugePayload`（SchemaVersion 固定 1）。</summary>
    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Machinist, 1, null) { Machinist = source.Machinist };
        return true;
    }

    public IReadOnlyList<JobGaugeBound> GaugeBounds => Bounds;

    /// <summary>AoE 诊断行的 tracker；每探针一个实例，包本身无状态。</summary>
    public IJobProbeTracker CreateProbeTracker() => new MachinistProbeTracker();

    /// <summary>时间轴 `jobGauge` 字段读取。</summary>
    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Kind != JobGaugeKind.Machinist || gauge.Machinist is not { } reading)
            return false;

        switch (field)
        {
            case "heat":
                value = reading.Heat;
                return true;
            case "battery":
                value = reading.Battery;
                return true;
            case "overheat":
                value = reading.IsOverheated ? 1 : 0;
                return true;
            case "overheatRemainingMs":
                value = reading.OverheatRemainingMs;
                return true;
            case "robotActive":
                value = reading.IsRobotActive ? 1 : 0;
                return true;
            case "robotRemainingMs":
                value = reading.RobotRemainingMs;
                return true;
            default:
                return false;
        }
    }

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields => DebugFields;

    /// <summary>时间轴 `jobGauge` 条件可查询的机工士量谱字段名。</summary>
    public IReadOnlyList<string> TimelineGaugeFields => GaugeFieldNames;
}
