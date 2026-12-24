using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist4.Jobs.Summoner;

/// <summary>召唤师各模拟世界独立持有的以太之魂、以太流、召唤计时与宝石就绪掩码。</summary>
internal sealed class SummonerGaugeModel : JobGaugeModel
{
    internal const byte AttunementSlot = 0;
    internal const byte AttunementTypeSlot = 1;
    internal const byte AetherflowSlot = 2;
    internal const byte SummonRemainingMsSlot = 3;
    internal const byte ReadyMaskSlot = 4;

    internal const int BahamutReadyBit = 1 << 0;
    internal const int PhoenixReadyBit = 1 << 1;
    internal const int IfritReadyBit = 1 << 2;
    internal const int TitanReadyBit = 1 << 3;
    internal const int GarudaReadyBit = 1 << 4;

    internal static readonly IReadOnlyList<CustomGaugeFieldMetadata> Fields =
    [
        new(AttunementSlot, "attunement", 0, MaxAttunementCap),
        new(AttunementTypeSlot, "attunementType", 0, (int)SummonerAttunement.Garuda),
        new(AetherflowSlot, "aetherflow", 0, AetherflowCap),
        new(SummonRemainingMsSlot, "summonRemainingMs", 0, MaxSummonRemainingMs),
        new(ReadyMaskSlot, "readyMask", 0, 31)
    ];

    internal enum ActiveDemiKind : byte
    {
        None = 0,
        Aethercharge = 1,
        DreadwyrmTrance = 2,
        Bahamut = 3,
        Phoenix = 4,
        SolarBahamut = 5
    }

    // 7.x Lv100 亚灵神循环步进：0=烈日巴哈姆特, 1=巴哈姆特, 2=烈日巴哈姆特, 3=不死鸟。
    internal byte DemiCycleStep;
    internal ActiveDemiKind ActiveDemi;
    internal bool CanDeathflare;
    internal bool CanEnkindle;
    internal bool CanSunflare;
    internal bool CanRekindle;

    private SummonerGauge? _gauge = CreateDefaultGauge();

    public override JobGaugeKind Kind => JobGaugeKind.Summoner;
    public override GaugeTimeScope TimeScope => GaugeTimeScope.Timers;
    public override bool TimersRequireCombat => false;
    public override byte MinimumTimerLevel => 1;
    public override IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => Fields;

    public override void SetPayload(in JobGaugePayload payload)
    {
        if (payload.Kind != Kind || payload.Summoner is not { } gauge)
        {
            _gauge = null;
            DemiCycleStep = 0;
            ActiveDemi = ActiveDemiKind.None;
            CanDeathflare = false;
            CanEnkindle = false;
            CanSunflare = false;
            CanRekindle = false;
            return;
        }

        _gauge = Normalize(gauge);
        if (gauge.SummonRemainingMs <= 0)
        {
            DemiCycleStep = gauge.IsPhoenixReady ? (byte)3 : (byte)0;
            ActiveDemi = ActiveDemiKind.None;
            CanDeathflare = false;
            CanEnkindle = false;
            CanSunflare = false;
            CanRekindle = false;
        }
        else
        {
            // ApplyDemiSummon 结算约定：巴哈姆特置 IsPhoenixReady=true 且步进 2，不死鸟置 IsPhoenixReady=false 且步进 0。
            DemiCycleStep = gauge.IsPhoenixReady ? (byte)2 : (byte)0;
            ActiveDemi = gauge.IsPhoenixReady ? ActiveDemiKind.Bahamut : ActiveDemiKind.Phoenix;
            CanEnkindle = true;
            CanDeathflare = gauge.IsPhoenixReady;
            CanRekindle = !gauge.IsPhoenixReady;
            CanSunflare = false;
        }
    }

    public override JobGaugePayload GetPayload() => new(Kind, 1, null) { Summoner = _gauge };

    public override void ResetToEmpty()
    {
        if (_gauge.HasValue)
            _gauge = CreateDefaultGauge();
        DemiCycleStep = 0;
        ActiveDemi = ActiveDemiKind.None;
        CanDeathflare = false;
        CanEnkindle = false;
        CanSunflare = false;
        CanRekindle = false;
    }

    public override void Apply(in SimulatedGaugeEffect effect)
    {
        if (_gauge is not { } gauge || effect.Kind != SimulatedGaugeEffectKind.Set)
            return;

        switch (effect.Field.Id)
        {
            case SimulatedGaugeFieldId.SummonerReturnSummon:
                _gauge = gauge with
                {
                    ReturnSummon = (SummonerPet)effect.Value,
                    ReturnSummonGlam = SummonerPetGlam.Carbuncle,
                    HasPet = effect.Value != 0
                };
                break;

            case SimulatedGaugeFieldId.SummonerDemiTrigger:
                ApplyDemiSummon(gauge, (uint)effect.Value);
                break;

            case SimulatedGaugeFieldId.SummonerDemiAbilityConsume:
                switch ((uint)effect.Value)
                {
                    case 3582:
                        CanDeathflare = false;
                        break;
                    case 7429:
                    case 16516:
                    case 36998:
                        CanEnkindle = false;
                        break;
                    case 36996:
                        CanSunflare = false;
                        break;
                    case 25830:
                        CanRekindle = false;
                        break;
                }
                break;
        }
    }

    private void ApplyDemiSummon(SummonerGauge gauge, uint actionId)
    {
        CanDeathflare = false;
        CanEnkindle = false;
        CanSunflare = false;
        CanRekindle = false;
        var bahamutReady = gauge.IsBahamutReady;
        var phoenixReady = gauge.IsPhoenixReady;

        switch (actionId)
        {
            case 25800:
                ActiveDemi = ActiveDemiKind.Aethercharge;
                break;

            case 3581:
                ActiveDemi = ActiveDemiKind.DreadwyrmTrance;
                CanDeathflare = true;
                break;

            case 7427:
                ActiveDemi = ActiveDemiKind.Bahamut;
                CanEnkindle = true;
                CanDeathflare = true;
                DemiCycleStep = 2;
                bahamutReady = false;
                phoenixReady = true;
                break;

            case 25831:
                ActiveDemi = ActiveDemiKind.Phoenix;
                CanEnkindle = true;
                CanRekindle = true;
                DemiCycleStep = 0;
                bahamutReady = true;
                phoenixReady = false;
                break;

            case 36992:
                ActiveDemi = ActiveDemiKind.SolarBahamut;
                CanEnkindle = true;
                CanSunflare = true;
                if (DemiCycleStep == 0)
                {
                    DemiCycleStep = 1;
                    bahamutReady = true;
                    phoenixReady = false;
                }
                else
                {
                    DemiCycleStep = 3;
                    bahamutReady = false;
                    phoenixReady = true;
                }
                break;
        }

        _gauge = gauge with
        {
            SummonRemainingMs = DemiDurationMs,
            IsBahamutReady = bahamutReady,
            IsPhoenixReady = phoenixReady
        };
    }

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript)
    {
        if (_gauge is not { } gauge || deltaMs <= 0)
            return;

        var summonMs = gauge.SummonRemainingMs > 0 ? Math.Max(0L, gauge.SummonRemainingMs - deltaMs) : 0L;
        var attuneMs = gauge.AttunementRemainingMs > 0 ? Math.Max(0L, gauge.AttunementRemainingMs - deltaMs) : 0L;

        if (summonMs == gauge.SummonRemainingMs && attuneMs == gauge.AttunementRemainingMs)
            return;

        var attune = gauge.Attunement;
        var attuneType = gauge.AttunementType;
        var ifritAttuned = gauge.IsIfritAttuned;
        var titanAttuned = gauge.IsTitanAttuned;
        var garudaAttuned = gauge.IsGarudaAttuned;

        if (attuneMs == 0 && gauge.AttunementRemainingMs > 0)
        {
            attune = 0;
            attuneType = SummonerAttunement.None;
            ifritAttuned = false;
            titanAttuned = false;
            garudaAttuned = false;
        }

        if (summonMs == 0 && gauge.SummonRemainingMs > 0)
        {
            ActiveDemi = ActiveDemiKind.None;
            CanDeathflare = false;
            CanEnkindle = false;
            CanSunflare = false;
            CanRekindle = false;
        }

        _gauge = gauge with
        {
            SummonRemainingMs = summonMs,
            AttunementRemainingMs = attuneMs,
            Attunement = attune,
            AttunementType = attuneType,
            IsIfritAttuned = ifritAttuned,
            IsTitanAttuned = titanAttuned,
            IsGarudaAttuned = garudaAttuned
        };
    }

    public override long NextTimerBoundaryAtMs(long nowMs)
    {
        if (_gauge is not { } gauge)
            return long.MaxValue;

        var next = long.MaxValue;
        if (gauge.SummonRemainingMs > 0)
            next = Math.Min(next, nowMs + gauge.SummonRemainingMs);
        if (gauge.AttunementRemainingMs > 0)
            next = Math.Min(next, nowMs + gauge.AttunementRemainingMs);
        return next;
    }

    public override bool TryReadField(SimulatedGaugeFieldId field, out int value)
    {
        if (_gauge is not { } gauge)
        {
            value = 0;
            return false;
        }

        switch (field)
        {
            case SimulatedGaugeFieldId.SummonerReturnSummon:
                value = gauge.HasCarbuncle ? 1 : 0;
                return true;
            case SimulatedGaugeFieldId.SummonerDemiCycleStep:
                value = DemiCycleStep;
                return true;
            case SimulatedGaugeFieldId.SummonerActiveDemi:
                value = (int)ActiveDemi;
                return true;
            case SimulatedGaugeFieldId.SummonerDemiAbilityMask:
                value = (CanDeathflare ? 1 : 0)
                    | (CanEnkindle ? 2 : 0)
                    | (CanSunflare ? 4 : 0)
                    | (CanRekindle ? 8 : 0);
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

    internal static int Read(SummonerGauge gauge, byte slot) => slot switch
    {
        AttunementSlot => Math.Clamp(gauge.Attunement, (byte)0, MaxAttunementCap),
        AttunementTypeSlot => (int)gauge.AttunementType,
        AetherflowSlot => Math.Clamp(gauge.AetherflowStacks, 0, AetherflowCap),
        SummonRemainingMsSlot => (int)Math.Clamp(gauge.SummonRemainingMs, 0L, MaxSummonRemainingMs),
        ReadyMaskSlot => EncodeReadyMask(gauge),
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };

    internal static int EncodeReadyMask(in SummonerGauge gauge) =>
        (gauge.IsBahamutReady ? BahamutReadyBit : 0)
        | (gauge.IsPhoenixReady ? PhoenixReadyBit : 0)
        | (gauge.IsIfritReady ? IfritReadyBit : 0)
        | (gauge.IsTitanReady ? TitanReadyBit : 0)
        | (gauge.IsGarudaReady ? GarudaReadyBit : 0);

    public override bool TryWriteCustomField(byte slot, int value)
    {
        if (_gauge is not { } gauge || slot >= Fields.Count
            || value < Fields[slot].MinValue || value > Fields[slot].MaxValue)
            return false;

        _gauge = slot switch
        {
            AttunementSlot => SyncAttunedFlags(gauge with
            {
                Attunement = (byte)value,
                AttunementType = value == 0 ? SummonerAttunement.None : gauge.AttunementType,
                AttunementRemainingMs = value == 0 ? 0 : gauge.AttunementRemainingMs > 0 ? gauge.AttunementRemainingMs : AttunementDurationMs
            }),
            AttunementTypeSlot => SyncAttunedFlags(gauge with
            {
                AttunementType = (SummonerAttunement)value,
                Attunement = value == 0 ? (byte)0 : gauge.Attunement,
                AttunementRemainingMs = value == 0 ? 0 : gauge.AttunementRemainingMs > 0 ? gauge.AttunementRemainingMs : AttunementDurationMs
            }),
            AetherflowSlot => gauge with
            {
                AetherflowStacks = value,
                HasAetherflowStacks = value > 0
            },
            SummonRemainingMsSlot => gauge with { SummonRemainingMs = value },
            _ => gauge with
            {
                IsBahamutReady = (value & BahamutReadyBit) != 0,
                IsPhoenixReady = (value & PhoenixReadyBit) != 0,
                IsIfritReady = (value & IfritReadyBit) != 0,
                IsTitanReady = (value & TitanReadyBit) != 0,
                IsGarudaReady = (value & GarudaReadyBit) != 0
            }
        };
        return true;
    }

    internal SummonerGauge Current => _gauge ?? default;
    internal bool HasGauge => _gauge.HasValue;

    internal void UpdateGauge(SummonerGauge next) => _gauge = Normalize(next);

    public override JobGaugeModel Clone() => (SummonerGaugeModel)MemberwiseClone();

    private static SummonerGauge CreateDefaultGauge() =>
        new(
            Attunement: 0,
            AttunementRemainingMs: 0,
            SummonRemainingMs: 0,
            AetherflowStacks: 0,
            HasAetherflowStacks: false,
            ReturnSummon: SummonerPet.None,
            ReturnSummonGlam: SummonerPetGlam.None,
            AttunementType: SummonerAttunement.None,
            IsBahamutReady: true,
            IsPhoenixReady: false,
            IsIfritReady: false,
            IsTitanReady: false,
            IsGarudaReady: false,
            IsIfritAttuned: false,
            IsTitanAttuned: false,
            IsGarudaAttuned: false);

    private static SummonerGauge Normalize(SummonerGauge gauge)
    {
        var attunement = Math.Clamp(gauge.Attunement, (byte)0, MaxAttunementCap);
        var attunementType = attunement == 0 ? SummonerAttunement.None : gauge.AttunementType;
        var aetherflow = Math.Clamp(gauge.AetherflowStacks, 0, AetherflowCap);
        return SyncAttunedFlags(gauge with
        {
            Attunement = attunement,
            AttunementType = attunementType,
            AttunementRemainingMs = attunement == 0 ? 0 : Math.Clamp(gauge.AttunementRemainingMs, 0L, AttunementDurationMs),
            SummonRemainingMs = Math.Clamp(gauge.SummonRemainingMs, 0L, MaxSummonRemainingMs),
            AetherflowStacks = aetherflow,
            HasAetherflowStacks = aetherflow > 0
        });
    }

    private static SummonerGauge SyncAttunedFlags(SummonerGauge gauge) => gauge with
    {
        IsIfritAttuned = gauge.Attunement > 0 && gauge.AttunementType == SummonerAttunement.Ifrit,
        IsTitanAttuned = gauge.Attunement > 0 && gauge.AttunementType == SummonerAttunement.Titan,
        IsGarudaAttuned = gauge.Attunement > 0 && gauge.AttunementType == SummonerAttunement.Garuda
    };
}
