using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Sage.SageJobFacts;

namespace AEAssist4.Jobs.Sage;

/// <summary>每个模拟世界独立持有的蛇胆、蛇刺、均衡状态与蛇胆充能计时。</summary>
internal sealed class SageGaugeModel : JobGaugeModel
{
    internal const byte AddersgallSlot = 0;
    internal const byte AdderstingSlot = 1;
    internal const byte EukrasiaSlot = 2;
    internal const byte AddersgallTimerSlot = 3;

    internal static readonly IReadOnlyList<CustomGaugeFieldMetadata> Fields =
    [
        new(AddersgallSlot, "addersgall", 0, AddersgallCap),
        new(AdderstingSlot, "addersting", 0, AdderstingCap),
        new(EukrasiaSlot, "eukrasia", 0, 1),
        new(AddersgallTimerSlot, "addersgallTimerMs", 0, (int)AddersgallIntervalMs)
    ];

    private SageGauge? _gauge = new SageGauge(0, 0, false, AddersgallIntervalMs);

    public override JobGaugeKind Kind => JobGaugeKind.Sage;
    public override GaugeTimeScope TimeScope => GaugeTimeScope.Timers;
    public override bool TimersRequireCombat => true;
    public override byte MinimumTimerLevel => AddersgallLevel;
    public override IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => Fields;

    public override void SetPayload(in JobGaugePayload payload) =>
        _gauge = payload.Kind == Kind && payload.Sage is { } gauge ? Normalize(gauge) : null;

    public override JobGaugePayload GetPayload() => new(Kind, 1, null) { Sage = _gauge };

    public override void ResetToEmpty()
    {
        if (_gauge.HasValue)
            _gauge = new SageGauge(0, 0, false, AddersgallIntervalMs);
    }

    public override void Apply(in SimulatedGaugeEffect effect) { }

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript)
    {
        if (deltaMs <= 0 || _gauge is not { Addersgall: < AddersgallCap } gauge)
            return;

        var addersgall = gauge.Addersgall;
        var remaining = gauge.AddersgallRemainingMs;
        while (addersgall < AddersgallCap && deltaMs >= remaining)
        {
            deltaMs -= remaining;
            addersgall++;
            remaining = AddersgallIntervalMs;
        }

        _gauge = gauge with
        {
            Addersgall = addersgall,
            AddersgallRemainingMs = addersgall == AddersgallCap ? 0 : Math.Max(0, remaining - deltaMs)
        };
    }

    public override long NextTimerBoundaryAtMs(long nowMs) =>
        _gauge is { Addersgall: < AddersgallCap } gauge ? nowMs + gauge.AddersgallRemainingMs : long.MaxValue;

    public override bool TryReadField(SimulatedGaugeFieldId field, out int value) =>
        TryReadFieldOf(_gauge, field, out value);

    internal static bool TryReadFieldOf(SageGauge? gauge, SimulatedGaugeFieldId field, out int value)
    {
        if (gauge is not { } g)
        {
            value = 0;
            return false;
        }

        switch (field)
        {
            case SimulatedGaugeFieldId.Addersgall:
                value = g.Addersgall;
                return true;
            case SimulatedGaugeFieldId.Addersting:
                value = g.Addersting;
                return true;
            case SimulatedGaugeFieldId.Eukrasia:
                value = g.Eukrasia ? 1 : 0;
                return true;
            case SimulatedGaugeFieldId.AddersgallRemainingMs:
                value = (int)g.AddersgallRemainingMs;
                return true;
            default:
                value = 0;
                return false;
        }
    }

    public override bool TryReadCustomField(byte slot, out int value)
    {
        value = 0;
        if (_gauge is not { } gauge || slot >= Fields.Count)
            return false;
        value = Read(gauge, slot);
        return true;
    }

    internal static int Read(SageGauge gauge, byte slot) => slot switch
    {
        AddersgallSlot => gauge.Addersgall,
        AdderstingSlot => gauge.Addersting,
        EukrasiaSlot => gauge.Eukrasia ? 1 : 0,
        AddersgallTimerSlot => (int)Math.Clamp(gauge.AddersgallRemainingMs, 0, AddersgallIntervalMs),
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    public override bool TryWriteCustomField(byte slot, int value)
    {
        if (_gauge is not { } gauge || slot >= Fields.Count
            || value < Fields[slot].MinValue || value > Fields[slot].MaxValue)
            return false;

        _gauge = slot switch
        {
            AddersgallSlot => Normalize(gauge with { Addersgall = (byte)value }),
            AdderstingSlot => gauge with { Addersting = (byte)value },
            EukrasiaSlot => gauge with { Eukrasia = value != 0 },
            _ => gauge with
            {
                AddersgallRemainingMs = gauge.Addersgall >= AddersgallCap ? 0 : Math.Clamp(value, 0, AddersgallIntervalMs)
            }
        };
        return true;
    }

    public override JobGaugeModel Clone() => (SageGaugeModel)MemberwiseClone();

    private static SageGauge Normalize(SageGauge gauge)
    {
        var addersgall = Math.Min(gauge.Addersgall, AddersgallCap);
        var addersting = Math.Min(gauge.Addersting, AdderstingCap);
        var remaining = addersgall >= AddersgallCap
            ? 0
            : gauge.AddersgallRemainingMs <= 0
                ? AddersgallIntervalMs
                : Math.Min(gauge.AddersgallRemainingMs, AddersgallIntervalMs);
        return new SageGauge(addersgall, addersting, gauge.Eukrasia, remaining);
    }
}
