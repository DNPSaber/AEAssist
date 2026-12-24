using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist4.Jobs.Reaper;

/// <summary>每个模拟世界独立持有的钐镰客灵魂、魂衣、虚空魂、夜游魂与附体计时模型。</summary>
internal sealed class ReaperGaugeModel : JobGaugeModel
{
    internal const byte SoulSlot = 0;
    internal const byte ShroudSlot = 1;
    internal const byte VoidShroudSlot = 2;
    internal const byte LemureShroudSlot = 3;
    internal const byte EnshroudedRemainingMsSlot = 4;

    internal static readonly IReadOnlyList<CustomGaugeFieldMetadata> Fields =
    [
        new(SoulSlot, "soul", 0, SoulCap),
        new(ShroudSlot, "shroud", 0, ShroudCap),
        new(VoidShroudSlot, "voidShroud", 0, VoidShroudCap),
        new(LemureShroudSlot, "lemureShroud", 0, LemureShroudCap),
        new(EnshroudedRemainingMsSlot, "enshroudedRemainingMs", 0, (int)EnshroudedDurationMs)
    ];

    private ReaperGauge? _gauge = default(ReaperGauge);

    public override JobGaugeKind Kind => JobGaugeKind.Reaper;
    public override GaugeTimeScope TimeScope => GaugeTimeScope.Timers;
    public override byte MinimumTimerLevel => EnshroudLevel;
    public override IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => Fields;

    public override void SetPayload(in JobGaugePayload payload) =>
        _gauge = payload.Kind == Kind && payload.Reaper is { } gauge
            ? Normalize(gauge)
            : null;

    public override JobGaugePayload GetPayload() => new(Kind, 1, null) { Reaper = _gauge };

    public override void ResetToEmpty()
    {
        if (_gauge.HasValue)
            _gauge = default(ReaperGauge);
    }

    public override void Apply(in SimulatedGaugeEffect effect) { }

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript)
    {
        if (deltaMs <= 0 || _gauge is not { EnshroudedRemainingMs: > 0 } gauge)
            return;

        var next = Math.Max(0L, gauge.EnshroudedRemainingMs - deltaMs);
        _gauge = next == 0
            ? gauge with { EnshroudedRemainingMs = 0, LemureShroud = 0, VoidShroud = 0 }
            : gauge with { EnshroudedRemainingMs = next };
    }

    public override long NextTimerBoundaryAtMs(long nowMs) =>
        _gauge is { EnshroudedRemainingMs: > 0 } gauge ? nowMs + gauge.EnshroudedRemainingMs : long.MaxValue;

    public override bool TryReadField(SimulatedGaugeFieldId field, out int value)
    {
        value = 0;
        return false;
    }

    public override bool TryReadCustomField(byte slot, out int value)
    {
        value = 0;
        if (_gauge is not { } gauge || slot >= Fields.Count)
            return false;

        value = Read(gauge, slot);
        return true;
    }

    internal static int Read(ReaperGauge gauge, byte slot) => slot switch
    {
        SoulSlot => gauge.Soul,
        ShroudSlot => gauge.Shroud,
        VoidShroudSlot => gauge.VoidShroud,
        LemureShroudSlot => gauge.LemureShroud,
        EnshroudedRemainingMsSlot => (int)Math.Clamp(gauge.EnshroudedRemainingMs, 0, EnshroudedDurationMs),
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    public override bool TryWriteCustomField(byte slot, int value)
    {
        if (_gauge is not { } gauge || slot >= Fields.Count
            || value < Fields[slot].MinValue || value > Fields[slot].MaxValue)
        {
            return false;
        }

        _gauge = slot switch
        {
            SoulSlot => gauge with { Soul = (byte)value },
            ShroudSlot => gauge with { Shroud = (byte)value },
            VoidShroudSlot => gauge with { VoidShroud = (byte)value },
            LemureShroudSlot => gauge with { LemureShroud = (byte)value },
            _ => gauge with { EnshroudedRemainingMs = value }
        };
        return true;
    }

    public override JobGaugeModel Clone() => (ReaperGaugeModel)MemberwiseClone();

    private static ReaperGauge Normalize(ReaperGauge gauge) =>
        new(
            Math.Min(SoulCap, gauge.Soul),
            Math.Min(ShroudCap, gauge.Shroud),
            Math.Min(VoidShroudCap, gauge.VoidShroud),
            Math.Min(LemureShroudCap, gauge.LemureShroud),
            Math.Clamp(gauge.EnshroudedRemainingMs, 0, EnshroudedDurationMs));
}
