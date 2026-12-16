using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;

namespace AEAssist4.Jobs.DarkKnight;

/// <summary>每个模拟世界独立持有的暗血、暗技、暗黑、掠影与血乱连击段位。</summary>
internal sealed class DarkKnightGaugeModel : JobGaugeModel
{
    internal const byte BloodSlot = 0;
    internal const byte HasDarkArtsSlot = 1;
    internal const byte DarksideRemainingMsSlot = 2;
    internal const byte ShadowRemainingMsSlot = 3;
    internal const byte DeliriumStepSlot = 4;

    internal static readonly SimulatedGaugeField BloodComboEffectField = new(SimulatedGaugeFieldId.None, "blood");

    internal static readonly IReadOnlyList<CustomGaugeFieldMetadata> Fields =
    [
        new(BloodSlot, "blood", 0, BloodCap),
        new(HasDarkArtsSlot, "hasDarkArts", 0, 1),
        new(DarksideRemainingMsSlot, "darksideRemainingMs", 0, (int)DarksideMaxMs),
        new(ShadowRemainingMsSlot, "shadowRemainingMs", 0, (int)ShadowMaxMs),
        new(DeliriumStepSlot, "deliriumStep", 0, 2)
    ];

    private DarkKnightGauge? _gauge = default(DarkKnightGauge);

    public override JobGaugeKind Kind => JobGaugeKind.DarkKnight;
    public override GaugeTimeScope TimeScope => GaugeTimeScope.Timers;
    public override IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => Fields;

    public override void SetPayload(in JobGaugePayload payload) =>
        _gauge = payload.Kind == Kind && payload.DarkKnight is { } gauge
            ? gauge with
            {
                Blood = Math.Min(BloodCap, gauge.Blood),
                DarksideRemainingMs = Math.Clamp(gauge.DarksideRemainingMs, 0L, DarksideMaxMs),
                ShadowRemainingMs = Math.Clamp(gauge.ShadowRemainingMs, 0L, ShadowMaxMs),
                DeliriumStep = (byte)gauge.DeliriumStep <= 2 ? gauge.DeliriumStep : DarkKnightDeliriumStep.ScarletDelirium
            }
            : null;

    public override JobGaugePayload GetPayload() => new(Kind, 1, null) { DarkKnight = _gauge };

    public override void ResetToEmpty()
    {
        if (_gauge.HasValue)
            _gauge = default(DarkKnightGauge);
    }

    public override void Apply(in SimulatedGaugeEffect effect)
    {
        if (_gauge is not { } gauge || !string.Equals(effect.Field.Name, "blood", StringComparison.Ordinal))
            return;

        var nextBlood = effect.Kind == SimulatedGaugeEffectKind.Add ? gauge.Blood + effect.Delta : effect.Value;
        _gauge = gauge with { Blood = (byte)Math.Clamp(nextBlood, 0, BloodCap) };
    }

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript)
    {
        if (_gauge is not { } gauge || deltaMs <= 0)
            return;

        var darkside = Math.Max(0L, gauge.DarksideRemainingMs - deltaMs);
        var shadow = Math.Max(0L, gauge.ShadowRemainingMs - deltaMs);
        if (darkside == gauge.DarksideRemainingMs && shadow == gauge.ShadowRemainingMs)
            return;

        _gauge = gauge with { DarksideRemainingMs = darkside, ShadowRemainingMs = shadow };
    }

    public override long NextTimerBoundaryAtMs(long nowMs)
    {
        if (_gauge is not { } gauge)
            return long.MaxValue;

        var next = long.MaxValue;
        if (gauge.DarksideRemainingMs > 0)
            next = Math.Min(next, nowMs + gauge.DarksideRemainingMs);
        if (gauge.ShadowRemainingMs > 0)
            next = Math.Min(next, nowMs + gauge.ShadowRemainingMs);
        return next;
    }

    public override bool TryReadField(SimulatedGaugeFieldId field, out int value) =>
        TryRead(_gauge, field, out value);

    internal static bool TryRead(DarkKnightGauge? gauge, SimulatedGaugeFieldId field, out int value)
    {
        value = 0;
        if (field != SimulatedGaugeFieldId.DarksideRemainingMs || gauge is not { } reading)
            return false;
        value = (int)Math.Min(int.MaxValue, reading.DarksideRemainingMs);
        return true;
    }

    public override bool TryReadCustomField(byte slot, out int value)
    {
        value = 0;
        if (_gauge is not { } gauge || slot >= Fields.Count)
            return false;
        value = (int)Read(gauge, slot);
        return true;
    }

    internal static long Read(DarkKnightGauge gauge, byte slot) => slot switch
    {
        BloodSlot => gauge.Blood,
        HasDarkArtsSlot => gauge.HasDarkArts ? 1L : 0L,
        DarksideRemainingMsSlot => gauge.DarksideRemainingMs,
        ShadowRemainingMsSlot => gauge.ShadowRemainingMs,
        DeliriumStepSlot => (byte)gauge.DeliriumStep,
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    public override bool TryWriteCustomField(byte slot, int value)
    {
        if (_gauge is not { } gauge || slot >= Fields.Count
            || value < Fields[slot].MinValue || value > Fields[slot].MaxValue)
            return false;

        _gauge = slot switch
        {
            BloodSlot => gauge with { Blood = (byte)value },
            HasDarkArtsSlot => gauge with { HasDarkArts = value != 0 },
            DarksideRemainingMsSlot => gauge with { DarksideRemainingMs = value },
            ShadowRemainingMsSlot => gauge with { ShadowRemainingMs = value },
            _ => gauge with { DeliriumStep = (DarkKnightDeliriumStep)value }
        };
        return true;
    }

    public override JobGaugeModel Clone() => (DarkKnightGaugeModel)MemberwiseClone();
}
