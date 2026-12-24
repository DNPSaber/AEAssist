using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist4.Jobs.BlackMage;

/// <summary>黑魔法师模拟量谱模型：管理通晓计时、星极火/灵极冰、灵极心、星极魂与悖论槽位。</summary>
internal sealed class BlackMageGaugeModel : JobGaugeModel
{
    internal const byte PolyglotSlot = 0;
    internal const byte UmbralIceSlot = 1;
    internal const byte AstralFireSlot = 2;
    internal const byte UmbralHeartsSlot = 3;
    internal const byte AstralSoulSlot = 4;
    internal const byte ParadoxSlot = 5;

    internal static readonly IReadOnlyList<CustomGaugeFieldMetadata> Fields =
    [
        new(PolyglotSlot, "polyglot", 0, PolyglotCap),
        new(UmbralIceSlot, "umbralIce", 0, ElementStackCap),
        new(AstralFireSlot, "astralFire", 0, ElementStackCap),
        new(UmbralHeartsSlot, "umbralHearts", 0, UmbralHeartCap),
        new(AstralSoulSlot, "astralSoul", 0, AstralSoulCap),
        new(ParadoxSlot, "paradox", 0, 1)
    ];

    private BlackMageGauge? _gauge = default(BlackMageGauge);

    public override JobGaugeKind Kind => JobGaugeKind.BlackMage;
    public override GaugeTimeScope TimeScope => GaugeTimeScope.Timers;
    public override bool TimersRequireCombat => true;
    public override byte MinimumTimerLevel => FoulLevel;
    public override IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => Fields;

    public override void SetPayload(in JobGaugePayload payload) =>
        _gauge = payload.Kind == Kind && payload.BlackMage is { } gauge ? Normalize(gauge) : null;

    public override JobGaugePayload GetPayload() => new(Kind, 1, null) { BlackMage = _gauge };

    public override void ResetToEmpty()
    {
        if (_gauge.HasValue)
            _gauge = default(BlackMageGauge);
    }

    public override void Apply(in SimulatedGaugeEffect effect) { }

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript) =>
        AdvanceTime(deltaMs, nowMs, procSeed, procScript, MaxLevel);

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript, byte playerLevel)
    {
        if (deltaMs <= 0 || _gauge is not { IsEnochianActive: true } gauge)
            return;

        var cap = MaxPolyglotForLevel(playerLevel);
        var polyglot = Math.Min(gauge.PolyglotStacks, cap);
        var remaining = gauge.EnochianRemainingMs > 0 ? gauge.EnochianRemainingMs : EnochianTimerMs;
        while (deltaMs >= remaining)
        {
            deltaMs -= remaining;
            if (polyglot < cap)
                polyglot++;
            remaining = EnochianTimerMs;
        }

        _gauge = gauge with
        {
            PolyglotStacks = polyglot,
            EnochianRemainingMs = Math.Max(1, remaining - deltaMs)
        };
    }

    public override long NextTimerBoundaryAtMs(long nowMs) =>
        _gauge is { IsEnochianActive: true } gauge
            ? nowMs + (gauge.EnochianRemainingMs > 0 ? gauge.EnochianRemainingMs : EnochianTimerMs)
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

    internal static int Read(BlackMageGauge gauge, byte slot) => slot switch
    {
        PolyglotSlot => gauge.PolyglotStacks,
        UmbralIceSlot => gauge.UmbralIceStacks,
        AstralFireSlot => gauge.AstralFireStacks,
        UmbralHeartsSlot => gauge.UmbralHearts,
        AstralSoulSlot => gauge.AstralSoulStacks,
        ParadoxSlot => gauge.IsParadoxActive ? 1 : 0,
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    public override bool TryWriteCustomField(byte slot, int value)
    {
        if (_gauge is not { } gauge || slot >= Fields.Count
            || value < Fields[slot].MinValue || value > Fields[slot].MaxValue)
            return false;

        _gauge = slot switch
        {
            PolyglotSlot => gauge with { PolyglotStacks = (byte)value },
            UmbralIceSlot => value > 0
                ? gauge with
                {
                    UmbralIceStacks = (byte)value,
                    InUmbralIce = true,
                    AstralFireStacks = 0,
                    InAstralFire = false,
                    AstralSoulStacks = 0,
                    IsEnochianActive = true,
                    EnochianRemainingMs = gauge.IsEnochianActive && gauge.EnochianRemainingMs > 0
                        ? gauge.EnochianRemainingMs : EnochianTimerMs
                }
                : gauge with
                {
                    UmbralIceStacks = 0,
                    InUmbralIce = false,
                    IsEnochianActive = gauge.InAstralFire,
                    EnochianRemainingMs = gauge.InAstralFire ? gauge.EnochianRemainingMs : 0
                },
            AstralFireSlot => value > 0
                ? gauge with
                {
                    AstralFireStacks = (byte)value,
                    InAstralFire = true,
                    UmbralIceStacks = 0,
                    InUmbralIce = false,
                    IsEnochianActive = true,
                    EnochianRemainingMs = gauge.IsEnochianActive && gauge.EnochianRemainingMs > 0
                        ? gauge.EnochianRemainingMs : EnochianTimerMs
                }
                : gauge with
                {
                    AstralFireStacks = 0,
                    InAstralFire = false,
                    AstralSoulStacks = 0,
                    IsEnochianActive = gauge.InUmbralIce,
                    EnochianRemainingMs = gauge.InUmbralIce ? gauge.EnochianRemainingMs : 0
                },
            UmbralHeartsSlot => gauge with { UmbralHearts = (byte)value },
            AstralSoulSlot => gauge with { AstralSoulStacks = value },
            _ => gauge with { IsParadoxActive = value != 0 }
        };
        return true;
    }

    public override JobGaugeModel Clone() => (BlackMageGaugeModel)MemberwiseClone();

    private static BlackMageGauge Normalize(BlackMageGauge gauge)
    {
        var ui = Math.Min(gauge.UmbralIceStacks, ElementStackCap);
        var af = ui > 0 ? (byte)0 : Math.Min(gauge.AstralFireStacks, ElementStackCap);
        var enochian = ui > 0 || af > 0;
        return gauge with
        {
            PolyglotStacks = Math.Min(gauge.PolyglotStacks, PolyglotCap),
            UmbralIceStacks = ui,
            AstralFireStacks = af,
            UmbralHearts = Math.Min(gauge.UmbralHearts, UmbralHeartCap),
            AstralSoulStacks = af > 0 ? Math.Clamp(gauge.AstralSoulStacks, 0, AstralSoulCap) : 0,
            InUmbralIce = ui > 0,
            InAstralFire = af > 0,
            IsEnochianActive = enochian,
            EnochianRemainingMs = enochian
                ? (gauge.EnochianRemainingMs > 0 ? Math.Min(gauge.EnochianRemainingMs, EnochianTimerMs) : EnochianTimerMs)
                : 0
        };
    }
}
