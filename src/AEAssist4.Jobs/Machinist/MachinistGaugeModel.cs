using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Jobs.Machinist;

/// <summary>模拟机工的两条量谱、过热层数和人偶计时。</summary>
internal sealed class MachinistGaugeModel : JobGaugeModel
{
    /// <summary>量谱载荷结构版本；契约固定为 1，本包自带这份常量，不依赖模拟世界。</summary>
    private const int PayloadSchemaVersion = 1;

    private MachinistGauge? _gauge = new MachinistGauge();
    private int _overheatStacks;
    private int _pendingChargeAdvances;

    public override JobGaugeKind Kind => JobGaugeKind.Machinist;
    public override GaugeTimeScope TimeScope => GaugeTimeScope.Timers;

    public override void SetPayload(in JobGaugePayload payload)
    {
        _gauge = payload.Machinist;
        _overheatStacks = _gauge is { IsOverheated: true } ? MachinistJobFacts.OverheatStacks : 0;
        _pendingChargeAdvances = 0;
    }

    public override JobGaugePayload GetPayload() => new(Kind, PayloadSchemaVersion, null) { Machinist = _gauge };

    public override void ResetToEmpty()
    {
        if (_gauge.HasValue)
            _gauge = default(MachinistGauge);
        _overheatStacks = 0;
        _pendingChargeAdvances = 0;
    }

    public override void Apply(in SimulatedGaugeEffect effect)
    {
        if (_gauge is not { } g)
            return;
        switch (effect.Field.Id)
        {
            case SimulatedGaugeFieldId.Heat:
                _gauge = g with { Heat = GaugeValue(g.Heat, effect) };
                break;
            case SimulatedGaugeFieldId.Battery:
                _gauge = g with { Battery = GaugeValue(g.Battery, effect) };
                break;
            case SimulatedGaugeFieldId.Overheat when effect.Kind == SimulatedGaugeEffectKind.Set:
                _overheatStacks = Math.Clamp(effect.Value, 0, MachinistJobFacts.OverheatStacks);
                _gauge = g with { IsOverheated = _overheatStacks > 0, OverheatRemainingMs = effect.DurationMs };
                break;
            case SimulatedGaugeFieldId.Overheat when effect.Kind == SimulatedGaugeEffectKind.Add && _overheatStacks > 0:
                _overheatStacks = Math.Clamp(_overheatStacks + effect.Delta, 0, MachinistJobFacts.OverheatStacks);
                _pendingChargeAdvances = effect.SuppressRecastAdvance ? 0 : 2;
                _gauge = g with
                {
                    IsOverheated = _overheatStacks > 0,
                    OverheatRemainingMs = _overheatStacks > 0 ? g.OverheatRemainingMs : 0
                };
                break;
            case SimulatedGaugeFieldId.RobotActive when effect.Kind == SimulatedGaugeEffectKind.Set:
                // 只有召唤消耗电量。超档不影响召唤后重新积攒的电量和本轮召唤记录。
                _gauge = g with
                {
                    IsRobotActive = effect.Value != 0,
                    RobotRemainingMs = effect.Value != 0 ? effect.DurationMs : 0,
                    LastSummonBatteryPower = effect.Value != 0 ? g.Battery : g.LastSummonBatteryPower,
                    Battery = effect.Value != 0 ? (byte)0 : g.Battery
                };
                break;
        }
    }

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript)
    {
        if (deltaMs <= 0 || _gauge is not { } g)
            return;
        var heat = Math.Max(0, g.OverheatRemainingMs - deltaMs);
        var robot = Math.Max(0, g.RobotRemainingMs - deltaMs);
        if (heat == 0)
            _overheatStacks = 0;
        _gauge = g with { OverheatRemainingMs = heat, IsOverheated = heat > 0, RobotRemainingMs = robot, IsRobotActive = robot > 0 };
    }

    public override long NextTimerBoundaryAtMs(long nowMs)
    {
        if (_gauge is not { } g)
            return long.MaxValue;

        var next = long.MaxValue;
        if (g.OverheatRemainingMs > 0)
            next = Math.Min(next, nowMs + g.OverheatRemainingMs);
        if (g.RobotRemainingMs > 0)
            next = Math.Min(next, nowMs + g.RobotRemainingMs);
        return next;
    }

    public override bool TryTakeRecastAdvance(out ushort recastGroup, out long advanceMs)
    {
        recastGroup = _pendingChargeAdvances switch
        {
            2 => MachinistJobFacts.DoubleCheckGroup,
            1 => MachinistJobFacts.CheckmateGroup,
            _ => 0
        };
        advanceMs = recastGroup == 0 ? 0 : MachinistJobFacts.BlazingRecastAdvanceMs;
        if (recastGroup == 0)
            return false;
        _pendingChargeAdvances--;
        return true;
    }

    public override bool TryReadField(SimulatedGaugeFieldId field, out int value) => TryReadFieldOf(_gauge, field, out value);

    public static bool TryReadFieldOf(MachinistGauge? gauge, SimulatedGaugeFieldId field, out int value)
    {
        value = 0;
        if (gauge is not { } g)
            return false;
        switch (field)
        {
            case SimulatedGaugeFieldId.Heat: value = g.Heat; return true;
            case SimulatedGaugeFieldId.Battery: value = g.Battery; return true;
            case SimulatedGaugeFieldId.Overheat: value = g.IsOverheated ? 1 : 0; return true;
            case SimulatedGaugeFieldId.RobotActive: value = g.IsRobotActive ? 1 : 0; return true;
            default: return false;
        }
    }

    public override JobGaugeModel Clone() => (MachinistGaugeModel)MemberwiseClone();

    private static byte GaugeValue(byte current, in SimulatedGaugeEffect effect)
        => (byte)Math.Clamp(effect.Kind == SimulatedGaugeEffectKind.Add ? current + effect.Delta : effect.Value, 0, MachinistJobFacts.GaugeMax);
}
