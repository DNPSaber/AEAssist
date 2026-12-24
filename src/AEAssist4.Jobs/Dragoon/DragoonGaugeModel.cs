using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dragoon.DragoonJobFacts;

namespace AEAssist4.Jobs.Dragoon;

/// <summary>每个模拟世界独立持有的龙骑士龙眼、天龙眼与苍天龙血状态模型。</summary>
internal sealed class DragoonGaugeModel : JobGaugeModel
{
    internal const byte EyeCountSlot = 0;
    internal const byte FirstmindsFocusSlot = 1;
    internal const byte LifeActiveSlot = 2;
    internal const byte LifeRemainingMsSlot = 3;

    internal static readonly IReadOnlyList<CustomGaugeFieldMetadata> Fields =
    [
        new(EyeCountSlot, "eyeCount", 0, EyeCountCap),
        new(FirstmindsFocusSlot, "firstmindsFocus", 0, FirstmindsFocusCap),
        new(LifeActiveSlot, "lifeActive", 0, 1),
        new(LifeRemainingMsSlot, "lifeRemainingMs", 0, MaxLifeDurationMs)
    ];

    private DragoonGauge? _gauge = default(DragoonGauge);

    public override JobGaugeKind Kind => JobGaugeKind.Dragoon;
    public override GaugeTimeScope TimeScope => GaugeTimeScope.Timers;
    public override IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => Fields;

    public override void SetPayload(in JobGaugePayload payload) =>
        _gauge = payload.Kind == Kind && payload.Dragoon is { } gauge
            ? Normalize(gauge)
            : null;

    public override JobGaugePayload GetPayload() => new(Kind, 1, null) { Dragoon = _gauge };

    public override void ResetToEmpty()
    {
        if (_gauge.HasValue)
            _gauge = default(DragoonGauge);
    }

    public override void Apply(in SimulatedGaugeEffect effect) { }

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript)
    {
        if (deltaMs <= 0 || _gauge is not { IsLifeOfTheDragonActive: true } gauge)
            return;

        var remaining = gauge.LifeOfTheDragonRemainingMs - deltaMs;
        _gauge = remaining <= 0
            ? gauge with { IsLifeOfTheDragonActive = false, LifeOfTheDragonRemainingMs = 0 }
            : gauge with { LifeOfTheDragonRemainingMs = remaining };
    }

    public override long NextTimerBoundaryAtMs(long nowMs) =>
        _gauge is { IsLifeOfTheDragonActive: true, LifeOfTheDragonRemainingMs: > 0 } gauge
            ? nowMs + gauge.LifeOfTheDragonRemainingMs
            : long.MaxValue;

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

    internal static int Read(DragoonGauge gauge, byte slot) => slot switch
    {
        EyeCountSlot => gauge.EyeCount,
        FirstmindsFocusSlot => gauge.FirstmindsFocus,
        LifeActiveSlot => gauge.IsLifeOfTheDragonActive ? 1 : 0,
        LifeRemainingMsSlot => (int)Math.Clamp(gauge.LifeOfTheDragonRemainingMs, 0, MaxLifeDurationMs),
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
            EyeCountSlot => gauge with { EyeCount = (byte)value },
            FirstmindsFocusSlot => gauge with { FirstmindsFocus = (byte)value },
            LifeActiveSlot => gauge with
            {
                IsLifeOfTheDragonActive = value != 0,
                LifeOfTheDragonRemainingMs = value == 0 ? 0 : gauge.LifeOfTheDragonRemainingMs
            },
            _ => gauge with { LifeOfTheDragonRemainingMs = value }
        };
        return true;
    }

    public override JobGaugeModel Clone() => (DragoonGaugeModel)MemberwiseClone();

    private static DragoonGauge Normalize(DragoonGauge gauge)
    {
        var remaining = gauge.IsLifeOfTheDragonActive
            ? Math.Clamp(gauge.LifeOfTheDragonRemainingMs, 0, MaxLifeDurationMs)
            : 0;
        return new DragoonGauge(
            Math.Min(EyeCountCap, gauge.EyeCount),
            Math.Min(FirstmindsFocusCap, gauge.FirstmindsFocus),
            gauge.IsLifeOfTheDragonActive && remaining > 0,
            remaining);
    }
}
