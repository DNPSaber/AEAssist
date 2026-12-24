using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.WhiteMage.WhiteMageJobFacts;

namespace AEAssist4.Jobs.WhiteMage;

/// <summary>每个模拟世界独立持有的治疗百合、血百合和充能计时。</summary>
internal sealed class WhiteMageGaugeModel : JobGaugeModel
{
    private WhiteMageGauge? _gauge = new WhiteMageGauge(0, 0, LilyIntervalMs);

    public override JobGaugeKind Kind => JobGaugeKind.WhiteMage;
    public override GaugeTimeScope TimeScope => GaugeTimeScope.Timers;
    public override bool TimersRequireCombat => true;
    public override byte MinimumTimerLevel => LilyLevel;

    public override void SetPayload(in JobGaugePayload payload) =>
        _gauge = payload.Kind == Kind && payload.WhiteMage is { } gauge ? Normalize(gauge) : null;

    public override JobGaugePayload GetPayload() => new(Kind, 1, null) { WhiteMage = _gauge };

    public override void ResetToEmpty()
    {
        if (_gauge.HasValue)
            _gauge = new(0, 0, LilyIntervalMs);
    }

    public override void Apply(in SimulatedGaugeEffect effect)
    {
        if (_gauge is not { } gauge)
            return;

        switch (effect.Field.Id)
        {
            case SimulatedGaugeFieldId.HealingLily:
                _gauge = Normalize(gauge with { Lily = Change(gauge.Lily, effect) });
                break;
            case SimulatedGaugeFieldId.BloodLily:
                _gauge = gauge with { BloodLily = Change(gauge.BloodLily, effect) };
                break;
        }
    }

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript)
    {
        if (deltaMs <= 0 || _gauge is not { Lily: < LilyCap } gauge)
            return;

        var lily = gauge.Lily;
        var remaining = gauge.LilyRemainingMs;
        while (lily < LilyCap && deltaMs >= remaining)
        {
            deltaMs -= remaining;
            lily++;
            remaining = LilyIntervalMs;
        }

        _gauge = gauge with { Lily = lily, LilyRemainingMs = lily == LilyCap ? 0 : remaining - deltaMs };
    }

    public override long NextTimerBoundaryAtMs(long nowMs) =>
        _gauge is { Lily: < LilyCap } gauge ? nowMs + gauge.LilyRemainingMs : long.MaxValue;

    public override bool TryReadField(SimulatedGaugeFieldId field, out int value) => TryReadFieldOf(_gauge, field, out value);

    internal static bool TryReadFieldOf(WhiteMageGauge? gauge, SimulatedGaugeFieldId field, out int value)
    {
        value = field switch
        {
            SimulatedGaugeFieldId.HealingLily => gauge?.Lily ?? -1,
            SimulatedGaugeFieldId.BloodLily => gauge?.BloodLily ?? -1,
            SimulatedGaugeFieldId.LilyRemainingMs => (int?)gauge?.LilyRemainingMs ?? -1,
            _ => -1
        };
        if (value >= 0)
            return true;

        value = 0;
        return false;
    }

    public override JobGaugeModel Clone() => (WhiteMageGaugeModel)MemberwiseClone();

    private static byte Change(byte current, in SimulatedGaugeEffect effect) =>
        (byte)Math.Clamp(effect.Kind == SimulatedGaugeEffectKind.Add ? current + effect.Delta : effect.Value, 0, LilyCap);

    private static WhiteMageGauge Normalize(WhiteMageGauge gauge) =>
        new(Math.Min(gauge.Lily, LilyCap), Math.Min(gauge.BloodLily, LilyCap),
            gauge.Lily >= LilyCap ? 0 : gauge.LilyRemainingMs <= 0 ? LilyIntervalMs : Math.Min(gauge.LilyRemainingMs, LilyIntervalMs));
}
