using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist4.Jobs.Monk;

/// <summary>每个模拟世界独立持有的武僧斗气、兽形查克拉、命轮、功力与必杀技计时模型。</summary>
internal sealed class MonkGaugeModel : JobGaugeModel
{
    internal const byte ChakraSlot = 0;
    internal const byte BeastChakra1Slot = 1;
    internal const byte BeastChakra2Slot = 2;
    internal const byte BeastChakra3Slot = 3;
    internal const byte NadiSlot = 4;
    internal const byte OpoOpoFurySlot = 5;
    internal const byte RaptorFurySlot = 6;
    internal const byte CoeurlFurySlot = 7;
    internal const byte BlitzRemainingMsSlot = 8;

    internal static readonly IReadOnlyList<CustomGaugeFieldMetadata> Fields =
    [
        new(ChakraSlot, "chakra", 0, BrotherhoodChakraCap),
        new(BeastChakra1Slot, "beastChakra1", 0, 3),
        new(BeastChakra2Slot, "beastChakra2", 0, 3),
        new(BeastChakra3Slot, "beastChakra3", 0, 3),
        new(NadiSlot, "nadi", 0, 3),
        new(OpoOpoFurySlot, "opoOpoFury", 0, OpoOpoFuryCap),
        new(RaptorFurySlot, "raptorFury", 0, RaptorFuryCap),
        new(CoeurlFurySlot, "coeurlFury", 0, CoeurlFuryCap),
        new(BlitzRemainingMsSlot, "blitzRemainingMs", 0, BlitzDurationMs)
    ];

    private MonkGauge? _gauge = default(MonkGauge);

    public override JobGaugeKind Kind => JobGaugeKind.Monk;
    public override GaugeTimeScope TimeScope => GaugeTimeScope.Timers;
    public override IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => Fields;

    public override void SetPayload(in JobGaugePayload payload) =>
        _gauge = payload.Kind == Kind && payload.Monk is { } gauge
            ? Normalize(gauge)
            : null;

    public override JobGaugePayload GetPayload() => new(Kind, 1, null) { Monk = _gauge };

    public override void ResetToEmpty()
    {
        if (_gauge.HasValue)
            _gauge = default(MonkGauge);
    }

    public override void Apply(in SimulatedGaugeEffect effect) { }

    public override void OnPlayerStatusRemoved(uint statusId, byte level)
    {
        if (statusId == MeditativeBrotherhoodStatus && _gauge is { } gauge && gauge.Chakra > ChakraCap)
            _gauge = gauge with { Chakra = ChakraCap };
    }

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript)
    {
        if (deltaMs <= 0 || _gauge is not { BlitzRemainingMs: > 0 } g)
            return;

        var remaining = Math.Max(0L, g.BlitzRemainingMs - deltaMs);
        _gauge = remaining > 0
            ? g with { BlitzRemainingMs = remaining }
            : g with
            {
                BlitzRemainingMs = 0,
                BeastChakra1 = MonkBeastChakra.None,
                BeastChakra2 = MonkBeastChakra.None,
                BeastChakra3 = MonkBeastChakra.None
            };
    }

    public override long NextTimerBoundaryAtMs(long nowMs) =>
        _gauge is { BlitzRemainingMs: > 0 and var rem } ? nowMs + rem : long.MaxValue;

    public override bool TryReadField(SimulatedGaugeFieldId field, out int value) =>
        TryReadFieldOf(_gauge, field, out value);

    internal static bool TryReadFieldOf(MonkGauge? gauge, SimulatedGaugeFieldId field, out int value)
    {
        if (gauge is { } g && field == SimulatedGaugeFieldId.MonkNadi)
        {
            value = (byte)g.Nadi;
            return true;
        }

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

    internal static int Read(MonkGauge gauge, byte slot) => slot switch
    {
        ChakraSlot => Math.Min(gauge.Chakra, BrotherhoodChakraCap),
        BeastChakra1Slot => (byte)gauge.BeastChakra1,
        BeastChakra2Slot => (byte)gauge.BeastChakra2,
        BeastChakra3Slot => (byte)gauge.BeastChakra3,
        NadiSlot => (byte)gauge.Nadi & 0x3,
        OpoOpoFurySlot => Math.Clamp(gauge.OpoOpoFury, 0, OpoOpoFuryCap),
        RaptorFurySlot => Math.Clamp(gauge.RaptorFury, 0, RaptorFuryCap),
        CoeurlFurySlot => Math.Clamp(gauge.CoeurlFury, 0, CoeurlFuryCap),
        BlitzRemainingMsSlot => (int)Math.Clamp(gauge.BlitzRemainingMs, 0L, BlitzDurationMs),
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
            ChakraSlot => gauge with { Chakra = (byte)value },
            BeastChakra1Slot => gauge with { BeastChakra1 = (MonkBeastChakra)value },
            BeastChakra2Slot => gauge with { BeastChakra2 = (MonkBeastChakra)value },
            BeastChakra3Slot => gauge with { BeastChakra3 = (MonkBeastChakra)value },
            NadiSlot => gauge with { Nadi = (MonkNadi)(value & 0x3) },
            OpoOpoFurySlot => gauge with { OpoOpoFury = value },
            RaptorFurySlot => gauge with { RaptorFury = value },
            CoeurlFurySlot => gauge with { CoeurlFury = value },
            _ => gauge with { BlitzRemainingMs = value }
        };
        return true;
    }

    public override JobGaugeModel Clone() => (MonkGaugeModel)MemberwiseClone();

    private static MonkGauge Normalize(MonkGauge gauge) =>
        new(
            Math.Min(BrotherhoodChakraCap, gauge.Chakra),
            Enum.IsDefined(gauge.BeastChakra1) ? gauge.BeastChakra1 : MonkBeastChakra.None,
            Enum.IsDefined(gauge.BeastChakra2) ? gauge.BeastChakra2 : MonkBeastChakra.None,
            Enum.IsDefined(gauge.BeastChakra3) ? gauge.BeastChakra3 : MonkBeastChakra.None,
            (MonkNadi)((byte)gauge.Nadi & 0x3),
            Math.Clamp(gauge.OpoOpoFury, 0, OpoOpoFuryCap),
            Math.Clamp(gauge.RaptorFury, 0, RaptorFuryCap),
            Math.Clamp(gauge.CoeurlFury, 0, CoeurlFuryCap),
            Math.Clamp(gauge.BlitzRemainingMs, 0L, BlitzDurationMs));
}
