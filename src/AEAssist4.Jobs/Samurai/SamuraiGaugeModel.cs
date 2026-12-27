using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist4.Jobs.Samurai;

/// <summary>每个模拟世界的武士剑气、剑压、雪月花闪与燕回返状态。比特位与客户端载荷一致。</summary>
internal sealed class SamuraiGaugeModel : JobGaugeModel
{
    internal const byte KenkiSlot = 0;
    internal const byte MeditationSlot = 1;
    internal const byte SenSlot = 2;
    internal const byte KaeshiSlot = 3;

    internal static readonly IReadOnlyList<CustomGaugeFieldMetadata> Fields =
    [
        new(KenkiSlot, "kenki", 0, KenkiCap),
        new(MeditationSlot, "meditation", 0, MeditationCap),
        new(SenSlot, "sen", 0, 7),
        new(KaeshiSlot, "kaeshi", 0, 4)
    ];

    /// <summary>默想引导开始信号（由动作表 GaugeEffects 发出；模拟器不改变通用动作表即可建模每跳/打断）。</summary>
    internal static readonly SimulatedGaugeEffect MeditateChannelStartEffect =
        new(SimulatedGaugeEffectKind.Set, SimulatedGaugeField.None, (int)Meditate.CanonicalId, 0, 0);

    private SamuraiGauge? _gauge = default(SamuraiGauge);
    private bool _meditatePendingStart;
    private bool _meditateActive;
    private long _meditateStartedAtMs;
    private long _meditateNextTickAtMs;
    private int _meditateTicksDelivered;

    public override JobGaugeKind Kind => JobGaugeKind.Samurai;
    public override IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => Fields;
    public override GaugeTimeScope TimeScope => GaugeTimeScope.Timers;
    public override bool TimersRequireCombat => true;
    public override byte MinimumTimerLevel => MeditateLevel;

    public override void SetPayload(in JobGaugePayload payload) =>
        _gauge = payload.Kind == Kind && payload.Samurai is { } gauge
            ? new SamuraiGauge(
                Math.Min(KenkiCap, gauge.Kenki),
                Math.Min(MeditationCap, gauge.MeditationStacks),
                (SamuraiSen)((byte)gauge.Sen & 7),
                (byte)gauge.Kaeshi <= 4 ? gauge.Kaeshi : SamuraiKaeshi.None)
            : null;

    public override JobGaugePayload GetPayload() => new(Kind, 1, null) { Samurai = _gauge };

    public override void ResetToEmpty()
    {
        if (_gauge.HasValue)
            _gauge = default(SamuraiGauge);
        _meditatePendingStart = false;
        _meditateActive = false;
        _meditateTicksDelivered = 0;
    }

    public override void Apply(in SimulatedGaugeEffect effect)
    {
        if (effect.Kind == SimulatedGaugeEffectKind.Set
            && effect.Field.Id == SimulatedGaugeFieldId.None
            && effect.Value == (int)Meditate.CanonicalId)
        {
            // 默想开始引导：下一段推进起按 3s 跳点结算；重复执行刷新引导起点。
            _meditatePendingStart = true;
            _meditateActive = false;
            _meditateTicksDelivered = 0;
        }
    }

    public override void OnPlayerStatusRemoved(uint statusId, byte level)
    {
        if (statusId == MeditateStatus)
        {
            // 动作打断、移动取消或 15s 到期：立即停止后续跳点（不补发）。
            _meditatePendingStart = false;
            _meditateActive = false;
        }
    }

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript) =>
        AdvanceTime(deltaMs, nowMs, procSeed, procScript, MaxLevel);

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript, byte playerLevel)
    {
        if (!_meditateActive)
        {
            if (!_meditatePendingStart)
                return;
            _meditatePendingStart = false;
            _meditateActive = true;
            _meditateStartedAtMs = nowMs - deltaMs;
            _meditateNextTickAtMs = _meditateStartedAtMs + MeditateTickIntervalMs;
            _meditateTicksDelivered = 0;
        }

        if (_gauge is not { } gauge || playerLevel < MeditateLevel)
        {
            _meditateActive = false;
            return;
        }

        while (_meditateActive
            && _meditateTicksDelivered < MeditateMaxTicks
            && nowMs >= _meditateNextTickAtMs)
        {
            var kenki = (byte)Math.Min(KenkiCap, gauge.Kenki + MeditateKenkiPerTick);
            var meditation = (byte)Math.Min(MeditationCap, gauge.MeditationStacks + MeditateMeditationPerTick);
            gauge = gauge with { Kenki = kenki, MeditationStacks = meditation };
            _meditateTicksDelivered++;
            _meditateNextTickAtMs += MeditateTickIntervalMs;
            if (_meditateTicksDelivered >= MeditateMaxTicks)
            {
                _meditateActive = false;
                break;
            }
        }

        _gauge = gauge;
    }

    public override bool TryReadField(SimulatedGaugeFieldId field, out int value) =>
        TryReadFieldOf(_gauge, field, out value);

    internal static bool TryReadFieldOf(SamuraiGauge? gauge, SimulatedGaugeFieldId field, out int value)
    {
        if (gauge is not { } g)
        {
            value = 0;
            return false;
        }

        switch (field)
        {
            case SimulatedGaugeFieldId.Kenki:
                value = g.Kenki;
                return true;
            case SimulatedGaugeFieldId.Meditation:
                value = g.MeditationStacks;
                return true;
            case SimulatedGaugeFieldId.Sen:
                value = (byte)g.Sen;
                return true;
            case SimulatedGaugeFieldId.Kaeshi:
                value = (byte)g.Kaeshi;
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

    internal static byte Read(SamuraiGauge gauge, byte slot) => slot switch
    {
        KenkiSlot => gauge.Kenki,
        MeditationSlot => gauge.MeditationStacks,
        SenSlot => (byte)gauge.Sen,
        KaeshiSlot => (byte)gauge.Kaeshi,
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    public override bool TryWriteCustomField(byte slot, int value)
    {
        if (_gauge is not { } gauge || slot >= Fields.Count
            || value < Fields[slot].MinValue || value > Fields[slot].MaxValue)
            return false;

        _gauge = slot switch
        {
            KenkiSlot => gauge with { Kenki = (byte)value },
            MeditationSlot => gauge with { MeditationStacks = (byte)value },
            SenSlot => gauge with { Sen = (SamuraiSen)value },
            _ => gauge with { Kaeshi = (SamuraiKaeshi)value }
        };
        return true;
    }

    public override JobGaugeModel Clone() => (SamuraiGaugeModel)MemberwiseClone();
}
