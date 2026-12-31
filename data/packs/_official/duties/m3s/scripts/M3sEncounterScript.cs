using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M3s;

/// <summary>
/// Encounter script for AAC Light-heavyweight M3 (Savage) - Brute Bomber (CFC 990, Territory 1230).
/// </summary>
public sealed class M3sEncounterScript : EcsEncounterModule
{
    public const string Key = "m3s";
    public const uint MapTerritoryId = 1230u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfExtent = 15f;

    private const ushort TagFuseFieldOn = 10;
    private const ushort TagFuseFieldOff = 11;
    internal const ushort ModIdFuseField = 10;
    internal const short ModPrioFuseField = 20;

    public static readonly ArenaBoundsSpec DefaultArenaBounds =
        ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtent, ArenaHalfExtent);

    public static readonly ArenaBoundsSpec FuseFieldArenaBounds =
        ArenaBoundsSpec.CustomDiff(ArenaCenterXZ, ArenaHalfExtent, ArenaHalfExtent, ArenaCenterXZ, 5f, 0f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M3sEncounterScript() : base(DefaultArenaBounds)
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(DefaultArenaBounds);

        b.SimpleAoe(
            M3sAid.BarbarousBarrageMurderousMist,
            HazardShape.Cone,
            40f,
            135f * (MathF.PI / 180f),
            0f,
            origin: AoeOriginSource.CastLocation,
            isCharge: false,
            defaultDurationSec: 6f);

        b.MapEffect(0x13, 0x00200010u, TagFuseFieldOn);
        b.MapEffect(0x13, 0x00080004u, TagFuseFieldOff);

        b.On(MechEventKind.MapEffect, TagFuseFieldOn)
            .SetArenaModifier(ModIdFuseField, ModPrioFuseField, ArenaModifierOp.ReplaceOuter, FuseFieldArenaBounds);
        b.On(MechEventKind.MapEffect, TagFuseFieldOff)
            .ClearArenaModifier(ModIdFuseField);
    }

    internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
    {
        SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
        TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
        MechWorld.FlushDestroyQueue();
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    internal void ClearArenaModifierSynced(ushort modifierId)
    {
        ClearArenaModifier(modifierId);
        var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
        if (idx >= 0)
        {
            MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
            MechWorld.FlushDestroyQueue();
        }
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BrutalImpactAndHintsComponent(this));
        ActivatePersistentComponent(new KnuckleSandwichComponent(this));
        ActivatePersistentComponent(new LariatComponent(this));
        ActivatePersistentComponent(new DiveboomComponent(this));
        ActivatePersistentComponent(new BarbarousBarrageComponent(this));
        ActivatePersistentComponent(new BarbarousBarrageLariatComboComponent(this));
        ActivatePersistentComponent(new TagTeamAndFusesOfFuryComponent(this));
        ActivatePersistentComponent(new FinalFusedownComponent(this));
        ActivatePersistentComponent(new FusefieldComponent(this));
        ActivatePersistentComponent(new BombarianSpecialComponent(this));
        ActivatePersistentComponent(new FuseOrFoeComponent(this));
    }
}

internal static class M3sOid
{
    public const uint LitFuse = 0x42C7u;
    public const uint SinisterSpark = 0x42CAu;
}

internal static class M3sAid
{
    public const uint BrutalImpact = 37925u;
    public const uint BrutalImpactAoe = 37926u;
    public const uint KnuckleSandwich = 37923u;
    public const uint KnuckleSandwichAoe = 37924u;
    public const uint DopingDraught1 = 37895u;
    public const uint DopingDraught2 = 37927u;
    public const uint DopingDraught3 = 39320u;

    public const uint OctupleLariatOut = 37848u;
    public const uint OctupleLariatOutAoe = 37864u;
    public const uint OctupleLariatIn = 37849u;
    public const uint OctupleLariatInAoe = 37865u;
    public const uint QuadrupleLariatOut = 37850u;
    public const uint QuadrupleLariatOutAoe = 37866u;
    public const uint QuadrupleLariatIn = 37851u;
    public const uint QuadrupleLariatInAoe = 37867u;
    public const uint BlazingLariatSpread = 37852u;
    public const uint BlazingLariatPair = 37853u;

    public const uint OctoboomDiveProximity = 37854u;
    public const uint OctoboomDiveProximityAoe = 37868u;
    public const uint OctoboomDiveKnockback = 37855u;
    public const uint OctoboomDiveKnockbackAoe = 37869u;
    public const uint QuadroboomDiveProximity = 37856u;
    public const uint QuadroboomDiveProximityAoe = 37877u;
    public const uint QuadroboomDiveKnockback = 37857u;
    public const uint QuadroboomDiveKnockbackAoe = 37878u;
    public const uint DiveboomSpread = 37858u;
    public const uint DiveboomPair = 37859u;

    public const uint BarbarousBarrage = 37883u;
    public const uint BarbarousBarrageExplosion4 = 38542u;
    public const uint BarbarousBarrageExplosion2 = 37884u;
    public const uint BarbarousBarrageExplosion8 = 38543u;
    public const uint BarbarousBarrageUnmitigatedExplosion = 37885u;
    public const uint BarbarousBarrageMurderousMist = 37886u;

    public const uint BarbarousBarrageLariatComboFirstRR = 39656u;
    public const uint BarbarousBarrageLariatComboFirstRL = 39657u;
    public const uint BarbarousBarrageLariatComboFirstLL = 39658u;
    public const uint BarbarousBarrageLariatComboFirstLR = 39659u;
    public const uint BarbarousBarrageLariatComboSecondRR = 39660u;
    public const uint BarbarousBarrageLariatComboSecondRL = 39661u;
    public const uint BarbarousBarrageLariatComboSecondLL = 39662u;
    public const uint BarbarousBarrageLariatComboSecondLR = 39663u;
    public const uint BarbarousBarrageLariatComboFirstRAoe = 39664u;
    public const uint BarbarousBarrageLariatComboFirstLAoe = 39665u;
    public const uint BarbarousBarrageLariatComboSecondRAoe = 39666u;
    public const uint BarbarousBarrageLariatComboSecondLAoe = 39667u;

    public const uint TagTeam = 37863u;
    public const uint ChainDeathmatch = 37861u;
    public const uint ChainDeathmatchVisual = 37862u;
    public const uint TagTeamLariatComboFirstRAoe = 39732u;
    public const uint TagTeamLariatComboFirstLAoe = 39733u;
    public const uint TagTeamLariatComboSecondRAoe = 39734u;
    public const uint TagTeamLariatComboSecondLAoe = 39735u;
    public const uint PunishingChain = 39886u;

    public const uint FusesOfFury = 37887u;
    public const uint FusesOfFuryMurderousMist = 39895u;
    public const uint FusesOfFuryLariatComboFirstRAoe = 39917u;
    public const uint FusesOfFuryLariatComboFirstLAoe = 39918u;
    public const uint FusesOfFuryLariatComboSecondRAoe = 39919u;
    public const uint FusesOfFuryLariatComboSecondLAoe = 39920u;

    public const uint FinalFusedown = 37894u;
    public const uint FinalFusedownSelfDestructShort = 37889u;
    public const uint FinalFusedownSelfDestructLong = 37890u;
    public const uint FinalFusedownExplosionShort = 37892u;
    public const uint FinalFusedownExplosionLong = 37893u;

    public const uint Fusefield = 37870u;
    public const uint BombarianFlame = 37871u;
    public const uint FusefieldVisualStart = 37872u;
    public const uint FusefieldVisualEnd = 37873u;
    public const uint Fuseflare = 37874u;
    public const uint ManaExplosion = 37875u;
    public const uint ManaExplosionKill = 39527u;

    public const uint OctoboomBombarianSpecial = 38738u;
    public const uint QuadroboomBombarianSpecial = 37898u;
    public const uint BombarianSpecialRaidwide1 = 37899u;
    public const uint BombarianSpecialRaidwide2 = 37900u;
    public const uint BombarianSpecialRaidwide3 = 37901u;
    public const uint BombarianSpecialRaidwide4 = 37902u;
    public const uint BombarianSpecialRaidwide5 = 37903u;
    public const uint BombarianSpecialOut = 37904u;
    public const uint BombarianSpecialIn = 37905u;
    public const uint BombarianSpecialRaidwide6 = 37906u;
    public const uint BombarianSpecialAoe = 37907u;
    public const uint BombarianSpecialKnockback = 37908u;
    public const uint BombariboomSpread = 38739u;
    public const uint BombariboomPair = 38740u;

    public const uint FuseOrFoe = 37891u;
    public const uint InfernalSpinFirstCW = 37916u;
    public const uint InfernalSpinFirstCCW = 37917u;
    public const uint InfernalSpinFirstAoe = 39855u;
    public const uint InfernalSpinRest = 37918u;
    public const uint InfernalSpinRestAoe = 39856u;
    public const uint ExplosiveRain11 = 37910u;
    public const uint ExplosiveRain12 = 37911u;
    public const uint ExplosiveRain13 = 37912u;
    public const uint ExplosiveRain21 = 37913u;
    public const uint ExplosiveRain22 = 37914u;
    public const uint ExplosiveRain23 = 37915u;

    public const uint SpecialBombarianSpecial = 37931u;
    public const uint SpecialBombarianSpecialRaidwide1 = 37932u;
    public const uint SpecialBombarianSpecialRaidwide2 = 37933u;
    public const uint SpecialBombarianSpecialRaidwide3 = 37934u;
    public const uint SpecialBombarianSpecialRaidwide4 = 37935u;
    public const uint SpecialBombarianSpecialRaidwide5 = 37936u;
    public const uint SpecialBombarianSpecialOut = 37937u;
    public const uint SpecialBombarianSpecialIn = 37938u;
    public const uint SpecialBombarianSpecialRaidwide6 = 37939u;
    public const uint SpecialBombarianSpecialEnrage = 37940u;
    public const uint SpecialBombarianSpecialEnrageAoe = 37941u;
}

internal static class M3sSid
{
    public const uint FinalFusedownFutureExplosionShort = 4024u;
    public const uint FinalFusedownFutureExplosionLong = 4025u;
    public const uint FinalFusedownImminentExplosionShort = 4026u;
    public const uint FinalFusedownImminentExplosionLong = 4027u;
    public const uint FinalFusedownFutureSelfDestructShort = 4015u;
    public const uint FinalFusedownFutureSelfDestructLong = 4016u;
    public const uint FinalFusedownImminentSelfDestructShort = 4017u;
    public const uint FinalFusedownImminentSelfDestructLong = 4018u;
    public const uint Bombarium = 4020u;
    public const uint MagicVulnerabilityUp = 2941u;
}

internal static class M3sIconId
{
    public const uint KnuckleSandwich = 467u;
}

internal static class M3sTetherId
{
    public const uint Fusefield = 273u;
    public const uint ChainDeathmatch = 274u;
    public const uint FusesOfFury = 275u;
}

internal static class M3sHelpers
{
    public static bool IsSupport(JobRole role) => role is JobRole.Tank or JobRole.Healer;

    public static void EmitPartnerPairsOrSpread(
        in EncounterWorldView world,
        IMechanicSink sink,
        bool isPairs,
        float radiusYalms,
        float hazStartSec,
        float endSec,
        uint aid)
    {
        var party = world.Party;
        var selfId = world.Player.EntityId;
        var selfSlot = world.PlayerSlot;

        if (!isPairs)
        {
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var member = ref party[i];
                if (member.IsDead || member.EntityId == selfId)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    member.PosXZ, radiusYalms, hazStartSec, endSec,
                    HazardCertainty.AllyOwnedDynamic, member.EntityId, aid ^ unchecked((uint)member.EntityId),
                    dangerWeight: 2f, actionId: aid));
            }
            return;
        }

        Span<int> anchorIdx = stackalloc int[4];
        Span<PartyPosition> anchorPositions = stackalloc PartyPosition[4];
        var anchorCount = 0;
        var selfAnchorIdx = -1;

        for (var i = 0; i < party.Length && anchorCount < 4; i++)
        {
            ref readonly var member = ref party[i];
            if (member.IsDead || !IsSupport(member.Role))
                continue;
            if (member.EntityId == selfId)
                selfAnchorIdx = anchorCount;
            anchorIdx[anchorCount] = i;
            anchorPositions[anchorCount] = member.PartyPosition;
            anchorCount++;
        }

        if (anchorCount == 0)
            return;

        if (selfAnchorIdx >= 0)
        {
            for (var k = 0; k < anchorCount; k++)
            {
                if (k == selfAnchorIdx)
                    continue;
                ref readonly var other = ref party[anchorIdx[k]];
                sink.SubmitHazard(HazardSpec.Circle(
                    other.PosXZ, radiusYalms, hazStartSec, endSec,
                    HazardCertainty.AllyOwnedDynamic, other.EntityId, aid ^ unchecked((uint)other.EntityId),
                    dangerWeight: 2f, actionId: aid));
            }
            return;
        }

        var slots = default(SlotCandidateBuffer8);
        var slotAllowed = PartyBitMask.All8;
        var selfPosBit = world.Player.PartyPosition != PartyPosition.None
            ? world.Player.PartyPosition.ToMask()
            : PartyPositionMask.None;
        var myPartnerIdx = -1;
        var hasGrouping = false;

        for (var k = 0; k < anchorCount; k++)
        {
            ref readonly var anchor = ref party[anchorIdx[k]];
            var anchorSlot = anchor.PartySlot >= 0 ? anchor.PartySlot : anchorIdx[k];
            if ((uint)anchorSlot < 8u && anchorSlot != selfSlot)
                slotAllowed = slotAllowed.Without(anchorSlot);

            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                PartyGroupingMode.PartnerPairs, anchorPositions[..anchorCount], k, out var pairMask);
            if (resolved)
            {
                hasGrouping = true;
                if (selfPosBit != PartyPositionMask.None && (pairMask & selfPosBit) != PartyPositionMask.None)
                    myPartnerIdx = k;
            }

            slots[k] = new SlotCandidateSpec
            {
                SlotIndex = (byte)k,
                AnchorXZ = anchor.PosXZ,
                CoreRadiusYalms = radiusYalms * 0.8f,
                AllowedPositions = resolved ? pairMask : PartyPositionMask.All,
                IsVitalSlot = true,
                MinSoakers = 1,
                MaxSoakers = 1
            };
        }

        if (hasGrouping && myPartnerIdx >= 0)
        {
            for (var k = 0; k < anchorCount; k++)
            {
                if (k == myPartnerIdx)
                    continue;
                ref readonly var other = ref party[anchorIdx[k]];
                sink.SubmitHazard(HazardSpec.Circle(
                    other.PosXZ, radiusYalms, hazStartSec, endSec,
                    HazardCertainty.AllyOwnedDynamic, other.EntityId, aid ^ unchecked((uint)other.EntityId),
                    dangerWeight: 2f, actionId: aid));
            }
        }

        sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = aid,
            StageIndex = 0,
            Mode = SlotAssignmentMode.RoleBalancedPairStack,
            SlotCount = (byte)anchorCount,
            Slots = slots,
            ResolveAtSec = endSec,
            AllowedPartyMask = slotAllowed
        });
    }

    public static int PriorityRank(in EncounterActor actor, int fallbackSlot) => actor.PartyPosition switch
    {
        PartyPosition.MT => 0,
        PartyPosition.ST => 1,
        PartyPosition.H1 => 2,
        PartyPosition.H2 => 3,
        PartyPosition.D1 => 4,
        PartyPosition.D2 => 5,
        PartyPosition.D3 => 6,
        PartyPosition.D4 => 7,
        _ => 8 + fallbackSlot
    };
}

/// <summary>
/// Raidwide, doping mitigation, and enrage combat hints for M3S.
/// </summary>
internal sealed class BrutalImpactAndHintsComponent : EncounterComponent
{
    private CombatHintKind _kind;
    private uint _actionId;
    private ulong _sourceId;
    private float _triggerAtSec;
    private byte _severity;
    private string _hintCode = "";
    private bool _active;

    public BrutalImpactAndHintsComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _active = false;
        _actionId = 0u;
        _sourceId = 0UL;
        _triggerAtSec = 0f;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M3sAid.BrutalImpact);
        sink.RegisterOwnedActionId(M3sAid.BrutalImpactAoe);
        sink.RegisterOwnedActionId(M3sAid.DopingDraught1);
        sink.RegisterOwnedActionId(M3sAid.DopingDraught2);
        sink.RegisterOwnedActionId(M3sAid.DopingDraught3);
        sink.RegisterOwnedActionId(M3sAid.BombarianSpecialRaidwide1);
        sink.RegisterOwnedActionId(M3sAid.BombarianSpecialRaidwide2);
        sink.RegisterOwnedActionId(M3sAid.BombarianSpecialRaidwide3);
        sink.RegisterOwnedActionId(M3sAid.BombarianSpecialRaidwide4);
        sink.RegisterOwnedActionId(M3sAid.BombarianSpecialRaidwide5);
        sink.RegisterOwnedActionId(M3sAid.BombarianSpecialRaidwide6);
        sink.RegisterOwnedActionId(M3sAid.SpecialBombarianSpecialRaidwide1);
        sink.RegisterOwnedActionId(M3sAid.SpecialBombarianSpecialRaidwide2);
        sink.RegisterOwnedActionId(M3sAid.SpecialBombarianSpecialRaidwide3);
        sink.RegisterOwnedActionId(M3sAid.SpecialBombarianSpecialRaidwide4);
        sink.RegisterOwnedActionId(M3sAid.SpecialBombarianSpecialRaidwide5);
        sink.RegisterOwnedActionId(M3sAid.SpecialBombarianSpecialRaidwide6);
        sink.RegisterOwnedActionId(M3sAid.SpecialBombarianSpecialEnrage);
        sink.RegisterOwnedActionId(M3sAid.SpecialBombarianSpecialEnrageAoe);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.BrutalImpact:
                SetHint(CombatHintKind.Raidwide, cast.ActionId, caster.EntityId, cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f, 4, "brutal_impact");
                break;
            case M3sAid.DopingDraught1:
            case M3sAid.DopingDraught2:
            case M3sAid.DopingDraught3:
                SetHint(CombatHintKind.Mitigation, cast.ActionId, caster.EntityId, cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f, 3, "doping_draught");
                break;
            case M3sAid.BombarianSpecialRaidwide1:
            case M3sAid.BombarianSpecialRaidwide2:
            case M3sAid.BombarianSpecialRaidwide3:
            case M3sAid.BombarianSpecialRaidwide4:
            case M3sAid.BombarianSpecialRaidwide5:
            case M3sAid.BombarianSpecialRaidwide6:
            case M3sAid.SpecialBombarianSpecialRaidwide1:
            case M3sAid.SpecialBombarianSpecialRaidwide2:
            case M3sAid.SpecialBombarianSpecialRaidwide3:
            case M3sAid.SpecialBombarianSpecialRaidwide4:
            case M3sAid.SpecialBombarianSpecialRaidwide5:
            case M3sAid.SpecialBombarianSpecialRaidwide6:
                SetHint(CombatHintKind.Raidwide, cast.ActionId, caster.EntityId, cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f, 4, "bombarian_raidwide");
                break;
            case M3sAid.SpecialBombarianSpecialEnrage:
            case M3sAid.SpecialBombarianSpecialEnrageAoe:
                SetHint(CombatHintKind.Raidwide, cast.ActionId, caster.EntityId, cast.EndSec > nowSec ? cast.EndSec : nowSec + 26.5f, 5, "enrage");
                break;
        }
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId is M3sAid.BrutalImpactAoe or M3sAid.BombarianSpecialRaidwide6 or M3sAid.SpecialBombarianSpecialRaidwide6)
        {
            _triggerAtSec = nowSec + 1.1f;
            _active = cast.ActionId == M3sAid.BrutalImpactAoe;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_active && world.NowSec > _triggerAtSec + 1.5f)
            _active = false;
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active)
            return;

        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = _kind,
            SourceEntityId = _sourceId,
            ActionOrStatusId = _actionId,
            TriggerAtSec = _triggerAtSec,
            Severity = _severity,
            HintCode = _hintCode,
            TargetPartyMask = PartyBitMask.All8
        });
    }

    private void SetHint(CombatHintKind kind, uint actionId, ulong sourceId, float triggerAt, byte severity, string code)
    {
        _kind = kind;
        _actionId = actionId;
        _sourceId = sourceId;
        _triggerAtSec = triggerAt;
        _severity = severity;
        _hintCode = code;
        _active = true;
    }
}

/// <summary>
/// Shared multi-hit tankbuster Knuckle Sandwich (radius 6).
/// </summary>
internal sealed class KnuckleSandwichComponent : EncounterComponent
{
    private const float RadiusYalms = 6f;

    private bool _active;
    private ulong _sourceId;
    private ulong _targetId;
    private float _startSec;
    private float _endSec;
    private float _lastHitSec;
    private int _numCasts;

    public KnuckleSandwichComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _active = false;
        _sourceId = 0UL;
        _targetId = 0UL;
        _numCasts = 0;
        _lastHitSec = 0f;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M3sAid.KnuckleSandwich);
        sink.RegisterOwnedActionId(M3sAid.KnuckleSandwichAoe);
        sink.RegisterOwnedHeadmarkerId(M3sIconId.KnuckleSandwich);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != M3sAid.KnuckleSandwich)
            return;
        _active = true;
        _sourceId = caster.EntityId;
        _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
        _startSec = nowSec;
        _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
        _lastHitSec = _endSec;
        _numCasts = 0;
    }

    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (iconId != M3sIconId.KnuckleSandwich)
            return;
        var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
        if (tid == 0UL)
            return;
        _active = true;
        _sourceId = actor.IsPlayer ? 0UL : actor.EntityId;
        _targetId = tid;
        _startSec = nowSec;
        _endSec = nowSec + 5f;
        _lastHitSec = _endSec;
        _numCasts = 0;
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId is not (M3sAid.KnuckleSandwich or M3sAid.KnuckleSandwichAoe))
            return;
        _numCasts++;
        _lastHitSec = nowSec;
        _endSec = nowSec + 1.0f;
        if (_numCasts >= 8)
            _active = false;
    }

    public override void Update(in EncounterWorldView world)
    {
        if (!_active)
            return;
        var timeoutSec = _numCasts > 0 ? _lastHitSec + 1.15f : _endSec + 1.5f;
        if (world.NowSec > timeoutSec)
            _active = false;
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var endSec = _endSec;
        if (endSec <= world.NowSec || !_active || _targetId == 0UL || !world.TryFindActor(_targetId, out var target) || target.IsDead)
            return;

        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.TankBuster,
            SourceEntityId = _sourceId,
            TargetEntityId = _targetId,
            ActionOrStatusId = M3sAid.KnuckleSandwich,
            TriggerAtSec = endSec,
            Severity = 5,
            HintCode = "shared_tankbuster",
            TargetPartyMask = PartyBitMask.All8
        });

        var soakMode = Module.ActiveStrategy.GetOption("knuckle_sandwich.soak", "shared");
        var isInvuln = string.Equals(soakMode, "invuln", StringComparison.OrdinalIgnoreCase);

        if (world.Player.Role == JobRole.Tank && !isInvuln)
        {
            if (world.Player.EntityId != _targetId)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = 4.5f,
                    TargetEntityId = _targetId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 6f,
                    StartSec = _startSec,
                    EndSec = endSec,
                    IsMandatory = true
                });
            }
        }
        else if (world.Player.EntityId != _targetId)
        {
            sink.SubmitHazard(HazardSpec.Circle(
                target.PosXZ,
                RadiusYalms,
                MathF.Max(world.NowSec, endSec - 0.35f),
                endSec,
                HazardCertainty.AllyOwnedDynamic,
                _targetId,
                M3sAid.KnuckleSandwich,
                dangerWeight: 4f, actionId: M3sAid.KnuckleSandwich));
        }
    }
}

/// <summary>
/// Octuple/Quadruple Lariat (in/out) combined with Blazing Lariat cone spread/pairs.
/// </summary>
internal sealed class LariatComponent : EncounterComponent
{
    private const float CircleDonutRadius = 10f;
    private const float DonutOuterRadius = 60f;
    private const float ConeRange = 40f;
    private const float SpreadHalfAngleRad = 22.5f * (MathF.PI / 180f);
    private const float PairHalfAngleRad = 10f * (MathF.PI / 180f);

    private bool _primaryActive;
    private bool _conesActive;
    private bool _isDonut;
    private bool _isPairs;
    private bool _originLocked;
    private ulong _sourceId;
    private Vector2 _originXZ;
    private float _startSec;
    private float _endSec;
    private float _conesEndSec;
    private uint _aoeId;
    private int _coneHitsInWave;
    private float _coneFirstHitSec;

    public LariatComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _primaryActive = false;
        _conesActive = false;
        _originLocked = false;
        _sourceId = 0UL;
        _aoeId = 0u;
        _coneHitsInWave = 0;
        _coneFirstHitSec = 0f;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M3sAid.OctupleLariatOut);
        sink.RegisterOwnedActionId(M3sAid.OctupleLariatOutAoe);
        sink.RegisterOwnedActionId(M3sAid.OctupleLariatIn);
        sink.RegisterOwnedActionId(M3sAid.OctupleLariatInAoe);
        sink.RegisterOwnedActionId(M3sAid.QuadrupleLariatOut);
        sink.RegisterOwnedActionId(M3sAid.QuadrupleLariatOutAoe);
        sink.RegisterOwnedActionId(M3sAid.QuadrupleLariatIn);
        sink.RegisterOwnedActionId(M3sAid.QuadrupleLariatInAoe);
        sink.RegisterOwnedActionId(M3sAid.BlazingLariatSpread);
        sink.RegisterOwnedActionId(M3sAid.BlazingLariatPair);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.OctupleLariatOut:
                Begin(caster, cast, nowSec, false, false, M3sAid.OctupleLariatOutAoe);
                break;
            case M3sAid.OctupleLariatIn:
                Begin(caster, cast, nowSec, true, false, M3sAid.OctupleLariatInAoe);
                break;
            case M3sAid.QuadrupleLariatOut:
                Begin(caster, cast, nowSec, false, true, M3sAid.QuadrupleLariatOutAoe);
                break;
            case M3sAid.QuadrupleLariatIn:
                Begin(caster, cast, nowSec, true, true, M3sAid.QuadrupleLariatInAoe);
                break;
            case M3sAid.OctupleLariatOutAoe:
            case M3sAid.QuadrupleLariatOutAoe:
                _primaryActive = true;
                _isDonut = false;
                _aoeId = cast.ActionId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _originLocked = cast.HasLocation;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : _endSec;
                if (!_conesActive) _conesEndSec = _endSec;
                break;
            case M3sAid.OctupleLariatInAoe:
            case M3sAid.QuadrupleLariatInAoe:
                _primaryActive = true;
                _isDonut = true;
                _aoeId = cast.ActionId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _originLocked = cast.HasLocation;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : _endSec;
                if (!_conesActive) _conesEndSec = _endSec;
                break;
        }
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.OctupleLariatOutAoe:
            case M3sAid.OctupleLariatInAoe:
            case M3sAid.QuadrupleLariatOutAoe:
            case M3sAid.QuadrupleLariatInAoe:
                _primaryActive = false;
                break;
            case M3sAid.BlazingLariatSpread:
            case M3sAid.BlazingLariatPair:
                if (!_conesActive)
                    break;
                if (_coneHitsInWave == 0)
                    _coneFirstHitSec = nowSec;
                _coneHitsInWave++;
                var expected = _isPairs ? 4 : 8;
                if (_coneHitsInWave >= expected)
                {
                    _conesActive = false;
                    _coneHitsInWave = 0;
                    _coneFirstHitSec = 0f;
                }
                break;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_primaryActive && world.NowSec > _endSec + 1.2f)
            _primaryActive = false;
        if (_conesActive && (_coneHitsInWave > 0 ? world.NowSec > _coneFirstHitSec + 0.5f : world.NowSec > _conesEndSec + 1.2f))
        {
            _conesActive = false;
            _coneHitsInWave = 0;
            _coneFirstHitSec = 0f;
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_primaryActive && !_conesActive)
            return;

        var origin = _originXZ;
        if (!_originLocked && _sourceId != 0UL && world.TryFindActor(_sourceId, out var src) && !src.IsDead)
            origin = src.PosXZ;

        if (_primaryActive)
        {
            var primaryStart = MathF.Max(world.NowSec, _endSec - 0.35f);
            var primary = _isDonut
                ? HazardSpec.Donut(origin, CircleDonutRadius, DonutOuterRadius, primaryStart, _endSec, id: _aoeId, dangerWeight: 3f, actionId: _aoeId)
                : HazardSpec.Circle(origin, CircleDonutRadius, primaryStart, _endSec, id: _aoeId, dangerWeight: 3f, actionId: _aoeId);
            sink.SubmitHazard(in primary);
        }

        if (!_conesActive)
            return;

        var coneStart = MathF.Max(world.NowSec, _conesEndSec - 0.35f);
        var halfAngle = _isPairs ? PairHalfAngleRad : SpreadHalfAngleRad;
        var playerIsSupport = M3sHelpers.IsSupport(world.Player.Role);
        var party = world.Party;
        var selfId = world.Player.EntityId;
        var selfSlot = world.PlayerSlot;

        if (_isPairs)
        {
            Span<int> anchorIdx = stackalloc int[4];
            Span<PartyPosition> anchorPositions = stackalloc PartyPosition[4];
            var anchorCount = 0;

            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var member = ref party[i];
                if (member.IsDead)
                    continue;
                if (M3sHelpers.IsSupport(member.Role) && anchorCount < 4)
                {
                    anchorIdx[anchorCount] = i;
                    anchorPositions[anchorCount] = member.PartyPosition;
                    anchorCount++;
                }
                if (member.EntityId == selfId)
                    continue;
                if (M3sHelpers.IsSupport(member.Role) == playerIsSupport)
                {
                    var dir = MechanicsMath.FacingBetween(origin, member.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(
                        origin, dir, ConeRange, halfAngle, coneStart, _conesEndSec,
                        HazardCertainty.AllyOwnedDynamic, member.EntityId, M3sAid.BlazingLariatPair ^ unchecked((uint)member.EntityId),
                        dangerWeight: 2f, actionId: M3sAid.BlazingLariatPair));
                }
            }

            if (!playerIsSupport && anchorCount > 0)
            {
                var slots = default(SlotCandidateBuffer8);
                var slotAllowed = PartyBitMask.All8;
                var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                    ? world.Player.PartyPosition.ToMask()
                    : PartyPositionMask.None;
                var myPartnerIdx = -1;
                var hasGrouping = false;

                for (var k = 0; k < anchorCount; k++)
                {
                    ref readonly var anchor = ref party[anchorIdx[k]];
                    var anchorSlot = anchor.PartySlot >= 0 ? anchor.PartySlot : anchorIdx[k];
                    if ((uint)anchorSlot < 8u && anchorSlot != selfSlot)
                        slotAllowed = slotAllowed.Without(anchorSlot);

                    var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                        PartyGroupingMode.PartnerPairs, anchorPositions[..anchorCount], k, out var pairMask);
                    if (resolved)
                    {
                        hasGrouping = true;
                        if (selfPosBit != PartyPositionMask.None && (pairMask & selfPosBit) != PartyPositionMask.None)
                            myPartnerIdx = k;
                    }

                    slots[k] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)k,
                        AnchorXZ = anchor.PosXZ,
                        CoreRadiusYalms = 3.0f,
                        AllowedPositions = resolved ? pairMask : PartyPositionMask.All,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                }

                if (hasGrouping && myPartnerIdx >= 0)
                {
                    for (var k = 0; k < anchorCount; k++)
                    {
                        if (k == myPartnerIdx)
                            continue;
                        ref readonly var other = ref party[anchorIdx[k]];
                        var dir = MechanicsMath.FacingBetween(origin, other.PosXZ);
                        sink.SubmitHazard(HazardSpec.Cone(
                            origin, dir, ConeRange, halfAngle, coneStart, _conesEndSec,
                            HazardCertainty.AllyOwnedDynamic, other.EntityId, M3sAid.BlazingLariatPair ^ unchecked((uint)other.EntityId),
                            dangerWeight: 2f, actionId: M3sAid.BlazingLariatPair));
                    }
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = M3sAid.BlazingLariatPair,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.RoleBalancedPairStack,
                    SlotCount = (byte)anchorCount,
                    Slots = slots,
                    ResolveAtSec = _conesEndSec,
                    AllowedPartyMask = slotAllowed
                });
            }
        }
        else
        {
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var member = ref party[i];
                if (member.IsDead || member.EntityId == selfId)
                    continue;
                var dir = MechanicsMath.FacingBetween(origin, member.PosXZ);
                sink.SubmitHazard(HazardSpec.Cone(
                    origin, dir, ConeRange, halfAngle, coneStart, _conesEndSec,
                    HazardCertainty.AllyOwnedDynamic, member.EntityId, M3sAid.BlazingLariatSpread ^ unchecked((uint)member.EntityId),
                    dangerWeight: 2f, actionId: M3sAid.BlazingLariatSpread));
            }
        }
    }

    private void Begin(in EncounterActor caster, in ActorCastInfo cast, float nowSec, bool isDonut, bool isPairs, uint aoeId)
    {
        _primaryActive = true;
        _conesActive = true;
        _coneHitsInWave = 0;
        _coneFirstHitSec = 0f;
        _isDonut = isDonut;
        _isPairs = isPairs;
        _originLocked = cast.HasLocation;
        _sourceId = caster.EntityId;
        _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        _startSec = nowSec;
        _endSec = cast.EndSec > nowSec ? cast.EndSec + 0.8f : nowSec + 7f;
        _conesEndSec = _endSec;
        _aoeId = aoeId;
    }
}

/// <summary>
/// Octoboom/Quadroboom Diveboom: proximity or knockback dive plus spread or support-paired stacks.
/// </summary>
internal sealed class DiveboomComponent : EncounterComponent
{
    private const float ProximityRadius = 20f;
    private const float KnockbackDistance = 25f;
    private const float SpreadStackRadius = 5f;

    private bool _active;
    private bool _isKnockback;
    private bool _isPairs;
    private Vector2 _originXZ;
    private float _startSec;
    private float _diveEndSec;
    private float _resolveEndSec;
    private uint _diveAid;
    private bool _diveFinished;
    private int _resolveHits;
    private float _firstResolveHitSec;

    public DiveboomComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _active = false;
        _diveFinished = false;
        _diveAid = 0u;
        _resolveHits = 0;
        _firstResolveHitSec = 0f;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M3sAid.OctoboomDiveProximity);
        sink.RegisterOwnedActionId(M3sAid.OctoboomDiveProximityAoe);
        sink.RegisterOwnedActionId(M3sAid.OctoboomDiveKnockback);
        sink.RegisterOwnedActionId(M3sAid.OctoboomDiveKnockbackAoe);
        sink.RegisterOwnedActionId(M3sAid.QuadroboomDiveProximity);
        sink.RegisterOwnedActionId(M3sAid.QuadroboomDiveProximityAoe);
        sink.RegisterOwnedActionId(M3sAid.QuadroboomDiveKnockback);
        sink.RegisterOwnedActionId(M3sAid.QuadroboomDiveKnockbackAoe);
        sink.RegisterOwnedActionId(M3sAid.DiveboomSpread);
        sink.RegisterOwnedActionId(M3sAid.DiveboomPair);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.OctoboomDiveProximity:
            case M3sAid.OctoboomDiveProximityAoe:
                Begin(caster, cast, nowSec, false, false, M3sAid.OctoboomDiveProximityAoe);
                break;
            case M3sAid.OctoboomDiveKnockback:
            case M3sAid.OctoboomDiveKnockbackAoe:
                Begin(caster, cast, nowSec, true, false, M3sAid.OctoboomDiveKnockbackAoe);
                break;
            case M3sAid.QuadroboomDiveProximity:
            case M3sAid.QuadroboomDiveProximityAoe:
                Begin(caster, cast, nowSec, false, true, M3sAid.QuadroboomDiveProximityAoe);
                break;
            case M3sAid.QuadroboomDiveKnockback:
            case M3sAid.QuadroboomDiveKnockbackAoe:
                Begin(caster, cast, nowSec, true, true, M3sAid.QuadroboomDiveKnockbackAoe);
                break;
        }
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.OctoboomDiveProximityAoe:
            case M3sAid.OctoboomDiveKnockbackAoe:
            case M3sAid.QuadroboomDiveProximityAoe:
            case M3sAid.QuadroboomDiveKnockbackAoe:
                _diveFinished = true;
                _resolveEndSec = nowSec + 4.3f;
                break;
            case M3sAid.DiveboomSpread:
            case M3sAid.DiveboomPair:
                if (!_active)
                    break;
                if (_resolveHits == 0)
                    _firstResolveHitSec = nowSec;
                _resolveHits++;
                var expected = _isPairs ? 4 : 8;
                if (_resolveHits >= expected)
                {
                    _active = false;
                    _resolveHits = 0;
                    _firstResolveHitSec = 0f;
                }
                break;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (!_active)
            return;
        if (_resolveHits > 0 ? world.NowSec > _firstResolveHitSec + 0.5f : world.NowSec > _resolveEndSec + 1.0f)
        {
            _active = false;
            _resolveHits = 0;
            _firstResolveHitSec = 0f;
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active)
            return;

        var diveEndSec = _diveEndSec;
        if (!_diveFinished && diveEndSec > world.NowSec)
        {
            if (_isKnockback)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DistanceYalms = KnockbackDistance,
                    StartSec = _startSec,
                    EndSec = diveEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            else
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    _originXZ, ProximityRadius, MathF.Max(world.NowSec, diveEndSec - 0.35f), diveEndSec, id: _diveAid, dangerWeight: 3f, actionId: _diveAid));
            }
        }

        if (_resolveEndSec <= world.NowSec)
            return;

        var hazStart = MathF.Max(world.NowSec, _resolveEndSec - 0.35f);
        var aid = _isPairs ? M3sAid.DiveboomPair : M3sAid.DiveboomSpread;
        M3sHelpers.EmitPartnerPairsOrSpread(in world, sink, _isPairs, SpreadStackRadius, hazStart, _resolveEndSec, aid);
    }

    private void Begin(in EncounterActor caster, in ActorCastInfo cast, float nowSec, bool isKb, bool isPairs, uint aoeId)
    {
        _active = true;
        _isKnockback = isKb;
        _isPairs = isPairs;
        _resolveHits = 0;
        _firstResolveHitSec = 0f;
        _diveFinished = false;
        _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        _startSec = nowSec;
        _diveEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
        _resolveEndSec = _diveEndSec + 4.3f;
        _diveAid = aoeId;
    }
}

/// <summary>
/// Barbarous Barrage knockback towers (cardinals 4-man KB23 -> corners 2-man KB19 -> center 8-man KB15).
/// </summary>
internal sealed class BarbarousBarrageComponent : EncounterComponent
{
    private const float TowerRadius = 4f;
    private const int StateNone = 0;
    private const int StateNS = 1;
    private const int StateEW = 2;
    private const int StateCorners = 3;
    private const int StateCenter = 4;
    private const int StateDone = 5;

    private int _state;
    private bool _startedNS;
    private float _startSec;
    private float _endSec;
    private readonly Vector2[] _positions = new Vector2[4];
    private int _posCount;
    private float _kbDist;

    private bool _hasMist;
    private float _mistFacing;
    private float _mistEndSec;

    public BarbarousBarrageComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _state = StateNone;
        _startedNS = false;
        _posCount = 0;
        _kbDist = 0f;
        _hasMist = false;
        _mistFacing = 0f;
        _mistEndSec = 0f;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrage);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageExplosion4);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageExplosion2);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageExplosion8);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageUnmitigatedExplosion);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageMurderousMist);
    }

    public override void OnMapEffect(in MapEffectEvent mapEffect)
    {
        if (_state == StateNone && mapEffect.State == 0x00020001u && (mapEffect.Index == 0x0E || mapEffect.Index == 0x0F))
        {
            _startedNS = mapEffect.Index == 0x0E;
            SetState(_startedNS ? StateNS : StateEW, mapEffect.ObservedAtSec, 10.1f);
        }
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == M3sAid.BarbarousBarrageMurderousMist)
        {
            _hasMist = true;
            _mistFacing = cast.RotationRad;
            _mistEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
        }
    }

    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == M3sAid.BarbarousBarrageMurderousMist)
            _hasMist = false;
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.BarbarousBarrageExplosion4:
                SetState(StateCorners, nowSec, 3f);
                break;
            case M3sAid.BarbarousBarrageExplosion2:
                SetState(StateCenter, nowSec, 3f);
                break;
            case M3sAid.BarbarousBarrageExplosion8:
            case M3sAid.BarbarousBarrageUnmitigatedExplosion:
                _state = StateDone;
                _posCount = 0;
                break;
            case M3sAid.BarbarousBarrageMurderousMist:
                _hasMist = false;
                break;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_state is > StateNone and < StateDone && world.NowSec > _endSec + 4f)
        {
            _state = StateDone;
            _posCount = 0;
        }
        if (_hasMist && world.NowSec > _mistEndSec + 0.5f)
            _hasMist = false;
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_state is StateNone or StateDone || _posCount == 0)
            return;

        byte soakers = _state switch
        {
            StateNS or StateEW => 4,
            StateCorners => 2,
            StateCenter => 8,
            _ => 1
        };

        var cornerSplitOpt = Module.ActiveStrategy.GetOption("barrage.corner_split", "adjacent");
        var mirrorCw = string.Equals(cornerSplitOpt, "mirror_cw", StringComparison.OrdinalIgnoreCase);

        var slots = default(SlotCandidateBuffer8);
        var kbTowerIdx = 0;
        var bestKbDistSq = float.MaxValue;
        var selfPos = world.Player.PartyPosition;
        var selfLp = PartyGroupHelper.ResolveLightPartyMask(selfPos);
        var selfPair = PartyGroupHelper.ResolvePartnerPairMask(selfPos);

        for (var i = 0; i < _posCount; i++)
        {
            var allowedPositions = PartyPositionMask.All;
            var anchor = _positions[i];
            var coreRadius = TowerRadius;

            if (_posCount == 2)
            {
                allowedPositions = i == 0 ? ChoreographyParsing.Group1Mask : ChoreographyParsing.Group2Mask;
            }
            else if (_posCount == 4)
            {
                // Corners: 0=NW, 1=SW, 2=NE, 3=SE.
                // StateNS (G1 North, G2 South) splits laterally N->NW/NE and S->SW/SE (11y, never 24.6y cross).
                // StateEW (G1 West, G2 East) splits laterally W->NW/SW and E->NE/SE (11y).
                if (_startedNS)
                {
                    allowedPositions = mirrorCw
                        ? (i switch
                        {
                            0 => PartyPositionMask.H1 | PartyPositionMask.D3,
                            2 => PartyPositionMask.MT | PartyPositionMask.D1,
                            1 => PartyPositionMask.H2 | PartyPositionMask.D4,
                            _ => PartyPositionMask.ST | PartyPositionMask.D2
                        })
                        : (i switch
                        {
                            0 => PartyPositionMask.MT | PartyPositionMask.D1,
                            2 => PartyPositionMask.H1 | PartyPositionMask.D3,
                            1 => PartyPositionMask.ST | PartyPositionMask.D2,
                            _ => PartyPositionMask.H2 | PartyPositionMask.D4
                        });
                }
                else
                {
                    allowedPositions = mirrorCw
                        ? (i switch
                        {
                            0 => PartyPositionMask.H1 | PartyPositionMask.D3,
                            1 => PartyPositionMask.MT | PartyPositionMask.D1,
                            2 => PartyPositionMask.H2 | PartyPositionMask.D4,
                            _ => PartyPositionMask.ST | PartyPositionMask.D2
                        })
                        : (i switch
                        {
                            0 => PartyPositionMask.MT | PartyPositionMask.D1,
                            1 => PartyPositionMask.H1 | PartyPositionMask.D3,
                            2 => PartyPositionMask.ST | PartyPositionMask.D2,
                            _ => PartyPositionMask.H2 | PartyPositionMask.D4
                        });
                }
            }
            else if (_posCount == 1 && _hasMist)
            {
                // Couple Wave 3 center KB (15y) to the Murderous Mist safe 90-degree wedge behind the boss.
                var aimDir = ResolveSafeKnockbackAimDir(_mistFacing + MathF.PI);
                anchor = _positions[0] + MechanicsMath.DirectionFromFacing(aimDir) * 1.5f;
                coreRadius = 1.8f;
            }

            slots[i] = new SlotCandidateSpec
            {
                SlotIndex = (byte)i,
                AnchorXZ = anchor,
                CoreRadiusYalms = coreRadius,
                AllowedPositions = allowedPositions,
                IsVitalSlot = true,
                MinSoakers = soakers,
                MaxSoakers = soakers
            };

            var dSq = Vector2.DistanceSquared(world.Player.PosXZ, _positions[i]);
            if (dSq < bestKbDistSq)
            {
                bestKbDistSq = dSq;
                kbTowerIdx = i;
            }
        }

        if (_posCount == 2 && selfLp != PartyPositionMask.None)
        {
            kbTowerIdx = selfLp == ChoreographyParsing.Group1Mask ? 0 : 1;
        }
        else if (_posCount == 4 && selfPair != PartyPositionMask.None)
        {
            for (var i = 0; i < 4; i++)
            {
                if ((slots[i].AllowedPositions & selfPair) == selfPair)
                {
                    kbTowerIdx = i;
                    break;
                }
            }
        }

        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.Knockback,
            OriginXZ = _positions[kbTowerIdx],
            DistanceYalms = _kbDist,
            StartSec = _startSec,
            EndSec = _endSec,
            IsRadial = true,
            ImmuneCanNegate = true,
            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
        });

        sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = M3sAid.BarbarousBarrage,
            StageIndex = (byte)_state,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = (byte)_posCount,
            Slots = slots,
            ResolveAtSec = _endSec,
            AllowedPartyMask = PartyBitMask.All8
        });
    }

    private static float ResolveSafeKnockbackAimDir(float safeCenterRad)
    {
        // Search within +-35 degrees of safeCenterRad (strictly inside the 90-degree safe cone)
        // for the direction that gives the largest clearance to the 30x30 arena wall (15y half-extent).
        var bestDir = safeCenterRad;
        var bestWallDist = -1f;
        const float maxOffsetRad = 35f * (MathF.PI / 180f);
        for (var step = -7; step <= 7; step++)
        {
            var dir = safeCenterRad + (step / 7f) * maxOffsetRad;
            var v = MechanicsMath.DirectionFromFacing(dir);
            var ax = MathF.Abs(v.X);
            var az = MathF.Abs(v.Y);
            var dxWall = ax > 1e-4f ? M3sEncounterScript.ArenaHalfExtent / ax : 100f;
            var dzWall = az > 1e-4f ? M3sEncounterScript.ArenaHalfExtent / az : 100f;
            var wallDist = MathF.Min(dxWall, dzWall);
            if (wallDist > bestWallDist)
            {
                bestWallDist = wallDist;
                bestDir = dir;
            }
        }
        return bestDir;
    }

    private void SetState(int state, float nowSec, float delaySec)
    {
        if (_state == state)
            return;
        _state = state;
        _startSec = nowSec;
        _endSec = nowSec + delaySec;
        var c = M3sEncounterScript.ArenaCenterXZ;
        switch (state)
        {
            case StateNS:
                _positions[0] = new Vector2(c.X, c.Y - 11f);
                _positions[1] = new Vector2(c.X, c.Y + 11f);
                _posCount = 2;
                _kbDist = 23f;
                break;
            case StateEW:
                _positions[0] = new Vector2(c.X - 11f, c.Y);
                _positions[1] = new Vector2(c.X + 11f, c.Y);
                _posCount = 2;
                _kbDist = 23f;
                break;
            case StateCorners:
                _positions[0] = new Vector2(c.X - 11f, c.Y - 11f);
                _positions[1] = new Vector2(c.X - 11f, c.Y + 11f);
                _positions[2] = new Vector2(c.X + 11f, c.Y - 11f);
                _positions[3] = new Vector2(c.X + 11f, c.Y + 11f);
                _posCount = 4;
                _kbDist = 19f;
                break;
            case StateCenter:
                _positions[0] = c;
                _posCount = 1;
                _kbDist = 15f;
                break;
            default:
                _posCount = 0;
                _kbDist = 0f;
                break;
        }
    }
}

/// <summary>
/// Barbarous Barrage Lariat Combo two-hit charge rectangles (70x17 half-width).
/// </summary>
internal sealed class BarbarousBarrageLariatComboComponent : EncounterComponent
{
    private const float RectLength = 70f;
    private const float RectHalfWidth = 17f;
    private const float HalfPi = MathF.PI * 0.5f;

    private struct PendingRect
    {
        public Vector2 OriginXZ;
        public float FacingRad;
        public float StartSec;
        public float EndSec;
        public uint Id;
    }

    private readonly PendingRect[] _rects = new PendingRect[4];
    private int _count;

    public BarbarousBarrageLariatComboComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _count = 0;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageLariatComboFirstRR);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageLariatComboFirstRL);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageLariatComboFirstLL);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageLariatComboFirstLR);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageLariatComboSecondRR);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageLariatComboSecondRL);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageLariatComboSecondLL);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageLariatComboSecondLR);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageLariatComboFirstRAoe);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageLariatComboFirstLAoe);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageLariatComboSecondRAoe);
        sink.RegisterOwnedActionId(M3sAid.BarbarousBarrageLariatComboSecondLAoe);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.BarbarousBarrageLariatComboFirstRAoe:
            case M3sAid.BarbarousBarrageLariatComboFirstLAoe:
            case M3sAid.BarbarousBarrageLariatComboSecondRAoe:
            case M3sAid.BarbarousBarrageLariatComboSecondLAoe:
            {
                var isRight = cast.ActionId is M3sAid.BarbarousBarrageLariatComboFirstRAoe or M3sAid.BarbarousBarrageLariatComboSecondRAoe;
                var isFirst = cast.ActionId is M3sAid.BarbarousBarrageLariatComboFirstRAoe or M3sAid.BarbarousBarrageLariatComboFirstLAoe;
                var lateralOff = isRight ? -HalfPi : HalfPi;
                var baseOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var shiftedOrigin = baseOrigin + MechanicsMath.DirectionFromFacing(cast.RotationRad + lateralOff) * 12f;
                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + (isFirst ? 6.1f : 3.1f);
                if (_count > 0)
                {
                    _rects[0].OriginXZ = shiftedOrigin;
                    _rects[0].FacingRad = cast.RotationRad;
                    _rects[0].EndSec = end;
                    _rects[0].Id = cast.ActionId;
                }
                else
                {
                    Push(shiftedOrigin, cast.RotationRad, nowSec, end, cast.ActionId);
                }
                return;
            }
        }

        float off1 = 0f;
        float off2 = 0f;
        var matched = true;
        switch (cast.ActionId)
        {
            case M3sAid.BarbarousBarrageLariatComboFirstRR:
                off1 = -HalfPi; off2 = -HalfPi; break;
            case M3sAid.BarbarousBarrageLariatComboFirstRL:
                off1 = -HalfPi; off2 = HalfPi; break;
            case M3sAid.BarbarousBarrageLariatComboFirstLR:
                off1 = HalfPi; off2 = -HalfPi; break;
            case M3sAid.BarbarousBarrageLariatComboFirstLL:
                off1 = HalfPi; off2 = HalfPi; break;
            default:
                matched = false; break;
        }
        if (!matched)
            return;

        var from = caster.PosXZ;
        var hasDest = cast.HasLocation && Vector2.DistanceSquared(cast.LocationXZ, from) >= 1f;
        var to = hasDest ? cast.LocationXZ : from + MechanicsMath.DirectionFromFacing(cast.RotationRad) * 15f;
        var offset = (to - from) * 0.6667f;
        var dir1 = hasDest ? MechanicsMath.FacingFromDirection(offset) : cast.RotationRad;
        var dir2 = dir1 + MathF.PI;
        var end1 = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.9f) + 1.2f;
        var end2 = end1 + 4.4f;

        _count = 0;
        var id1 = off1 < 0f ? M3sAid.BarbarousBarrageLariatComboFirstRAoe : M3sAid.BarbarousBarrageLariatComboFirstLAoe;
        var id2 = off2 < 0f ? M3sAid.BarbarousBarrageLariatComboSecondRAoe : M3sAid.BarbarousBarrageLariatComboSecondLAoe;
        Push(from - offset + MechanicsMath.DirectionFromFacing(dir1 + off1) * 12f, dir1, nowSec, end1, id1);
        Push(to + offset + MechanicsMath.DirectionFromFacing(dir2 + off2) * 12f, dir2, end1, end2, id2);
    }

    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId is M3sAid.BarbarousBarrageLariatComboFirstRAoe
            or M3sAid.BarbarousBarrageLariatComboFirstLAoe
            or M3sAid.BarbarousBarrageLariatComboSecondRAoe
            or M3sAid.BarbarousBarrageLariatComboSecondLAoe)
        {
            PopFirst();
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_count > 0 && world.NowSec > _rects[0].EndSec + 1.5f)
            PopFirst();
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_count <= 0)
            return;

        ref readonly var cur = ref _rects[0];
        var curStart = MathF.Max(world.NowSec, cur.EndSec - 0.35f);
        sink.SubmitHazard(HazardSpec.Rect(
            cur.OriginXZ, cur.FacingRad, RectLength, RectHalfWidth, curStart, cur.EndSec, id: cur.Id, dangerWeight: 3f, actionId: cur.Id));

        if (_count > 1)
        {
            ref readonly var next = ref _rects[1];
            var nextStart = MathF.Max(world.NowSec, next.EndSec - 0.35f);
            sink.SubmitFutureHazard(HazardSpec.Rect(
                next.OriginXZ, next.FacingRad, RectLength, RectHalfWidth, nextStart, next.EndSec, id: next.Id, dangerWeight: 3f, actionId: next.Id));
        }
    }

    private void Push(Vector2 origin, float facing, float startSec, float endSec, uint id)
    {
        if (_count >= _rects.Length)
            return;
        _rects[_count++] = new PendingRect
        {
            OriginXZ = origin,
            FacingRad = facing,
            StartSec = startSec,
            EndSec = endSec,
            Id = id
        };
    }

    private void PopFirst()
    {
        if (_count <= 0)
            return;
        for (var i = 1; i < _count; i++)
            _rects[i - 1] = _rects[i];
        _count--;
    }
}

/// <summary>
/// Tag Team and Fuses of Fury clone chain cleaves plus Fuses of Fury Murderous Mist cone.
/// </summary>
internal sealed class TagTeamAndFusesOfFuryComponent : EncounterComponent
{
    private const float RectLength = 70f;
    private const float RectHalfWidth = 17f;
    private const float MistRange = 40f;
    private const float MistHalfAngleRad = 135f * (MathF.PI / 180f);

    private struct CleaveRect
    {
        public ulong CasterId;
        public Vector2 BaseOriginXZ;
        public Vector2 OriginXZ;
        public float FacingRad;
        public float LateralOffsetRad;
        public float StartSec;
        public float EndSec;
        public uint Id;
        public bool IsFirst;
    }

    private readonly CleaveRect[] _aoes = new CleaveRect[4];
    private int _aoeCount;
    private readonly ulong[] _tetherTargetIds = new ulong[8];
    private readonly ulong[] _tetherSourceIds = new ulong[8];
    private int _tetherCount;
    private bool _hasMist;
    private Vector2 _mistOrigin;
    private float _mistFacing;
    private float _mistStartSec;
    private float _mistEndSec;

    public TagTeamAndFusesOfFuryComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _aoeCount = 0;
        ClearTethers();
        _hasMist = false;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M3sAid.TagTeam);
        sink.RegisterOwnedActionId(M3sAid.ChainDeathmatch);
        sink.RegisterOwnedActionId(M3sAid.ChainDeathmatchVisual);
        sink.RegisterOwnedActionId(M3sAid.TagTeamLariatComboFirstRAoe);
        sink.RegisterOwnedActionId(M3sAid.TagTeamLariatComboFirstLAoe);
        sink.RegisterOwnedActionId(M3sAid.TagTeamLariatComboSecondRAoe);
        sink.RegisterOwnedActionId(M3sAid.TagTeamLariatComboSecondLAoe);
        sink.RegisterOwnedActionId(M3sAid.PunishingChain);
        sink.RegisterOwnedActionId(M3sAid.FusesOfFury);
        sink.RegisterOwnedActionId(M3sAid.FusesOfFuryMurderousMist);
        sink.RegisterOwnedActionId(M3sAid.FusesOfFuryLariatComboFirstRAoe);
        sink.RegisterOwnedActionId(M3sAid.FusesOfFuryLariatComboFirstLAoe);
        sink.RegisterOwnedActionId(M3sAid.FusesOfFuryLariatComboSecondRAoe);
        sink.RegisterOwnedActionId(M3sAid.FusesOfFuryLariatComboSecondLAoe);
        sink.RegisterOwnedTetherId(M3sTetherId.ChainDeathmatch);
        sink.RegisterOwnedTetherId(M3sTetherId.FusesOfFury);
    }

    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId is not (M3sTetherId.ChainDeathmatch or M3sTetherId.FusesOfFury))
            return;
        if (tether.TargetEntityId == 0UL)
            return;
        // Normalize (cloneId, playerId) regardless of tether direction.
        var playerId = source.IsPlayer ? source.EntityId : tether.TargetEntityId;
        var cloneId = source.IsPlayer ? tether.TargetEntityId : source.EntityId;
        StoreTether(cloneId, playerId);
    }

    private void StoreTether(ulong sourceId, ulong targetId)
    {
        for (var i = 0; i < _tetherCount; i++)
        {
            if (_tetherTargetIds[i] == targetId)
            {
                _tetherSourceIds[i] = sourceId;
                return;
            }
        }
        if (_tetherCount < 8)
        {
            _tetherTargetIds[_tetherCount] = targetId;
            _tetherSourceIds[_tetherCount] = sourceId;
            _tetherCount++;
        }
    }

    private void ClearTethers()
    {
        Array.Clear(_tetherTargetIds, 0, _tetherTargetIds.Length);
        Array.Clear(_tetherSourceIds, 0, _tetherSourceIds.Length);
        _tetherCount = 0;
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.TagTeamLariatComboFirstRAoe:
            case M3sAid.TagTeamLariatComboFirstLAoe:
            case M3sAid.FusesOfFuryLariatComboFirstRAoe:
            case M3sAid.FusesOfFuryLariatComboFirstLAoe:
                if (_aoeCount < _aoes.Length)
                {
                    var isRight = cast.ActionId is M3sAid.TagTeamLariatComboFirstRAoe or M3sAid.FusesOfFuryLariatComboFirstRAoe;
                    var lateralOff = isRight ? -MathF.PI * 0.5f : MathF.PI * 0.5f;
                    var baseOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _aoes[_aoeCount++] = new CleaveRect
                    {
                        CasterId = caster.EntityId,
                        BaseOriginXZ = baseOrigin,
                        OriginXZ = baseOrigin + MechanicsMath.DirectionFromFacing(cast.RotationRad + lateralOff) * 12f,
                        FacingRad = cast.RotationRad,
                        LateralOffsetRad = lateralOff,
                        StartSec = nowSec,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.1f,
                        Id = cast.ActionId,
                        IsFirst = true
                    };
                }
                break;
            case M3sAid.TagTeamLariatComboSecondRAoe:
            case M3sAid.TagTeamLariatComboSecondLAoe:
            case M3sAid.FusesOfFuryLariatComboSecondRAoe:
            case M3sAid.FusesOfFuryLariatComboSecondLAoe:
            {
                var isRight = cast.ActionId is M3sAid.TagTeamLariatComboSecondRAoe or M3sAid.FusesOfFuryLariatComboSecondRAoe;
                var lateralOff = isRight ? -MathF.PI * 0.5f : MathF.PI * 0.5f;
                var baseOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var shiftedOrigin = baseOrigin + MechanicsMath.DirectionFromFacing(cast.RotationRad + lateralOff) * 12f;
                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.8f;
                var matched = false;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (!_aoes[i].IsFirst && Vector2.DistanceSquared(_aoes[i].BaseOriginXZ, baseOrigin) <= 4f)
                    {
                        _aoes[i].BaseOriginXZ = baseOrigin;
                        _aoes[i].OriginXZ = shiftedOrigin;
                        _aoes[i].FacingRad = cast.RotationRad;
                        _aoes[i].LateralOffsetRad = lateralOff;
                        _aoes[i].EndSec = end;
                        _aoes[i].Id = cast.ActionId;
                        matched = true;
                        break;
                    }
                }
                if (!matched && _aoeCount < _aoes.Length)
                {
                    _aoes[_aoeCount++] = new CleaveRect
                    {
                        BaseOriginXZ = baseOrigin,
                        OriginXZ = shiftedOrigin,
                        FacingRad = cast.RotationRad,
                        LateralOffsetRad = lateralOff,
                        StartSec = nowSec,
                        EndSec = end,
                        Id = cast.ActionId,
                        IsFirst = false
                    };
                }
                break;
            }
            case M3sAid.FusesOfFuryMurderousMist:
                _hasMist = true;
                _mistOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _mistFacing = cast.RotationRad;
                _mistStartSec = nowSec;
                _mistEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
                break;
        }
    }

    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == M3sAid.FusesOfFuryMurderousMist)
        {
            _hasMist = false;
            return;
        }

        var isFirst = cast.ActionId is M3sAid.TagTeamLariatComboFirstRAoe
            or M3sAid.TagTeamLariatComboFirstLAoe
            or M3sAid.FusesOfFuryLariatComboFirstRAoe
            or M3sAid.FusesOfFuryLariatComboFirstLAoe;
        var isSecond = cast.ActionId is M3sAid.TagTeamLariatComboSecondRAoe
            or M3sAid.TagTeamLariatComboSecondLAoe
            or M3sAid.FusesOfFuryLariatComboSecondRAoe
            or M3sAid.FusesOfFuryLariatComboSecondLAoe;
        if (!isFirst && !isSecond)
            return;

        var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        var idx = -1;
        for (var i = 0; i < _aoeCount; i++)
        {
            if ((_aoes[i].CasterId != 0UL && _aoes[i].CasterId == caster.EntityId)
                || Vector2.DistanceSquared(_aoes[i].BaseOriginXZ, pos) <= 4f)
            {
                idx = i;
                break;
            }
        }
        if (idx < 0)
            return;

        if (isFirst)
        {
            var c = M3sEncounterScript.ArenaCenterXZ;
            ref var aoe = ref _aoes[idx];
            aoe.BaseOriginXZ = c - (aoe.BaseOriginXZ - c);
            aoe.FacingRad += MathF.PI;
            aoe.OriginXZ = aoe.BaseOriginXZ + MechanicsMath.DirectionFromFacing(aoe.FacingRad + aoe.LateralOffsetRad) * 12f;
            aoe.StartSec = nowSec;
            aoe.EndSec = nowSec + 4.3f;
            aoe.IsFirst = false;

            // Only clear tethers after ALL clones finish their first cleave.
            var anyFirstRemaining = false;
            for (var i = 0; i < _aoeCount; i++)
            {
                if (_aoes[i].IsFirst)
                {
                    anyFirstRemaining = true;
                    break;
                }
            }
            if (!anyFirstRemaining)
                ClearTethers();
        }
        else
        {
            for (var i = idx + 1; i < _aoeCount; i++)
                _aoes[i - 1] = _aoes[i];
            _aoeCount--;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        for (var i = _aoeCount - 1; i >= 0; i--)
        {
            if (world.NowSec > _aoes[i].EndSec + 1.5f)
            {
                for (var j = i + 1; j < _aoeCount; j++)
                    _aoes[j - 1] = _aoes[j];
                _aoeCount--;
            }
        }
        if (_hasMist && world.NowSec > _mistEndSec + 1.0f)
            _hasMist = false;
        if (_aoeCount == 0 && _tetherCount > 0 && !_hasMist)
            ClearTethers();
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_hasMist)
        {
            var mistStart = MathF.Max(world.NowSec, _mistEndSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Cone(
                _mistOrigin, _mistFacing, MistRange, MistHalfAngleRad, mistStart, _mistEndSec,
                id: M3sAid.FusesOfFuryMurderousMist, dangerWeight: 3f, actionId: M3sAid.FusesOfFuryMurderousMist));
        }

        if (_aoeCount <= 0)
            return;

        ulong mySourceId = 0UL;
        for (var i = 0; i < _tetherCount; i++)
        {
            if (_tetherTargetIds[i] == world.Player.EntityId)
            {
                mySourceId = _tetherSourceIds[i];
                break;
            }
        }

        EncounterActor mySource = default;
        var hasMySource = mySourceId != 0UL && world.TryFindActor(mySourceId, out mySource);
        var mySourcePos = hasMySource ? mySource.PosXZ : Vector2.Zero;

        var mySafeIdx = -1;
        for (var i = 0; i < _aoeCount; i++)
        {
            ref readonly var aoe = ref _aoes[i];
            var isMySafeRect = aoe.IsFirst && mySourceId != 0UL
                && ((aoe.CasterId != 0UL && aoe.CasterId == mySourceId)
                    || (aoe.CasterId == 0UL && hasMySource && Vector2.DistanceSquared(mySourcePos, aoe.BaseOriginXZ) <= 9f));
            if (isMySafeRect)
            {
                mySafeIdx = i;
            }
            else
            {
                var hazStart = MathF.Max(world.NowSec, aoe.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(
                    aoe.OriginXZ, aoe.FacingRad, RectLength, RectHalfWidth, hazStart, aoe.EndSec,
                    id: aoe.Id ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: aoe.Id));
            }
        }

        if (mySafeIdx >= 0)
        {
            ref readonly var myAoe = ref _aoes[mySafeIdx];
            var safeGoalPos = ResolveSafeLaneTarget(in world, mySafeIdx);
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = safeGoalPos,
                RadiusYalms = 3.0f,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 6f,
                StartSec = myAoe.StartSec,
                EndSec = myAoe.EndSec,
                IsMandatory = true
            });
        }
    }

    private Vector2 ResolveSafeLaneTarget(in EncounterWorldView world, int mySafeIdx)
    {
        var c = M3sEncounterScript.ArenaCenterXZ;
        var minBound = M3sEncounterScript.ArenaHalfExtent - 2.0f;
        var playerPos = world.Player.PosXZ;

        // Pass 0: strict margin (1.5y inside my clone, 1.5y outside other clones & mist).
        // Pass 1: relaxed margin (0.4y) fallback if lanes are very tight.
        for (var pass = 0; pass < 2; pass++)
        {
            var myHalfW = pass == 0 ? RectHalfWidth - 1.5f : RectHalfWidth - 0.4f;
            var otherHalfW = pass == 0 ? RectHalfWidth + 1.5f : RectHalfWidth + 0.4f;
            var mistPad = pass == 0 ? 0.08f : 0.02f;
            var found = false;
            var bestScore = float.MaxValue;
            var bestPos = c;

            for (var ix = -6; ix <= 6; ix++)
            {
                var px = c.X + (ix / 6f) * minBound;
                for (var iz = -6; iz <= 6; iz++)
                {
                    var pz = c.Y + (iz / 6f) * minBound;
                    var cand = new Vector2(px, pz);
                    if (!IsPointInRect(cand, in _aoes[mySafeIdx], myHalfW))
                        continue;

                    var blocked = false;
                    for (var j = 0; j < _aoeCount; j++)
                    {
                        if (j == mySafeIdx)
                            continue;
                        if (IsPointInRect(cand, in _aoes[j], otherHalfW))
                        {
                            blocked = true;
                            break;
                        }
                    }
                    if (blocked)
                        continue;

                    if (_hasMist && IsPointInCone(cand, _mistOrigin, _mistFacing, MistRange, MistHalfAngleRad + mistPad))
                        continue;

                    var score = Vector2.DistanceSquared(cand, playerPos) + 0.05f * Vector2.DistanceSquared(cand, c);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestPos = cand;
                        found = true;
                    }
                }
            }

            if (found)
                return bestPos;
        }

        // Clamped fallback inside arena near my clone's lane centerline.
        ref readonly var my = ref _aoes[mySafeIdx];
        var fwd = MechanicsMath.DirectionFromFacing(my.FacingRad);
        var proj = Math.Clamp(Vector2.Dot(c - my.OriginXZ, fwd), 2f, RectLength - 2f);
        var fallback = my.OriginXZ + fwd * proj;
        return new Vector2(
            Math.Clamp(fallback.X, c.X - minBound, c.X + minBound),
            Math.Clamp(fallback.Y, c.Y - minBound, c.Y + minBound));
    }

    private static bool IsPointInRect(Vector2 p, in CleaveRect rect, float halfWidth)
    {
        var fwd = MechanicsMath.DirectionFromFacing(rect.FacingRad);
        var rel = p - rect.OriginXZ;
        var along = Vector2.Dot(rel, fwd);
        if (along < 0f || along > RectLength)
            return false;
        var perp = MathF.Abs(rel.X * fwd.Y - rel.Y * fwd.X);
        return perp <= halfWidth;
    }

    private static bool IsPointInCone(Vector2 p, Vector2 origin, float facingRad, float range, float halfAngleRad)
    {
        var rel = p - origin;
        var dSq = rel.LengthSquared();
        if (dSq > range * range)
            return false;
        if (dSq < 1e-4f)
            return true;
        var dir = MechanicsMath.DirectionFromFacing(facingRad);
        var cos = Vector2.Dot(rel, dir) / MathF.Sqrt(dSq);
        return cos >= MathF.Cos(halfAngleRad);
    }
}

/// <summary>
/// Final Fusedown bombs (radius 8) and two-wave player spreads (radius 6).
/// </summary>
internal sealed class FinalFusedownComponent : EncounterComponent
{
    private const float BombRadius = 8f;
    private const float SpreadRadius = 6f;

    private struct TimedCircle
    {
        public Vector2 PosXZ;
        public ulong TargetId;
        public float StartSec;
        public float EndSec;
        public uint Id;
    }

    private readonly TimedCircle[] _bombs = new TimedCircle[12];
    private int _bombCount;
    private readonly TimedCircle[] _spreadsWave1 = new TimedCircle[8];
    private int _wave1Count;
    private readonly TimedCircle[] _spreadsWave2 = new TimedCircle[8];
    private int _wave2Count;
    private int _spreadWaveIndex;
    private int _wave1Hits;
    private float _wave1FirstHitSec;
    private int _wave2Hits;
    private float _wave2FirstHitSec;

    public FinalFusedownComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _bombCount = 0;
        _wave1Count = 0;
        _wave2Count = 0;
        _spreadWaveIndex = 0;
        _wave1Hits = 0;
        _wave1FirstHitSec = 0f;
        _wave2Hits = 0;
        _wave2FirstHitSec = 0f;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M3sAid.FinalFusedown);
        sink.RegisterOwnedActionId(M3sAid.FinalFusedownSelfDestructShort);
        sink.RegisterOwnedActionId(M3sAid.FinalFusedownSelfDestructLong);
        sink.RegisterOwnedActionId(M3sAid.FinalFusedownExplosionShort);
        sink.RegisterOwnedActionId(M3sAid.FinalFusedownExplosionLong);
    }

    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        switch (status.StatusId)
        {
            case M3sSid.FinalFusedownFutureSelfDestructShort:
            case M3sSid.FinalFusedownImminentSelfDestructShort:
            {
                var fallback = status.StatusId == M3sSid.FinalFusedownFutureSelfDestructShort ? 12.2f : 5.0f;
                var endSec = nowSec + (status.RemainingSec > 0.5f ? status.RemainingSec : fallback);
                UpsertBomb(actor.EntityId, actor.PosXZ, nowSec, endSec, M3sAid.FinalFusedownSelfDestructShort);
                break;
            }
            case M3sSid.FinalFusedownFutureSelfDestructLong:
            case M3sSid.FinalFusedownImminentSelfDestructLong:
            {
                var fallback = status.StatusId == M3sSid.FinalFusedownFutureSelfDestructLong ? 17.2f : 5.0f;
                var endSec = nowSec + (status.RemainingSec > 0.5f ? status.RemainingSec : fallback);
                UpsertBomb(actor.EntityId, actor.PosXZ, nowSec, endSec, M3sAid.FinalFusedownSelfDestructLong);
                break;
            }
            case M3sSid.FinalFusedownFutureExplosionShort:
            case M3sSid.FinalFusedownImminentExplosionShort:
            {
                var fallback = status.StatusId == M3sSid.FinalFusedownFutureExplosionShort ? 12.2f : 5.0f;
                var endSec = nowSec + (status.RemainingSec > 0.5f ? status.RemainingSec : fallback);
                UpsertSpread(_spreadsWave1, ref _wave1Count, actor.EntityId, nowSec, endSec, M3sAid.FinalFusedownExplosionShort);
                if (_spreadWaveIndex == 0)
                    _spreadWaveIndex = 1;
                break;
            }
            case M3sSid.FinalFusedownFutureExplosionLong:
            case M3sSid.FinalFusedownImminentExplosionLong:
            {
                var fallback = status.StatusId == M3sSid.FinalFusedownFutureExplosionLong ? 17.2f : 5.0f;
                var endSec = nowSec + (status.RemainingSec > 0.5f ? status.RemainingSec : fallback);
                UpsertSpread(_spreadsWave2, ref _wave2Count, actor.EntityId, nowSec, endSec, M3sAid.FinalFusedownExplosionLong);
                if (_spreadWaveIndex == 0 && _wave1Count == 0 && status.StatusId == M3sSid.FinalFusedownImminentExplosionLong)
                    _spreadWaveIndex = 2;
                break;
            }
        }
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.FinalFusedownSelfDestructShort:
            case M3sAid.FinalFusedownSelfDestructLong:
                if (_bombCount > 0)
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var bestIdx = 0;
                    var bestDistSq = float.MaxValue;
                    for (var i = 0; i < _bombCount; i++)
                    {
                        var dSq = Vector2.DistanceSquared(_bombs[i].PosXZ, pos);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestIdx = i;
                        }
                    }
                    for (var i = bestIdx + 1; i < _bombCount; i++)
                        _bombs[i - 1] = _bombs[i];
                    _bombCount--;
                }
                break;
            case M3sAid.FinalFusedownExplosionShort:
                if (_wave1Hits == 0)
                    _wave1FirstHitSec = nowSec;
                _wave1Hits++;
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = _wave1Count - 1; i >= 0; i--)
                    {
                        if (_spreadsWave1[i].TargetId == cast.TargetEntityId)
                        {
                            _spreadsWave1[i] = _spreadsWave1[--_wave1Count];
                            break;
                        }
                    }
                }
                if (_wave1Hits >= 4 || _wave1Count == 0)
                {
                    _spreadWaveIndex = 2;
                    _wave1Hits = 0;
                    _wave1FirstHitSec = 0f;
                }
                break;
            case M3sAid.FinalFusedownExplosionLong:
                if (_wave2Hits == 0)
                    _wave2FirstHitSec = nowSec;
                _wave2Hits++;
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = _wave2Count - 1; i >= 0; i--)
                    {
                        if (_spreadsWave2[i].TargetId == cast.TargetEntityId)
                        {
                            _spreadsWave2[i] = _spreadsWave2[--_wave2Count];
                            break;
                        }
                    }
                }
                if (_wave2Hits >= 4 || _wave2Count == 0)
                {
                    _wave1Count = 0;
                    _wave2Count = 0;
                    _spreadWaveIndex = 0;
                    _wave2Hits = 0;
                    _wave2FirstHitSec = 0f;
                }
                break;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        for (var i = 0; i < _bombCount; i++)
        {
            if (_bombs[i].TargetId != 0UL
                && world.TryFindActor(_bombs[i].TargetId, out var bombActor)
                && bombActor.DataId == M3sOid.LitFuse)
            {
                _bombs[i].PosXZ = bombActor.PosXZ;
            }
        }
        while (_bombCount > 0 && world.NowSec > _bombs[0].EndSec + 1.0f)
        {
            for (var i = 1; i < _bombCount; i++)
                _bombs[i - 1] = _bombs[i];
            _bombCount--;
        }
        if (_spreadWaveIndex == 1 && (_wave1Hits > 0 ? world.NowSec > _wave1FirstHitSec + 0.5f : (_wave1Count > 0 && world.NowSec > _spreadsWave1[0].EndSec + 1.0f)))
        {
            _spreadWaveIndex = 2;
            _wave1Hits = 0;
            _wave1FirstHitSec = 0f;
        }
        if (_spreadWaveIndex == 2 && (_wave2Hits > 0 ? world.NowSec > _wave2FirstHitSec + 0.5f : (_wave2Count > 0 && world.NowSec > _spreadsWave2[0].EndSec + 1.0f)))
        {
            _wave1Count = 0;
            _wave2Count = 0;
            _spreadWaveIndex = 0;
            _wave2Hits = 0;
            _wave2FirstHitSec = 0f;
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var activeBombs = _bombCount < 4 ? _bombCount : 4;
        for (var i = 0; i < activeBombs; i++)
        {
            ref readonly var b = ref _bombs[i];
            var start = MathF.Max(world.NowSec, b.EndSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Circle(b.PosXZ, BombRadius, start, b.EndSec, id: b.Id ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: b.Id));
        }
        for (var i = 4; i < _bombCount && i < 8; i++)
        {
            ref readonly var b = ref _bombs[i];
            var start = MathF.Max(world.NowSec, b.EndSec - 0.35f);
            sink.SubmitFutureHazard(HazardSpec.Circle(b.PosXZ, BombRadius, start, b.EndSec, id: b.Id ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: b.Id));
        }

        if (_spreadWaveIndex == 1)
        {
            EmitSpreads(in world, sink, _spreadsWave1, _wave1Count);
        }
        else if (_spreadWaveIndex == 2)
        {
            EmitSpreads(in world, sink, _spreadsWave2, _wave2Count);
        }
    }

    private static void EmitSpreads(in EncounterWorldView world, IMechanicSink sink, TimedCircle[] arr, int count)
    {
        var selfId = world.Player.EntityId;
        var selfSpreadIdx = -1;
        for (var i = 0; i < count; i++)
        {
            if (arr[i].TargetId == selfId)
            {
                selfSpreadIdx = i;
                break;
            }
        }

        if (selfSpreadIdx >= 0)
        {
            // Local player carries the active 6y spread: avoid ALL other alive party members (both same-wave and opposite-wave).
            ref readonly var selfSpread = ref arr[selfSpreadIdx];
            var start = MathF.Max(world.NowSec, selfSpread.EndSec - 0.35f);
            var party = world.Party;
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var member = ref party[i];
                if (member.IsDead || member.EntityId == selfId)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    member.PosXZ, SpreadRadius, start, selfSpread.EndSec,
                    HazardCertainty.AllyOwnedDynamic, member.EntityId,
                    selfSpread.Id ^ unchecked((uint)member.EntityId), dangerWeight: 2f, actionId: selfSpread.Id));
            }
            return;
        }

        // Local player is opposite-wave: avoid all active spread carriers.
        for (var i = 0; i < count; i++)
        {
            ref readonly var s = ref arr[i];
            if (s.TargetId == selfId)
                continue;
            if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                continue;
            var start = MathF.Max(world.NowSec, s.EndSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Circle(
                target.PosXZ, SpreadRadius, start, s.EndSec,
                HazardCertainty.AllyOwnedDynamic, s.TargetId, s.Id ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: s.Id));
        }
    }

    private void UpsertBomb(ulong actorId, Vector2 pos, float startSec, float endSec, uint id)
    {
        // Resync existing bomb if Imminent arrives after Future.
        for (var i = 0; i < _bombCount; i++)
        {
            var sameActor = actorId != 0UL && _bombs[i].TargetId == actorId;
            var samePos = _bombs[i].Id == id && Vector2.DistanceSquared(_bombs[i].PosXZ, pos) <= 4f;
            if (sameActor || samePos)
            {
                var updated = _bombs[i];
                updated.PosXZ = pos;
                updated.TargetId = actorId != 0UL ? actorId : updated.TargetId;
                updated.EndSec = endSec;
                for (var j = i + 1; j < _bombCount; j++)
                    _bombs[j - 1] = _bombs[j];
                _bombCount--;
                InsertBombSorted(updated);
                return;
            }
        }
        InsertBombSorted(new TimedCircle
        {
            PosXZ = pos,
            TargetId = actorId,
            StartSec = startSec,
            EndSec = endSec,
            Id = id
        });
    }

    private void InsertBombSorted(TimedCircle item)
    {
        if (_bombCount >= _bombs.Length)
            return;
        var insertAt = _bombCount;
        while (insertAt > 0 && _bombs[insertAt - 1].EndSec > item.EndSec)
        {
            _bombs[insertAt] = _bombs[insertAt - 1];
            insertAt--;
        }
        _bombs[insertAt] = item;
        _bombCount++;
    }

    private static void UpsertSpread(TimedCircle[] arr, ref int count, ulong targetId, float startSec, float endSec, uint id)
    {
        if (targetId == 0UL)
            return;
        for (var i = 0; i < count; i++)
        {
            if (arr[i].TargetId == targetId)
            {
                arr[i].EndSec = endSec;
                return;
            }
        }
        if (count < arr.Length)
        {
            arr[count++] = new TimedCircle
            {
                TargetId = targetId,
                StartSec = startSec,
                EndSec = endSec,
                Id = id
            };
        }
    }
}

/// <summary>
/// Fusefield dynamic center voidzone and Bombarium spark order intercepts.
/// </summary>
internal sealed class FusefieldComponent : EncounterComponent
{
    private struct SparkEntry
    {
        public ulong SparkId;
        public ulong TargetId;
        public int Order;
    }

    private readonly SparkEntry[] _sparks = new SparkEntry[8];
    private int _sparkCount;
    private readonly int[] _orderBySlot = new int[8];
    private readonly ulong[] _orderTargetIds = new ulong[8];
    private readonly float[] _orderExpireSec = new float[8];
    private readonly ulong[] _magicVulnIds = new ulong[8];
    private readonly float[] _magicVulnExpireSec = new float[8];
    private float _lastPopSec;
    private bool _previewActive;
    private float _previewStartSec;
    private float _previewEndSec;
    private bool _voidzoneActive;

    public FusefieldComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _sparkCount = 0;
        Array.Clear(_orderBySlot, 0, _orderBySlot.Length);
        Array.Clear(_orderTargetIds, 0, _orderTargetIds.Length);
        Array.Clear(_orderExpireSec, 0, _orderExpireSec.Length);
        Array.Clear(_magicVulnIds, 0, _magicVulnIds.Length);
        Array.Clear(_magicVulnExpireSec, 0, _magicVulnExpireSec.Length);
        _lastPopSec = -100f;
        _previewActive = false;
        _voidzoneActive = false;
        if (Module is M3sEncounterScript script)
            script.ClearArenaModifierSynced(M3sEncounterScript.ModIdFuseField);
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M3sAid.Fusefield);
        sink.RegisterOwnedActionId(M3sAid.BombarianFlame);
        sink.RegisterOwnedActionId(M3sAid.FusefieldVisualStart);
        sink.RegisterOwnedActionId(M3sAid.FusefieldVisualEnd);
        sink.RegisterOwnedActionId(M3sAid.Fuseflare);
        sink.RegisterOwnedActionId(M3sAid.ManaExplosion);
        sink.RegisterOwnedActionId(M3sAid.ManaExplosionKill);
        sink.RegisterOwnedTetherId(M3sTetherId.Fusefield);
    }

    public override void OnMapEffect(in MapEffectEvent mapEffect)
    {
        if (mapEffect.Index != 0x13)
            return;
        switch (mapEffect.State)
        {
            case 0x00020001u:
                _previewActive = true;
                _previewStartSec = mapEffect.ObservedAtSec;
                _previewEndSec = mapEffect.ObservedAtSec + 9.1f;
                break;
            case 0x00200010u:
                _previewActive = false;
                _voidzoneActive = true;
                if (Module is M3sEncounterScript setScript)
                    setScript.SetArenaModifierSynced(M3sEncounterScript.ModIdFuseField, M3sEncounterScript.ModPrioFuseField, ArenaModifierOp.ReplaceOuter, in M3sEncounterScript.FuseFieldArenaBounds);
                break;
            case 0x00080004u:
                _previewActive = false;
                _voidzoneActive = false;
                _sparkCount = 0;
                if (Module is M3sEncounterScript clearScript)
                    clearScript.ClearArenaModifierSynced(M3sEncounterScript.ModIdFuseField);
                break;
        }
    }

    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (status.StatusId == M3sSid.MagicVulnerabilityUp)
        {
            var expireSec = nowSec + (status.RemainingSec > 0.1f ? status.RemainingSec : 3.0f);
            for (var i = 0; i < 8; i++)
            {
                if (_magicVulnIds[i] == actor.EntityId || _magicVulnIds[i] == 0UL)
                {
                    _magicVulnIds[i] = actor.EntityId;
                    _magicVulnExpireSec[i] = expireSec;
                    break;
                }
            }
            return;
        }
        if (status.StatusId != M3sSid.Bombarium)
            return;
        var order = status.RemainingSec < 30f ? 1 : 2;
        for (var i = 0; i < 8; i++)
        {
            if (_orderTargetIds[i] == actor.EntityId || _orderTargetIds[i] == 0UL)
            {
                _orderTargetIds[i] = actor.EntityId;
                _orderBySlot[i] = order;
                _orderExpireSec[i] = nowSec + status.RemainingSec;
                break;
            }
        }
    }

    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (status.StatusId == M3sSid.MagicVulnerabilityUp)
        {
            for (var i = 0; i < 8; i++)
            {
                if (_magicVulnIds[i] == actor.EntityId)
                {
                    _magicVulnIds[i] = 0UL;
                    _magicVulnExpireSec[i] = 0f;
                    break;
                }
            }
            return;
        }
        if (status.StatusId != M3sSid.Bombarium)
            return;
        for (var i = 0; i < 8; i++)
        {
            if (_orderTargetIds[i] == actor.EntityId)
            {
                _orderTargetIds[i] = 0UL;
                _orderBySlot[i] = 0;
                _orderExpireSec[i] = 0f;
                break;
            }
        }
    }

    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (source.DataId != M3sOid.SinisterSpark || tether.TetherId != M3sTetherId.Fusefield)
            return;
        if (_sparkCount >= _sparks.Length)
            return;
        _sparks[_sparkCount++] = new SparkEntry
        {
            SparkId = source.EntityId,
            TargetId = tether.TargetEntityId,
            Order = 0
        };
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId is not (M3sAid.ManaExplosion or M3sAid.ManaExplosionKill))
            return;
        _lastPopSec = nowSec;
        for (var i = _sparkCount - 1; i >= 0; i--)
        {
            if (_sparks[i].SparkId == caster.EntityId)
            {
                for (var j = i + 1; j < _sparkCount; j++)
                    _sparks[j - 1] = _sparks[j];
                _sparkCount--;
            }
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_previewActive)
        {
            var previewStart = MathF.Max(world.NowSec, _previewEndSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Circle(
                M3sEncounterScript.ArenaCenterXZ, 5f, previewStart, _previewEndSec, id: M3sAid.Fusefield, dangerWeight: 4f, actionId: M3sAid.Fusefield));
        }

        if (!_voidzoneActive || _sparkCount == 0)
            return;

        var selfId = world.Player.EntityId;
        var myOrder = 0;
        var myExpireSec = 0f;
        var hasOrder1Player = false;
        for (var i = 0; i < 8; i++)
        {
            if (_orderTargetIds[i] == 0UL || _orderBySlot[i] <= 0)
                continue;
            if (_orderBySlot[i] == 1)
                hasOrder1Player = true;
            if (_orderTargetIds[i] == selfId)
            {
                myOrder = _orderBySlot[i];
                myExpireSec = _orderExpireSec[i];
            }
        }

        // Determine active order (short order 1 first while any order-1 player still holds Bombarium).
        var activeOrder = hasOrder1Player ? 1 : 2;
        var isMyTurn = false;
        if (myOrder == activeOrder && myOrder > 0)
        {
            var orderMode = Module.ActiveStrategy.GetOption("fusefield.order", "role_priority");
            var useCwClock = string.Equals(orderMode, "cw_clock", StringComparison.OrdinalIgnoreCase);

            var selfActor = world.Player;
            var myKey = ResolvePopOrderKey(in selfActor, world.PlayerSlot >= 0 ? world.PlayerSlot : 0, useCwClock);
            var hasHigherPriorityPending = false;
            var party = world.Party;
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var p = ref party[i];
                if (p.IsDead || p.EntityId == selfId)
                    continue;
                var pOrder = 0;
                for (var k = 0; k < 8; k++)
                {
                    if (_orderTargetIds[k] == p.EntityId)
                    {
                        pOrder = _orderBySlot[k];
                        break;
                    }
                }
                if (pOrder != activeOrder)
                    continue;
                var pSlot = p.PartySlot >= 0 ? p.PartySlot : i;
                if (ResolvePopOrderKey(in p, pSlot, useCwClock) < myKey)
                {
                    hasHigherPriorityPending = true;
                    break;
                }
            }

            // Emergency expiry (<5.5s) overrides rank deadlock if PF uses a different pop order.
            var isEmergency = myExpireSec > 0f && myExpireSec - world.NowSec < 5.5f;
            var hasActiveMagicVuln = HasActiveMagicVuln(in world);
            var vulnSafe = !hasActiveMagicVuln && world.NowSec >= _lastPopSec + 3.1f;
            isMyTurn = isEmergency || (!hasHigherPriorityPending && vulnSafe);
        }

        // Pick at most ONE spark to soak when it is our turn; emit all other sparks as avoidance hazards.
        var chosenSparkIdx = -1;
        var bestSparkDistSq = float.MaxValue;
        for (var i = 0; i < _sparkCount; i++)
        {
            ref var s = ref _sparks[i];
            if (!world.TryFindActor(s.SparkId, out var spark))
                continue;
            if (s.Order == 0 && world.TryFindActor(s.TargetId, out var target))
                s.Order = Vector2.DistanceSquared(spark.PosXZ, target.PosXZ) < 55f ? 1 : 2;

            if (isMyTurn && s.Order == myOrder)
            {
                var dSq = Vector2.DistanceSquared(world.Player.PosXZ, spark.PosXZ);
                if (dSq < bestSparkDistSq)
                {
                    bestSparkDistSq = dSq;
                    chosenSparkIdx = i;
                }
            }
        }

        for (var i = 0; i < _sparkCount; i++)
        {
            ref readonly var s = ref _sparks[i];
            if (!world.TryFindActor(s.SparkId, out var spark))
                continue;

            if (i == chosenSparkIdx)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = spark.PosXZ,
                    RadiusYalms = 1.5f,
                    TargetEntityId = s.SparkId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 4.5f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 3f,
                    IsMandatory = true
                });
            }
            else
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    spark.PosXZ, 2.5f, world.NowSec, world.NowSec + 2f,
                    HazardCertainty.DeterministicStatic, s.SparkId, M3sAid.ManaExplosionKill ^ unchecked((uint)s.SparkId),
                    dangerWeight: 3f, actionId: M3sAid.ManaExplosionKill));
            }
        }
    }

    private float ResolvePopOrderKey(in EncounterActor actor, int fallbackSlot, bool useCwClock)
    {
        if (useCwClock)
        {
            var rel = actor.PosXZ - M3sEncounterScript.ArenaCenterXZ;
            var angle = MathF.Atan2(rel.X, -rel.Y);
            if (angle < 0f)
                angle += MathF.PI * 2f;
            return angle;
        }
        return actor.PartyPosition != PartyPosition.None
            ? Module.ActiveStrategy.GetRoleRank(actor.PartyPosition)
            : M3sHelpers.PriorityRank(in actor, fallbackSlot);
    }

    private bool HasActiveMagicVuln(in EncounterWorldView world)
    {
        var nowSec = world.NowSec;
        for (var i = 0; i < 8; i++)
        {
            if (_magicVulnIds[i] != 0UL && _magicVulnExpireSec[i] > nowSec + 0.05f)
                return true;
        }
        var statuses = world.Statuses;
        for (var i = 0; i < statuses.Length; i++)
        {
            if (statuses[i].StatusId == M3sSid.MagicVulnerabilityUp && statuses[i].RemainingSec > 0.05f)
                return true;
        }
        return false;
    }
}

/// <summary>
/// Bombarian Special (and Special Bombarian Special enrage): out circle, in donut, center KB + spreads/pairs.
/// </summary>
internal sealed class BombarianSpecialComponent : EncounterComponent
{
    private const int MechNone = 0;
    private const int MechSpread = 1;
    private const int MechPairs = 2;

    private int _mechanic;
    private bool _outActive;
    private Vector2 _outOrigin;
    private float _outStart;
    private float _outEnd;
    private uint _outId;

    private bool _inActive;
    private Vector2 _inOrigin;
    private float _inStart;
    private float _inEnd;
    private uint _inId;

    private bool _aoeActive;
    private Vector2 _aoeOrigin;
    private float _aoeStart;
    private float _aoeEnd;

    private bool _kbActive;
    private Vector2 _kbOrigin;
    private float _kbStart;
    private float _kbEnd;

    private bool _spreadPairActive;
    private float _spreadPairStart;
    private float _spreadPairEnd;
    private int _spreadPairHits;
    private float _spreadPairFirstHitSec;

    public BombarianSpecialComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _mechanic = MechNone;
        _outActive = false;
        _inActive = false;
        _aoeActive = false;
        _kbActive = false;
        _spreadPairActive = false;
        _spreadPairHits = 0;
        _spreadPairFirstHitSec = 0f;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M3sAid.OctoboomBombarianSpecial);
        sink.RegisterOwnedActionId(M3sAid.QuadroboomBombarianSpecial);
        sink.RegisterOwnedActionId(M3sAid.SpecialBombarianSpecial);
        sink.RegisterOwnedActionId(M3sAid.BombarianSpecialOut);
        sink.RegisterOwnedActionId(M3sAid.SpecialBombarianSpecialOut);
        sink.RegisterOwnedActionId(M3sAid.BombarianSpecialIn);
        sink.RegisterOwnedActionId(M3sAid.SpecialBombarianSpecialIn);
        sink.RegisterOwnedActionId(M3sAid.BombarianSpecialAoe);
        sink.RegisterOwnedActionId(M3sAid.BombarianSpecialKnockback);
        sink.RegisterOwnedActionId(M3sAid.BombariboomSpread);
        sink.RegisterOwnedActionId(M3sAid.BombariboomPair);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.OctoboomBombarianSpecial:
                _mechanic = MechSpread;
                break;
            case M3sAid.QuadroboomBombarianSpecial:
                _mechanic = MechPairs;
                break;
            case M3sAid.BombarianSpecialOut:
            case M3sAid.SpecialBombarianSpecialOut:
                _outActive = true;
                _outOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _outStart = nowSec;
                _outEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 15.8f;
                _outId = cast.ActionId;
                break;
            case M3sAid.BombarianSpecialIn:
            case M3sAid.SpecialBombarianSpecialIn:
                _inActive = true;
                _inOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _inStart = nowSec;
                _inEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 18.3f;
                _inId = cast.ActionId;
                break;
            case M3sAid.BombarianSpecialAoe:
                _aoeActive = true;
                _aoeOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _aoeStart = nowSec;
                _aoeEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 26.5f;
                break;
            case M3sAid.BombarianSpecialKnockback:
                _kbActive = true;
                _kbOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _kbStart = nowSec;
                _kbEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 26.5f;
                break;
        }
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.BombarianSpecialOut:
            case M3sAid.SpecialBombarianSpecialOut:
                _outActive = false;
                break;
            case M3sAid.BombarianSpecialIn:
            case M3sAid.SpecialBombarianSpecialIn:
                _inActive = false;
                break;
            case M3sAid.BombarianSpecialAoe:
                _aoeActive = false;
                break;
            case M3sAid.BombarianSpecialKnockback:
                _kbActive = false;
                if (_mechanic != MechNone)
                {
                    _spreadPairActive = true;
                    _spreadPairStart = nowSec;
                    _spreadPairEnd = nowSec + 3.8f;
                    _spreadPairHits = 0;
                    _spreadPairFirstHitSec = 0f;
                }
                break;
            case M3sAid.BombariboomSpread:
            case M3sAid.BombariboomPair:
                if (!_spreadPairActive)
                    break;
                if (_spreadPairHits == 0)
                    _spreadPairFirstHitSec = nowSec;
                _spreadPairHits++;
                var expected = _mechanic == MechPairs ? 4 : 8;
                if (_spreadPairHits >= expected)
                {
                    _spreadPairActive = false;
                    _mechanic = MechNone;
                    _spreadPairHits = 0;
                    _spreadPairFirstHitSec = 0f;
                }
                break;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_outActive && world.NowSec > _outEnd + 0.5f) _outActive = false;
        if (_inActive && world.NowSec > _inEnd + 0.5f) _inActive = false;
        if (_aoeActive && world.NowSec > _aoeEnd + 0.5f) _aoeActive = false;
        if (_kbActive && world.NowSec > _kbEnd + 0.5f) _kbActive = false;
        if (_spreadPairActive && (_spreadPairHits > 0 ? world.NowSec > _spreadPairFirstHitSec + 0.5f : world.NowSec > _spreadPairEnd + 1.0f))
        {
            _spreadPairActive = false;
            _mechanic = MechNone;
            _spreadPairHits = 0;
            _spreadPairFirstHitSec = 0f;
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var earliestEnd = float.PositiveInfinity;
        var earliestKind = 0; // 1 = out, 2 = in, 3 = aoe
        if (_outActive && _outEnd < earliestEnd) { earliestEnd = _outEnd; earliestKind = 1; }
        if (_inActive && _inEnd < earliestEnd) { earliestEnd = _inEnd; earliestKind = 2; }
        if (_aoeActive && _aoeEnd < earliestEnd) { earliestEnd = _aoeEnd; earliestKind = 3; }

        if (_outActive)
        {
            var outStart = MathF.Max(world.NowSec, _outEnd - 0.35f);
            var spec = HazardSpec.Circle(_outOrigin, 10f, outStart, _outEnd, id: _outId, dangerWeight: 3f, actionId: _outId);
            if (earliestKind == 1)
                sink.SubmitHazard(in spec);
            else
                sink.SubmitFutureHazard(in spec);
        }

        if (_inActive)
        {
            var inStart = MathF.Max(world.NowSec, _inEnd - 0.35f);
            var spec = HazardSpec.Donut(_inOrigin, 6f, 40f, inStart, _inEnd, id: _inId, dangerWeight: 3f, actionId: _inId);
            if (earliestKind == 2)
                sink.SubmitHazard(in spec);
            else
                sink.SubmitFutureHazard(in spec);
        }

        if (_aoeActive)
        {
            var aoeStart = MathF.Max(world.NowSec, _aoeEnd - 0.35f);
            var spec = HazardSpec.Circle(_aoeOrigin, 8f, aoeStart, _aoeEnd, id: M3sAid.BombarianSpecialAoe, dangerWeight: 3f, actionId: M3sAid.BombarianSpecialAoe);
            if (earliestKind == 3)
                sink.SubmitHazard(in spec);
            else
                sink.SubmitFutureHazard(in spec);
        }

        if (_kbActive && (earliestKind == 3 || _kbEnd - world.NowSec <= 4.5f))
        {
            var kbStart = _inActive ? _inEnd : (_outActive ? _outEnd : _kbStart);
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _kbOrigin,
                DistanceYalms = 10f,
                StartSec = kbStart,
                EndSec = _kbEnd,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });
        }

        if (!_spreadPairActive)
            return;

        var hazStart = MathF.Max(world.NowSec, _spreadPairEnd - 0.35f);
        var isPairs = _mechanic == MechPairs;
        var aid = isPairs ? M3sAid.BombariboomPair : M3sAid.BombariboomSpread;
        M3sHelpers.EmitPartnerPairsOrSpread(in world, sink, isPairs, 5f, hazStart, _spreadPairEnd, aid);
    }
}

/// <summary>
/// Fuse or Foe: Infernal Spin rotating cones plus twin Explosive Rain concentric rings.
/// </summary>
internal sealed class FuseOrFoeComponent : EncounterComponent
{
    private const float SpinRange = 40f;
    private const float SpinHalfAngleRad = 30f * (MathF.PI / 180f);
    private const float SpinStepRad = 45f * (MathF.PI / 180f);
    private const float SpinIntervalSec = 1.1f;

    private struct RainSeq
    {
        public bool Active;
        public Vector2 CenterXZ;
        public int Stage; // 0 = circle 8, 1 = donut 8..16, 2 = donut 16..24
        public float StartSec;
        public float NextHitSec;
        public uint Id;
    }

    private bool _spinActive;
    private Vector2 _spinOrigin;
    private float _spinFacing;
    private float _spinStep;
    private float _spinNextSec;
    private float _lastSpinAdvanceSec;
    private int _spinLeft;

    private RainSeq _rain1;
    private RainSeq _rain2;

    public FuseOrFoeComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _spinActive = false;
        _spinLeft = 0;
        _lastSpinAdvanceSec = -100f;
        _rain1 = default;
        _rain2 = default;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M3sAid.FuseOrFoe);
        sink.RegisterOwnedActionId(M3sAid.InfernalSpinFirstCW);
        sink.RegisterOwnedActionId(M3sAid.InfernalSpinFirstCCW);
        sink.RegisterOwnedActionId(M3sAid.InfernalSpinFirstAoe);
        sink.RegisterOwnedActionId(M3sAid.InfernalSpinRest);
        sink.RegisterOwnedActionId(M3sAid.InfernalSpinRestAoe);
        sink.RegisterOwnedActionId(M3sAid.ExplosiveRain11);
        sink.RegisterOwnedActionId(M3sAid.ExplosiveRain12);
        sink.RegisterOwnedActionId(M3sAid.ExplosiveRain13);
        sink.RegisterOwnedActionId(M3sAid.ExplosiveRain21);
        sink.RegisterOwnedActionId(M3sAid.ExplosiveRain22);
        sink.RegisterOwnedActionId(M3sAid.ExplosiveRain23);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.InfernalSpinFirstCW:
            case M3sAid.InfernalSpinFirstCCW:
                _spinActive = true;
                _spinOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _spinFacing = cast.RotationRad;
                _spinStep = cast.ActionId == M3sAid.InfernalSpinFirstCW ? -SpinStepRad : SpinStepRad;
                _spinNextSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f) + 0.5f;
                _spinLeft = 8;
                break;
            case M3sAid.ExplosiveRain11:
                StartRain(ref _rain1, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f, cast.ActionId);
                break;
            case M3sAid.ExplosiveRain21:
                StartRain(ref _rain2, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f, cast.ActionId);
                break;
        }
    }

    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.InfernalSpinFirstAoe:
            case M3sAid.InfernalSpinRestAoe:
                AdvanceSpin(nowSec);
                break;
            case M3sAid.ExplosiveRain11:
                AdvanceRain(ref _rain1, 0, nowSec, M3sAid.ExplosiveRain12);
                break;
            case M3sAid.ExplosiveRain12:
                AdvanceRain(ref _rain1, 1, nowSec, M3sAid.ExplosiveRain13);
                break;
            case M3sAid.ExplosiveRain13:
                _rain1.Active = false;
                break;
            case M3sAid.ExplosiveRain21:
                AdvanceRain(ref _rain2, 0, nowSec, M3sAid.ExplosiveRain22);
                break;
            case M3sAid.ExplosiveRain22:
                AdvanceRain(ref _rain2, 1, nowSec, M3sAid.ExplosiveRain23);
                break;
            case M3sAid.ExplosiveRain23:
                _rain2.Active = false;
                break;
        }
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M3sAid.InfernalSpinFirstAoe:
            case M3sAid.InfernalSpinRestAoe:
                AdvanceSpin(nowSec);
                break;
            case M3sAid.ExplosiveRain11:
                AdvanceRain(ref _rain1, 0, nowSec, M3sAid.ExplosiveRain12);
                break;
            case M3sAid.ExplosiveRain12:
                AdvanceRain(ref _rain1, 1, nowSec, M3sAid.ExplosiveRain13);
                break;
            case M3sAid.ExplosiveRain13:
                _rain1.Active = false;
                break;
            case M3sAid.ExplosiveRain21:
                AdvanceRain(ref _rain2, 0, nowSec, M3sAid.ExplosiveRain22);
                break;
            case M3sAid.ExplosiveRain22:
                AdvanceRain(ref _rain2, 1, nowSec, M3sAid.ExplosiveRain23);
                break;
            case M3sAid.ExplosiveRain23:
                _rain2.Active = false;
                break;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_spinActive && world.NowSec > _spinNextSec + 2.0f)
            _spinActive = false;
        if (_rain1.Active && world.NowSec > _rain1.NextHitSec + 2.0f)
            _rain1.Active = false;
        if (_rain2.Active && world.NowSec > _rain2.NextHitSec + 2.0f)
            _rain2.Active = false;
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_spinActive)
        {
            var curStart = MathF.Max(world.NowSec, _spinNextSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Cone(
                _spinOrigin, _spinFacing, SpinRange, SpinHalfAngleRad, curStart, _spinNextSec,
                id: M3sAid.InfernalSpinFirstAoe, dangerWeight: 3f, actionId: M3sAid.InfernalSpinFirstAoe));

            var futureSteps = _spinLeft - 1;
            if (futureSteps > 2) futureSteps = 2;
            for (var s = 1; s <= futureSteps; s++)
            {
                var hitAt = _spinNextSec + s * SpinIntervalSec;
                sink.SubmitFutureHazard(HazardSpec.Cone(
                    _spinOrigin, _spinFacing + s * _spinStep, SpinRange, SpinHalfAngleRad,
                    hitAt - 0.35f, hitAt, id: M3sAid.InfernalSpinRestAoe ^ unchecked((uint)s), dangerWeight: 3f, actionId: M3sAid.InfernalSpinRestAoe));
            }
        }

        EmitRain(in _rain1, world.NowSec, sink);
        EmitRain(in _rain2, world.NowSec, sink);
    }

    private void AdvanceSpin(float nowSec)
    {
        if (!_spinActive || nowSec - _lastSpinAdvanceSec < 0.35f)
            return;
        _lastSpinAdvanceSec = nowSec;
        _spinLeft--;
        if (_spinLeft <= 0)
        {
            _spinActive = false;
        }
        else
        {
            _spinFacing += _spinStep;
            _spinNextSec = nowSec + SpinIntervalSec;
        }
    }

    private static void StartRain(ref RainSeq seq, Vector2 center, float nowSec, float hitAt, uint id)
    {
        seq.Active = true;
        seq.CenterXZ = center;
        seq.Stage = 0;
        seq.StartSec = nowSec;
        seq.NextHitSec = hitAt;
        seq.Id = id;
    }

    private static void AdvanceRain(ref RainSeq seq, int expectedStage, float nowSec, uint nextId)
    {
        if (!seq.Active || seq.Stage != expectedStage)
            return;
        seq.Stage++;
        seq.StartSec = nowSec;
        seq.NextHitSec = nowSec + 4f;
        seq.Id = nextId;
    }

    private static void EmitRain(in RainSeq seq, float nowSec, IMechanicSink sink)
    {
        if (!seq.Active)
            return;

        var start = MathF.Max(nowSec, seq.NextHitSec - 0.35f);
        sink.SubmitHazard(BuildRainHazard(seq.CenterXZ, seq.Stage, start, seq.NextHitSec, seq.Id));

        for (var s = 1; s <= 2; s++)
        {
            var nextStage = seq.Stage + s;
            if (nextStage > 2)
                break;
            var hitAt = seq.NextHitSec + s * 4f;
            sink.SubmitFutureHazard(BuildRainHazard(seq.CenterXZ, nextStage, hitAt - 0.35f, hitAt, seq.Id + (uint)s));
        }
    }

    private static HazardSpec BuildRainHazard(Vector2 center, int stage, float startSec, float endSec, uint id) =>
        stage switch
        {
            0 => HazardSpec.Circle(center, 8f, startSec, endSec, id: id, dangerWeight: 3f, actionId: id),
            1 => HazardSpec.Donut(center, 8f, 16f, startSec, endSec, id: id, dangerWeight: 3f, actionId: id),
            _ => HazardSpec.Donut(center, 16f, 24f, startSec, endSec, id: id, dangerWeight: 3f, actionId: id)
        };
}
