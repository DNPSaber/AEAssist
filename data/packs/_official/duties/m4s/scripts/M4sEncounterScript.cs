using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M4s;

/// <summary>
/// Encounter script for AAC Light-heavyweight M4 (Savage) - Wicked Thunder (CFC 992, Territory 1232).
/// </summary>
public sealed class M4sEncounterScript : EcsEncounterModule
{
    public const string Key = "m4s";
    public const uint MapTerritoryId = 1232u;

    internal const ushort ModIdTransition = 10;
    internal const short ModPrioTransition = 10;
    internal const ushort ModIdStampedingSplit = 15;
    internal const short ModPrioStampedingSplit = 20;
    internal const ushort ModIdP2Default = 20;
    internal const short ModPrioP2Default = 30;
    internal const ushort ModIdP2Circle = 30;
    internal const short ModPrioP2Circle = 40;
    internal const ushort ModIdFlameSlashSplit = 40;
    internal const short ModPrioFlameSlashSplit = 50;

    public static readonly Vector2 P1CenterXZ = new(100f, 100f);
    public static readonly Vector2 P2CenterXZ = new(100f, 165f);

    public static readonly ArenaBoundsSpec P1DefaultBounds =
        ArenaBoundsSpec.Rect(P1CenterXZ, 20f, 20f);

    public static readonly ArenaBoundsSpec TransitionBounds =
        ArenaBoundsSpec.Rect(new Vector2(100f, 130f), 20f, 50f);

    public static readonly ArenaBoundsSpec P2DefaultBounds =
        ArenaBoundsSpec.Rect(P2CenterXZ, 20f, 15f);

    public static readonly ArenaBoundsSpec P2CircleBounds =
        ArenaBoundsSpec.Circle(P2CenterXZ, 15f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M4sEncounterScript() : base(P1DefaultBounds)
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(P1DefaultBounds);

        b.SimpleAoe(M4sAid.BewitchingFlightAoe, HazardShape.Rect, 40f, 2.5f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7f);
        b.SimpleAoe(M4sAid.WickedSpecialCenterAoe, HazardShape.Rect, 40f, 10f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6f);
        b.SimpleAoe(M4sAid.WickedSpecialSidesAoe, HazardShape.Rect, 40f, 7.5f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6f);
        b.SimpleAoe(M4sAid.WickedFireAoe, HazardShape.Circle, 10f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4f);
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
        ActivatePersistentComponent(new M4sHintsAndTransitionComponent(this));
        ActivatePersistentComponent(new ElectrayComponent(this));
        ActivatePersistentComponent(new ElectrifyingWitchHuntComponent(this));
        ActivatePersistentComponent(new WideningNarrowingWitchHuntComponent(this));
        ActivatePersistentComponent(new ElectropeEdgeComponent(this));
        ActivatePersistentComponent(new WickedBoltBlazeComponent(this));
        ActivatePersistentComponent(new IonClusterComponent(this));
        ActivatePersistentComponent(new ElectropeTransplantComponent(this));
        ActivatePersistentComponent(new ExaflareComponent(
            this, M4sAid.SabertailFirst, M4sAid.SabertailRest, 6f, 6.5f, 0.7f, 5));
        ActivatePersistentComponent(new MustardBombComponent(this));
        ActivatePersistentComponent(new AetherialConversionComponent(this));
        ActivatePersistentComponent(new TwilightSabbathComponent(this));
        ActivatePersistentComponent(new MidnightSabbathComponent(this));
        ActivatePersistentComponent(new FlameSlashAndChainLightningComponent(this));
        ActivatePersistentComponent(new SunriseSabbathComponent(this));
        ActivatePersistentComponent(new SwordQuiverComponent(this));
    }
}

internal static class M4sOid
{
    public const uint BossP1 = 0x43AAu;
    public const uint BossP2 = 0x43AEu;
    public const uint WickedReplica = 0x43ABu;
    public const uint GunBattery = 0x43ACu;
}

internal static class M4sAid
{
    public const uint WrathOfZeus = 38383u;
    public const uint WickedJolt = 38384u;
    public const uint WickedJoltSecond = 38385u;
    public const uint WickedBolt = 37570u;
    public const uint WickedBoltAoe = 38382u;

    public const uint BewitchingFlightAoe = 38377u;
    public const uint Electray = 38379u;

    public const uint ElectrifyingWitchHunt = 38373u;
    public const uint ElectrifyingWitchHuntAoe = 38374u;
    public const uint ElectrifyingWitchHuntBurst = 38378u;
    public const uint ForkedLightning = 38375u;
    public const uint WitchHunt = 38366u;
    public const uint ElectrifyingWitchHuntBait = 38367u;

    public const uint WideningWitchHunt = 38368u;
    public const uint NarrowingWitchHunt = 38369u;
    public const uint LightningVortexAoe = 19729u;
    public const uint ThunderingAoe = 19730u;
    public const uint WitchHuntAoe = 38372u;

    public const uint ElectropeEdge = 38341u;
    public const uint ElectropeEdgeWitchgleam = 38342u;
    public const uint ElectropeEdgeWitchgleamAoe = 38343u;
    public const uint ElectropeEdgeSpark1 = 38345u;
    public const uint ElectropeEdgeSpark2 = 38346u;
    public const uint ElectropeEdgeSidewiseSparkR = 38380u;
    public const uint ElectropeEdgeSidewiseSparkL = 38381u;
    public const uint FourStar = 38352u;
    public const uint EightStar = 38353u;
    public const uint LightningCageWitchgleam = 38789u;
    public const uint LightningCageWitchgleamAoe = 38790u;
    public const uint LightningCage = 38350u;
    public const uint LightningCageAoe = 38351u;
    public const uint LightningCageSpark2 = 38347u;
    public const uint LightningCageSpark3 = 38348u;
    public const uint LightningCageSparkUnmitigatedExplosion = 38349u;

    public const uint IonCluster = 38356u;
    public const uint IonClusterVisualR = 38354u;
    public const uint IonClusterVisualL = 38355u;
    public const uint StampedingThunderAoe = 36151u;
    public const uint StampedingThunderFinish = 36399u;
    public const uint ElectronStream1 = 38358u;
    public const uint ElectronStream2 = 38359u;
    public const uint PositronStream = 38360u;
    public const uint NegatronStream = 38361u;
    public const uint AxeCurrent = 38362u;
    public const uint SpinningCurrent = 38363u;
    public const uint RoundhouseCurrent = 38364u;
    public const uint ColliderCurrent = 38365u;

    public const uint ElectropeTransplant = 39123u;
    public const uint FulminousField = 37118u;
    public const uint FulminousFieldRest = 39117u;
    public const uint ConductionPoint = 39118u;
    public const uint ForkedFissures = 39119u;
    public const uint Soulshock = 20033u;
    public const uint Impact = 20034u;
    public const uint Cannonbolt = 39120u;
    public const uint CrossTailSwitch = 38386u;
    public const uint CrossTailSwitchAoe = 38387u;
    public const uint CrossTailSwitchLast = 38388u;

    public const uint AzureThunder = 38447u;
    public const uint WickedThunder = 38043u;

    public const uint SabertailFirst = 38389u;
    public const uint SabertailRest = 38390u;
    public const uint WickedBlaze = 38391u;
    public const uint WickedBlazeAoe = 38392u;
    public const uint WickedSpecialCenterAoe = 38417u;
    public const uint WickedSpecialSidesAoe = 38419u;

    public const uint MustardBomb = 38430u;
    public const uint MustardBombFirst = 38431u;
    public const uint KindlingCauldron = 38432u;
    public const uint MustardBombSecond = 38433u;

    public const uint AetherialConversionHitLR = 38402u;
    public const uint AetherialConversionKnockbackLR = 38403u;
    public const uint AetherialConversionHitRL = 38404u;
    public const uint AetherialConversionKnockbackRL = 38405u;
    public const uint TailThrust1HitL = 38406u;
    public const uint TailThrust1KnockbackL = 38407u;
    public const uint TailThrust1HitR = 38408u;
    public const uint TailThrust1KnockbackR = 38409u;
    public const uint TailThrust = 38414u;
    public const uint SwitchOfTides = 38415u;

    public const uint TwilightSabbath = 38435u;
    public const uint WickedFireAoe = 38449u;
    public const uint TwilightSabbathSidewiseSparkR = 38441u;
    public const uint TwilightSabbathSidewiseSparkL = 38442u;

    public const uint MidnightSabbath = 39609u;
    public const uint ConcentratedBurst = 38443u;
    public const uint ScatteredBurst = 38444u;
    public const uint WickedSpark = 38445u;
    public const uint WickedFlare = 38446u;
    public const uint MidnightSabbathThundering = 38439u;
    public const uint MidnightSabbathWickedCannon = 38436u;

    public const uint FlameSlash = 38420u;
    public const uint FlameSlashAoe = 38421u;
    public const uint RainingSwordsAoe = 38423u;
    public const uint RainingSwordsUnmitigatedExplosion = 38424u;
    public const uint ChainLightning = 38425u;
    public const uint ChainLightningAoeFirst = 38426u;
    public const uint ChainLightningAoeRest = 38427u;

    public const uint SunriseSabbathIonCluster = 38434u;
    public const uint SunriseSabbath = 39610u;
    public const uint SunriseSabbathPositronStream1 = 38437u;
    public const uint SunriseSabbathNegatronStream1 = 38438u;
    public const uint SoaringSoulpress1 = 38440u;
    public const uint SunriseSabbathPositronStream2 = 39257u;
    public const uint SunriseSabbathNegatronStream2 = 39258u;
    public const uint SoaringSoulpress2 = 39259u;
    public const uint SoaringSoulpressUnmitigatedExplosion = 39297u;

    public const uint SwordQuiverN = 38393u;
    public const uint SwordQuiverC = 38394u;
    public const uint SwordQuiverS = 38395u;
    public const uint SwordQuiverRaidwide1 = 38396u;
    public const uint SwordQuiverRaidwide2 = 38397u;
    public const uint SwordQuiverRaidwide3 = 38398u;
    public const uint SwordQuiverRaidwide4 = 38399u;
    public const uint SwordQuiverBurst = 38400u;
    public const uint SwordQuiverLaceration = 38401u;

    public const uint Enrage = 38450u;
}

internal static class M4sSid
{
    public const uint ForkedLightning = 587u;
    public const uint Marker = 2970u;
    public const uint ElectricalCondenser = 3999u;
    public const uint Positron = 4000u;
    public const uint Negatron = 4001u;
    public const uint RemoteCurrent = 4002u;
    public const uint ProximateCurrent = 4003u;
    public const uint SpinningConductor = 4004u;
    public const uint RoundhouseConductor = 4005u;
    public const uint ColliderConductor = 4006u;
    public const uint MustardBomb = 4007u;
    public const uint MustardBombproof = 4008u;
}

internal static class M4sIconId
{
    public const uint WickedJolt = 471u;
    public const uint WickedBolt = 316u;
}

internal static class M4sTetherId
{
    public const uint ChainLightning1 = 279u;
    public const uint ChainLightning2 = 280u;
    public const uint MustardBomb = 283u;
}

internal static class M4sHelpers
{
    public static bool IsSupport(JobRole role) => role is JobRole.Tank or JobRole.Healer;
}

/// <summary>
/// Shared P1/P2 raidwides, Wicked Jolt tank swap line TB, Cannonbolt transition knockback, and P2 bounds transitions.
/// </summary>
internal sealed class M4sHintsAndTransitionComponent : EncounterComponent
{
    private bool _hintActive;
    private CombatHintKind _hintKind;
    private uint _hintActionId;
    private ulong _hintSourceId;
    private ulong _hintTargetId;
    private float _hintEndSec;
    private byte _hintSeverity;
    private string _hintCode = "";

    private bool _joltActive;
    private ulong _joltCasterId;
    private ulong _joltTargetId;
    private Vector2 _joltOrigin;
    private float _joltFacing;
    private float _joltStartSec;
    private float _joltEndSec;
    private int _joltHits;

    private bool _cannonboltKbActive;
    private Vector2 _cannonboltOrigin;
    private float _cannonboltStartSec;
    private float _cannonboltEndSec;
    private bool _inP2;

    public M4sHintsAndTransitionComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _hintActive = false;
        _joltActive = false;
        _joltHits = 0;
        _cannonboltKbActive = false;
        _inP2 = false;
        if (Module is M4sEncounterScript script)
        {
            script.ClearArenaModifierSynced(M4sEncounterScript.ModIdTransition);
            script.ClearArenaModifierSynced(M4sEncounterScript.ModIdP2Default);
            script.ClearArenaModifierSynced(M4sEncounterScript.ModIdP2Circle);
        }
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.WrathOfZeus);
        sink.RegisterOwnedActionId(M4sAid.WickedJolt);
        sink.RegisterOwnedActionId(M4sAid.WickedJoltSecond);
        sink.RegisterOwnedHeadmarkerId(M4sIconId.WickedJolt);
        sink.RegisterOwnedActionId(M4sAid.Soulshock);
        sink.RegisterOwnedActionId(M4sAid.Impact);
        sink.RegisterOwnedActionId(M4sAid.Cannonbolt);
        sink.RegisterOwnedActionId(M4sAid.CrossTailSwitch);
        sink.RegisterOwnedActionId(M4sAid.CrossTailSwitchAoe);
        sink.RegisterOwnedActionId(M4sAid.CrossTailSwitchLast);
        sink.RegisterOwnedActionId(M4sAid.AzureThunder);
        sink.RegisterOwnedActionId(M4sAid.WickedThunder);
        sink.RegisterOwnedActionId(M4sAid.Enrage);
    }

    public override void OnActorTargetable(in EncounterActor actor, float nowSec)
    {
        if (actor.DataId == M4sOid.BossP1 && _inP2)
        {
            _inP2 = false;
        }
        else if (actor.DataId == M4sOid.BossP2 && !_inP2)
        {
            _inP2 = true;
            _cannonboltKbActive = false;
            if (Module is M4sEncounterScript script)
            {
                script.ClearArenaModifierSynced(M4sEncounterScript.ModIdTransition);
                script.SetArenaModifierSynced(M4sEncounterScript.ModIdP2Default, M4sEncounterScript.ModPrioP2Default, ArenaModifierOp.ReplaceOuter, in M4sEncounterScript.P2DefaultBounds);
            }
        }
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.WrathOfZeus:
            case M4sAid.CrossTailSwitch:
            case M4sAid.AzureThunder:
                SetHint(CombatHintKind.Raidwide, cast.ActionId, caster.EntityId, 0UL, cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f, 4, "raidwide");
                break;
            case M4sAid.WickedThunder:
                if (Module is M4sEncounterScript wtScript)
                {
                    wtScript.ClearArenaModifierSynced(M4sEncounterScript.ModIdP2Circle);
                    wtScript.SetArenaModifierSynced(M4sEncounterScript.ModIdP2Default, M4sEncounterScript.ModPrioP2Default, ArenaModifierOp.ReplaceOuter, in M4sEncounterScript.P2DefaultBounds);
                }
                SetHint(CombatHintKind.Raidwide, cast.ActionId, caster.EntityId, 0UL, cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f, 4, "raidwide");
                break;
            case M4sAid.Enrage:
                SetHint(CombatHintKind.Raidwide, cast.ActionId, caster.EntityId, 0UL, cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f, 5, "enrage");
                break;
            case M4sAid.WickedJolt:
                _joltActive = true;
                _joltCasterId = caster.EntityId;
                _joltTargetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                _joltOrigin = caster.PosXZ;
                _joltFacing = cast.RotationRad;
                _joltStartSec = nowSec;
                _joltEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _joltHits = 0;
                SetHint(CombatHintKind.TankSwap, cast.ActionId, caster.EntityId, _joltTargetId, _joltEndSec, 5, "tank_swap");
                break;
        }
    }

    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == M4sAid.AzureThunder)
        {
            if (Module is M4sEncounterScript script)
                script.SetArenaModifierSynced(M4sEncounterScript.ModIdP2Circle, M4sEncounterScript.ModPrioP2Circle, ArenaModifierOp.ReplaceOuter, in M4sEncounterScript.P2CircleBounds);
        }
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.WickedJolt:
                _joltHits = 1;
                _joltEndSec = nowSec + 3.2f;
                break;
            case M4sAid.WickedJoltSecond:
                _joltActive = false;
                _joltHits = 2;
                break;
            case M4sAid.Soulshock:
                _cannonboltKbActive = true;
                _cannonboltOrigin = caster.PosXZ;
                _cannonboltStartSec = nowSec;
                _cannonboltEndSec = nowSec + 8.5f;
                if (Module is M4sEncounterScript ssScript)
                    ssScript.SetArenaModifierSynced(M4sEncounterScript.ModIdTransition, M4sEncounterScript.ModPrioTransition, ArenaModifierOp.ReplaceOuter, in M4sEncounterScript.TransitionBounds);
                SetHint(CombatHintKind.Raidwide, cast.ActionId, caster.EntityId, 0UL, nowSec + 1f, 4, "soulshock");
                break;
            case M4sAid.Impact:
                SetHint(CombatHintKind.Raidwide, cast.ActionId, caster.EntityId, 0UL, nowSec + 1f, 4, "impact");
                break;
            case M4sAid.Cannonbolt:
                _cannonboltKbActive = false;
                _cannonboltOrigin = caster.PosXZ;
                SetHint(CombatHintKind.Raidwide, cast.ActionId, caster.EntityId, 0UL, nowSec + 1f, 5, "cannonbolt");
                break;
            case M4sAid.CrossTailSwitchAoe:
            case M4sAid.CrossTailSwitchLast:
                SetHint(CombatHintKind.Raidwide, cast.ActionId, caster.EntityId, 0UL, nowSec + 1f, 4, "cross_tail_switch");
                break;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_hintActive && world.NowSec > _hintEndSec + 1.0f)
            _hintActive = false;
        if (_joltActive && world.NowSec > _joltEndSec + 1.0f)
            _joltActive = false;
        if (_cannonboltKbActive && world.NowSec > _cannonboltEndSec + 3.0f)
            _cannonboltKbActive = false;
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_hintActive)
        {
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = _hintKind,
                SourceEntityId = _hintSourceId,
                TargetEntityId = _hintTargetId,
                ActionOrStatusId = _hintActionId,
                TriggerAtSec = _hintEndSec,
                Severity = _hintSeverity,
                HintCode = _hintCode,
                TargetPartyMask = PartyBitMask.All8
            });
        }

        var joltEndSec = _joltEndSec;
        if (_joltActive && joltEndSec > world.NowSec)
        {
            var origin = _joltOrigin;
            var facing = _joltFacing;
            var targetId = _joltTargetId;
            if (_joltCasterId != 0UL && world.TryFindActor(_joltCasterId, out var c))
            {
                origin = c.PosXZ;
                if (_joltHits >= 1 && c.TargetId != 0UL)
                    targetId = c.TargetId;
                if (targetId != 0UL && world.TryFindActor(targetId, out var t))
                    facing = MechanicsMath.FacingBetween(origin, t.PosXZ);
            }
            if (world.Player.EntityId != targetId)
            {
                var aid = _joltHits == 0 ? M4sAid.WickedJolt : M4sAid.WickedJoltSecond;
                sink.SubmitHazard(HazardSpec.Rect(
                    origin, facing, 60f, 2.5f, MathF.Max(world.NowSec, joltEndSec - 0.35f), joltEndSec,
                    certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: targetId,
                    id: aid, dangerWeight: 4f, actionId: aid));
            }
        }

        if (_cannonboltKbActive)
        {
            var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _cannonboltOrigin;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = origin,
                DistanceYalms = 50f,
                StartSec = _cannonboltStartSec,
                EndSec = _cannonboltEndSec,
                IsRadial = true,
                ImmuneCanNegate = false,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private void SetHint(CombatHintKind kind, uint actionId, ulong sourceId, ulong targetId, float endSec, byte severity, string code)
    {
        _hintActive = true;
        _hintKind = kind;
        _hintActionId = actionId;
        _hintSourceId = sourceId;
        _hintTargetId = targetId;
        _hintEndSec = endSec;
        _hintSeverity = severity;
        _hintCode = code;
    }
}

/// <summary>
/// GunBattery Electray line AoEs (40x2.5 half-width).
/// </summary>
internal sealed class ElectrayComponent : EncounterComponent
{
    private struct RayEntry
    {
        public ulong ActorId;
        public Vector2 OriginXZ;
        public float FacingRad;
        public float StartSec;
        public float EndSec;
    }

    private readonly RayEntry[] _rays = new RayEntry[16];
    private int _count;

    public ElectrayComponent(EncounterModule module) : base(module) { }

    public override void Reset() => _count = 0;

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.Electray);
    }

    public override void OnActorCreated(in EncounterActor actor, float nowSec)
    {
        if (actor.DataId != M4sOid.GunBattery || _count >= _rays.Length)
            return;
        _rays[_count++] = new RayEntry
        {
            ActorId = actor.EntityId,
            OriginXZ = actor.PosXZ,
            FacingRad = actor.FacingRad,
            StartSec = nowSec,
            EndSec = nowSec + 6.8f
        };
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != M4sAid.Electray)
            return;
        for (var i = 0; i < _count; i++)
        {
            if (_rays[i].ActorId == caster.EntityId)
            {
                for (var j = i + 1; j < _count; j++)
                    _rays[j - 1] = _rays[j];
                _count--;
                return;
            }
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _rays[i].EndSec + 1.5f)
            {
                for (var j = i + 1; j < _count; j++)
                    _rays[j - 1] = _rays[j];
                _count--;
            }
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var r = ref _rays[i];
            var start = MathF.Max(world.NowSec, r.EndSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Rect(
                r.OriginXZ, r.FacingRad, 40f, 2.5f, start, r.EndSec,
                ownerEntityId: r.ActorId, id: M4sAid.Electray ^ unchecked((uint)r.ActorId), dangerWeight: 2f, actionId: M4sAid.Electray));
        }
    }
}

/// <summary>
/// Electrifying Witch Hunt: center/sides burst lines (40x8), initial spreads (r=6), and Forked Lightning near/far baits.
/// </summary>
internal sealed class ElectrifyingWitchHuntComponent : EncounterComponent
{
    private const int MechNone = 0;
    private const int MechNear = 1;
    private const int MechFar = 2;

    private struct BurstLine
    {
        public ulong CasterId;
        public Vector2 OriginXZ;
        public float FacingRad;
        public float StartSec;
        public float EndSec;
    }

    private readonly BurstLine[] _bursts = new BurstLine[4];
    private int _burstCount;

    private bool _spreadActive;
    private float _spreadStart;
    private float _spreadEnd;

    private int _baitMechanic;
    private float _baitStart;
    private float _baitEnd;
    private float _electrifyingWindowEndSec;
    private int _spreadHits;
    private float _spreadFirstHitSec;
    private int _baitHits;
    private float _baitFirstHitSec;
    private int _forkedHits;
    private float _forkedFirstHitSec;
    private readonly ulong[] _forbidEntityIds = new ulong[8];

    public ElectrifyingWitchHuntComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _burstCount = 0;
        _spreadActive = false;
        _baitMechanic = MechNone;
        _electrifyingWindowEndSec = 0f;
        _spreadHits = 0;
        _spreadFirstHitSec = 0f;
        _baitHits = 0;
        _baitFirstHitSec = 0f;
        _forkedHits = 0;
        _forkedFirstHitSec = 0f;
        Array.Clear(_forbidEntityIds, 0, _forbidEntityIds.Length);
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.ElectrifyingWitchHunt);
        sink.RegisterOwnedActionId(M4sAid.ElectrifyingWitchHuntAoe);
        sink.RegisterOwnedActionId(M4sAid.ElectrifyingWitchHuntBurst);
        sink.RegisterOwnedActionId(M4sAid.ForkedLightning);
        sink.RegisterOwnedActionId(M4sAid.WitchHunt);
        sink.RegisterOwnedActionId(M4sAid.ElectrifyingWitchHuntBait);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.ElectrifyingWitchHuntBurst:
            {
                _electrifyingWindowEndSec = nowSec + 25f;
                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                for (var i = 0; i < _burstCount; i++)
                {
                    if ((caster.EntityId != 0UL && _bursts[i].CasterId == caster.EntityId)
                        || Vector2.DistanceSquared(_bursts[i].OriginXZ, origin) < 1f)
                    {
                        _bursts[i].OriginXZ = origin;
                        _bursts[i].FacingRad = cast.RotationRad;
                        _bursts[i].StartSec = nowSec;
                        _bursts[i].EndSec = end;
                        return;
                    }
                }
                if (_burstCount < _bursts.Length)
                {
                    _bursts[_burstCount++] = new BurstLine
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = origin,
                        FacingRad = cast.RotationRad,
                        StartSec = nowSec,
                        EndSec = end
                    };
                }
                break;
            }
            case M4sAid.ElectrifyingWitchHunt:
                _electrifyingWindowEndSec = nowSec + 25f;
                _spreadActive = true;
                _spreadStart = nowSec;
                _spreadEnd = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.1f;
                break;
        }
    }

    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == M4sAid.ElectrifyingWitchHuntBurst)
            RemoveBurst(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
    }

    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        switch (status.StatusId)
        {
            case M4sSid.ForkedLightning:
                _electrifyingWindowEndSec = nowSec + 20f;
                for (var i = 0; i < 8; i++)
                {
                    if (_forbidEntityIds[i] == actor.EntityId || _forbidEntityIds[i] == 0UL)
                    {
                        _forbidEntityIds[i] = actor.EntityId;
                        break;
                    }
                }
                break;
            case M4sSid.Marker:
                if (nowSec > _electrifyingWindowEndSec)
                    break;
                if (status.ExtraParam == 0x2F6)
                {
                    _baitMechanic = MechNear;
                    _baitStart = nowSec;
                    _baitEnd = nowSec + MathF.Max(0.5f, status.RemainingSec);
                }
                else if (status.ExtraParam == 0x2F7)
                {
                    _baitMechanic = MechFar;
                    _baitStart = nowSec;
                    _baitEnd = nowSec + MathF.Max(0.5f, status.RemainingSec);
                }
                break;
        }
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.ElectrifyingWitchHuntBurst:
                RemoveBurst(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
                break;
            case M4sAid.ElectrifyingWitchHuntAoe:
                if (_spreadHits == 0)
                    _spreadFirstHitSec = nowSec;
                _spreadHits++;
                if (_spreadHits >= 8)
                {
                    _spreadActive = false;
                    _spreadHits = 0;
                    _spreadFirstHitSec = 0f;
                }
                break;
            case M4sAid.ElectrifyingWitchHuntBait:
                if (_baitHits == 0)
                    _baitFirstHitSec = nowSec;
                _baitHits++;
                if (_baitHits >= 4)
                {
                    _baitMechanic = MechNone;
                    _baitHits = 0;
                    _baitFirstHitSec = 0f;
                }
                break;
            case M4sAid.ForkedLightning:
                if (_forkedHits == 0)
                    _forkedFirstHitSec = nowSec;
                _forkedHits++;
                if (_forkedHits >= 4)
                {
                    Array.Clear(_forbidEntityIds, 0, _forbidEntityIds.Length);
                    _forkedHits = 0;
                    _forkedFirstHitSec = 0f;
                }
                break;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        for (var i = _burstCount - 1; i >= 0; i--)
        {
            if (world.NowSec > _bursts[i].EndSec + 0.5f)
            {
                for (var j = i + 1; j < _burstCount; j++)
                    _bursts[j - 1] = _bursts[j];
                _burstCount--;
            }
        }
        if (_spreadActive && (_spreadHits > 0 ? world.NowSec > _spreadFirstHitSec + 0.5f : world.NowSec > _spreadEnd + 0.5f))
        {
            _spreadActive = false;
            _spreadHits = 0;
            _spreadFirstHitSec = 0f;
        }
        if (_baitMechanic != MechNone && (_baitHits > 0 ? world.NowSec > _baitFirstHitSec + 0.5f : world.NowSec > _baitEnd + 1.0f))
        {
            _baitMechanic = MechNone;
            _baitHits = 0;
            _baitFirstHitSec = 0f;
        }
        if (_forkedHits > 0 && world.NowSec > _forkedFirstHitSec + 0.5f)
        {
            Array.Clear(_forbidEntityIds, 0, _forbidEntityIds.Length);
            _forkedHits = 0;
            _forkedFirstHitSec = 0f;
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        // Action 38378 (CN Lumina: effectRange=40, xAxisModifier=16 => halfWidth=8f).
        for (var i = 0; i < _burstCount; i++)
        {
            ref readonly var b = ref _bursts[i];
            sink.SubmitHazard(HazardSpec.Rect(
                b.OriginXZ, b.FacingRad, 40f, 8f, MathF.Max(world.NowSec, b.EndSec - 0.35f), b.EndSec,
                id: M4sAid.ElectrifyingWitchHuntBurst ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: M4sAid.ElectrifyingWitchHuntBurst));
        }

        var party = world.Party;
        if (_spreadActive)
        {
            var spStart = MathF.Max(world.NowSec, _spreadEnd - 0.35f);
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var m = ref party[i];
                if (m.IsDead || m.EntityId == world.Player.EntityId)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    m.PosXZ, 6f, spStart, _spreadEnd,
                    HazardCertainty.AllyOwnedDynamic, m.EntityId, M4sAid.ElectrifyingWitchHuntAoe ^ unchecked((uint)m.EntityId),
                    dangerWeight: 2f, actionId: M4sAid.ElectrifyingWitchHuntAoe));
            }
        }

        if (_baitMechanic == MechNone)
            return;

        var center = world.Arena.CenterXZ;
        var count = party.Length < 8 ? party.Length : 8;
        Span<int> indices = stackalloc int[count];
        Span<float> distSq = stackalloc float[count];
        var validCount = 0;
        for (var i = 0; i < count; i++)
        {
            if (party[i].IsDead)
                continue;
            // Exclude Forked Lightning holders from bait selection.
            var isForbidden = false;
            for (var k = 0; k < 8; k++)
            {
                if (_forbidEntityIds[k] == party[i].EntityId)
                {
                    isForbidden = true;
                    break;
                }
            }
            if (isForbidden)
                continue;
            var d = Vector2.DistanceSquared(party[i].PosXZ, center);
            var pos = validCount;
            while (pos > 0 && distSq[pos - 1] > d)
            {
                distSq[pos] = distSq[pos - 1];
                indices[pos] = indices[pos - 1];
                pos--;
            }
            distSq[pos] = d;
            indices[pos] = i;
            validCount++;
        }

        var baitHazStart = MathF.Max(world.NowSec, _baitEnd - 0.35f);
        var take = validCount < 4 ? validCount : 4;
        var farthest = _baitMechanic == MechFar;
        for (var i = 0; i < take; i++)
        {
            var idx = indices[farthest ? validCount - 1 - i : i];
            ref readonly var m = ref party[idx];
            if (m.EntityId == world.Player.EntityId)
                continue;
            sink.SubmitHazard(HazardSpec.Circle(
                m.PosXZ, 6f, baitHazStart, _baitEnd,
                HazardCertainty.AllyOwnedDynamic, m.EntityId, M4sAid.ElectrifyingWitchHuntBait ^ unchecked((uint)m.EntityId),
                dangerWeight: 2f, actionId: M4sAid.ElectrifyingWitchHuntBait));
        }

        var selfHasForked = false;
        for (var k = 0; k < 8; k++)
        {
            if (_forbidEntityIds[k] == world.Player.EntityId)
            {
                selfHasForked = true;
                break;
            }
        }

        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.IsDead || m.EntityId == world.Player.EntityId)
                continue;
            var isForbidden = false;
            for (var k = 0; k < 8; k++)
            {
                if (_forbidEntityIds[k] == m.EntityId)
                {
                    isForbidden = true;
                    break;
                }
            }
            if (isForbidden)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    m.PosXZ, 5f, baitHazStart, _baitEnd,
                    HazardCertainty.AllyOwnedDynamic, m.EntityId, M4sAid.ForkedLightning ^ unchecked((uint)m.EntityId),
                    dangerWeight: 2f, actionId: M4sAid.ForkedLightning));
            }
        }

        // Near/Far bait positioning anchor: baiters stand near (4.5y) or far (14.5y), Forked Lightning stands opposite.
        if (!world.Player.IsDead)
        {
            var shouldStandNear = (!selfHasForked && _baitMechanic == MechNear) || (selfHasForked && _baitMechanic == MechFar);
            var targetRadius = shouldStandNear ? (selfHasForked ? 5.5f : 4.5f) : (selfHasForked ? 13.5f : 14.5f);
            var dir = ResolveClockDirection(world.Player.PartyPosition, world.Player.PosXZ - center);
            var anchor = center + dir * targetRadius;
            anchor = new Vector2(
                Math.Clamp(anchor.X, center.X - 17f, center.X + 17f),
                Math.Clamp(anchor.Y, center.Y - 17f, center.Y + 17f));
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = anchor,
                RadiusYalms = 2.5f,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 2.5f,
                StartSec = _baitStart,
                EndSec = _baitEnd,
                IsMandatory = false
            });
        }
    }

    private void RemoveBurst(ulong casterId, Vector2 pos)
    {
        if (_burstCount <= 0)
            return;
        var idx = -1;
        for (var i = 0; i < _burstCount; i++)
        {
            if (casterId != 0UL && _bursts[i].CasterId == casterId)
            {
                idx = i;
                break;
            }
        }
        if (idx < 0)
        {
            var bestDistSq = float.MaxValue;
            for (var i = 0; i < _burstCount; i++)
            {
                var dSq = Vector2.DistanceSquared(_bursts[i].OriginXZ, pos);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    idx = i;
                }
            }
        }
        if (idx < 0)
            idx = 0;
        for (var i = idx + 1; i < _burstCount; i++)
            _bursts[i - 1] = _bursts[i];
        _burstCount--;
    }

    private static Vector2 ResolveClockDirection(PartyPosition pos, Vector2 fallbackRel)
    {
        var deg = pos switch
        {
            PartyPosition.MT => 180f,
            PartyPosition.D4 => 135f,
            PartyPosition.H2 => 90f,
            PartyPosition.D2 => 45f,
            PartyPosition.ST => 0f,
            PartyPosition.D1 => -45f,
            PartyPosition.H1 => -90f,
            PartyPosition.D3 => -135f,
            _ => float.NaN
        };
        if (!float.IsNaN(deg))
            return MechanicsMath.DirectionFromFacing(deg * (MathF.PI / 180f));
        return MechanicsMath.NormalizeOrDefault(fallbackRel, new Vector2(0f, -1f));
    }
}

/// <summary>
/// Widening / Narrowing Witch Hunt: 4-step alternating Out/In (10y / 10..60y) plus alternating Near/Far 2-player baits.
/// </summary>
internal sealed class WideningNarrowingWitchHuntComponent : EncounterComponent
{
    private const int BaitNone = 0;
    private const int BaitNear = 1;
    private const int BaitFar = 2;

    private struct StepAoe
    {
        public bool IsDonut;
        public float StartSec;
        public float EndSec;
        public uint Id;
    }

    private readonly StepAoe[] _steps = new StepAoe[4];
    private int _stepCount;
    private Vector2 _originXZ;
    private int _baitMechanic;
    private int _baitCasts;
    private float _baitEndSec;
    private readonly ulong[] _baitedEntityIds = new ulong[8];
    private int _baitedCount;

    public WideningNarrowingWitchHuntComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _stepCount = 0;
        _baitMechanic = BaitNone;
        _baitCasts = 0;
        _baitedCount = 0;
        Array.Clear(_baitedEntityIds, 0, _baitedEntityIds.Length);
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.WideningWitchHunt);
        sink.RegisterOwnedActionId(M4sAid.NarrowingWitchHunt);
        sink.RegisterOwnedActionId(M4sAid.LightningVortexAoe);
        sink.RegisterOwnedActionId(M4sAid.ThunderingAoe);
        sink.RegisterOwnedActionId(M4sAid.WitchHuntAoe);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId is M4sAid.LightningVortexAoe or M4sAid.ThunderingAoe)
        {
            if (_stepCount > 0)
            {
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var expectDonut = cast.ActionId == M4sAid.ThunderingAoe;
                if (_steps[0].IsDonut == expectDonut)
                {
                    _steps[0].StartSec = nowSec;
                    _steps[0].EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.0f;
                    for (var i = 1; i < _stepCount; i++)
                    {
                        _steps[i].StartSec = _steps[i - 1].EndSec;
                        if (_steps[i].EndSec < _steps[i].StartSec + 1.0f)
                            _steps[i].EndSec = _steps[i].StartSec + 3.55f;
                    }
                    if (_baitMechanic != BaitNone)
                        _baitEndSec = _steps[0].EndSec;
                }
            }
            return;
        }

        if (cast.ActionId is not (M4sAid.WideningWitchHunt or M4sAid.NarrowingWitchHunt))
            return;

        var firstDonut = cast.ActionId == M4sAid.NarrowingWitchHunt;
        var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 14f;
        _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        _stepCount = 4;
        for (var i = 0; i < 4; i++)
        {
            var isDonut = (i & 1) == 0 ? firstDonut : !firstDonut;
            _steps[i] = new StepAoe
            {
                IsDonut = isDonut,
                StartSec = i == 0 ? nowSec : baseEnd + 1.1f + (i - 1) * 3.55f,
                EndSec = baseEnd + 1.1f + i * 3.55f,
                Id = isDonut ? M4sAid.ThunderingAoe : M4sAid.LightningVortexAoe
            };
        }
        _baitCasts = 0;
        _baitedCount = 0;
        if (_baitMechanic != BaitNone)
            _baitEndSec = _steps[0].EndSec;
    }

    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (status.StatusId != M4sSid.Marker || _baitMechanic != BaitNone || _stepCount == 0)
            return;
        if (status.ExtraParam == 0x2F6)
        {
            _baitMechanic = BaitNear;
            _baitEndSec = _stepCount > 0 ? _steps[0].EndSec : nowSec + MathF.Max(0.5f, status.RemainingSec) + 12.2f;
        }
        else if (status.ExtraParam == 0x2F7)
        {
            _baitMechanic = BaitFar;
            _baitEndSec = _stepCount > 0 ? _steps[0].EndSec : nowSec + MathF.Max(0.5f, status.RemainingSec) + 12.2f;
        }
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId is M4sAid.LightningVortexAoe or M4sAid.ThunderingAoe)
        {
            if (_stepCount > 0)
            {
                for (var i = 1; i < _stepCount; i++)
                    _steps[i - 1] = _steps[i];
                _stepCount--;
                if (_baitMechanic != BaitNone && _stepCount > 0)
                    _baitEndSec = _steps[0].EndSec;
            }
        }
        else if (cast.ActionId == M4sAid.WitchHuntAoe)
        {
            _baitCasts++;
            if (cast.TargetEntityId != 0UL && _baitedCount < _baitedEntityIds.Length)
                _baitedEntityIds[_baitedCount++] = cast.TargetEntityId;
            _baitEndSec = _stepCount > 0 ? _steps[0].EndSec : nowSec + 3.5f;
            if ((_baitCasts & 1) == 0)
                _baitMechanic = _baitMechanic == BaitNear ? BaitFar : BaitNear;
            if (_baitCasts >= 8)
            {
                _baitMechanic = BaitNone;
                _baitedCount = 0;
            }
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_stepCount > 0 && world.NowSec > _steps[0].EndSec + 0.5f)
        {
            for (var i = 1; i < _stepCount; i++)
                _steps[i - 1] = _steps[i];
            _stepCount--;
        }
        if (_baitMechanic != BaitNone && world.NowSec > _baitEndSec + 2.0f)
        {
            _baitMechanic = BaitNone;
            _baitedCount = 0;
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_stepCount > 0)
        {
            ref readonly var cur = ref _steps[0];
            var curStart = MathF.Max(world.NowSec, cur.EndSec - 0.35f);
            var curSpec = cur.IsDonut
                ? HazardSpec.Donut(_originXZ, 10f, 60f, curStart, cur.EndSec, id: cur.Id, dangerWeight: 3f, actionId: cur.Id)
                : HazardSpec.Circle(_originXZ, 10f, curStart, cur.EndSec, id: cur.Id, dangerWeight: 3f, actionId: cur.Id);
            sink.SubmitHazard(in curSpec);

            var futureCount = _stepCount - 1;
            if (futureCount > 2) futureCount = 2;
            for (var i = 1; i <= futureCount; i++)
            {
                ref readonly var fut = ref _steps[i];
                var futStart = MathF.Max(world.NowSec, fut.EndSec - 0.35f);
                var futSpec = fut.IsDonut
                    ? HazardSpec.Donut(_originXZ, 10f, 60f, futStart, fut.EndSec, id: fut.Id ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: fut.Id)
                    : HazardSpec.Circle(_originXZ, 10f, futStart, fut.EndSec, id: fut.Id ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: fut.Id);
                sink.SubmitFutureHazard(in futSpec);
            }
        }

        if (_baitMechanic == BaitNone)
            return;

        // Boss ALWAYS targets the 2 closest/farthest alive players (never skipping already-baited players).
        var center = _stepCount > 0 ? _originXZ : world.Arena.CenterXZ;
        var party = world.Party;
        var len = party.Length < 8 ? party.Length : 8;
        Span<int> indices = stackalloc int[len];
        Span<float> distSq = stackalloc float[len];
        var validCount = 0;
        for (var i = 0; i < len; i++)
        {
            if (party[i].IsDead)
                continue;
            var d = Vector2.DistanceSquared(party[i].PosXZ, center);
            var pos = validCount;
            while (pos > 0 && distSq[pos - 1] > d)
            {
                distSq[pos] = distSq[pos - 1];
                indices[pos] = indices[pos - 1];
                pos--;
            }
            distSq[pos] = d;
            indices[pos] = i;
            validCount++;
        }

        var baitEnd = _stepCount > 0 ? _steps[0].EndSec : _baitEndSec;
        var baitHazStart = MathF.Max(world.NowSec, baitEnd - 0.35f);
        var take = validCount < 2 ? validCount : 2;
        var isNear = _baitMechanic == BaitNear;
        for (var i = 0; i < take; i++)
        {
            var idx = indices[isNear ? i : validCount - 1 - i];
            ref readonly var m = ref party[idx];
            if (m.EntityId == world.Player.EntityId)
                continue;
            sink.SubmitHazard(HazardSpec.Circle(
                m.PosXZ, 6f, baitHazStart, baitEnd,
                HazardCertainty.AllyOwnedDynamic, m.EntityId, M4sAid.WitchHuntAoe ^ unchecked((uint)m.EntityId), dangerWeight: 2f, actionId: M4sAid.WitchHuntAoe));
        }

        // In/Out bait positioning goal honoring strategy witch_hunt.order while staying inside current safe ring.
        if (!world.Player.IsDead)
        {
            var selfBaited = false;
            for (var b = 0; b < _baitedCount; b++)
            {
                if (_baitedEntityIds[b] == world.Player.EntityId)
                {
                    selfBaited = true;
                    break;
                }
            }
            var orderOpt = Module.ActiveStrategy.GetOption("witch_hunt.order", "supports_first");
            var dpsFirst = string.Equals(orderOpt, "dps_first", StringComparison.OrdinalIgnoreCase);
            var stepWave = _baitCasts / 2; // 0..3
            var selfIsSupport = M4sHelpers.IsSupport(world.Player.Role);
            var myHalfWave = (stepWave < 2) ? (dpsFirst ? !selfIsSupport : selfIsSupport) : (dpsFirst ? selfIsSupport : !selfIsSupport);
            var shouldBaitNow = !selfBaited && myHalfWave;

            var isDonutSafeIn = _stepCount > 0 && _steps[0].IsDonut;
            float targetRadius;
            if (isDonutSafeIn)
            {
                // Safe zone is inside r < 10y: near-baiters hug 4.0y, far-baiters/non-baiters stay at 8.0y.
                targetRadius = (shouldBaitNow == isNear) ? 4.0f : 8.0f;
            }
            else
            {
                // Safe zone is outside r > 10y: near-baiters stay at 11.5y, far-baiters stretch to 16.5y.
                targetRadius = (shouldBaitNow == isNear) ? 11.5f : 16.5f;
            }

            var rel = world.Player.PosXZ - center;
            var dir = MechanicsMath.NormalizeOrDefault(rel, new Vector2(0f, -1f));
            var goalPos = center + dir * targetRadius;
            var arenaCenter = world.Arena.CenterXZ;
            goalPos = new Vector2(
                Math.Clamp(goalPos.X, arenaCenter.X - 18f, arenaCenter.X + 18f),
                Math.Clamp(goalPos.Y, arenaCenter.Y - 18f, arenaCenter.Y + 18f));
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = goalPos,
                RadiusYalms = 2.0f,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 3.0f,
                StartSec = world.NowSec,
                EndSec = baitEnd,
                IsMandatory = false
            });
        }
    }
}

/// <summary>
/// Electrope Edge (witchgleam cross, mine sparks 10/30, sidewise spark cleave, Four/Eight Star) and Lightning Cage 5x5 cell patterns.
/// </summary>
internal sealed class ElectropeEdgeComponent : EncounterComponent
{
    private const float QuarterPi = MathF.PI * 0.25f;
    private const float HalfPi = MathF.PI * 0.5f;

    private struct ActiveRect
    {
        public Vector2 OriginXZ;
        public float FacingRad;
        public float Length;
        public float HalfWidth;
        public float BackLength;
        public float StartSec;
        public float EndSec;
        public uint Id;
    }

    private bool _crossActive;
    private Vector2 _crossOrigin;
    private float _crossStart;
    private float _crossEnd;

    private readonly ActiveRect[] _sparks = new ActiveRect[16];
    private int _sparkCount;

    private bool _sidewiseActive;
    private Vector2 _sidewiseOrigin;
    private float _sidewiseFacing;
    private float _sidewiseStart;
    private float _sidewiseEnd;
    private uint _sidewiseId;

    private int _starMode; // 0 none, 1 pairs (0x2F0), 2 spread (0x2F1)
    private float _starStart;
    private float _starEnd;
    private int _starHits;
    private float _starFirstHitSec;

    private bool _cageGleamActive;
    private Vector2 _cageGleamOrigin;
    private float _cageGleamStart;
    private float _cageGleamEnd;

    private ulong _cagePatternMask;
    private int _resolvedCagePatternIdx = -1;
    private float _cageStart;
    private float _cageEnd;
    private int _cageSparks;
    private int _cageGleams;
    private readonly ulong[] _playerIds = new ulong[8];
    private readonly int[] _condenserOrder = new int[8];
    private readonly int[] _gleamHits = new int[8];

    private static readonly ulong[] CageMasks =
    [
        BuildMask(0, 1, 3, 4, 10, 18, 24, 26, 28, 33, 34, 35),
        BuildMask(1, 4, 8, 12, 16, 17, 18, 19, 24, 28, 33, 36),
        BuildMask(1, 2, 3, 8, 10, 12, 18, 26, 32, 33, 35, 36),
        BuildMask(0, 3, 8, 12, 17, 18, 19, 20, 24, 28, 32, 35),
    ];

    private static readonly int[] CageSafeCell = [2, 20, 34, 16];
    private static readonly int[] CageTwo1 = [8, 3, 24, 1];
    private static readonly int[] CageTwo2 = [12, 35, 28, 33];
    private static readonly int[] CageThree1 = [32, 0, 0, 4];
    private static readonly int[] CageThree2 = [36, 32, 4, 36];

    public ElectropeEdgeComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _crossActive = false;
        _sparkCount = 0;
        _sidewiseActive = false;
        _starMode = 0;
        _cageGleamActive = false;
        _cagePatternMask = 0UL;
        _resolvedCagePatternIdx = -1;
        _cageSparks = 0;
        _cageGleams = 0;
        Array.Clear(_playerIds, 0, _playerIds.Length);
        Array.Clear(_condenserOrder, 0, _condenserOrder.Length);
        Array.Clear(_gleamHits, 0, _gleamHits.Length);
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.ElectropeEdge);
        sink.RegisterOwnedActionId(M4sAid.ElectropeEdgeWitchgleam);
        sink.RegisterOwnedActionId(M4sAid.ElectropeEdgeWitchgleamAoe);
        sink.RegisterOwnedActionId(M4sAid.ElectropeEdgeSpark1);
        sink.RegisterOwnedActionId(M4sAid.ElectropeEdgeSpark2);
        sink.RegisterOwnedActionId(M4sAid.ElectropeEdgeSidewiseSparkR);
        sink.RegisterOwnedActionId(M4sAid.ElectropeEdgeSidewiseSparkL);
        sink.RegisterOwnedActionId(M4sAid.FourStar);
        sink.RegisterOwnedActionId(M4sAid.EightStar);
        sink.RegisterOwnedActionId(M4sAid.LightningCageWitchgleam);
        sink.RegisterOwnedActionId(M4sAid.LightningCageWitchgleamAoe);
        sink.RegisterOwnedActionId(M4sAid.LightningCage);
        sink.RegisterOwnedActionId(M4sAid.LightningCageAoe);
        sink.RegisterOwnedActionId(M4sAid.LightningCageSpark2);
        sink.RegisterOwnedActionId(M4sAid.LightningCageSpark3);
        sink.RegisterOwnedActionId(M4sAid.LightningCageSparkUnmitigatedExplosion);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.ElectropeEdgeWitchgleam:
                _crossActive = true;
                _crossOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _crossStart = nowSec;
                _crossEnd = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 1.2f;
                break;
            case M4sAid.ElectropeEdgeSpark1:
                AddSpark(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, 10f, 5f, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f, cast.ActionId);
                break;
            case M4sAid.ElectropeEdgeSpark2:
                AddSpark(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, 30f, 15f, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f, cast.ActionId);
                break;
            case M4sAid.ElectropeEdgeSidewiseSparkR:
            case M4sAid.ElectropeEdgeSidewiseSparkL:
                _sidewiseActive = true;
                _sidewiseOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _sidewiseFacing = cast.RotationRad;
                _sidewiseStart = nowSec;
                _sidewiseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
                _sidewiseId = cast.ActionId;
                break;
            case M4sAid.LightningCageWitchgleam:
                _cageGleamActive = true;
                _cageGleamOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _cageGleamStart = nowSec;
                _cageGleamEnd = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 1.2f;
                break;
            case M4sAid.LightningCageAoe:
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var idx = PositionToIndex(pos);
                _cagePatternMask |= 1UL << idx;
                _cageStart = nowSec;
                _cageEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
                for (var p = 0; p < CageMasks.Length; p++)
                {
                    if (CageMasks[p] == _cagePatternMask)
                    {
                        _resolvedCagePatternIdx = p;
                        break;
                    }
                }
                break;
        }
    }

    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.ElectropeEdgeSidewiseSparkR:
            case M4sAid.ElectropeEdgeSidewiseSparkL:
                _sidewiseActive = false;
                break;
            case M4sAid.ElectropeEdgeSpark1:
            case M4sAid.ElectropeEdgeSpark2:
                if (_sparkCount > 0)
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var bestIdx = 0;
                    var bestDistSq = float.MaxValue;
                    for (var i = 0; i < _sparkCount; i++)
                    {
                        var dSq = Vector2.DistanceSquared(_sparks[i].OriginXZ, pos);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestIdx = i;
                        }
                    }
                    for (var i = bestIdx + 1; i < _sparkCount; i++)
                        _sparks[i - 1] = _sparks[i];
                    _sparkCount--;
                }
                break;
            case M4sAid.LightningCageAoe:
                var finPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var finIdx = PositionToIndex(finPos);
                _cagePatternMask &= ~(1UL << finIdx);
                if (_cagePatternMask == 0UL)
                    _resolvedCagePatternIdx = -1;
                break;
        }
    }

    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (status.StatusId == M4sSid.Marker)
        {
            if (status.ExtraParam == 0x2F0)
            {
                _starMode = 1;
                _starStart = nowSec;
                _starEnd = nowSec + MathF.Max(0.5f, status.RemainingSec) + 1f;
                _starHits = 0;
                _starFirstHitSec = 0f;
            }
            else if (status.ExtraParam == 0x2F1)
            {
                _starMode = 2;
                _starStart = nowSec;
                _starEnd = nowSec + MathF.Max(0.5f, status.RemainingSec) + 1f;
                _starHits = 0;
                _starFirstHitSec = 0f;
            }
        }
        else if (status.StatusId == M4sSid.ElectricalCondenser)
        {
            var idx = GetOrAllocPlayerIndex(actor.EntityId);
            if (idx >= 0)
                _condenserOrder[idx] = status.RemainingSec < 30f ? 1 : 2;
        }
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.ElectropeEdgeWitchgleamAoe:
                _crossActive = false;
                break;
            case M4sAid.FourStar:
            case M4sAid.EightStar:
                if (_starMode == 0)
                    break;
                if (_starHits == 0)
                    _starFirstHitSec = nowSec;
                _starHits++;
                var expectedStars = _starMode == 1 ? 4 : 8;
                if (_starHits >= expectedStars)
                {
                    _starMode = 0;
                    _starHits = 0;
                    _starFirstHitSec = 0f;
                }
                break;
            case M4sAid.LightningCageWitchgleamAoe:
                _cageGleams++;
                if (cast.TargetEntityId != 0UL)
                {
                    var idx = GetOrAllocPlayerIndex(cast.TargetEntityId);
                    if (idx >= 0)
                        _gleamHits[idx]++;
                }
                if (_cageGleams >= 16)
                    _cageGleamActive = false;
                break;
            case M4sAid.LightningCageSpark2:
            case M4sAid.LightningCageSpark3:
                _cageSparks++;
                break;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_crossActive && world.NowSec > _crossEnd + 5.0f) _crossActive = false;
        if (_sidewiseActive && world.NowSec > _sidewiseEnd + 0.5f) _sidewiseActive = false;
        if (_starMode != 0 && (_starHits > 0 ? world.NowSec > _starFirstHitSec + 0.5f : world.NowSec > _starEnd + 1.0f))
        {
            _starMode = 0;
            _starHits = 0;
            _starFirstHitSec = 0f;
        }
        if (_cageGleamActive && world.NowSec > _cageGleamEnd + 6.0f) _cageGleamActive = false;
        if (_cagePatternMask != 0UL && world.NowSec > _cageEnd + 1.0f)
        {
            _cagePatternMask = 0UL;
            _resolvedCagePatternIdx = -1;
        }
        for (var i = _sparkCount - 1; i >= 0; i--)
        {
            if (world.NowSec > _sparks[i].EndSec + 0.5f)
            {
                for (var j = i + 1; j < _sparkCount; j++)
                    _sparks[j - 1] = _sparks[j];
                _sparkCount--;
            }
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_crossActive)
        {
            var crossStart = MathF.Max(world.NowSec, _crossEnd - 0.35f);
            sink.SubmitHazard(HazardSpec.Cross(_crossOrigin, QuarterPi, 60f, 2.5f, crossStart, _crossEnd, id: M4sAid.ElectropeEdgeWitchgleamAoe, dangerWeight: 2f, actionId: M4sAid.ElectropeEdgeWitchgleamAoe));
        }

        // CN Lumina verified: Spark1 (38345, castType=12, 10x10) and Spark2 (38346, castType=12, 30x30) use forward rect BackLength=0f.
        for (var i = 0; i < _sparkCount; i++)
        {
            ref readonly var sp = ref _sparks[i];
            var spStart = MathF.Max(world.NowSec, sp.EndSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Rect(sp.OriginXZ, sp.FacingRad, sp.Length, sp.HalfWidth, spStart, sp.EndSec, sp.BackLength, id: sp.Id ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: sp.Id));
        }

        if (_sidewiseActive)
        {
            var swStart = MathF.Max(world.NowSec, _sidewiseEnd - 0.35f);
            sink.SubmitHazard(HazardSpec.Cone(_sidewiseOrigin, _sidewiseFacing, 60f, HalfPi, swStart, _sidewiseEnd, id: _sidewiseId, dangerWeight: 3f, actionId: _sidewiseId));
        }

        if (_starMode == 2)
        {
            var party = world.Party;
            var hazStart = MathF.Max(world.NowSec, _starEnd - 0.35f);
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var m = ref party[i];
                if (m.IsDead || m.EntityId == world.Player.EntityId)
                    continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    m.PosXZ, 6f, hazStart, _starEnd,
                    HazardCertainty.AllyOwnedDynamic, m.EntityId, M4sAid.EightStar ^ unchecked((uint)m.EntityId), dangerWeight: 2f, actionId: M4sAid.EightStar));
            }
        }
        else if (_starMode == 1)
        {
            var party = world.Party;
            var hazStart = MathF.Max(world.NowSec, _starEnd - 0.35f);
            Span<int> anchorIdx = stackalloc int[4];
            Span<PartyPosition> anchorPositions = stackalloc PartyPosition[4];
            var anchorCount = 0;
            var selfAnchorIdx = -1;
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;

            for (var i = 0; i < party.Length && anchorCount < 4; i++)
            {
                ref readonly var m = ref party[i];
                if (m.IsDead || m.Role is not (JobRole.Tank or JobRole.Healer))
                    continue;
                if (m.EntityId == selfId)
                    selfAnchorIdx = anchorCount;
                anchorIdx[anchorCount] = i;
                anchorPositions[anchorCount] = m.PartyPosition;
                anchorCount++;
            }

            if (anchorCount > 0)
            {
                if (selfAnchorIdx >= 0)
                {
                    for (var k = 0; k < anchorCount; k++)
                    {
                        if (k == selfAnchorIdx)
                            continue;
                        ref readonly var other = ref party[anchorIdx[k]];
                        sink.SubmitHazard(HazardSpec.Circle(
                            other.PosXZ, 6f, hazStart, _starEnd,
                            HazardCertainty.AllyOwnedDynamic, other.EntityId, M4sAid.FourStar ^ unchecked((uint)other.EntityId), dangerWeight: 2f, actionId: M4sAid.FourStar));
                    }
                }
                else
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
                            CoreRadiusYalms = 4.0f,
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
                                other.PosXZ, 6f, hazStart, _starEnd,
                                HazardCertainty.AllyOwnedDynamic, other.EntityId, M4sAid.FourStar ^ unchecked((uint)other.EntityId), dangerWeight: 2f, actionId: M4sAid.FourStar));
                        }
                    }

                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = M4sAid.FourStar,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.RoleBalancedPairStack,
                        SlotCount = (byte)anchorCount,
                        Slots = slots,
                        ResolveAtSec = _starEnd,
                        AllowedPartyMask = slotAllowed
                    });
                }
            }
        }

        if (_cageGleamActive)
        {
            var party = world.Party;
            var gleamStart = MathF.Max(world.NowSec, _cageGleamEnd - 0.35f);
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var m = ref party[i];
                if (m.IsDead || m.EntityId == world.Player.EntityId)
                    continue;
                var facing = MechanicsMath.FacingBetween(_cageGleamOrigin, m.PosXZ);
                sink.SubmitHazard(HazardSpec.Rect(
                    _cageGleamOrigin, facing, 60f, 2.5f, gleamStart, _cageGleamEnd,
                    ownerEntityId: m.EntityId, id: M4sAid.LightningCageWitchgleamAoe ^ unchecked((uint)m.EntityId), dangerWeight: 2f, actionId: M4sAid.LightningCageWitchgleamAoe));
            }
        }

        if (_cagePatternMask != 0UL)
        {
            var cageHazStart = MathF.Max(world.NowSec, _cageEnd - 0.35f);
            for (var bit = 0; bit < 40; bit++)
            {
                if ((_cagePatternMask & (1UL << bit)) != 0UL)
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        CellCenter(bit), 0f, 4f, 4f, cageHazStart, _cageEnd, backLengthYalms: 4f,
                        id: M4sAid.LightningCageAoe ^ unchecked((uint)(bit + 1)), dangerWeight: 3f, actionId: M4sAid.LightningCageAoe));
                }
            }

            var patternIdx = _resolvedCagePatternIdx;
            if (patternIdx < 0)
            {
                for (var p = 0; p < CageMasks.Length; p++)
                {
                    if (CageMasks[p] == _cagePatternMask)
                    {
                        patternIdx = p;
                        _resolvedCagePatternIdx = p;
                        break;
                    }
                }
            }
            if (patternIdx >= 0)
            {
                var nextOrder = _cageSparks < 4 ? 1 : (_cageSparks < 8 ? 2 : 3);

                // Emit ally LightningCageSpark2 (24x24, half-extent 12) and Spark3 (40x40, half-extent 20) explosions.
                var party = world.Party;
                for (var i = 0; i < party.Length; i++)
                {
                    ref readonly var ally = ref party[i];
                    if (ally.IsDead || ally.EntityId == world.Player.EntityId)
                        continue;
                    var pi = GetPlayerIndex(ally.EntityId);
                    if (pi < 0 || _condenserOrder[pi] != nextOrder)
                        continue;
                    var sum = _gleamHits[pi] + nextOrder;
                    if (sum == 3)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            ally.PosXZ, 0f, 12f, 12f, cageHazStart, _cageEnd, backLengthYalms: 12f,
                            certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: ally.EntityId,
                            id: M4sAid.LightningCageSpark2 ^ unchecked((uint)ally.EntityId), dangerWeight: 2.5f, actionId: M4sAid.LightningCageSpark2));
                    }
                    else if (sum == 4)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            ally.PosXZ, 0f, 20f, 20f, cageHazStart, _cageEnd, backLengthYalms: 20f,
                            certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: ally.EntityId,
                            id: M4sAid.LightningCageSpark3 ^ unchecked((uint)ally.EntityId), dangerWeight: 2.5f, actionId: M4sAid.LightningCageSpark3));
                    }
                }

                var pIdx = GetPlayerIndex(world.Player.EntityId);
                var myOrder = pIdx >= 0 ? _condenserOrder[pIdx] : 0;
                var myGleams = pIdx >= 0 ? _gleamHits[pIdx] : 0;
                int safeCell = CageSafeCell[patternIdx];
                int altSafeCell = -1;
                var targetSum = 0;
                if (myOrder == nextOrder)
                {
                    if (myGleams + nextOrder == 3)
                    {
                        safeCell = CageTwo1[patternIdx];
                        altSafeCell = CageTwo2[patternIdx];
                        targetSum = 3;
                    }
                    else if (myGleams + nextOrder == 4)
                    {
                        safeCell = CageThree1[patternIdx];
                        altSafeCell = CageThree2[patternIdx];
                        targetSum = 4;
                    }
                }
                if (altSafeCell >= 0)
                {
                    // Assign the 2 same-charge cells via SlotAssignmentSpec (Supports West/North, DPS East/South).
                    // Break X-ties on rotated East/West Patterns 1 & 3 by North/South (Y).
                    var c0 = CellCenter(safeCell);
                    var c1 = CellCenter(altSafeCell);
                    var c0IsSupport = MathF.Abs(c0.X - c1.X) >= 1f ? c0.X < c1.X : c0.Y < c1.Y;
                    var matchingMask = PartyBitMask.Empty;
                    for (var i = 0; i < party.Length; i++)
                    {
                        ref readonly var p = ref party[i];
                        if (p.IsDead)
                            continue;
                        var pi = GetPlayerIndex(p.EntityId);
                        if (pi >= 0 && _condenserOrder[pi] == nextOrder && _gleamHits[pi] + nextOrder == targetSum)
                        {
                            var pSlot = p.PartySlot >= 0 ? p.PartySlot : i;
                            if ((uint)pSlot < 8u)
                                matchingMask = matchingMask.With(pSlot);
                        }
                    }
                    if (world.PlayerSlot >= 0)
                        matchingMask = matchingMask.With(world.PlayerSlot);

                    var cageSlots = default(SlotCandidateBuffer8);
                    cageSlots[0] = new SlotCandidateSpec
                    {
                        SlotIndex = 0,
                        AnchorXZ = c0,
                        CoreRadiusYalms = 3f,
                        AllowedPositions = c0IsSupport ? PartyGroupHelper.SupportsMask : PartyGroupHelper.DpsMask,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                    cageSlots[1] = new SlotCandidateSpec
                    {
                        SlotIndex = 1,
                        AnchorXZ = c1,
                        CoreRadiusYalms = 3f,
                        AllowedPositions = c0IsSupport ? PartyGroupHelper.DpsMask : PartyGroupHelper.SupportsMask,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = M4sAid.LightningCageAoe,
                        StageIndex = (byte)nextOrder,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = 2,
                        Slots = cageSlots,
                        ResolveAtSec = _cageEnd,
                        AllowedPartyMask = matchingMask,
                        IsSingleSoakerTowerSet = true
                    });
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = CellCenter(safeCell),
                        RadiusYalms = 3f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 3f,
                        StartSec = _cageStart,
                        EndSec = _cageEnd
                    });
                }
            }
        }
    }

    private void AddSpark(Vector2 origin, float facing, float length, float halfWidth, float startSec, float endSec, uint id)
    {
        if (_sparkCount >= _sparks.Length)
            return;
        _sparks[_sparkCount++] = new ActiveRect
        {
            OriginXZ = origin,
            FacingRad = facing,
            Length = length,
            HalfWidth = halfWidth,
            BackLength = 0f,
            StartSec = startSec,
            EndSec = endSec,
            Id = id
        };
    }

    private int GetPlayerIndex(ulong id)
    {
        for (var i = 0; i < 8; i++)
            if (_playerIds[i] == id) return i;
        return -1;
    }

    private int GetOrAllocPlayerIndex(ulong id)
    {
        var existing = GetPlayerIndex(id);
        if (existing >= 0) return existing;
        for (var i = 0; i < 8; i++)
        {
            if (_playerIds[i] == 0UL)
            {
                _playerIds[i] = id;
                return i;
            }
        }
        return -1;
    }

    private static ulong BuildMask(int b0, int b1, int b2, int b3, int b4, int b5, int b6, int b7, int b8, int b9, int b10, int b11) =>
        (1UL << b0) | (1UL << b1) | (1UL << b2) | (1UL << b3) |
        (1UL << b4) | (1UL << b5) | (1UL << b6) | (1UL << b7) |
        (1UL << b8) | (1UL << b9) | (1UL << b10) | (1UL << b11);

    private static int CoordToIdx(float c) => c < 88f ? 0 : (c < 96f ? 1 : (c < 104f ? 2 : (c < 112f ? 3 : 4)));
    private static int PositionToIndex(Vector2 pos) => (CoordToIdx(pos.Y) << 3) | CoordToIdx(pos.X);
    private static Vector2 CellCenter(int index) => new(84f + 8f * (index & 7), 84f + 8f * (index >> 3));
}

/// <summary>
/// Wicked Bolt (P1, r=5, 5 hits) and Wicked Blaze (P2, r=10, 4 hits) sharing headmarker icon 316.
/// </summary>
internal sealed class WickedBoltBlazeComponent : EncounterComponent
{
    private bool _active;
    private bool _isBlaze;
    private readonly ulong[] _targetIds = new ulong[2];
    private int _targetCount;
    private float _startSec;
    private float _endSec;
    private float _nextNonDupSec;
    private int _hitsRemaining;

    public WickedBoltBlazeComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _active = false;
        _isBlaze = false;
        _targetCount = 0;
        Array.Clear(_targetIds, 0, _targetIds.Length);
        _hitsRemaining = 0;
        _nextNonDupSec = 0f;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedHeadmarkerId(M4sIconId.WickedBolt);
        sink.RegisterOwnedActionId(M4sAid.WickedBolt);
        sink.RegisterOwnedActionId(M4sAid.WickedBoltAoe);
        sink.RegisterOwnedActionId(M4sAid.WickedBlaze);
        sink.RegisterOwnedActionId(M4sAid.WickedBlazeAoe);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == M4sAid.WickedBolt)
        {
            if (!_active || nowSec > _endSec + 1f)
            {
                _targetCount = 0;
                Array.Clear(_targetIds, 0, _targetIds.Length);
            }
            _isBlaze = false;
            _hitsRemaining = 5;
            _active = true;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec + 1.1f : nowSec + 5.1f;
        }
        else if (cast.ActionId == M4sAid.WickedBlaze)
        {
            if (!_active || nowSec > _endSec + 1f)
            {
                _targetCount = 0;
                Array.Clear(_targetIds, 0, _targetIds.Length);
            }
            _isBlaze = true;
            _hitsRemaining = 4;
            _active = true;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec + 0.1f : nowSec + 5.1f;
        }
    }

    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (iconId != M4sIconId.WickedBolt)
            return;
        var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
        if (tid == 0UL)
            return;
        if (!_active || nowSec > _endSec + 1f)
        {
            _targetCount = 0;
            Array.Clear(_targetIds, 0, _targetIds.Length);
        }
        var exists = false;
        for (var i = 0; i < _targetCount; i++)
        {
            if (_targetIds[i] == tid)
            {
                exists = true;
                break;
            }
        }
        if (!exists && _targetCount < _targetIds.Length)
            _targetIds[_targetCount++] = tid;

        _active = true;
        _startSec = nowSec;
        _endSec = nowSec + 5.1f;
        if (_hitsRemaining <= 0)
            _hitsRemaining = (_isBlaze || _targetCount >= 2) ? 4 : 5;
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (!_active)
            return;
        if (cast.ActionId == M4sAid.WickedBoltAoe)
        {
            _hitsRemaining--;
            _endSec = nowSec + 2.3f;
            if (_hitsRemaining <= 0)
            {
                _active = false;
                _targetCount = 0;
                Array.Clear(_targetIds, 0, _targetIds.Length);
            }
        }
        else if (cast.ActionId == M4sAid.WickedBlazeAoe && nowSec > _nextNonDupSec)
        {
            _nextNonDupSec = nowSec + 0.5f;
            _hitsRemaining--;
            _endSec = nowSec + 2.3f;
            if (_hitsRemaining <= 0)
            {
                _active = false;
                _targetCount = 0;
                Array.Clear(_targetIds, 0, _targetIds.Length);
            }
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_active && world.NowSec > _endSec + 1.5f)
        {
            _active = false;
            _targetCount = 0;
            Array.Clear(_targetIds, 0, _targetIds.Length);
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active || _targetCount == 0)
            return;

        var selfId = world.Player.EntityId;
        var selfSlot = world.PlayerSlot;
        Span<ulong> validIds = stackalloc ulong[2];
        Span<Vector2> validPos = stackalloc Vector2[2];
        Span<PartyPosition> carrierPositions = stackalloc PartyPosition[2];
        var validCount = 0;
        var selfCarrierIdx = -1;

        for (var i = 0; i < _targetCount && validCount < 2; i++)
        {
            if (_targetIds[i] == 0UL || !world.TryFindActor(_targetIds[i], out var target) || target.IsDead)
                continue;
            if (target.EntityId == selfId)
                selfCarrierIdx = validCount;
            validIds[validCount] = target.EntityId;
            validPos[validCount] = target.PosXZ;
            carrierPositions[validCount] = target.PartyPosition;
            validCount++;
        }

        if (validCount == 0)
            return;

        var radius = (_isBlaze || validCount >= 2) ? 10f : 5f;
        var aid = (_isBlaze || validCount >= 2) ? M4sAid.WickedBlazeAoe : M4sAid.WickedBoltAoe;
        var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);

        if (validCount == 1)
        {
            if (selfCarrierIdx >= 0)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.PersonalDamage,
                    TargetEntityId = selfId,
                    ActionOrStatusId = aid,
                    TriggerAtSec = _endSec,
                    Severity = 4,
                    HintCode = "stack_soak",
                    TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8
                });
                return;
            }
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = validPos[0],
                RadiusYalms = radius * 0.8f,
                TargetEntityId = validIds[0],
                TargetPartyMask = PartyBitMask.All8,
                Weight = 5f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = true
            });
            return;
        }

        // 2 simultaneous targets (P2 Wicked Blaze 2x4 Light Party stacks).
        if (selfCarrierIdx >= 0)
        {
            var otherIdx = 1 - selfCarrierIdx;
            sink.SubmitHazard(HazardSpec.Circle(
                validPos[otherIdx], radius, hazStart, _endSec,
                HazardCertainty.DeterministicStatic, validIds[otherIdx], aid ^ unchecked((uint)validIds[otherIdx]),
                dangerWeight: 3f, actionId: aid));
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.PersonalDamage,
                TargetEntityId = selfId,
                ActionOrStatusId = aid,
                TriggerAtSec = _endSec,
                Severity = 4,
                HintCode = "stack_soak",
                TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8
            });
            return;
        }

        var slots = default(SlotCandidateBuffer8);
        var slotAllowed = PartyBitMask.All8;
        var selfPosBit = world.Player.PartyPosition != PartyPosition.None
            ? world.Player.PartyPosition.ToMask()
            : PartyPositionMask.None;
        var myGroupIdx = -1;
        var hasGrouping = false;

        for (var k = 0; k < validCount; k++)
        {
            if (world.TryFindPartySlot(validIds[k], out var cSlot) && (uint)cSlot < 8u && cSlot != selfSlot)
                slotAllowed = slotAllowed.Without(cSlot);

            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                PartyGroupingMode.LightParty, carrierPositions[..validCount], k, out var groupMask);
            if (resolved)
            {
                hasGrouping = true;
                if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                    myGroupIdx = k;
            }

            slots[k] = new SlotCandidateSpec
            {
                SlotIndex = (byte)k,
                AnchorXZ = validPos[k],
                CoreRadiusYalms = radius * 0.7f,
                AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                IsVitalSlot = true,
                MinSoakers = 3,
                MaxSoakers = 3
            };
        }

        if (hasGrouping && myGroupIdx >= 0)
        {
            var otherIdx = 1 - myGroupIdx;
            sink.SubmitHazard(HazardSpec.Circle(
                validPos[otherIdx], radius, hazStart, _endSec,
                HazardCertainty.DeterministicStatic, validIds[otherIdx], aid ^ unchecked((uint)validIds[otherIdx]),
                dangerWeight: 3f, actionId: aid));
        }

        sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = aid,
            StageIndex = 0,
            Mode = SlotAssignmentMode.RoleBalancedPairStack,
            SlotCount = (byte)validCount,
            Slots = slots,
            ResolveAtSec = _endSec,
            AllowedPartyMask = slotAllowed
        });
    }
}

/// <summary>
/// Ion Cluster: Stampeding Thunder platform destruction, Positron/Negatron Electron Streams, and Current debuffs.
/// </summary>
internal sealed class IonClusterComponent : EncounterComponent
{
    private bool _stampedeActive;
    private Vector2 _stampedeOrigin;
    private float _stampedeFacing;
    private float _stampedeStart;
    private float _stampedeEnd;

    private bool _posActive;
    private Vector2 _posOrigin;
    private float _posFacing;
    private float _posStart;
    private float _posEnd;

    private bool _negActive;
    private Vector2 _negOrigin;
    private float _negFacing;
    private float _negStart;
    private float _negEnd;

    private readonly ulong[] _playerIds = new ulong[8];
    private readonly int[] _polarity = new int[8]; // 1 positron, 2 negatron
    private readonly uint[] _currentStatus = new uint[8];
    private float _currentEndSec;
    private int _axeCurrentHits;
    private float _axeFirstHitSec;

    public IonClusterComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _stampedeActive = false;
        _posActive = false;
        _negActive = false;
        Array.Clear(_playerIds, 0, _playerIds.Length);
        Array.Clear(_polarity, 0, _polarity.Length);
        Array.Clear(_currentStatus, 0, _currentStatus.Length);
        _currentEndSec = 0f;
        _axeCurrentHits = 0;
        _axeFirstHitSec = 0f;
        if (Module is M4sEncounterScript script)
            script.ClearArenaModifierSynced(M4sEncounterScript.ModIdStampedingSplit);
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.IonCluster);
        sink.RegisterOwnedActionId(M4sAid.IonClusterVisualR);
        sink.RegisterOwnedActionId(M4sAid.IonClusterVisualL);
        sink.RegisterOwnedActionId(M4sAid.StampedingThunderAoe);
        sink.RegisterOwnedActionId(M4sAid.StampedingThunderFinish);
        sink.RegisterOwnedActionId(M4sAid.ElectronStream1);
        sink.RegisterOwnedActionId(M4sAid.ElectronStream2);
        sink.RegisterOwnedActionId(M4sAid.PositronStream);
        sink.RegisterOwnedActionId(M4sAid.NegatronStream);
        sink.RegisterOwnedActionId(M4sAid.AxeCurrent);
        sink.RegisterOwnedActionId(M4sAid.SpinningCurrent);
        sink.RegisterOwnedActionId(M4sAid.RoundhouseCurrent);
        sink.RegisterOwnedActionId(M4sAid.ColliderCurrent);
    }

    public override void OnMapEffect(in MapEffectEvent mapEffect)
    {
        if (mapEffect.Index == 0x00 && mapEffect.State is 0x00400004u or 0x00800004u)
        {
            if (Module is M4sEncounterScript script)
                script.ClearArenaModifierSynced(M4sEncounterScript.ModIdStampedingSplit);
        }
    }

    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        switch (status.StatusId)
        {
            case M4sSid.Positron:
                SetPolarity(actor.EntityId, 1);
                break;
            case M4sSid.Negatron:
                SetPolarity(actor.EntityId, 2);
                break;
            case M4sSid.RemoteCurrent:
            case M4sSid.ProximateCurrent:
            case M4sSid.SpinningConductor:
            case M4sSid.RoundhouseConductor:
            case M4sSid.ColliderConductor:
                var idx = GetOrAllocPlayerIndex(actor.EntityId);
                if (idx >= 0)
                    _currentStatus[idx] = status.StatusId;
                _currentEndSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
                break;
        }
    }

    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (status.StatusId is M4sSid.Positron or M4sSid.Negatron)
        {
            var idx = GetPlayerIndex(actor.EntityId);
            if (idx >= 0)
            {
                var lostPolarity = status.StatusId == M4sSid.Positron ? 1 : 2;
                if (_polarity[idx] == lostPolarity)
                    _polarity[idx] = 0;
            }
            return;
        }
        if (status.StatusId is M4sSid.RemoteCurrent or M4sSid.ProximateCurrent or M4sSid.SpinningConductor or M4sSid.RoundhouseConductor or M4sSid.ColliderConductor)
        {
            var idx = GetPlayerIndex(actor.EntityId);
            if (idx >= 0 && _currentStatus[idx] == status.StatusId)
                _currentStatus[idx] = 0u;
        }
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.PositronStream:
                _posActive = true;
                _posOrigin = caster.PosXZ;
                _posFacing = cast.RotationRad;
                _posStart = nowSec;
                _posEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                break;
            case M4sAid.NegatronStream:
                _negActive = true;
                _negOrigin = caster.PosXZ;
                _negFacing = cast.RotationRad;
                _negStart = nowSec;
                _negEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                break;
        }
    }

    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == M4sAid.PositronStream)
            _posActive = false;
        else if (cast.ActionId == M4sAid.NegatronStream)
            _negActive = false;
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.IonClusterVisualR:
                _stampedeActive = true;
                _stampedeOrigin = new Vector2(caster.PosXZ.X - 5f, caster.PosXZ.Y);
                _stampedeFacing = cast.RotationRad;
                _stampedeStart = nowSec;
                _stampedeEnd = nowSec + 2.4f;
                break;
            case M4sAid.IonClusterVisualL:
                _stampedeActive = true;
                _stampedeOrigin = new Vector2(caster.PosXZ.X + 5f, caster.PosXZ.Y);
                _stampedeFacing = cast.RotationRad;
                _stampedeStart = nowSec;
                _stampedeEnd = nowSec + 2.4f;
                break;
            case M4sAid.StampedingThunderFinish:
                _stampedeActive = false;
                var centerX = MathF.Sin(cast.RotationRad) > 0f ? 85f : 115f;
                if (Module is M4sEncounterScript stScript)
                {
                    var splitBounds = ArenaBoundsSpec.Rect(new Vector2(centerX, 100f), 5f, 20f);
                    stScript.SetArenaModifierSynced(M4sEncounterScript.ModIdStampedingSplit, M4sEncounterScript.ModPrioStampedingSplit, ArenaModifierOp.ReplaceOuter, in splitBounds);
                }
                break;
            case M4sAid.AxeCurrent:
                if (_axeCurrentHits == 0)
                    _axeFirstHitSec = nowSec;
                _axeCurrentHits++;
                if (_axeCurrentHits >= 2)
                {
                    Array.Clear(_currentStatus, 0, _currentStatus.Length);
                    _currentEndSec = 0f;
                    _axeCurrentHits = 0;
                    _axeFirstHitSec = 0f;
                }
                break;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_stampedeActive && world.NowSec > _stampedeEnd + 6.0f) _stampedeActive = false;
        if (_posActive && world.NowSec > _posEnd + 0.5f) _posActive = false;
        if (_negActive && world.NowSec > _negEnd + 0.5f) _negActive = false;
        if (_axeCurrentHits > 0 && world.NowSec > _axeFirstHitSec + 0.5f)
        {
            Array.Clear(_currentStatus, 0, _currentStatus.Length);
            _currentEndSec = 0f;
            _axeCurrentHits = 0;
            _axeFirstHitSec = 0f;
        }
        if (_currentEndSec > 0f && world.NowSec > _currentEndSec + 1.0f)
        {
            Array.Clear(_currentStatus, 0, _currentStatus.Length);
            _currentEndSec = 0f;
            _axeCurrentHits = 0;
            _axeFirstHitSec = 0f;
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var stampedeEnd = _stampedeEnd;
        if (_stampedeActive && stampedeEnd > world.NowSec)
        {
            sink.SubmitHazard(HazardSpec.Rect(
                _stampedeOrigin, _stampedeFacing, 40f, 15f, MathF.Max(world.NowSec, stampedeEnd - 0.35f), stampedeEnd,
                id: M4sAid.StampedingThunderAoe, dangerWeight: 4f, actionId: M4sAid.StampedingThunderAoe));
        }

        var myIdx = GetPlayerIndex(world.Player.EntityId);
        var myPolarity = myIdx >= 0 ? _polarity[myIdx] : 0;
        var myStatus = myIdx >= 0 ? _currentStatus[myIdx] : 0u;
        var needColliderCleanse = myStatus == M4sSid.ColliderConductor;

        var posEnd = _posEnd;
        var posActive = _posActive && posEnd > world.NowSec;
        if (posActive && myPolarity == 1)
            sink.SubmitHazard(HazardSpec.Rect(_posOrigin, _posFacing, 40f, 5f, MathF.Max(world.NowSec, posEnd - 0.35f), posEnd, id: M4sAid.PositronStream, dangerWeight: 4f, actionId: M4sAid.PositronStream));

        var negEnd = _negEnd;
        var negActive = _negActive && negEnd > world.NowSec;
        if (negActive && myPolarity == 2)
            sink.SubmitHazard(HazardSpec.Rect(_negOrigin, _negFacing, 40f, 5f, MathF.Max(world.NowSec, negEnd - 0.35f), negEnd, id: M4sAid.NegatronStream, dangerWeight: 4f, actionId: M4sAid.NegatronStream));

        // Wild-charge ordering on opposite-polarity Electron Stream: Tank in front, non-tanks behind Tank.
        var hasOppositeStream = (myPolarity == 1 && negActive) || (myPolarity == 2 && posActive);
        if (hasOppositeStream && !world.Player.IsDead)
        {
            var oppOrigin = myPolarity == 1 ? _negOrigin : _posOrigin;
            var oppFacing = myPolarity == 1 ? _negFacing : _posFacing;
            var oppEnd = myPolarity == 1 ? negEnd : posEnd;
            var fwd = MechanicsMath.DirectionFromFacing(oppFacing);
            var arenaCenter = world.Arena.CenterXZ;
            var halfW = MathF.Max(2f, world.Arena.HalfWidthOrRadius - 1.5f);
            var halfL = MathF.Max(2f, (world.Arena.Shape == ArenaShape.Rect ? world.Arena.HalfLength : world.Arena.HalfWidthOrRadius) - 1.5f);

            // Project arena center onto opposite stream centerline so the anchor stays strictly inside the stream lane.
            var centerProj = Math.Clamp(Vector2.Dot(arenaCenter - oppOrigin, fwd), 4f, 32f);
            var frontProj = MathF.Max(3.5f, centerProj - 4.0f);
            var backProj = MathF.Min(36f, frontProj + 4.5f);

            Vector2 streamGoalPos;
            if (world.Player.Role == JobRole.Tank)
            {
                streamGoalPos = oppOrigin + fwd * frontProj;
            }
            else
            {
                // Stand behind the same-polarity tank if alive; otherwise use rear lane anchor.
                var foundTank = false;
                var tankProj = frontProj;
                var pList = world.Party;
                for (var i = 0; i < pList.Length; i++)
                {
                    ref readonly var m = ref pList[i];
                    if (m.IsDead || m.Role != JobRole.Tank)
                        continue;
                    var ti = GetPlayerIndex(m.EntityId);
                    if (ti >= 0 && _polarity[ti] == myPolarity)
                    {
                        tankProj = Math.Clamp(Vector2.Dot(m.PosXZ - oppOrigin, fwd), 2f, 32f);
                        foundTank = true;
                        break;
                    }
                }
                var desiredProj = foundTank ? MathF.Min(36f, tankProj + 3.5f) : backProj;
                streamGoalPos = oppOrigin + fwd * desiredProj;
            }

            streamGoalPos = new Vector2(
                Math.Clamp(streamGoalPos.X, arenaCenter.X - halfW, arenaCenter.X + halfW),
                Math.Clamp(streamGoalPos.Y, arenaCenter.Y - halfL, arenaCenter.Y + halfL));

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = streamGoalPos,
                RadiusYalms = 2.0f,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 5.5f,
                StartSec = world.NowSec,
                EndSec = oppEnd,
                IsMandatory = true
            });
        }

        if (_currentEndSec <= world.NowSec)
            return;

        var hazStart = MathF.Max(world.NowSec, _currentEndSec - 0.35f);
        var selfId = world.Player.EntityId;
        var party = world.Party;
        var hasCleanseAnchor = false;
        var bestCleanseDistSq = float.MaxValue;
        var cleanseAnchorXZ = Vector2.Zero;
        var cleanseOwnerId = 0UL;

        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.IsDead)
                continue;
            var idx = GetPlayerIndex(m.EntityId);
            if (idx < 0)
                continue;
            var st = _currentStatus[idx];
            if (st == M4sSid.SpinningConductor)
            {
                if (m.EntityId != selfId)
                    sink.SubmitHazard(HazardSpec.Circle(m.PosXZ, 2f, hazStart, _currentEndSec, HazardCertainty.AllyOwnedDynamic, m.EntityId, M4sAid.SpinningCurrent ^ unchecked((uint)m.EntityId), dangerWeight: 2f, actionId: M4sAid.SpinningCurrent));
            }
            else if (st == M4sSid.RoundhouseConductor)
            {
                if (m.EntityId != selfId)
                    sink.SubmitHazard(HazardSpec.Donut(m.PosXZ, 10f, 25f, hazStart, _currentEndSec, HazardCertainty.AllyOwnedDynamic, m.EntityId, M4sAid.RoundhouseCurrent ^ unchecked((uint)m.EntityId), dangerWeight: 2f, actionId: M4sAid.RoundhouseCurrent));
            }
            else if (st is M4sSid.RemoteCurrent or M4sSid.ProximateCurrent)
            {
                var farthest = st == M4sSid.RemoteCurrent;
                var bestDist = farthest ? -1f : float.MaxValue;
                var bestIdx = -1;
                for (var j = 0; j < party.Length; j++)
                {
                    if (j == i || party[j].IsDead) continue;
                    var d = Vector2.DistanceSquared(party[j].PosXZ, m.PosXZ);
                    if (farthest ? d > bestDist : d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = j;
                    }
                }
                if (bestIdx >= 0)
                {
                    var facing = MechanicsMath.FacingBetween(m.PosXZ, party[bestIdx].PosXZ);
                    if (needColliderCleanse && m.EntityId != selfId)
                    {
                        // ColliderConductor must stand inside a Remote/Proximate AxeCurrent cone to cleanse.
                        var standPos = m.PosXZ + MechanicsMath.DirectionFromFacing(facing) * 4.5f;
                        var dSq = Vector2.DistanceSquared(world.Player.PosXZ, standPos);
                        if (dSq < bestCleanseDistSq)
                        {
                            bestCleanseDistSq = dSq;
                            cleanseAnchorXZ = standPos;
                            cleanseOwnerId = m.EntityId;
                            hasCleanseAnchor = true;
                        }
                    }
                    else if (m.EntityId != selfId)
                    {
                        sink.SubmitHazard(HazardSpec.Cone(
                            m.PosXZ, facing, 50f, 12.5f * (MathF.PI / 180f), hazStart, _currentEndSec,
                            HazardCertainty.AllyOwnedDynamic, m.EntityId, M4sAid.AxeCurrent ^ unchecked((uint)m.EntityId),
                            dangerWeight: 2f, actionId: M4sAid.AxeCurrent));
                    }
                }
            }
        }

        if (needColliderCleanse && hasCleanseAnchor)
        {
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = cleanseAnchorXZ,
                RadiusYalms = 2.5f,
                TargetEntityId = cleanseOwnerId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 5f,
                StartSec = world.NowSec,
                EndSec = _currentEndSec,
                IsMandatory = true
            });
        }
        else if (!hasOppositeStream && myStatus is M4sSid.RemoteCurrent or M4sSid.ProximateCurrent && !world.Player.IsDead)
        {
            // Guide Remote/Proximate Current holders to opposite platform ends so their AxeCurrent cones aim cleanly.
            var aimOpt = Module.ActiveStrategy.GetOption("ion_cluster.current_aim", "north_south");
            var invertEnds = string.Equals(aimOpt, "south_north", StringComparison.OrdinalIgnoreCase);
            var goNorth = (myStatus == M4sSid.RemoteCurrent) != invertEnds;
            var arenaCenter = world.Arena.CenterXZ;
            var halfL = MathF.Max(4f, (world.Arena.Shape == ArenaShape.Rect ? world.Arena.HalfLength : world.Arena.HalfWidthOrRadius) - 4f);
            var aimPos = new Vector2(arenaCenter.X, arenaCenter.Y + (goNorth ? -halfL : halfL));
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = aimPos,
                RadiusYalms = 2.5f,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 3.5f,
                StartSec = world.NowSec,
                EndSec = _currentEndSec,
                IsMandatory = false
            });
        }
    }

    private void SetPolarity(ulong id, int polarity)
    {
        var idx = GetOrAllocPlayerIndex(id);
        if (idx >= 0) _polarity[idx] = polarity;
    }

    private int GetPlayerIndex(ulong id)
    {
        for (var i = 0; i < 8; i++)
            if (_playerIds[i] == id) return i;
        return -1;
    }

    private int GetOrAllocPlayerIndex(ulong id)
    {
        var existing = GetPlayerIndex(id);
        if (existing >= 0) return existing;
        for (var i = 0; i < 8; i++)
        {
            if (_playerIds[i] == 0UL)
            {
                _playerIds[i] = id;
                return i;
            }
        }
        return -1;
    }
}

/// <summary>
/// Electrope Transplant: Fulminous Field rotating 8-cone star, Conduction Point spreads, and Forked Fissures wild charges.
/// </summary>
internal sealed class ElectropeTransplantComponent : EncounterComponent
{
    private const float ConeRange = 30f;
    private const float ConeHalfAngleRad = 15f * (MathF.PI / 180f);
    private const float QuarterPi = MathF.PI * 0.25f;
    private const float StepRotRad = 22.5f * (MathF.PI / 180f);

    private bool _fieldActive;
    private Vector2 _fieldOrigin;
    private float _fieldDir;
    private float _fieldEndSec;
    private int _fieldTicks;

    private bool _spreadActive;
    private float _spreadStart;
    private float _spreadEnd;

    private bool _chargeActive;
    private Vector2 _chargeOrigin;
    private float _chargeEnd;
    private readonly ulong[] _targetNotFirstIds = new ulong[4];
    private int _targetNotFirstCount;

    public ElectropeTransplantComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _fieldActive = false;
        _fieldTicks = 0;
        _spreadActive = false;
        _chargeActive = false;
        _targetNotFirstCount = 0;
        Array.Clear(_targetNotFirstIds, 0, _targetNotFirstIds.Length);
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.ElectropeTransplant);
        sink.RegisterOwnedActionId(M4sAid.FulminousField);
        sink.RegisterOwnedActionId(M4sAid.FulminousFieldRest);
        sink.RegisterOwnedActionId(M4sAid.ConductionPoint);
        sink.RegisterOwnedActionId(M4sAid.ForkedFissures);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != M4sAid.FulminousField)
            return;
        _fieldActive = true;
        _fieldOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        _fieldDir = cast.RotationRad;
        _fieldEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
        _fieldTicks = 0;
        _targetNotFirstCount = 0;
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.FulminousField:
            case M4sAid.FulminousFieldRest:
                if (_fieldActive)
                {
                    _fieldTicks++;
                    _fieldDir = cast.RotationRad + StepRotRad;
                    _fieldEndSec = nowSec + 3f;
                    if (_fieldTicks == 8)
                    {
                        _spreadActive = true;
                        _spreadStart = nowSec;
                        _spreadEnd = nowSec + 12f;
                    }
                    if (_fieldTicks >= 56)
                        _fieldActive = false;
                }
                break;
            case M4sAid.ConductionPoint:
                _spreadActive = false;
                _chargeActive = true;
                _chargeOrigin = caster.PosXZ;
                _chargeEnd = nowSec + 3f;
                if (cast.TargetEntityId != 0UL && _targetNotFirstCount < _targetNotFirstIds.Length)
                {
                    var exists = false;
                    for (var i = 0; i < _targetNotFirstCount; i++)
                    {
                        if (_targetNotFirstIds[i] == cast.TargetEntityId)
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                        _targetNotFirstIds[_targetNotFirstCount++] = cast.TargetEntityId;
                }
                break;
            case M4sAid.ForkedFissures:
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = 0; i < _targetNotFirstCount; i++)
                    {
                        if (_targetNotFirstIds[i] == cast.TargetEntityId)
                        {
                            _targetNotFirstIds[i] = _targetNotFirstIds[--_targetNotFirstCount];
                            _targetNotFirstIds[_targetNotFirstCount] = 0UL;
                            break;
                        }
                    }
                    if (_targetNotFirstCount == 0)
                        _chargeActive = false;
                }
                else
                {
                    _chargeActive = false;
                    _targetNotFirstCount = 0;
                }
                break;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_fieldActive && world.NowSec > _fieldEndSec + 1.5f) _fieldActive = false;
        if (_spreadActive && world.NowSec > _spreadEnd + 1.0f) _spreadActive = false;
        if (_chargeActive && world.NowSec > _chargeEnd + 1.0f) _chargeActive = false;
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_fieldActive)
        {
            var start = MathF.Max(world.NowSec, _fieldEndSec - 0.35f);
            for (var i = 0; i < 8; i++)
            {
                sink.SubmitHazard(HazardSpec.Cone(
                    _fieldOrigin, _fieldDir + i * QuarterPi, ConeRange, ConeHalfAngleRad,
                    start, _fieldEndSec, id: M4sAid.FulminousField ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: M4sAid.FulminousField));
            }
        }

        if (_spreadActive)
        {
            var party = world.Party;
            var spreadHazStart = MathF.Max(world.NowSec, _spreadEnd - 0.35f);
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var m = ref party[i];
                if (m.IsDead || m.EntityId == world.Player.EntityId) continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    m.PosXZ, 6f, spreadHazStart, _spreadEnd,
                    HazardCertainty.AllyOwnedDynamic, m.EntityId, M4sAid.ConductionPoint ^ unchecked((uint)m.EntityId), dangerWeight: 2f, actionId: M4sAid.ConductionPoint));
            }
        }

        if (_chargeActive)
        {
            Span<ulong> validIds = stackalloc ulong[4];
            Span<Vector2> validPos = stackalloc Vector2[4];
            Span<PartyPosition> validPartyPos = stackalloc PartyPosition[4];
            var validCount = 0;
            var selfTargetIdx = -1;
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;

            for (var i = 0; i < _targetNotFirstCount && validCount < 4; i++)
            {
                if (!world.TryFindActor(_targetNotFirstIds[i], out var target) || target.IsDead)
                    continue;
                if (target.EntityId == selfId)
                    selfTargetIdx = validCount;
                validIds[validCount] = target.EntityId;
                validPos[validCount] = target.PosXZ;
                validPartyPos[validCount] = target.PartyPosition;
                validCount++;
            }

            if (validCount > 0)
            {
                var hazStart = MathF.Max(world.NowSec, _chargeEnd - 0.35f);
                if (selfTargetIdx >= 0)
                {
                    for (var v = 0; v < validCount; v++)
                    {
                        if (v == selfTargetIdx)
                            continue;
                        var facing = MechanicsMath.FacingBetween(_chargeOrigin, validPos[v]);
                        sink.SubmitHazard(HazardSpec.Rect(
                            _chargeOrigin, facing, 40f, 5f, hazStart, _chargeEnd,
                            certainty: HazardCertainty.DeterministicStatic,
                            ownerEntityId: validIds[v], id: M4sAid.ForkedFissures ^ unchecked((uint)validIds[v]), dangerWeight: 2.5f, actionId: M4sAid.ForkedFissures));
                    }
                }
                else
                {
                    var slots = default(SlotCandidateBuffer8);
                    var slotAllowed = PartyBitMask.All8;
                    var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                        ? world.Player.PartyPosition.ToMask()
                        : PartyPositionMask.None;
                    var myTargetIdx = -1;
                    var hasGrouping = false;

                    for (var v = 0; v < validCount; v++)
                    {
                        if (world.TryFindPartySlot(validIds[v], out var tSlot) && (uint)tSlot < 8u && tSlot != selfSlot)
                            slotAllowed = slotAllowed.Without(tSlot);

                        var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                            PartyGroupingMode.PartnerPairs, validPartyPos[..validCount], v, out var pairMask);
                        if (resolved)
                        {
                            hasGrouping = true;
                            if (selfPosBit != PartyPositionMask.None && (pairMask & selfPosBit) != PartyPositionMask.None)
                                myTargetIdx = v;
                        }

                        var dir = MechanicsMath.NormalizeOrDefault(validPos[v] - _chargeOrigin, new Vector2(0f, 1f));
                        var dist = Vector2.Distance(_chargeOrigin, validPos[v]);
                        var blockDist = dist > 4f ? MathF.Max(2f, dist - 2.5f) : MathF.Max(1.5f, dist * 0.5f);
                        var blockPos = _chargeOrigin + dir * blockDist;

                        slots[v] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)v,
                            AnchorXZ = blockPos,
                            CoreRadiusYalms = 2.0f,
                            AllowedPositions = resolved ? pairMask : PartyPositionMask.All,
                            IsVitalSlot = true,
                            MinSoakers = 1,
                            MaxSoakers = 1
                        };
                    }

                    if (hasGrouping && myTargetIdx >= 0)
                    {
                        for (var v = 0; v < validCount; v++)
                        {
                            if (v == myTargetIdx)
                                continue;
                            var facing = MechanicsMath.FacingBetween(_chargeOrigin, validPos[v]);
                            sink.SubmitHazard(HazardSpec.Rect(
                                _chargeOrigin, facing, 40f, 5f, hazStart, _chargeEnd,
                                certainty: HazardCertainty.DeterministicStatic,
                                ownerEntityId: validIds[v], id: M4sAid.ForkedFissures ^ unchecked((uint)validIds[v]), dangerWeight: 2.5f, actionId: M4sAid.ForkedFissures));
                        }
                    }

                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = M4sAid.ForkedFissures,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.RoleBalancedPairStack,
                        SlotCount = (byte)validCount,
                        Slots = slots,
                        ResolveAtSec = _chargeEnd,
                        AllowedPartyMask = slotAllowed
                    });
                }
            }
        }
    }
}

/// <summary>
/// Mustard Bomb: tether passing to tanks followed by nisi passing to un-hit players (radius 6 spreads).
/// </summary>
internal sealed class MustardBombComponent : EncounterComponent
{
    private const int MechNone = 0;
    private const int MechTethers = 1;
    private const int MechNisi = 2;

    private int _mech;
    private float _startSec;
    private float _endSec;
    private readonly ulong[] _forbiddenIds = new ulong[8];
    private int _forbiddenCount;
    private readonly ulong[] _debuffIds = new ulong[8];
    private int _debuffCount;
    private readonly ulong[] _tetherSources = new ulong[8];
    private readonly ulong[] _tetherPlayers = new ulong[8];
    private int _tetherPairCount;

    public MustardBombComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _mech = MechNone;
        _forbiddenCount = 0;
        _debuffCount = 0;
        _tetherPairCount = 0;
        Array.Clear(_forbiddenIds, 0, _forbiddenIds.Length);
        Array.Clear(_debuffIds, 0, _debuffIds.Length);
        Array.Clear(_tetherSources, 0, _tetherSources.Length);
        Array.Clear(_tetherPlayers, 0, _tetherPlayers.Length);
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.MustardBomb);
        sink.RegisterOwnedActionId(M4sAid.MustardBombFirst);
        sink.RegisterOwnedActionId(M4sAid.KindlingCauldron);
        sink.RegisterOwnedActionId(M4sAid.MustardBombSecond);
        sink.RegisterOwnedTetherId(M4sTetherId.MustardBomb);
    }

    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId != M4sTetherId.MustardBomb)
            return;
        if (_mech == MechNone)
        {
            _mech = MechTethers;
            _startSec = nowSec;
            _endSec = nowSec + 8.8f;
        }
        var tetheredId = source.IsPlayer ? source.EntityId : tether.TargetEntityId;
        if (tetheredId == 0UL)
            tetheredId = source.EntityId;
        AddId(_debuffIds, ref _debuffCount, tetheredId);
        var updated = false;
        for (var i = 0; i < _tetherPairCount; i++)
        {
            if (_tetherSources[i] == source.EntityId && _tetherPlayers[i] == tetheredId)
            {
                updated = true;
                break;
            }
        }
        if (!updated && _tetherPairCount < _tetherSources.Length)
        {
            _tetherSources[_tetherPairCount] = source.EntityId;
            _tetherPlayers[_tetherPairCount] = tetheredId;
            _tetherPairCount++;
        }
    }

    public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId == 0u || tether.TetherId == M4sTetherId.MustardBomb)
        {
            RemoveId(_debuffIds, ref _debuffCount, source.EntityId);
            if (tether.TargetEntityId != 0UL)
                RemoveId(_debuffIds, ref _debuffCount, tether.TargetEntityId);
            for (var i = _tetherPairCount - 1; i >= 0; i--)
            {
                var matchSource = _tetherSources[i] == source.EntityId
                    && (tether.TargetEntityId == 0UL || _tetherPlayers[i] == tether.TargetEntityId);
                var matchPlayer = _tetherPlayers[i] == source.EntityId
                    || (tether.TargetEntityId != 0UL && _tetherPlayers[i] == tether.TargetEntityId);
                if (matchSource || matchPlayer)
                {
                    RemoveId(_debuffIds, ref _debuffCount, _tetherPlayers[i]);
                    _tetherPairCount--;
                    _tetherSources[i] = _tetherSources[_tetherPairCount];
                    _tetherPlayers[i] = _tetherPlayers[_tetherPairCount];
                    _tetherSources[_tetherPairCount] = 0UL;
                    _tetherPlayers[_tetherPairCount] = 0UL;
                }
            }
        }
    }

    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (status.StatusId == M4sSid.MustardBomb)
        {
            AddId(_debuffIds, ref _debuffCount, actor.EntityId);
            _endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
        }
        else if (status.StatusId == M4sSid.MustardBombproof)
        {
            AddId(_forbiddenIds, ref _forbiddenCount, actor.EntityId);
        }
    }

    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (status.StatusId == M4sSid.MustardBomb)
            RemoveId(_debuffIds, ref _debuffCount, actor.EntityId);
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.MustardBombFirst:
            case M4sAid.KindlingCauldron:
                _mech = MechNisi;
                _endSec = nowSec + 9.7f;
                if (cast.TargetEntityId != 0UL)
                    AddId(_forbiddenIds, ref _forbiddenCount, cast.TargetEntityId);
                break;
            case M4sAid.MustardBombSecond:
                if (cast.TargetEntityId != 0UL)
                {
                    RemoveId(_debuffIds, ref _debuffCount, cast.TargetEntityId);
                    if (_debuffCount == 0)
                        Reset();
                }
                else
                {
                    Reset();
                }
                break;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_mech != MechNone && world.NowSec > _endSec + 2.0f)
            Reset();
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_mech == MechNone)
            return;

        var selfId = world.Player.EntityId;
        var selfSlot = world.PlayerSlot;
        var party = world.Party;
        var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);

        if (_mech == MechTethers)
        {
            var selfHasTether = ContainsId(_debuffIds, _debuffCount, selfId);
            if (world.Player.Role == JobRole.Tank && !selfHasTether)
            {
                var bossPos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : M4sEncounterScript.P2CenterXZ;
                var slots = default(SlotCandidateBuffer8);
                byte interceptCount = 0;
                for (var i = 0; i < _debuffCount && interceptCount < 2; i++)
                {
                    var holderId = _debuffIds[i];
                    if (!world.TryFindActor(holderId, out var holder) || holder.IsDead || holder.Role == JobRole.Tank)
                        continue;
                    slots[interceptCount] = new SlotCandidateSpec
                    {
                        SlotIndex = interceptCount,
                        AnchorXZ = Vector2.Lerp(bossPos, holder.PosXZ, 0.5f),
                        CoreRadiusYalms = 1.8f,
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                    interceptCount++;
                }

                if (interceptCount > 0)
                {
                    var untetheredTanks = PartyBitMask.Empty;
                    for (var i = 0; i < party.Length; i++)
                    {
                        ref readonly var m = ref party[i];
                        if (m.IsDead || m.Role != JobRole.Tank || ContainsId(_debuffIds, _debuffCount, m.EntityId))
                            continue;
                        var mSlot = m.PartySlot >= 0 ? m.PartySlot : i;
                        if ((uint)mSlot < 8u)
                            untetheredTanks = untetheredTanks.With(mSlot);
                    }
                    if (!untetheredTanks.IsEmpty)
                    {
                        sink.SubmitSlotAssignment(new SlotAssignmentSpec
                        {
                            RuleId = M4sAid.MustardBombFirst,
                            StageIndex = 0,
                            Mode = SlotAssignmentMode.PriorityQueue,
                            SlotCount = interceptCount,
                            Slots = slots,
                            ResolveAtSec = _endSec,
                            AllowedPartyMask = untetheredTanks
                        });
                    }
                }
            }

            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var m = ref party[i];
                if (m.IsDead || m.EntityId == selfId) continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    m.PosXZ, 6f, hazStart, _endSec,
                    HazardCertainty.AllyOwnedDynamic, m.EntityId, M4sAid.KindlingCauldron ^ unchecked((uint)m.EntityId), dangerWeight: 2f, actionId: M4sAid.KindlingCauldron));
            }
        }
        else if (_mech == MechNisi)
        {
            Span<ulong> tankCarrierIds = stackalloc ulong[4];
            Span<Vector2> tankCarrierPos = stackalloc Vector2[4];
            Span<PartyPosition> tankCarrierPartyPos = stackalloc PartyPosition[4];
            var tankCarrierCount = 0;

            for (var i = 0; i < _debuffCount; i++)
            {
                var id = _debuffIds[i];
                if (!world.TryFindActor(id, out var m) || m.IsDead)
                    continue;
                if (m.Role == JobRole.Tank)
                {
                    if (tankCarrierCount < 4)
                    {
                        tankCarrierIds[tankCarrierCount] = id;
                        tankCarrierPos[tankCarrierCount] = m.PosXZ;
                        tankCarrierPartyPos[tankCarrierCount] = m.PartyPosition;
                        tankCarrierCount++;
                    }
                }
                else if (id != selfId)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        m.PosXZ, 6f, hazStart, _endSec,
                        HazardCertainty.AllyOwnedDynamic, id, M4sAid.MustardBombSecond ^ unchecked((uint)id), dangerWeight: 2.5f, actionId: M4sAid.MustardBombSecond));
                }
            }

            if (tankCarrierCount == 0)
                return;

            var selfIsForbidden = ContainsId(_forbiddenIds, _forbiddenCount, selfId) || world.Player.Role == JobRole.Tank;
            var selfHasDebuff = ContainsId(_debuffIds, _debuffCount, selfId);

            if (!selfIsForbidden && !selfHasDebuff)
            {
                var eligibleReceivers = PartyBitMask.Empty;
                for (var i = 0; i < party.Length; i++)
                {
                    ref readonly var m = ref party[i];
                    if (m.IsDead || m.Role == JobRole.Tank
                        || ContainsId(_forbiddenIds, _forbiddenCount, m.EntityId)
                        || ContainsId(_debuffIds, _debuffCount, m.EntityId))
                        continue;
                    var mSlot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if ((uint)mSlot < 8u)
                        eligibleReceivers = eligibleReceivers.With(mSlot);
                }

                var slots = default(SlotCandidateBuffer8);
                for (var t = 0; t < tankCarrierCount; t++)
                {
                    var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                        PartyGroupingMode.LightParty, tankCarrierPartyPos[..tankCarrierCount], t, out var lpMask);
                    slots[t] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)t,
                        AnchorXZ = tankCarrierPos[t],
                        CoreRadiusYalms = 1.5f,
                        AllowedPositions = resolved ? lpMask : PartyPositionMask.All,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = M4sAid.MustardBombSecond,
                    StageIndex = 1,
                    Mode = SlotAssignmentMode.RoleBalancedPairStack,
                    SlotCount = (byte)tankCarrierCount,
                    Slots = slots,
                    ResolveAtSec = _endSec,
                    AllowedPartyMask = eligibleReceivers.IsEmpty && (uint)selfSlot < 8u ? PartyBitMask.FromSlot(selfSlot) : eligibleReceivers
                });
            }
            else if (selfHasDebuff && world.Player.Role == JobRole.Tank)
            {
                for (var t = 0; t < tankCarrierCount; t++)
                {
                    if (tankCarrierIds[t] == selfId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        tankCarrierPos[t], 6f, hazStart, _endSec,
                        HazardCertainty.AllyOwnedDynamic, tankCarrierIds[t], M4sAid.MustardBombSecond ^ unchecked((uint)tankCarrierIds[t]), dangerWeight: 2.5f, actionId: M4sAid.MustardBombSecond));
                }

                Span<Vector2> receiverPos = stackalloc Vector2[4];
                Span<PartyPosition> receiverPartyPos = stackalloc PartyPosition[4];
                var receiverCount = 0;
                for (var i = 0; i < party.Length && receiverCount < 4; i++)
                {
                    ref readonly var m = ref party[i];
                    if (m.IsDead || m.Role == JobRole.Tank
                        || ContainsId(_forbiddenIds, _forbiddenCount, m.EntityId)
                        || ContainsId(_debuffIds, _debuffCount, m.EntityId))
                        continue;
                    receiverPos[receiverCount] = m.PosXZ;
                    receiverPartyPos[receiverCount] = m.PartyPosition;
                    receiverCount++;
                }

                if (receiverCount > 0)
                {
                    var debuffedTanks = PartyBitMask.Empty;
                    for (var t = 0; t < tankCarrierCount; t++)
                    {
                        if (world.TryFindPartySlot(tankCarrierIds[t], out var tSlot) && (uint)tSlot < 8u)
                            debuffedTanks = debuffedTanks.With(tSlot);
                    }

                    var slots = default(SlotCandidateBuffer8);
                    for (var r = 0; r < receiverCount; r++)
                    {
                        var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                            PartyGroupingMode.LightParty, receiverPartyPos[..receiverCount], r, out var lpMask);
                        slots[r] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)r,
                            AnchorXZ = receiverPos[r],
                            CoreRadiusYalms = 1.5f,
                            AllowedPositions = resolved ? lpMask : PartyPositionMask.All,
                            IsVitalSlot = true,
                            MinSoakers = 1,
                            MaxSoakers = 1
                        };
                    }

                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = M4sAid.MustardBombSecond,
                        StageIndex = 2,
                        Mode = SlotAssignmentMode.RoleBalancedPairStack,
                        SlotCount = (byte)receiverCount,
                        Slots = slots,
                        ResolveAtSec = _endSec,
                        AllowedPartyMask = debuffedTanks.IsEmpty && (uint)selfSlot < 8u ? PartyBitMask.FromSlot(selfSlot) : debuffedTanks
                    });
                }
            }
            else
            {
                for (var t = 0; t < tankCarrierCount; t++)
                {
                    if (tankCarrierIds[t] == selfId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(
                        tankCarrierPos[t], 6f, hazStart, _endSec,
                        HazardCertainty.AllyOwnedDynamic, tankCarrierIds[t], M4sAid.MustardBombSecond ^ unchecked((uint)tankCarrierIds[t]), dangerWeight: 2.5f, actionId: M4sAid.MustardBombSecond));
                }
            }
        }
    }

    private static bool ContainsId(ulong[] arr, int count, ulong id)
    {
        if (id == 0UL) return false;
        for (var i = 0; i < count; i++)
            if (arr[i] == id) return true;
        return false;
    }

    private static void AddId(ulong[] arr, ref int count, ulong id)
    {
        if (id == 0UL) return;
        for (var i = 0; i < count; i++)
            if (arr[i] == id) return;
        if (count < arr.Length) arr[count++] = id;
    }

    private static void RemoveId(ulong[] arr, ref int count, ulong id)
    {
        for (var i = 0; i < count; i++)
        {
            if (arr[i] == id)
            {
                for (var j = i + 1; j < count; j++)
                    arr[j - 1] = arr[j];
                count--;
                return;
            }
        }
    }
}

/// <summary>
/// Aetherial Conversion: alternating left/right Tail Thrust (r=18 circle) or Switch of Tides (KB 25).
/// </summary>
internal sealed class AetherialConversionComponent : EncounterComponent
{
    private const int MechNone = 0;
    private const int MechAoe = 1;
    private const int MechKb = 2;

    private int _mech;
    private float _firstOffsetX;
    private int _casts;
    private bool _resolving;
    private float _startSec;
    private float _endSec;

    public AetherialConversionComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _mech = MechNone;
        _firstOffsetX = 0f;
        _casts = 0;
        _resolving = false;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.AetherialConversionHitLR);
        sink.RegisterOwnedActionId(M4sAid.AetherialConversionKnockbackLR);
        sink.RegisterOwnedActionId(M4sAid.AetherialConversionHitRL);
        sink.RegisterOwnedActionId(M4sAid.AetherialConversionKnockbackRL);
        sink.RegisterOwnedActionId(M4sAid.TailThrust1HitL);
        sink.RegisterOwnedActionId(M4sAid.TailThrust1KnockbackL);
        sink.RegisterOwnedActionId(M4sAid.TailThrust1HitR);
        sink.RegisterOwnedActionId(M4sAid.TailThrust1KnockbackR);
        sink.RegisterOwnedActionId(M4sAid.TailThrust);
        sink.RegisterOwnedActionId(M4sAid.SwitchOfTides);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.AetherialConversionHitLR:
                Set(MechAoe, -10f); break;
            case M4sAid.AetherialConversionKnockbackLR:
                Set(MechKb, -10f); break;
            case M4sAid.AetherialConversionHitRL:
                Set(MechAoe, 10f); break;
            case M4sAid.AetherialConversionKnockbackRL:
                Set(MechKb, 10f); break;
            case M4sAid.TailThrust1HitL:
            case M4sAid.TailThrust1KnockbackL:
            case M4sAid.TailThrust1HitR:
            case M4sAid.TailThrust1KnockbackR:
                _resolving = true;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1.1f;
                break;
        }
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId is M4sAid.TailThrust or M4sAid.SwitchOfTides)
        {
            _casts++;
            if (_casts >= 2)
            {
                _mech = MechNone;
                _resolving = false;
            }
            else
            {
                _startSec = nowSec;
                _endSec = nowSec + 4.1f;
            }
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_resolving && world.NowSec > _endSec + 2.0f)
        {
            _mech = MechNone;
            _resolving = false;
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_mech == MechNone || !_resolving || _casts >= 2)
            return;

        var offsetX = _casts == 0 ? _firstOffsetX : -_firstOffsetX;
        var origin = new Vector2(M4sEncounterScript.P2CenterXZ.X + offsetX, M4sEncounterScript.P2CenterXZ.Y);
        if (_mech == MechAoe)
        {
            var start = MathF.Max(world.NowSec, _endSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Circle(origin, 18f, start, _endSec, id: M4sAid.TailThrust ^ 1u, dangerWeight: 3f, actionId: M4sAid.TailThrust));
            if (_casts == 0)
            {
                var nextOrigin = new Vector2(M4sEncounterScript.P2CenterXZ.X - _firstOffsetX, M4sEncounterScript.P2CenterXZ.Y);
                var nextEnd = _endSec + 4.1f;
                sink.SubmitFutureHazard(HazardSpec.Circle(nextOrigin, 18f, nextEnd - 0.35f, nextEnd, id: M4sAid.TailThrust ^ 2u, dangerWeight: 3f, actionId: M4sAid.TailThrust));
            }
        }
        else if (_mech == MechKb)
        {
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = origin,
                DistanceYalms = 25f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = false,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private void Set(int mech, float offsetX)
    {
        _mech = mech;
        _firstOffsetX = offsetX;
        _casts = 0;
        _resolving = false;
    }
}

/// <summary>
/// Twilight Sabbath: timed replica 180-degree sidewise spark cleaves.
/// </summary>
internal sealed class TwilightSabbathComponent : EncounterComponent
{
    private const float HalfPi = MathF.PI * 0.5f;

    private struct ConeEntry
    {
        public ulong CasterId;
        public Vector2 OriginXZ;
        public float FacingRad;
        public float StartSec;
        public float EndSec;
    }

    private readonly ConeEntry[] _cones = new ConeEntry[8];
    private int _count;

    public TwilightSabbathComponent(EncounterModule module) : base(module) { }

    public override void Reset() => _count = 0;

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.TwilightSabbath);
        sink.RegisterOwnedActionId(M4sAid.TwilightSabbathSidewiseSparkR);
        sink.RegisterOwnedActionId(M4sAid.TwilightSabbathSidewiseSparkL);
    }

    public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
    {
        if (actor.DataId != M4sOid.WickedReplica)
            return;

        int offset;
        float delay;
        switch (timelineId)
        {
            case 0x11D6: offset = -1; delay = 7.1f; break;
            case 0x11D7: offset = -1; delay = 15.2f; break;
            case 0x11D8: offset = 1; delay = 7.1f; break;
            case 0x11D9: offset = 1; delay = 15.2f; break;
            default: return;
        }

        if (_count >= _cones.Length)
            return;
        var endSec = nowSec + delay;
        var insertAt = _count;
        while (insertAt > 0 && _cones[insertAt - 1].EndSec > endSec)
        {
            _cones[insertAt] = _cones[insertAt - 1];
            insertAt--;
        }
        _cones[insertAt] = new ConeEntry
        {
            CasterId = actor.EntityId,
            OriginXZ = actor.PosXZ,
            FacingRad = actor.FacingRad + offset * HalfPi,
            StartSec = nowSec,
            EndSec = endSec
        };
        _count++;
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId is M4sAid.TwilightSabbathSidewiseSparkR or M4sAid.TwilightSabbathSidewiseSparkL)
            RemoveMatching(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
    }

    public override void Update(in EncounterWorldView world)
    {
        while (_count > 0 && world.NowSec > _cones[0].EndSec + 1.5f)
            RemoveAt(0);
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_count <= 0)
            return;

        var waveCutoff = _cones[0].EndSec + 1.0f;
        var activeEnd = 0;
        while (activeEnd < _count && _cones[activeEnd].EndSec <= waveCutoff)
        {
            ref readonly var c = ref _cones[activeEnd];
            var start = MathF.Max(world.NowSec, c.EndSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Cone(
                c.OriginXZ, c.FacingRad, 60f, HalfPi, start, c.EndSec,
                id: M4sAid.TwilightSabbathSidewiseSparkR ^ unchecked((uint)(activeEnd + 1)), dangerWeight: 3f, actionId: M4sAid.TwilightSabbathSidewiseSparkR));
            activeEnd++;
        }

        if (activeEnd < _count)
        {
            var nextCutoff = _cones[activeEnd].EndSec + 1.0f;
            for (var i = activeEnd; i < _count && _cones[i].EndSec <= nextCutoff; i++)
            {
                ref readonly var c = ref _cones[i];
                var start = MathF.Max(world.NowSec, c.EndSec - 0.35f);
                sink.SubmitFutureHazard(HazardSpec.Cone(
                    c.OriginXZ, c.FacingRad, 60f, HalfPi, start, c.EndSec,
                    id: M4sAid.TwilightSabbathSidewiseSparkL ^ unchecked((uint)(i + 1)), dangerWeight: 3f, actionId: M4sAid.TwilightSabbathSidewiseSparkL));
            }
        }
    }

    private void RemoveMatching(ulong casterId, Vector2 pos)
    {
        if (_count <= 0) return;
        for (var i = 0; i < _count; i++)
        {
            if (casterId != 0UL && _cones[i].CasterId == casterId)
            {
                RemoveAt(i);
                return;
            }
        }
        for (var i = 0; i < _count; i++)
        {
            if (Vector2.DistanceSquared(_cones[i].OriginXZ, pos) <= 4f)
            {
                RemoveAt(i);
                return;
            }
        }
        RemoveAt(0);
    }

    private void RemoveAt(int idx)
    {
        if ((uint)idx >= (uint)_count) return;
        for (var i = idx + 1; i < _count; i++)
            _cones[i - 1] = _cones[i];
        _count--;
    }
}

/// <summary>
/// Midnight Sabbath: timed cannon rects (40x5) / thundering donuts (5..15) plus Concentrated/Scattered Burst stacks and spreads.
/// </summary>
internal sealed class MidnightSabbathComponent : EncounterComponent
{
    private struct ReplicaAoe
    {
        public ulong CasterId;
        public bool IsDonut;
        public Vector2 OriginXZ;
        public float FacingRad;
        public float StartSec;
        public float EndSec;
    }

    private readonly ReplicaAoe[] _aoes = new ReplicaAoe[12];
    private int _count;

    private int _burstMode; // 0 none, 1 pairs (WickedFlare), 2 spread (WickedSpark)
    private bool _doneStacks;
    private bool _doneSpreads;
    private int _burstHitsInWave;
    private float _burstFirstHitSec;
    private float _burstStart;
    private float _burstEnd;

    public MidnightSabbathComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _count = 0;
        _burstMode = 0;
        _doneStacks = false;
        _doneSpreads = false;
        _burstHitsInWave = 0;
        _burstFirstHitSec = 0f;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.MidnightSabbath);
        sink.RegisterOwnedActionId(M4sAid.ConcentratedBurst);
        sink.RegisterOwnedActionId(M4sAid.ScatteredBurst);
        sink.RegisterOwnedActionId(M4sAid.WickedSpark);
        sink.RegisterOwnedActionId(M4sAid.WickedFlare);
        sink.RegisterOwnedActionId(M4sAid.MidnightSabbathThundering);
        sink.RegisterOwnedActionId(M4sAid.MidnightSabbathWickedCannon);
    }

    public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
    {
        if (actor.DataId != M4sOid.WickedReplica)
            return;

        bool isDonut;
        float delay;
        switch (timelineId)
        {
            case 0x11D1: isDonut = false; delay = 8.1f; break;
            case 0x11D2: isDonut = false; delay = 12.1f; break;
            case 0x11D3: isDonut = true; delay = 8.1f; break;
            case 0x11D4: isDonut = true; delay = 12.1f; break;
            default: return;
        }

        if (_count >= _aoes.Length) return;
        var endSec = nowSec + delay;
        var insertAt = _count;
        while (insertAt > 0 && _aoes[insertAt - 1].EndSec > endSec)
        {
            _aoes[insertAt] = _aoes[insertAt - 1];
            insertAt--;
        }
        _aoes[insertAt] = new ReplicaAoe
        {
            CasterId = actor.EntityId,
            IsDonut = isDonut,
            OriginXZ = actor.PosXZ,
            FacingRad = actor.FacingRad,
            StartSec = nowSec,
            EndSec = endSec
        };
        _count++;
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == M4sAid.ConcentratedBurst)
        {
            _burstMode = 1;
            _doneStacks = false;
            _doneSpreads = false;
            _burstHitsInWave = 0;
            _burstFirstHitSec = 0f;
            _burstStart = nowSec;
            _burstEnd = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 0.1f;
        }
        else if (cast.ActionId == M4sAid.ScatteredBurst)
        {
            _burstMode = 2;
            _doneStacks = false;
            _doneSpreads = false;
            _burstHitsInWave = 0;
            _burstFirstHitSec = 0f;
            _burstStart = nowSec;
            _burstEnd = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 0.1f;
        }
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.MidnightSabbathThundering:
            case M4sAid.MidnightSabbathWickedCannon:
                RemoveMatching(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
                break;
            case M4sAid.WickedSpark:
                if (_burstMode != 2)
                    break;
                if (_burstHitsInWave == 0)
                    _burstFirstHitSec = nowSec;
                _burstHitsInWave++;
                if (_burstHitsInWave >= 8)
                    FinishBurstWave(nowSec);
                break;
            case M4sAid.WickedFlare:
                if (_burstMode != 1)
                    break;
                if (_burstHitsInWave == 0)
                    _burstFirstHitSec = nowSec;
                _burstHitsInWave++;
                if (_burstHitsInWave >= 4)
                    FinishBurstWave(nowSec);
                break;
        }
    }

    private void FinishBurstWave(float nowSec)
    {
        if (_burstMode == 2)
        {
            _doneSpreads = true;
            _burstMode = _doneStacks ? 0 : 1;
        }
        else if (_burstMode == 1)
        {
            _doneStacks = true;
            _burstMode = _doneSpreads ? 0 : 2;
        }
        _burstHitsInWave = 0;
        _burstFirstHitSec = 0f;
        _burstStart = nowSec;
        _burstEnd = _burstMode != 0 ? nowSec + 3.1f : 0f;
    }

    public override void Update(in EncounterWorldView world)
    {
        while (_count > 0 && world.NowSec > _aoes[0].EndSec + 1.5f)
            RemoveAt(0);
        if (_burstMode != 0)
        {
            if (_burstHitsInWave > 0 && world.NowSec > _burstFirstHitSec + 0.5f)
                FinishBurstWave(world.NowSec);
            else if (world.NowSec > _burstEnd + 1.5f)
                _burstMode = 0;
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_count > 0)
        {
            var waveCutoff = _aoes[0].EndSec + 1.0f;
            var activeEnd = 0;
            while (activeEnd < _count && _aoes[activeEnd].EndSec <= waveCutoff)
            {
                ref readonly var a = ref _aoes[activeEnd];
                var start = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                var spec = a.IsDonut
                    ? HazardSpec.Donut(a.OriginXZ, 5f, 15f, start, a.EndSec, id: M4sAid.MidnightSabbathThundering ^ unchecked((uint)(activeEnd + 1)), dangerWeight: 3f, actionId: M4sAid.MidnightSabbathThundering)
                    : HazardSpec.Rect(a.OriginXZ, a.FacingRad, 40f, 5f, start, a.EndSec, id: M4sAid.MidnightSabbathWickedCannon ^ unchecked((uint)(activeEnd + 1)), dangerWeight: 3f, actionId: M4sAid.MidnightSabbathWickedCannon);
                sink.SubmitHazard(in spec);
                activeEnd++;
            }

            if (activeEnd < _count)
            {
                var nextCutoff = _aoes[activeEnd].EndSec + 1.0f;
                for (var i = activeEnd; i < _count && _aoes[i].EndSec <= nextCutoff; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var start = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                    var spec = a.IsDonut
                        ? HazardSpec.Donut(a.OriginXZ, 5f, 15f, start, a.EndSec, id: M4sAid.MidnightSabbathThundering ^ unchecked((uint)(i + 1)), dangerWeight: 2f, actionId: M4sAid.MidnightSabbathThundering)
                        : HazardSpec.Rect(a.OriginXZ, a.FacingRad, 40f, 5f, start, a.EndSec, id: M4sAid.MidnightSabbathWickedCannon ^ unchecked((uint)(i + 1)), dangerWeight: 2f, actionId: M4sAid.MidnightSabbathWickedCannon);
                    sink.SubmitFutureHazard(in spec);
                }
            }
        }

        if (_burstMode == 0)
            return;

        var party = world.Party;
        var hazStart = MathF.Max(world.NowSec, _burstEnd - 0.35f);
        var selfId = world.Player.EntityId;
        var selfSlot = world.PlayerSlot;

        if (_burstMode == 2)
        {
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var m = ref party[i];
                if (m.IsDead || m.EntityId == selfId) continue;
                sink.SubmitHazard(HazardSpec.Circle(
                    m.PosXZ, 5f, hazStart, _burstEnd,
                    HazardCertainty.AllyOwnedDynamic, m.EntityId, M4sAid.WickedSpark ^ unchecked((uint)m.EntityId),
                    dangerWeight: 2f, actionId: M4sAid.WickedSpark));
            }
            return;
        }

        Span<int> anchorIdx = stackalloc int[4];
        Span<PartyPosition> anchorPositions = stackalloc PartyPosition[4];
        var anchorCount = 0;
        var selfAnchorIdx = -1;

        for (var i = 0; i < party.Length && anchorCount < 4; i++)
        {
            ref readonly var m = ref party[i];
            if (m.IsDead || !M4sHelpers.IsSupport(m.Role))
                continue;
            if (m.EntityId == selfId)
                selfAnchorIdx = anchorCount;
            anchorIdx[anchorCount] = i;
            anchorPositions[anchorCount] = m.PartyPosition;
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
                    other.PosXZ, 5f, hazStart, _burstEnd,
                    HazardCertainty.AllyOwnedDynamic, other.EntityId, M4sAid.WickedFlare ^ unchecked((uint)other.EntityId),
                    dangerWeight: 2f, actionId: M4sAid.WickedFlare));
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
                CoreRadiusYalms = 4.0f,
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
                    other.PosXZ, 5f, hazStart, _burstEnd,
                    HazardCertainty.AllyOwnedDynamic, other.EntityId, M4sAid.WickedFlare ^ unchecked((uint)other.EntityId),
                    dangerWeight: 2f, actionId: M4sAid.WickedFlare));
            }
        }

        sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = M4sAid.WickedFlare,
            StageIndex = 0,
            Mode = SlotAssignmentMode.RoleBalancedPairStack,
            SlotCount = (byte)anchorCount,
            Slots = slots,
            ResolveAtSec = _burstEnd,
            AllowedPartyMask = slotAllowed
        });
    }

    private void RemoveMatching(ulong casterId, Vector2 pos)
    {
        if (_count <= 0) return;
        for (var i = 0; i < _count; i++)
        {
            if (casterId != 0UL && _aoes[i].CasterId == casterId)
            {
                RemoveAt(i);
                return;
            }
        }
        for (var i = 0; i < _count; i++)
        {
            if (Vector2.DistanceSquared(_aoes[i].OriginXZ, pos) <= 4f)
            {
                RemoveAt(i);
                return;
            }
        }
        RemoveAt(0);
    }

    private void RemoveAt(int idx)
    {
        if ((uint)idx >= (uint)_count) return;
        for (var i = idx + 1; i < _count; i++)
            _aoes[i - 1] = _aoes[i];
        _count--;
    }
}

/// <summary>
/// Flame Slash center split platform bounds and Chain Lightning tethered circles (r=7).
/// </summary>
internal sealed class FlameSlashAndChainLightningComponent : EncounterComponent
{
    private struct SwordTower
    {
        public Vector2 PosXZ;
        public float EndSec;
    }

    private struct ChainEntry
    {
        public ulong SwordId;
        public Vector2 PosXZ;
        public float EndSec;
        public bool HasPos;
    }

    private bool _slashActive;
    private bool _splitActive;
    private Vector2 _slashOrigin;
    private float _slashFacing;
    private float _slashStart;
    private float _slashEnd;

    private readonly ChainEntry[] _chains = new ChainEntry[32];
    private int _chainCount;

    private readonly SwordTower[] _swordTowers = new SwordTower[8];
    private int _swordTowerCount;

    public FlameSlashAndChainLightningComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _slashActive = false;
        _splitActive = false;
        _chainCount = 0;
        _swordTowerCount = 0;
        if (Module is M4sEncounterScript script)
            script.ClearArenaModifierSynced(M4sEncounterScript.ModIdFlameSlashSplit);
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.FlameSlash);
        sink.RegisterOwnedActionId(M4sAid.FlameSlashAoe);
        sink.RegisterOwnedActionId(M4sAid.RainingSwordsAoe);
        sink.RegisterOwnedActionId(M4sAid.RainingSwordsUnmitigatedExplosion);
        sink.RegisterOwnedActionId(M4sAid.ChainLightning);
        sink.RegisterOwnedActionId(M4sAid.ChainLightningAoeFirst);
        sink.RegisterOwnedActionId(M4sAid.ChainLightningAoeRest);
        sink.RegisterOwnedTetherId(M4sTetherId.ChainLightning1);
        sink.RegisterOwnedTetherId(M4sTetherId.ChainLightning2);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == M4sAid.FlameSlashAoe)
        {
            _slashActive = true;
            _slashOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _slashFacing = cast.RotationRad;
            _slashStart = nowSec;
            _slashEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
        }
        else if (cast.ActionId == M4sAid.RainingSwordsAoe && _swordTowerCount < _swordTowers.Length)
        {
            _swordTowers[_swordTowerCount++] = new SwordTower
            {
                PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f
            };
        }
    }

    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == M4sAid.FlameSlashAoe)
        {
            _slashActive = false;
            _splitActive = true;
            var center = M4sEncounterScript.P2CenterXZ;
            if (Module is M4sEncounterScript script)
            {
                var splitBounds = ArenaBoundsSpec.CustomDiff(center, 20f, 15f, center, 10f, 15f);
                script.SetArenaModifierSynced(M4sEncounterScript.ModIdFlameSlashSplit, M4sEncounterScript.ModPrioFlameSlashSplit, ArenaModifierOp.ReplaceOuter, in splitBounds);
            }
        }
        else if (cast.ActionId == M4sAid.RainingSwordsAoe)
        {
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = _swordTowerCount - 1; i >= 0; i--)
            {
                if (Vector2.DistanceSquared(_swordTowers[i].PosXZ, pos) < 4f)
                {
                    _swordTowers[i] = _swordTowers[--_swordTowerCount];
                    break;
                }
            }
        }
    }

    public override void OnMapEffect(in MapEffectEvent mapEffect)
    {
        if (mapEffect.Index == 17 && mapEffect.State == 0x00400001u)
        {
            _chainCount = 0;
            _swordTowerCount = 0;
            _splitActive = false;
            if (Module is M4sEncounterScript script)
                script.ClearArenaModifierSynced(M4sEncounterScript.ModIdFlameSlashSplit);
        }
    }

    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId is not (M4sTetherId.ChainLightning1 or M4sTetherId.ChainLightning2))
            return;

        // Normalize tether endpoints whether sword->boss or boss->sword.
        var swordIsTarget = source.DataId == M4sOid.BossP2 && tether.TargetEntityId != 0UL;
        var swordId = swordIsTarget ? tether.TargetEntityId : source.EntityId;
        var endSec = nowSec + 2.7f;

        for (var i = 0; i < _chainCount; i++)
        {
            if (swordId != 0UL && _chains[i].SwordId == swordId && MathF.Abs(_chains[i].EndSec - endSec) < 0.8f)
                return;
        }

        if (_chainCount >= _chains.Length)
            return;

        var entry = new ChainEntry
        {
            SwordId = swordId,
            PosXZ = swordIsTarget ? Vector2.Zero : source.PosXZ,
            EndSec = endSec,
            HasPos = !swordIsTarget
        };
        var insertAt = _chainCount;
        while (insertAt > 0 && _chains[insertAt - 1].EndSec > endSec)
        {
            _chains[insertAt] = _chains[insertAt - 1];
            insertAt--;
        }
        _chains[insertAt] = entry;
        _chainCount++;
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId is M4sAid.ChainLightningAoeFirst or M4sAid.ChainLightningAoeRest)
        {
            if (_chainCount <= 0)
                return;
            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var idx = -1;
            for (var i = 0; i < _chainCount; i++)
            {
                if (caster.EntityId != 0UL && _chains[i].SwordId == caster.EntityId)
                {
                    idx = i;
                    break;
                }
            }
            if (idx < 0)
            {
                var bestDistSq = 16f;
                for (var i = 0; i < _chainCount; i++)
                {
                    if (!_chains[i].HasPos)
                        continue;
                    var dSq = Vector2.DistanceSquared(_chains[i].PosXZ, pos);
                    if (dSq <= bestDistSq)
                    {
                        bestDistSq = dSq;
                        idx = i;
                    }
                }
            }
            if (idx < 0)
                idx = 0;
            for (var i = idx + 1; i < _chainCount; i++)
                _chains[i - 1] = _chains[i];
            _chainCount--;
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_slashActive && world.NowSec > _slashEnd + 1.0f)
            _slashActive = false;
        for (var i = _swordTowerCount - 1; i >= 0; i--)
        {
            if (world.NowSec > _swordTowers[i].EndSec + 1.0f)
                _swordTowers[i] = _swordTowers[--_swordTowerCount];
        }
        // Resolve deferred sword positions and prune expired Chain Lightning entries.
        for (var i = _chainCount - 1; i >= 0; i--)
        {
            if (world.NowSec > _chains[i].EndSec + 0.6f)
            {
                for (var j = i + 1; j < _chainCount; j++)
                    _chains[j - 1] = _chains[j];
                _chainCount--;
                continue;
            }
            if (!_chains[i].HasPos && _chains[i].SwordId != 0UL && world.TryFindActor(_chains[i].SwordId, out var sw))
            {
                _chains[i].PosXZ = sw.PosXZ;
                _chains[i].HasPos = true;
            }
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var slashEnd = _slashEnd;
        if (_slashActive && slashEnd > world.NowSec)
        {
            sink.SubmitHazard(HazardSpec.Rect(
                _slashOrigin, _slashFacing, 40f, 10f, MathF.Max(world.NowSec, slashEnd - 0.35f), slashEnd,
                id: M4sAid.FlameSlashAoe, dangerWeight: 4f, actionId: M4sAid.FlameSlashAoe));
        }

        // Island-isolated Raining Swords towers: never assign a player across the center chasm (X = 100).
        if (_swordTowerCount > 0)
        {
            var westMask = PartyBitMask.Empty;
            var eastMask = PartyBitMask.Empty;
            var party = world.Party;
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var p = ref party[i];
                if (p.IsDead)
                    continue;
                var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                if ((uint)slot >= 8u)
                    continue;
                if (p.PosXZ.X < M4sEncounterScript.P2CenterXZ.X)
                    westMask = westMask.With(slot);
                else
                    eastMask = eastMask.With(slot);
            }

            var selfIsWest = world.Player.PosXZ.X < M4sEncounterScript.P2CenterXZ.X;
            var slots = default(SlotCandidateBuffer8);
            var n = 0;
            var minEnd = float.MaxValue;
            for (var i = 0; i < _swordTowerCount && n < 8; i++)
            {
                var towerIsWest = _swordTowers[i].PosXZ.X < M4sEncounterScript.P2CenterXZ.X;
                if (_splitActive && towerIsWest != selfIsWest)
                    continue;
                if (_swordTowers[i].EndSec < minEnd)
                    minEnd = _swordTowers[i].EndSec;
                slots[n] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)n,
                    AnchorXZ = _swordTowers[i].PosXZ,
                    CoreRadiusYalms = 3f,
                    AllowedPositions = PartyPositionMask.All,
                    ForbiddenPartyMask = _splitActive ? (towerIsWest ? eastMask : westMask) : PartyBitMask.Empty,
                    IsVitalSlot = true,
                    MinSoakers = 1,
                    MaxSoakers = 1
                };
                n++;
            }

            if (n > 0)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = M4sAid.RainingSwordsAoe,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)n,
                    Slots = slots,
                    ResolveAtSec = minEnd,
                    AllowedPartyMask = _splitActive ? (selfIsWest ? westMask : eastMask) : PartyBitMask.All8,
                    IsSingleSoakerTowerSet = true
                });
            }
        }

        // Wave-grouped Chain Lightning emission: emit only the imminent wave as active hazards (never bleed Wave 2 into Wave 1).
        if (_chainCount <= 0)
            return;

        var activeCutoff = _chains[0].EndSec + 0.8f;
        var activeEnd = 0;
        while (activeEnd < _chainCount && _chains[activeEnd].EndSec <= activeCutoff)
        {
            ref readonly var entry = ref _chains[activeEnd];
            if (entry.HasPos && entry.EndSec >= world.NowSec - 0.1f)
            {
                var endSec = MathF.Max(world.NowSec + 0.05f, entry.EndSec);
                var aid = activeEnd == 0 ? M4sAid.ChainLightningAoeFirst : M4sAid.ChainLightningAoeRest;
                sink.SubmitHazard(HazardSpec.Circle(
                    entry.PosXZ, 7f, MathF.Max(world.NowSec, endSec - 0.35f), endSec,
                    id: aid ^ unchecked((uint)(activeEnd + 1)), dangerWeight: 3f, actionId: aid));
            }
            activeEnd++;
        }

        if (activeEnd < _chainCount)
        {
            var nextCutoff = _chains[activeEnd].EndSec + 0.8f;
            for (var i = activeEnd; i < _chainCount && _chains[i].EndSec <= nextCutoff; i++)
            {
                ref readonly var entry = ref _chains[i];
                if (!entry.HasPos)
                    continue;
                sink.SubmitFutureHazard(HazardSpec.Circle(
                    entry.PosXZ, 7f, MathF.Max(world.NowSec, entry.EndSec - 0.35f), entry.EndSec,
                    id: M4sAid.ChainLightningAoeRest ^ unchecked((uint)(i + 1)), dangerWeight: 2f, actionId: M4sAid.ChainLightningAoeRest));
            }
        }
    }
}

/// <summary>
/// Sunrise Sabbath: Positron/Negatron order, Soaring Soulpress 2x2 bird towers, and 4 opposite-polarity Electron Stream cannons.
/// </summary>
internal sealed class SunriseSabbathComponent : EncounterComponent
{
    private readonly ulong[] _playerIds = new ulong[8];
    private readonly bool[] _positron = new bool[8];
    private readonly int[] _order = new int[8];

    private readonly Vector2[] _birdOrigins = new Vector2[4];
    private readonly float[] _birdFacings = new float[4];
    private int _birdCount;

    private readonly Vector2[] _towerPos = new Vector2[4];
    private int _towerCount;
    private int _towerWave;
    private int _towerForbiddenOrder;
    private float _towerEndSec;

    private readonly ulong[] _cannonIds = new ulong[4];
    private readonly Vector2[] _cannonPos = new Vector2[4];
    private readonly float[] _cannonFacing = new float[4];
    private readonly bool[] _cannonPositron = new bool[4];
    private int _cannonCount;
    private int _cannonWave;
    private int _cannonHitsInWave;
    private float _cannonFirstHitSec;
    private float _cannonEndSec;

    public SunriseSabbathComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        Array.Clear(_playerIds, 0, _playerIds.Length);
        Array.Clear(_positron, 0, _positron.Length);
        Array.Clear(_order, 0, _order.Length);
        _birdCount = 0;
        _towerCount = 0;
        _towerWave = 0;
        _towerForbiddenOrder = 0;
        _cannonCount = 0;
        _cannonWave = 0;
        _cannonHitsInWave = 0;
        _cannonFirstHitSec = 0f;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.SunriseSabbathIonCluster);
        sink.RegisterOwnedActionId(M4sAid.SunriseSabbath);
        sink.RegisterOwnedActionId(M4sAid.SunriseSabbathPositronStream1);
        sink.RegisterOwnedActionId(M4sAid.SunriseSabbathNegatronStream1);
        sink.RegisterOwnedActionId(M4sAid.SoaringSoulpress1);
        sink.RegisterOwnedActionId(M4sAid.SunriseSabbathPositronStream2);
        sink.RegisterOwnedActionId(M4sAid.SunriseSabbathNegatronStream2);
        sink.RegisterOwnedActionId(M4sAid.SoaringSoulpress2);
        sink.RegisterOwnedActionId(M4sAid.SoaringSoulpressUnmitigatedExplosion);
    }

    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (status.StatusId is M4sSid.Positron or M4sSid.Negatron)
        {
            var idx = GetOrAllocPlayerIndex(actor.EntityId);
            if (idx >= 0)
            {
                _positron[idx] = status.StatusId == M4sSid.Positron;
                _order[idx] = status.RemainingSec < 30f ? 1 : 2;
            }
        }
        else if (actor.DataId == M4sOid.WickedReplica && status.StatusId == M4sSid.Marker && status.ExtraParam is 0x2F4 or 0x2F5)
        {
            // 0x2F4 = Negatron (blue), 0x2F5 = Positron (orange). Players must bait the OPPOSITE polarity cannon.
            for (var i = 0; i < _cannonCount; i++)
            {
                if (_cannonIds[i] == actor.EntityId)
                {
                    _cannonPos[i] = actor.PosXZ;
                    _cannonFacing[i] = actor.FacingRad;
                    _cannonPositron[i] = status.ExtraParam == 0x2F5;
                    _cannonEndSec = nowSec + 7.6f;
                    return;
                }
            }
            if (_cannonCount < _cannonIds.Length)
            {
                _cannonIds[_cannonCount] = actor.EntityId;
                _cannonPos[_cannonCount] = actor.PosXZ;
                _cannonFacing[_cannonCount] = actor.FacingRad;
                _cannonPositron[_cannonCount] = status.ExtraParam == 0x2F5;
                _cannonCount++;
                _cannonEndSec = nowSec + 7.6f;
            }
        }
    }

    public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
    {
        if (timelineId != 0x11D5 || actor.DataId != M4sOid.WickedReplica)
            return;

        // Track wave forbidden order: Wave 1 forbids order 1; Wave 2 forbids order 2 (never overwrite back to 1).
        var forbiddenOrder = (_cannonWave == 0 && _towerWave == 0) ? 1 : 2;
        if (forbiddenOrder == 1)
        {
            var dupBird = false;
            for (var i = 0; i < _birdCount; i++)
            {
                if (Vector2.DistanceSquared(_birdOrigins[i], actor.PosXZ) < 4f)
                {
                    dupBird = true;
                    break;
                }
            }
            if (!dupBird && _birdCount < 2)
            {
                _birdOrigins[_birdCount] = actor.PosXZ;
                _birdFacings[_birdCount] = actor.FacingRad;
                _birdCount++;
            }
        }
        AddTower(actor.PosXZ, actor.FacingRad, forbiddenOrder, nowSec);
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.SoaringSoulpress1:
            case M4sAid.SoaringSoulpress2:
                if (_towerCount > 0)
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var bestIdx = 0;
                    var bestDistSq = float.MaxValue;
                    for (var i = 0; i < _towerCount; i++)
                    {
                        var dSq = Vector2.DistanceSquared(_towerPos[i], pos);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestIdx = i;
                        }
                    }
                    _towerPos[bestIdx] = _towerPos[--_towerCount];
                }
                if (cast.ActionId == M4sAid.SoaringSoulpress1 && _towerCount == 0)
                    _towerWave = 1;
                break;
            case M4sAid.WickedSpecialCenterAoe:
            case M4sAid.WickedSpecialSidesAoe:
                _towerWave = 1;
                if (_birdCount > 0)
                {
                    if (_towerForbiddenOrder != 2)
                        _towerCount = 0;
                    for (var i = 0; i < _birdCount; i++)
                        AddTower(_birdOrigins[i], _birdFacings[i], 2, nowSec);
                }
                break;
            case M4sAid.SunriseSabbathPositronStream1:
            case M4sAid.SunriseSabbathNegatronStream1:
            case M4sAid.SunriseSabbathPositronStream2:
            case M4sAid.SunriseSabbathNegatronStream2:
                if (_cannonHitsInWave == 0)
                    _cannonFirstHitSec = nowSec;
                _cannonHitsInWave++;
                for (var i = _cannonCount - 1; i >= 0; i--)
                {
                    if (_cannonIds[i] == caster.EntityId)
                    {
                        var last = --_cannonCount;
                        _cannonIds[i] = _cannonIds[last];
                        _cannonPos[i] = _cannonPos[last];
                        _cannonFacing[i] = _cannonFacing[last];
                        _cannonPositron[i] = _cannonPositron[last];
                        break;
                    }
                }
                if (_cannonHitsInWave >= 4 || _cannonCount == 0)
                    FinishCannonWave();
                break;
        }
    }

    private void FinishCannonWave()
    {
        _cannonWave++;
        _cannonCount = 0;
        _cannonHitsInWave = 0;
        _cannonFirstHitSec = 0f;
        if (_cannonWave >= 2)
        {
            _birdCount = 0;
            if (Module is M4sEncounterScript csScript)
                csScript.ClearArenaModifierSynced(M4sEncounterScript.ModIdFlameSlashSplit);
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (_towerCount > 0 && world.NowSec > _towerEndSec + 2.0f)
            _towerCount = 0;
        if (_cannonHitsInWave > 0 && world.NowSec > _cannonFirstHitSec + 0.6f)
            FinishCannonWave();
        else if (_cannonCount > 0 && world.NowSec > _cannonEndSec + 2.0f)
            _cannonCount = 0;
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var selfId = world.Player.EntityId;
        var pIdx = GetPlayerIndex(selfId);
        var myOrder = pIdx >= 0 ? _order[pIdx] : 0;
        var myPositron = pIdx >= 0 && _positron[pIdx];
        var party = world.Party;

        var sunriseOpt = Module.ActiveStrategy.GetOption("sunrise.towers_cannons", "support_sw_dps_ne");
        var supportNwTowers = string.Equals(sunriseOpt, "support_nw_dps_se", StringComparison.OrdinalIgnoreCase);

        // 1. Bird towers (2x2 soakers): forbid active cannon-baiting order; assign Supports/DPS per strategy.
        if (_towerCount > 0)
        {
            var towerForbidden = PartyBitMask.Empty;
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var p = ref party[i];
                if (p.IsDead)
                    continue;
                var pi = GetPlayerIndex(p.EntityId);
                if (pi >= 0 && _order[pi] == _towerForbiddenOrder)
                {
                    var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                    if ((uint)slot < 8u)
                        towerForbidden = towerForbidden.With(slot);
                }
            }

            if (myOrder != _towerForbiddenOrder)
            {
                var slots = default(SlotCandidateBuffer8);
                var tower0IsSupport = _towerCount == 2 && (supportNwTowers
                    ? (_towerPos[0].X + _towerPos[0].Y) <= (_towerPos[1].X + _towerPos[1].Y)
                    : (_towerPos[0].Y - _towerPos[0].X) >= (_towerPos[1].Y - _towerPos[1].X));
                for (var i = 0; i < _towerCount; i++)
                {
                    var allowedPos = PartyPositionMask.All;
                    if (_towerCount == 2)
                    {
                        var isSupportTower = (i == 0) == tower0IsSupport;
                        allowedPos = isSupportTower ? PartyGroupHelper.SupportsMask : PartyGroupHelper.DpsMask;
                    }
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _towerPos[i],
                        CoreRadiusYalms = 3.6f,
                        AllowedPositions = allowedPos,
                        ForbiddenPartyMask = towerForbidden,
                        IsVitalSlot = true,
                        MinSoakers = 2,
                        MaxSoakers = 2
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = _towerForbiddenOrder == 2 ? M4sAid.SoaringSoulpress2 : M4sAid.SoaringSoulpress1,
                    StageIndex = (byte)_towerForbiddenOrder,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)_towerCount,
                    Slots = slots,
                    ResolveAtSec = _towerEndSec,
                    AllowedPartyMask = PartyBitMask.All8 & ~towerForbidden
                });
            }
        }

        if (_cannonCount <= 0)
            return;

        // 2. Electron Stream cannons: emit beam hazards + assign opposite-polarity cannons with Support N/W vs DPS S/E priority.
        var baitOrder = _cannonWave == 0 ? 1 : 2;
        var cannonHazStart = MathF.Max(world.NowSec, _cannonEndSec - 0.35f);
        var center = M4sEncounterScript.P2CenterXZ;

        var myCannonSlots = default(SlotCandidateBuffer8);
        Span<Vector2> myCannonOrigins = stackalloc Vector2[4];
        var myCannonCount = 0;

        for (var i = 0; i < _cannonCount; i++)
        {
            var bestDist = float.MaxValue;
            var bestIdx = -1;
            for (var j = 0; j < party.Length; j++)
            {
                if (party[j].IsDead) continue;
                var d = Vector2.DistanceSquared(party[j].PosXZ, _cannonPos[i]);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIdx = j;
                }
            }
            // Only suppress cannon beam hazard if local player is INTENDED to bait this opposite-polarity cannon.
            var selfIntendedForThisCannon = myOrder == baitOrder && pIdx >= 0 && _cannonPositron[i] != myPositron;
            if (bestIdx >= 0 && (party[bestIdx].EntityId != selfId || !selfIntendedForThisCannon))
            {
                var facing = MechanicsMath.FacingBetween(_cannonPos[i], party[bestIdx].PosXZ);
                var aid = _cannonWave == 0
                    ? (_cannonPositron[i] ? M4sAid.SunriseSabbathPositronStream1 : M4sAid.SunriseSabbathNegatronStream1)
                    : (_cannonPositron[i] ? M4sAid.SunriseSabbathPositronStream2 : M4sAid.SunriseSabbathNegatronStream2);
                sink.SubmitHazard(HazardSpec.Rect(
                    _cannonPos[i], facing, 40f, 6f, cannonHazStart, _cannonEndSec,
                    backLengthYalms: 0f,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: party[bestIdx].EntityId,
                    id: aid ^ unchecked((uint)_cannonIds[i]),
                    dangerWeight: 3f, actionId: aid));
            }

            // Players bait OPPOSITE polarity cannon (_cannonPositron[i] != myPositron).
            if (selfIntendedForThisCannon && myCannonCount < 4)
            {
                // Aim laser outward away from center / towers by standing slightly outside the cannon.
                var outDir = _cannonPos[i] - center;
                var len = outDir.Length();
                var standPos = len > 0.1f ? _cannonPos[i] + (outDir / len) * 2.5f : _cannonPos[i];
                standPos = new Vector2(
                    Math.Clamp(standPos.X, center.X - 18.5f, center.X + 18.5f),
                    Math.Clamp(standPos.Y, center.Y - 13.5f, center.Y + 13.5f));

                myCannonOrigins[myCannonCount] = _cannonPos[i];
                myCannonSlots[myCannonCount] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)myCannonCount,
                    AnchorXZ = standPos,
                    CoreRadiusYalms = 2.5f,
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = true,
                    MinSoakers = 1,
                    MaxSoakers = 1
                };
                myCannonCount++;
            }
        }

        if (myOrder == baitOrder && myCannonCount > 0)
        {
            // Assign Support -> N/W cannon and DPS -> S/E cannon when 2 matching cannons exist.
            if (myCannonCount == 2)
            {
                var p0 = myCannonOrigins[0];
                var p1 = myCannonOrigins[1];
                var sum0 = p0.X + p0.Y;
                var sum1 = p1.X + p1.Y;
                var c0IsNW = MathF.Abs(sum0 - sum1) >= 1f
                    ? sum0 < sum1
                    : (MathF.Abs(p0.X - p1.X) >= 1f ? p0.X < p1.X : p0.Y < p1.Y);
                myCannonSlots[0] = myCannonSlots[0] with { AllowedPositions = c0IsNW ? PartyGroupHelper.SupportsMask : PartyGroupHelper.DpsMask };
                myCannonSlots[1] = myCannonSlots[1] with { AllowedPositions = c0IsNW ? PartyGroupHelper.DpsMask : PartyGroupHelper.SupportsMask };
            }

            var sameGroupMask = PartyBitMask.Empty;
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var p = ref party[i];
                if (p.IsDead)
                    continue;
                var pi = GetPlayerIndex(p.EntityId);
                if (pi >= 0 && _order[pi] == baitOrder && _positron[pi] == myPositron)
                {
                    var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                    if ((uint)slot < 8u)
                        sameGroupMask = sameGroupMask.With(slot);
                }
            }
            if (world.PlayerSlot >= 0)
                sameGroupMask = sameGroupMask.With(world.PlayerSlot);

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = M4sAid.SunriseSabbath,
                StageIndex = (byte)baitOrder,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = (byte)myCannonCount,
                Slots = myCannonSlots,
                ResolveAtSec = _cannonEndSec,
                AllowedPartyMask = sameGroupMask,
                IsSingleSoakerTowerSet = true
            });
        }
    }

    private void AddTower(Vector2 origin, float facingRad, int forbiddenOrder, float nowSec)
    {
        var deg = facingRad * (180f / MathF.PI);
        var intercard = ((int)MathF.Round(deg / 45f) & 1) != 0;
        var dist = intercard ? 21.21320344f : 30f;
        var destPos = origin + MechanicsMath.DirectionFromFacing(facingRad) * dist;

        // Deduplicate tower destinations so WickedSpecial + 0x11D5 never exceed 2 towers per wave.
        for (var i = 0; i < _towerCount; i++)
        {
            if (Vector2.DistanceSquared(_towerPos[i], destPos) < 9f)
            {
                _towerForbiddenOrder = forbiddenOrder;
                _towerEndSec = nowSec + 10.2f;
                return;
            }
        }
        if (_towerCount >= 2)
            return;
        _towerPos[_towerCount++] = destPos;
        _towerForbiddenOrder = forbiddenOrder;
        _towerEndSec = nowSec + 10.2f;
    }

    private int GetPlayerIndex(ulong id)
    {
        for (var i = 0; i < 8; i++)
            if (_playerIds[i] == id) return i;
        return -1;
    }

    private int GetOrAllocPlayerIndex(ulong id)
    {
        var existing = GetPlayerIndex(id);
        if (existing >= 0) return existing;
        for (var i = 0; i < 8; i++)
        {
            if (_playerIds[i] == 0UL)
            {
                _playerIds[i] = id;
                return i;
            }
        }
        return -1;
    }
}

/// <summary>
/// Sword Quiver: 4-hit raidwide followed by 4 sword burst line rects (30x6, back 30) and 4x2 partner laceration cones.
/// </summary>
internal sealed class SwordQuiverComponent : EncounterComponent
{
    private const float DegToRad = MathF.PI / 180f;

    private bool _active;
    private float _zOffset;
    private float _startSec;
    private float _endSec;
    private int _lacerationHits;
    private float _lacerationFirstHitSec;

    public SwordQuiverComponent(EncounterModule module) : base(module) { }

    public override void Reset()
    {
        _active = false;
        _zOffset = 0f;
        _lacerationHits = 0;
        _lacerationFirstHitSec = 0f;
    }

    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        sink.RegisterOwnedActionId(M4sAid.SwordQuiverN);
        sink.RegisterOwnedActionId(M4sAid.SwordQuiverC);
        sink.RegisterOwnedActionId(M4sAid.SwordQuiverS);
        sink.RegisterOwnedActionId(M4sAid.SwordQuiverRaidwide1);
        sink.RegisterOwnedActionId(M4sAid.SwordQuiverRaidwide2);
        sink.RegisterOwnedActionId(M4sAid.SwordQuiverRaidwide3);
        sink.RegisterOwnedActionId(M4sAid.SwordQuiverRaidwide4);
        sink.RegisterOwnedActionId(M4sAid.SwordQuiverBurst);
        sink.RegisterOwnedActionId(M4sAid.SwordQuiverLaceration);
    }

    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        switch (cast.ActionId)
        {
            case M4sAid.SwordQuiverN:
                _zOffset = -10f; break;
            case M4sAid.SwordQuiverC:
                _zOffset = 0f; break;
            case M4sAid.SwordQuiverS:
                _zOffset = 10f; break;
            default:
                return;
        }
        _active = true;
        _lacerationHits = 0;
        _lacerationFirstHitSec = 0f;
        _startSec = nowSec;
        _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 8.9f;
    }

    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == M4sAid.SwordQuiverLaceration && _active)
        {
            if (_lacerationHits == 0)
                _lacerationFirstHitSec = nowSec;
            _lacerationHits++;
            if (_lacerationHits >= 4)
            {
                _active = false;
                _lacerationHits = 0;
                _lacerationFirstHitSec = 0f;
            }
        }
    }

    public override void Update(in EncounterWorldView world)
    {
        if (!_active)
            return;
        if (_lacerationHits > 0 ? world.NowSec > _lacerationFirstHitSec + 0.6f : world.NowSec > _endSec + 1.5f)
        {
            _active = false;
            _lacerationHits = 0;
            _lacerationFirstHitSec = 0f;
        }
    }

    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active)
            return;

        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.Raidwide,
            ActionOrStatusId = M4sAid.SwordQuiverRaidwide1,
            TriggerAtSec = _endSec - 3.5f,
            Severity = 4,
            HintCode = "sword_quiver",
            TargetPartyMask = PartyBitMask.All8
        });

        var c = M4sEncounterScript.P2CenterXZ;
        var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);
        sink.SubmitHazard(HazardSpec.Rect(c, -0.003f * DegToRad, 30f, 6f, hazStart, _endSec, backLengthYalms: 30f, id: M4sAid.SwordQuiverBurst ^ 1u, dangerWeight: 3f, actionId: M4sAid.SwordQuiverBurst));
        sink.SubmitHazard(HazardSpec.Rect(c, 117.998f * DegToRad, 30f, 6f, hazStart, _endSec, backLengthYalms: 30f, id: M4sAid.SwordQuiverBurst ^ 2u, dangerWeight: 3f, actionId: M4sAid.SwordQuiverBurst));
        sink.SubmitHazard(HazardSpec.Rect(c, -118.003f * DegToRad, 30f, 6f, hazStart, _endSec, backLengthYalms: 30f, id: M4sAid.SwordQuiverBurst ^ 3u, dangerWeight: 3f, actionId: M4sAid.SwordQuiverBurst));
        sink.SubmitHazard(HazardSpec.Rect(new Vector2(c.X, c.Y + _zOffset), 89.999f * DegToRad, 30f, 6f, hazStart, _endSec, backLengthYalms: 30f, id: M4sAid.SwordQuiverBurst ^ 4u, dangerWeight: 3f, actionId: M4sAid.SwordQuiverBurst));

        var playerIsSupport = M4sHelpers.IsSupport(world.Player.Role);
        var selfId = world.Player.EntityId;
        var selfSlot = world.PlayerSlot;
        var party = world.Party;
        Span<int> anchorIdx = stackalloc int[4];
        Span<PartyPosition> anchorPositions = stackalloc PartyPosition[4];
        var anchorCount = 0;

        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.IsDead) continue;
            if (M4sHelpers.IsSupport(m.Role) && anchorCount < 4)
            {
                anchorIdx[anchorCount] = i;
                anchorPositions[anchorCount] = m.PartyPosition;
                anchorCount++;
            }
            if (m.EntityId == selfId) continue;
            if (M4sHelpers.IsSupport(m.Role) == playerIsSupport)
            {
                var facing = MechanicsMath.FacingBetween(c, m.PosXZ);
                sink.SubmitHazard(HazardSpec.Cone(
                    c, facing, 40f, 30f * DegToRad, hazStart, _endSec,
                    HazardCertainty.AllyOwnedDynamic, m.EntityId, M4sAid.SwordQuiverLaceration ^ unchecked((uint)m.EntityId),
                    dangerWeight: 2f, actionId: M4sAid.SwordQuiverLaceration));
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
                    CoreRadiusYalms = 3.5f,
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
                    var facing = MechanicsMath.FacingBetween(c, other.PosXZ);
                    sink.SubmitHazard(HazardSpec.Cone(
                        c, facing, 40f, 30f * DegToRad, hazStart, _endSec,
                        HazardCertainty.AllyOwnedDynamic, other.EntityId, M4sAid.SwordQuiverLaceration ^ unchecked((uint)other.EntityId),
                        dangerWeight: 2f, actionId: M4sAid.SwordQuiverLaceration));
                }
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = M4sAid.SwordQuiverLaceration,
                StageIndex = 0,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = (byte)anchorCount,
                Slots = slots,
                ResolveAtSec = _endSec,
                AllowedPartyMask = slotAllowed
            });
        }
    }
}
