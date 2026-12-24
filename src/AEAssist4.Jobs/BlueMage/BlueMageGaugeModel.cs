using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlueMage.BlueMageJobFacts;

namespace AEAssist4.Jobs.BlueMage;

/// <summary>
/// 青魔法师无游戏侧职业量谱（<see cref="JobGaugePayload.HasSlotForKind"/> 恒为 false）；
/// 本模型仅维护模拟世界内的月之笛后遗症（狂战士化的副作用）相对倒计时，不依赖绝对时钟截断。
/// </summary>
internal sealed class BlueMageGaugeModel : JobGaugeModel
{
    internal const byte WaningDelaySlot = 0;
    internal const byte WaningRemainingSlot = 1;

    internal static readonly IReadOnlyList<CustomGaugeFieldMetadata> Fields =
    [
        new(WaningDelaySlot, "waningDelayMs", 0, WaxingNocturneDurationMs),
        new(WaningRemainingSlot, "waningRemainingMs", 0, WaningNocturneDurationMs)
    ];

    private long _waningDelayMs;
    private long _waningRemainingMs;

    public override JobGaugeKind Kind => JobGaugeKind.BlueMage;
    public override GaugeTimeScope TimeScope => GaugeTimeScope.Timers;
    public override IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => Fields;

    public override void SetPayload(in JobGaugePayload payload)
    {
        // 青魔在游戏侧没有量谱分区，忽略外部载荷写入。
    }

    public override JobGaugePayload GetPayload() => new(JobGaugeKind.BlueMage, 1, null);

    public override void ResetToEmpty()
    {
        _waningDelayMs = 0;
        _waningRemainingMs = 0;
    }

    public override void Apply(in SimulatedGaugeEffect effect) { }

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript)
    {
        if (deltaMs <= 0 || (_waningDelayMs <= 0 && _waningRemainingMs <= 0))
            return;

        if (_waningDelayMs > 0)
        {
            if (deltaMs < _waningDelayMs)
            {
                _waningDelayMs -= deltaMs;
                return;
            }

            deltaMs -= _waningDelayMs;
            _waningDelayMs = 0;
        }

        if (_waningRemainingMs > 0)
            _waningRemainingMs = Math.Max(0L, _waningRemainingMs - deltaMs);
    }

    public override long NextTimerBoundaryAtMs(long nowMs)
    {
        if (_waningDelayMs > 0)
            return nowMs + _waningDelayMs;
        if (_waningRemainingMs > 0)
            return nowMs + _waningRemainingMs;
        return long.MaxValue;
    }

    public override bool TryReadField(SimulatedGaugeFieldId field, out int value)
    {
        value = 0;
        return false;
    }

    public override bool TryReadCustomField(byte slot, out int value)
    {
        switch (slot)
        {
            case WaningDelaySlot:
                value = (int)Math.Clamp(_waningDelayMs, 0L, WaxingNocturneDurationMs);
                return true;
            case WaningRemainingSlot:
                value = (int)Math.Clamp(_waningRemainingMs, 0L, WaningNocturneDurationMs);
                return true;
            default:
                value = 0;
                return false;
        }
    }

    public override bool TryWriteCustomField(byte slot, int value)
    {
        switch (slot)
        {
            case WaningDelaySlot:
                _waningDelayMs = Math.Clamp(value, 0, WaxingNocturneDurationMs);
                return true;
            case WaningRemainingSlot:
                _waningRemainingMs = Math.Clamp(value, 0, WaningNocturneDurationMs);
                return true;
            default:
                return false;
        }
    }

    public override JobGaugeModel Clone() => (BlueMageGaugeModel)MemberwiseClone();
}
