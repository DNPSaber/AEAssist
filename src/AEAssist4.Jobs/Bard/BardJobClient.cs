using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Bard;

// 诗人真机读数面：从宿主给的量谱来源读出诗人量谱，装成契约载荷。
// 宿主只认识 `IJobClient`；量谱上界、探针、时间轴字段与调试面板字段的解释权都在包里。
public sealed class BardJobClient : IJobClient
{
    // 钳位上界：真机量谱接口偶发读出超过上限的值（观测到过 101 灵魂之声），超限即读数错位，宿主要计数告警。
    // FieldId 与 `IJobWorld.TryReadGaugeField` 强类型对齐，宿主不自己认识 `Repertoire`/`SoulVoice`。
    private static readonly IReadOnlyList<JobGaugeBound> Bounds = Array.AsReadOnly<JobGaugeBound>([
        new(SimulatedGaugeFieldId.Repertoire, "Repertoire", 4),
        new(SimulatedGaugeFieldId.SoulVoice, "SoulVoice", 100),
    ]);

    // 调试面板的三个键是对外契约（文档与用户的对照表按它们写），不许换名。
    private static readonly IReadOnlyList<JobStatsDebugField> DebugFields = Array.AsReadOnly<JobStatsDebugField>([
        new("song", gauge => gauge.Bard is { } bard ? bard.ActiveSong.ToString() : null),
        new("repertoire", gauge => gauge.Bard is { } bard ? bard.Repertoire : null),
        new(
            "repertoireGcdMultiplier",
            gauge => gauge.Bard is { } bard
                ? bard.ActiveSong == BardSong.ArmysPaeon ? MathF.Max(0.84f, 1f - (0.04f * bard.Repertoire)) : 1f
                : null),
    ]);

    /// <summary>读诗人量谱，装成 `JobGaugePayload`（SchemaVersion 固定 1）。</summary>
    public bool TryReadGauge(IJobGaugeSource source, out JobGaugePayload payload)
    {
        payload = new(JobGaugeKind.Bard, 1, source.Bard);
        return true;
    }

    public IReadOnlyList<JobGaugeBound> GaugeBounds => Bounds;

    /// <summary>每个探针实例一只 tracker：跨帧比较状态属于探针，不属于包。</summary>
    public IJobProbeTracker CreateProbeTracker() => new BardProbeTracker();

    /// <summary>时间轴 `jobGauge` 条件的字段解释；名字与量谱字段/探针口径一致。</summary>
    public bool TryReadTimelineField(in JobGaugePayload gauge, string field, out long value)
    {
        value = 0;
        if (gauge.Bard is not { } bard)
            return false;

        switch (field)
        {
            case "ActiveSong":
                value = (byte)bard.ActiveSong;
                return true;
            case "SongRemainingMs":
                value = bard.SongRemainingMs;
                return true;
            case "Repertoire":
                value = bard.Repertoire;
                return true;
            case "SoulVoice":
                value = bard.SoulVoice;
                return true;
            case "CodaCount":
                value = bard.CodaCount();
                return true;
            default:
                return false;
        }
    }

    public IReadOnlyList<JobStatsDebugField> StatsDebugFields => DebugFields;

    /// <summary>时间轴 `jobGauge` 条件可查询的诗人量谱字段名。</summary>
    public IReadOnlyList<string> TimelineGaugeFields { get; } =
        ["ActiveSong", "SongRemainingMs", "Repertoire", "SoulVoice", "CodaCount"];
}
