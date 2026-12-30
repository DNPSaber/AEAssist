using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Uwu;

/// <summary>
/// The Weapon's Refrain (Ultimate) (UWU) P1-P5 self-contained encounter script.
/// Preserves UwuAwakeningTracker and UwuGaolQueueComponent while completing
/// full-phase mechanics from BMR with zero hot-path allocations.
/// </summary>
public sealed class UwuEncounterScript : EcsEncounterModule
{
    public const string Key = "uwu";
    public const uint MapTerritoryId = 777u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadiusYalms = 20f;
    private const float DegToRad = MathF.PI / 180f;

    // -------------------------------------------------------------------------
    // Object IDs (BMR UWUEnums.cs)
    // -------------------------------------------------------------------------
    public const uint OidGaruda = 0x2212u;
    public const uint OidGarudaSister = 0x2213u;
    public const uint OidRazorPlume = 0x2214u;
    public const uint OidSatinPlume = 0x2215u;
    public const uint OidSpinyPlume = 0x2216u;
    public const uint OidSpinyShield = 0x1E8F68u;
    public const uint OidIfrit = 0x221Au;
    public const uint OidInfernalNail = 0x221Bu;
    public const uint OidTitan = 0x2217u;
    public const uint OidBombBoulder = 0x2218u;
    public const uint OidGraniteGaol = 0x2219u;
    public const uint OidLahabrea = 0x221Cu;
    public const uint OidMagitekBit = 0x221Du;
    public const uint OidUltimaWeapon = 0x221Eu;
    public const uint OidAetheroplasm = 0x221Fu;
    public const uint OidUltimaplasm = 0x2220u;

    // -------------------------------------------------------------------------
    // Legacy preserved constants
    // -------------------------------------------------------------------------
    public const uint SidGarudaWoken = 1525u;
    public const uint SidIfritWoken = 1526u;
    public const uint SidTitanWoken = 1527u;
    public const uint AidGraniteGaol = 11068u;
    public const uint AidSuppression = 11104u;

    // -------------------------------------------------------------------------
    // P1 Garuda Action IDs
    // -------------------------------------------------------------------------
    public const uint AidGreatWhirlwind = 11073u;
    public const uint AidMistralSongBoss = 11074u;
    public const uint AidFeatherlance = 11075u;
    public const uint AidThermalTumult = 11076u;
    public const uint AidCyclone = 11077u;
    public const uint AidGigastorm = 11078u;
    public const uint AidSuperCyclone1 = 11079u;
    public const uint AidFriction = 11080u;
    public const uint AidMesohigh = 11081u;
    public const uint AidMistralSongAdds = 11083u;
    public const uint AidWickedWheelSister = 11084u;
    public const uint AidFeatherRain = 11085u;
    public const uint AidWickedWheel = 11086u;
    public const uint AidWickedTornado = 11087u;
    public const uint AidDownburst = 11088u;
    public const uint AidEyeOfTheStorm = 11090u;
    public const uint AidSlipstream = 11091u;
    public const uint AidMistralShriek = 11092u;
    public const uint AidAerialBlast = 11093u;
    public const uint AidSuperCyclone2 = 11189u;
    public const uint AidSuperCyclone3 = 11190u;

    // -------------------------------------------------------------------------
    // P2 Ifrit Action IDs
    // -------------------------------------------------------------------------
    public const uint AidIncinerate = 11094u;
    public const uint AidVulcanBurst = 11095u;
    public const uint AidInfernalSurge = 11096u;
    public const uint AidEruption = 11097u;
    public const uint AidEruptionAoe = 11098u;
    public const uint AidInfernoHowl = 11099u;
    public const uint AidSearingWind = 11100u;
    public const uint AidFlamingCrush = 11101u;
    public const uint AidHellfire = 11102u;
    public const uint AidCrimsonCyclone = 11103u;
    public const uint AidCrimsonCycloneCross = 11104u;
    public const uint AidRadiantPlumeAoe = 11105u;
    public const uint AidInfernalFetters = 11289u;

    // -------------------------------------------------------------------------
    // P3 Titan Action IDs
    // -------------------------------------------------------------------------
    public const uint AidRockBuster = 11106u;
    public const uint AidMountainBuster = 11107u;
    public const uint AidWeightOfTheLand = 11108u;
    public const uint AidWeightOfTheLandAoe = 11109u;
    public const uint AidGeocrush2 = 11110u;
    public const uint AidUpheaval = 11111u;
    public const uint AidBury = 11113u;
    public const uint AidBurst = 11114u;
    public const uint AidRockThrowBoss = 11115u;
    public const uint AidRockThrowHelper = 11116u;
    public const uint AidGraniteImpactLong = 11117u;
    public const uint AidFreefireGaol = 11118u;
    public const uint AidLandslideBoss = 11119u;
    public const uint AidLandslideHelper = 11120u;
    public const uint AidLandslideBossAwakened = 11121u;
    public const uint AidTumult = 11288u;
    public const uint AidLandslideHelperAwakened = 11298u;
    public const uint AidGraniteImpactShort = 11448u;
    public const uint AidEarthenFury = 11152u;
    public const uint AidGeocrush1 = 11517u;

    // -------------------------------------------------------------------------
    // P4 Intermission & P5 Ultima Action IDs
    // -------------------------------------------------------------------------
    public const uint AidSelfDetonate = 11122u;
    public const uint AidBlight = 11123u;
    public const uint AidDark = 11124u;
    public const uint AidUltimatePredation = 11126u;
    public const uint AidDiffractiveLaser = 11128u;
    public const uint AidViscousAetheroplasmApply = 11129u;
    public const uint AidViscousAetheroplasmResolve = 11130u;
    public const uint AidHomingLasers = 11131u;
    public const uint AidCeruleumVent = 11132u;
    public const uint AidRadiantPlumeUltima = 11133u;
    public const uint AidLandslideUltima = 11134u;
    public const uint AidLandslideUltimaHelper = 11135u;
    public const uint AidAetheroplasm = 11137u;
    public const uint AidLightPillar = 11138u;
    public const uint AidLightPillarAoe = 11139u;
    public const uint AidAetherochemicalLaserCenter = 11140u;
    public const uint AidAetherochemicalLaserRight = 11141u;
    public const uint AidAetherochemicalLaserLeft = 11142u;
    public const uint AidTankPurge = 11143u;
    public const uint AidAethericBoom = 11144u;
    public const uint AidAetheroplasmUltima = 11145u;
    public const uint AidFusionBurst = 11146u;
    public const uint AidUltima = 11147u;
    public const uint AidEnrageSequenceStart = 11148u;
    public const uint AidMistralSongCone = 11150u;
    public const uint AidViscousAetheroplasmTriple = 11151u;
    public const uint AidEnrageSelectVictim = 11154u;
    public const uint AidSabik = 11155u;
    public const uint AidVulcanBurstUltima = 11508u;
    public const uint AidFreefireIntermission = 11509u;
    public const uint AidUltimateAnnihilation = 11596u;
    public const uint AidUltimateSuppression = 11597u;

    // -------------------------------------------------------------------------
    // Status, Icon & Tether IDs
    // -------------------------------------------------------------------------
    public const uint SidFetters = 292u;
    public const uint SidInfernalFetters = 377u;
    public const uint SidThermalHigh = 380u;
    public const uint SidThermalLow = 1525u;
    public const uint SidWoken = 1529u;
    public const uint SidBeyondLimits = 1530u;
    public const uint SidViscousAetheroplasm = 1532u;
    public const uint SidSearingWind = 1578u;

    public const uint IconMistralSong = 16u;
    public const uint IconFlamingCrush = 117u;

    public const uint TetherMesohigh = 4u;

    internal const ushort ModIdGeocrush = 10;
    internal const short ModPrioGeocrush = 20;
    private const ushort TagUltimaReset = 100;
    private const ushort TagFreefireReset = 101;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public UwuEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));

        b.Oid(OidGaruda, 1, isBoss: true);
        b.Oid(OidIfrit, 2, isBoss: true);
        b.Oid(OidTitan, 3, isBoss: true);
        b.Oid(OidLahabrea, 4, isBoss: false);
        b.Oid(OidUltimaWeapon, 5, isBoss: true);

        b.Action(AidGeocrush2, 10);
        b.Action(AidUltima, TagUltimaReset);
        b.Action(AidFreefireIntermission, TagFreefireReset);
        b.Action(AidAerialBlast, 11);
        b.Action(AidHellfire, 12);
        b.Action(AidEarthenFury, 13);
        b.Action(AidTankPurge, 14);
        b.Action(AidSabik, 15);

        b.On(MechEventKind.CastFinished, TagUltimaReset).ClearArenaModifier(ModIdGeocrush);
        b.On(MechEventKind.EventCast, TagFreefireReset).ClearArenaModifier(ModIdGeocrush);

        b.Transformer(new UwuArenaRuleTransformer());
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

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new UwuAwakeningTracker(this));
        ActivatePersistentComponent(new UwuP1GarudaComponent(this));
        ActivatePersistentComponent(new UwuP2IfritComponent(this));
        ActivatePersistentComponent(new UwuP3TitanComponent(this));
        ActivatePersistentComponent(new UwuGaolQueueComponent(this));
        ActivatePersistentComponent(new UwuP4IntermissionComponent(this));
        ActivatePersistentComponent(new UwuP4P5UltimaComponent(this));
    }

    // =========================================================================
    // 1. Awakening Tracker (preserved contract + real Woken/BeyondLimits)
    // =========================================================================
    private sealed class UwuAwakeningTracker : EncounterComponent
    {
        private PartyBitMask _beyondLimitsMask;
        private PartyBitMask _thermalHighMask;
        private int _wokenCount;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UwuAwakeningTracker(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _beyondLimitsMask = PartyBitMask.Empty;
            _thermalHighMask = PartyBitMask.Empty;
            _wokenCount = 0;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidWoken)
            {
                _wokenCount++;
                RunState.SetInt64("uwu_woken_events", _wokenCount);
                return;
            }
            if (status.StatusId == SidBeyondLimits && actor.PartySlot >= 0 && actor.PartySlot < 8)
            {
                _beyondLimitsMask = _beyondLimitsMask.With(actor.PartySlot);
                return;
            }
            if (status.StatusId == SidThermalHigh && actor.PartySlot >= 0 && actor.PartySlot < 8)
            {
                _thermalHighMask = _thermalHighMask.With(actor.PartySlot);
                return;
            }

            byte bit = status.StatusId switch
            {
                SidGarudaWoken => 1,
                SidIfritWoken => 2,
                SidTitanWoken => 3,
                _ => 0
            };
            if (bit == 0)
                return;

            var mask = RunState.GetInt64("uwu_awoken_mask");
            var flag = 1L << (bit - 1);
            if ((mask & flag) != 0L)
                return;

            RunState.SetInt64("uwu_awoken_mask", mask | flag);
            RunState.PushSequenceByte(0, bit);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            if (status.StatusId == SidBeyondLimits)
                _beyondLimitsMask = _beyondLimitsMask.Without(actor.PartySlot);
            else if (status.StatusId == SidThermalHigh)
                _thermalHighMask = _thermalHighMask.Without(actor.PartySlot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidSuppression or AidUltimateSuppression)
                RunState.SetFloat("uwu_suppression_start_sec", nowSec);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var supStart = RunState.GetFloat("uwu_suppression_start_sec");
            if (supStart > 0f && world.NowSec < supStart + 18f)
            {
                sink.SubmitSprintWindow(new SprintWindowSpec
                {
                    WindowId = AidSuppression,
                    Priority = SprintPriority.MandatoryHard,
                    StartSec = supStart,
                    EndSec = supStart + 10f,
                    MinDistanceYalms = 20f,
                    ReasonCode = "uwu_suppression_sprint"
                });
            }

            if (_beyondLimitsMask.Bits != 0UL)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = SidBeyondLimits,
                    TargetPartyMask = _beyondLimitsMask,
                    TriggerAtSec = world.NowSec + 2.0f,
                    Severity = 4,
                    HintCode = "uwu_beyond_limits"
                });
            }
        }
    }

    // =========================================================================
    // 2. P1 Garuda
    // =========================================================================
    private sealed class UwuP1GarudaComponent : EncounterComponent
    {
        private struct ActiveCircle
        {
            public bool Active;
            public Vector2 PosXZ;
            public float Radius;
            public float InnerRadius;
            public float EndSec;
            public uint ActionId;
        }

        private readonly ActiveCircle[] _circles = new ActiveCircle[12];
        private bool _slipstreamActive;
        private Vector2 _slipstreamOriginXZ;
        private float _slipstreamFacingRad;
        private float _slipstreamEndSec;
        private bool _downburstActive;
        private Vector2 _downburstOriginXZ;
        private float _downburstFacingRad;
        private float _downburstEndSec;
        private bool _aerialBlastActive;
        private float _aerialBlastEndSec;
        private bool _mistralShriekActive;
        private float _mistralShriekEndSec;
        private bool _mistralIconActive;
        private ulong _mistralIconTargetId;
        private float _mistralIconEndSec;
        private bool _mistralAddsActive;
        private float _mistralAddsEndSec;
        private bool _frictionActive;
        private float _frictionEndSec;
        private bool _superCycloneActive;
        private float _superCycloneEndSec;
        private bool _mesohighActive;
        private ulong _mesohighSourceId;
        private ulong _mesohighTargetId;
        private float _mesohighEndSec;
        private PartyBitMask _thermalLowMask;
        private readonly byte[] _thermalLowStacks = new byte[8];
        private bool _garudaWoken;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UwuP1GarudaComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_circles, 0, _circles.Length);
            _slipstreamActive = false;
            _downburstActive = false;
            _aerialBlastActive = false;
            _mistralShriekActive = false;
            _mistralIconActive = false;
            _mistralAddsActive = false;
            _frictionActive = false;
            _superCycloneActive = false;
            _mesohighActive = false;
            _mesohighSourceId = 0UL;
            _mesohighTargetId = 0UL;
            _thermalLowMask = PartyBitMask.Empty;
            Array.Clear(_thermalLowStacks, 0, _thermalLowStacks.Length);
            _garudaWoken = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSlipstream);
            sink.RegisterOwnedActionId(AidDownburst);
            sink.RegisterOwnedActionId(AidAerialBlast);
            sink.RegisterOwnedActionId(AidMistralShriek);
            sink.RegisterOwnedActionId(AidFeatherRain);
            sink.RegisterOwnedActionId(AidMistralSongBoss);
            sink.RegisterOwnedActionId(AidMistralSongAdds);
            sink.RegisterOwnedActionId(AidGreatWhirlwind);
            sink.RegisterOwnedActionId(AidFriction);
            sink.RegisterOwnedActionId(AidSuperCyclone1);
            sink.RegisterOwnedActionId(AidSuperCyclone2);
            sink.RegisterOwnedActionId(AidSuperCyclone3);
            sink.RegisterOwnedActionId(AidEyeOfTheStorm);
            sink.RegisterOwnedActionId(AidWickedWheel);
            sink.RegisterOwnedActionId(AidWickedTornado);
            sink.RegisterOwnedActionId(AidWickedWheelSister);
            sink.RegisterOwnedActionId(AidMesohigh);
            sink.RegisterOwnedActionId(AidFeatherlance);
            sink.RegisterOwnedActionId(AidThermalTumult);
            sink.RegisterOwnedActionId(AidGigastorm);
            sink.RegisterOwnedHeadmarkerId(IconMistralSong);
            sink.RegisterOwnedTetherId(TetherMesohigh);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.DataId == OidGaruda && status.StatusId == SidWoken)
                _garudaWoken = true;
            else if (status.StatusId == SidThermalLow && (uint)actor.PartySlot < 8u)
            {
                _thermalLowMask = _thermalLowMask.With(actor.PartySlot);
                _thermalLowStacks[actor.PartySlot] = (byte)Math.Clamp((int)status.ExtraParam, 1, 3);
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 3f;
            switch (cast.ActionId)
            {
                case AidSlipstream:
                    _slipstreamActive = true;
                    _slipstreamOriginXZ = caster.PosXZ;
                    _slipstreamFacingRad = cast.RotationRad;
                    _slipstreamEndSec = nowSec + dur;
                    break;
                case AidAerialBlast:
                    _aerialBlastActive = true;
                    _aerialBlastEndSec = nowSec + dur;
                    break;
                case AidMistralShriek:
                    _mistralShriekActive = true;
                    _mistralShriekEndSec = nowSec + dur;
                    break;
                case AidFeatherRain:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 3f, 0f, nowSec + dur, AidFeatherRain);
                    break;
                case AidGreatWhirlwind:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 8f, 0f, nowSec + dur, AidGreatWhirlwind);
                    break;
                case AidEyeOfTheStorm:
                    AddCircle(caster.PosXZ, 25f, 12f, nowSec + dur, AidEyeOfTheStorm);
                    break;
                case AidWickedWheel:
                    AddCircle(caster.PosXZ, 8.7f, 0f, nowSec + dur, AidWickedWheel);
                    if (_garudaWoken)
                        AddCircle(caster.PosXZ, 20f, 7f, nowSec + dur + 2.1f, AidWickedTornado);
                    break;
                case AidWickedWheelSister:
                    AddCircle(caster.PosXZ, 8.36f, 0f, nowSec + dur, AidWickedWheelSister);
                    break;
                case AidFriction:
                    _frictionActive = true;
                    _frictionEndSec = nowSec + dur;
                    break;
                case AidGigastorm:
                    AddCircle(caster.PosXZ, 6.5f, 0f, nowSec + dur, AidGigastorm);
                    break;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconMistralSong)
            {
                _mistralIconActive = true;
                _mistralIconTargetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                _mistralIconEndSec = nowSec + 5.2f;
                _mistralAddsActive = true;
                _mistralAddsEndSec = nowSec + 6.9f;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidThermalLow && (uint)actor.PartySlot < 8u)
            {
                _thermalLowMask = _thermalLowMask.Without(actor.PartySlot);
                _thermalLowStacks[actor.PartySlot] = 0;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherMesohigh)
            {
                _mesohighActive = true;
                _mesohighSourceId = source.EntityId;
                _mesohighTargetId = tether.TargetEntityId;
                _mesohighEndSec = nowSec + 5.1f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidSlipstream:
                    _slipstreamActive = false;
                    break;
                case AidDownburst:
                    _downburstActive = true;
                    _downburstOriginXZ = caster.PosXZ;
                    _downburstFacingRad = cast.RotationRad;
                    _downburstEndSec = nowSec + 1.2f;
                    break;
                case AidAerialBlast:
                    _aerialBlastActive = false;
                    break;
                case AidMistralShriek:
                    _mistralShriekActive = false;
                    break;
                case AidMistralSongBoss:
                    _mistralIconActive = false;
                    break;
                case AidMistralSongAdds:
                    _mistralAddsActive = false;
                    break;
                case AidSuperCyclone1:
                case AidSuperCyclone2:
                case AidSuperCyclone3:
                    _superCycloneActive = true;
                    _superCycloneEndSec = nowSec + 2.0f;
                    break;
                case AidWickedTornado:
                    ClearCircleById(AidWickedTornado);
                    break;
                case AidMesohigh:
                    _mesohighActive = false;
                    _mesohighSourceId = 0UL;
                    _mesohighTargetId = 0UL;
                    break;
                case AidFriction:
                    _frictionActive = false;
                    break;
            }
        }

        private void AddCircle(Vector2 pos, float r, float innerR, float endSec, uint aid)
        {
            for (var i = 0; i < _circles.Length; i++)
            {
                if (!_circles[i].Active)
                {
                    _circles[i] = new ActiveCircle { Active = true, PosXZ = pos, Radius = r, InnerRadius = innerR, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        private void ClearCircleById(uint aid)
        {
            for (var i = 0; i < _circles.Length; i++)
            {
                if (_circles[i].Active && _circles[i].ActionId == aid)
                    _circles[i].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_slipstreamActive && now > _slipstreamEndSec) _slipstreamActive = false;
            if (_downburstActive && now > _downburstEndSec) _downburstActive = false;
            if (_aerialBlastActive && now > _aerialBlastEndSec) _aerialBlastActive = false;
            if (_mistralShriekActive && now > _mistralShriekEndSec) _mistralShriekActive = false;
            if (_mistralIconActive && now > _mistralIconEndSec) _mistralIconActive = false;
            if (_mistralAddsActive && now > _mistralAddsEndSec) _mistralAddsActive = false;
            if (_frictionActive && now > _frictionEndSec) _frictionActive = false;
            if (_superCycloneActive && now > _superCycloneEndSec) _superCycloneActive = false;
            if (_mesohighActive && now > _mesohighEndSec) _mesohighActive = false;
            for (var i = 0; i < _circles.Length; i++)
                if (_circles[i].Active && now > _circles[i].EndSec) _circles[i].Active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            if (_slipstreamActive)
            {
                sink.SubmitHazard(HazardSpec.Cone(_slipstreamOriginXZ, _slipstreamFacingRad, 11.7f, 45f * DegToRad,
                    now, _slipstreamEndSec, id: AidSlipstream, dangerWeight: 6f, actionId: AidSlipstream));
            }
            if (_downburstActive)
            {
                sink.SubmitHazard(HazardSpec.Cone(_downburstOriginXZ, _downburstFacingRad, 11.7f, 45f * DegToRad,
                    now, _downburstEndSec, id: AidDownburst, dangerWeight: 4f, actionId: AidDownburst));
            }
            for (var i = 0; i < _circles.Length; i++)
            {
                if (!_circles[i].Active)
                    continue;
                ref readonly var c = ref _circles[i];
                if (c.InnerRadius > 0f)
                {
                    sink.SubmitHazard(HazardSpec.Donut(c.PosXZ, c.InnerRadius, c.Radius,
                        now, c.EndSec, id: c.ActionId + (uint)i, dangerWeight: 6f, actionId: c.ActionId));
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Circle(c.PosXZ, c.Radius,
                        now, c.EndSec, id: c.ActionId + (uint)i, dangerWeight: 6f, actionId: c.ActionId));
                }
            }
            if (_aerialBlastActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidAerialBlast,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _aerialBlastEndSec,
                    Severity = 4,
                    HintCode = "uwu_aerial_blast"
                });
            }
            if (_mistralShriekActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidMistralShriek,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _mistralShriekEndSec,
                    Severity = 4,
                    HintCode = "uwu_mistral_shriek"
                });
            }
            if (_mistralIconActive && world.TryFindActor(_mistralIconTargetId, out var mt))
            {
                var origin = world.PrimaryBoss.PosXZ.LengthSquared() > 1f ? world.PrimaryBoss.PosXZ : ArenaCenterXZ;
                var dir = MechanicsMath.NormalizeOrDefault(mt.PosXZ - origin, MechanicsMath.TrueNorthXZ);
                var facing = MechanicsMath.FacingFromDirection(dir);
                if (world.Player.Role == JobRole.Tank)
                {
                    var dist = Vector2.Distance(origin, mt.PosXZ);
                    var interceptPos = origin + (dir * Math.Clamp(dist * 0.5f, 3.5f, MathF.Max(3.5f, dist - 2.0f)));
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = interceptPos,
                        RadiusYalms = 2.0f,
                        TargetPartyMask = (uint)world.PlayerSlot < 8u ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 5.5f,
                        StartSec = now,
                        EndSec = _mistralIconEndSec,
                        IsMandatory = true
                    });
                }
                else if (mt.EntityId != world.Player.EntityId)
                {
                    sink.SubmitHazard(HazardSpec.Rect(origin, facing, 40f, 3.5f, now, _mistralIconEndSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: mt.EntityId,
                        id: AidMistralSongBoss, dangerWeight: 5f, actionId: AidMistralSongBoss));
                }
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidMistralSongBoss,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _mistralIconEndSec,
                    Severity = 4,
                    HintCode = "uwu_mistral_song_intercept"
                });
            }
            if (_mistralAddsActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidMistralSongAdds,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _mistralAddsEndSec,
                    Severity = 4,
                    HintCode = "uwu_mistral_song_adds"
                });
            }
            if (_frictionActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidFriction,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _frictionEndSec,
                    Severity = 3,
                    HintCode = "uwu_friction"
                });
            }
            if (_superCycloneActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidSuperCyclone1,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _superCycloneEndSec,
                    Severity = 4,
                    HintCode = "uwu_super_cyclone"
                });
            }
            if (_mesohighActive && world.TryFindActor(_mesohighTargetId, out var mht))
            {
                var selfSlot = world.PlayerSlot;
                var selfHasLow1 = (uint)selfSlot < 8u && _thermalLowMask.Has(selfSlot) && _thermalLowStacks[selfSlot] == 1;
                if (selfHasLow1 && mht.EntityId != world.Player.EntityId && world.TryFindActor(_mesohighSourceId, out var mhSrc))
                {
                    var mid = (mhSrc.PosXZ + mht.PosXZ) * 0.5f;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = mid,
                        RadiusYalms = 2.0f,
                        TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                        Weight = 4.5f,
                        StartSec = now,
                        EndSec = _mesohighEndSec,
                        IsMandatory = false
                    });
                }
                else if (mht.EntityId != world.Player.EntityId)
                {
                    sink.SubmitHazard(HazardSpec.Circle(mht.PosXZ, 3f, now, _mesohighEndSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: mht.EntityId,
                        id: AidMesohigh, dangerWeight: 5f, actionId: AidMesohigh));
                }
            }
        }
    }

    // =========================================================================
    // 3. P2 Ifrit
    // =========================================================================
    private sealed class UwuP2IfritComponent : EncounterComponent
    {
        private struct ActiveRect
        {
            public bool Active;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float BackLen;
            public float HalfWidth;
            public float EndSec;
            public uint ActionId;
        }

        private struct ActiveCircle
        {
            public bool Active;
            public Vector2 PosXZ;
            public float Radius;
            public float EndSec;
            public uint ActionId;
        }

        private readonly ActiveRect[] _dashes = new ActiveRect[6];
        private readonly ActiveCircle[] _circles = new ActiveCircle[12];
        private bool _ifritWoken;
        private bool _vulcanActive;
        private Vector2 _vulcanOriginXZ;
        private float _vulcanEndSec;
        private bool _incinerateActive;
        private Vector2 _incinerateOriginXZ;
        private float _incinerateFacingRad;
        private float _incinerateEndSec;
        private bool _hellfireActive;
        private float _hellfireEndSec;
        private bool _flamingCrushActive;
        private ulong _flamingCrushTargetId;
        private float _flamingCrushEndSec;
        private PartyBitMask _searingWindMask;
        private PartyBitMask _fettersMask;
        private bool _infernalSurgeActive;
        private float _infernalSurgeEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UwuP2IfritComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_dashes, 0, _dashes.Length);
            Array.Clear(_circles, 0, _circles.Length);
            _ifritWoken = false;
            _vulcanActive = false;
            _incinerateActive = false;
            _hellfireActive = false;
            _flamingCrushActive = false;
            _searingWindMask = PartyBitMask.Empty;
            _fettersMask = PartyBitMask.Empty;
            _infernalSurgeActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCrimsonCyclone);
            sink.RegisterOwnedActionId(AidCrimsonCycloneCross);
            sink.RegisterOwnedActionId(AidRadiantPlumeAoe);
            sink.RegisterOwnedActionId(AidHellfire);
            sink.RegisterOwnedActionId(AidVulcanBurst);
            sink.RegisterOwnedActionId(AidIncinerate);
            sink.RegisterOwnedActionId(AidInfernalFetters);
            sink.RegisterOwnedActionId(AidInfernoHowl);
            sink.RegisterOwnedActionId(AidSearingWind);
            sink.RegisterOwnedActionId(AidEruption);
            sink.RegisterOwnedActionId(AidEruptionAoe);
            sink.RegisterOwnedActionId(AidInfernalSurge);
            sink.RegisterOwnedActionId(AidFlamingCrush);
            sink.RegisterOwnedHeadmarkerId(IconFlamingCrush);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.DataId == OidIfrit && status.StatusId == SidWoken)
                _ifritWoken = true;
            else if (status.StatusId == SidSearingWind && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _searingWindMask = _searingWindMask.With(actor.PartySlot);
            else if (status.StatusId == SidInfernalFetters && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _fettersMask = _fettersMask.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;
            if (status.StatusId == SidSearingWind)
                _searingWindMask = _searingWindMask.Without(actor.PartySlot);
            else if (status.StatusId == SidInfernalFetters)
                _fettersMask = _fettersMask.Without(actor.PartySlot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 3f;
            switch (cast.ActionId)
            {
                case AidCrimsonCyclone:
                    AddDash(caster.PosXZ, cast.RotationRad, 49f, 5f, 9f, nowSec + dur, AidCrimsonCyclone);
                    break;
                case AidRadiantPlumeAoe:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 8f, nowSec + dur, AidRadiantPlumeAoe);
                    break;
                case AidEruptionAoe:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 8f, nowSec + dur, AidEruptionAoe);
                    break;
                case AidHellfire:
                    _hellfireActive = true;
                    _hellfireEndSec = nowSec + dur;
                    break;
                case AidInfernoHowl:
                    if (cast.TargetEntityId != 0UL)
                    {
                        // tracked via status gain
                    }
                    break;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconFlamingCrush)
            {
                _flamingCrushActive = true;
                _flamingCrushTargetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                _flamingCrushEndSec = nowSec + 5.0f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidCrimsonCyclone:
                    if (_ifritWoken)
                    {
                        var a45 = cast.RotationRad + (45f * DegToRad);
                        var am45 = cast.RotationRad - (45f * DegToRad);
                        var d1 = MechanicsMath.DirectionFromFacing(a45);
                        var d2 = MechanicsMath.DirectionFromFacing(am45);
                        AddDash(ArenaCenterXZ - (d1 * 19.5f), a45, 44.5f, 0.5f, 5f, nowSec + 2.2f, AidCrimsonCycloneCross);
                        AddDash(ArenaCenterXZ - (d2 * 19.5f), am45, 44.5f, 0.5f, 5f, nowSec + 2.2f, AidCrimsonCycloneCross);
                    }
                    break;
                case AidVulcanBurst:
                    _vulcanActive = true;
                    _vulcanOriginXZ = caster.PosXZ;
                    _vulcanEndSec = nowSec + 1.2f;
                    break;
                case AidIncinerate:
                    _incinerateActive = true;
                    _incinerateOriginXZ = caster.PosXZ;
                    _incinerateFacingRad = cast.RotationRad;
                    _incinerateEndSec = nowSec + 1.2f;
                    break;
                case AidFlamingCrush:
                    _flamingCrushActive = false;
                    break;
                case AidHellfire:
                    _hellfireActive = false;
                    break;
                case AidInfernalSurge:
                    _infernalSurgeActive = true;
                    _infernalSurgeEndSec = nowSec + 1.5f;
                    break;
            }
        }

        private void AddDash(Vector2 origin, float facing, float len, float backLen, float halfW, float endSec, uint aid)
        {
            for (var i = 0; i < _dashes.Length; i++)
            {
                if (!_dashes[i].Active)
                {
                    _dashes[i] = new ActiveRect { Active = true, OriginXZ = origin, FacingRad = facing, Length = len, BackLen = backLen, HalfWidth = halfW, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        private void AddCircle(Vector2 pos, float r, float endSec, uint aid)
        {
            for (var i = 0; i < _circles.Length; i++)
            {
                if (!_circles[i].Active)
                {
                    _circles[i] = new ActiveCircle { Active = true, PosXZ = pos, Radius = r, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = 0; i < _dashes.Length; i++)
                if (_dashes[i].Active && now > _dashes[i].EndSec) _dashes[i].Active = false;
            for (var i = 0; i < _circles.Length; i++)
                if (_circles[i].Active && now > _circles[i].EndSec) _circles[i].Active = false;
            if (_vulcanActive && now > _vulcanEndSec) _vulcanActive = false;
            if (_incinerateActive && now > _incinerateEndSec) _incinerateActive = false;
            if (_hellfireActive && now > _hellfireEndSec) _hellfireActive = false;
            if (_flamingCrushActive && now > _flamingCrushEndSec) _flamingCrushActive = false;
            if (_infernalSurgeActive && now > _infernalSurgeEndSec) _infernalSurgeActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            for (var i = 0; i < _dashes.Length; i++)
            {
                if (_dashes[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Rect(_dashes[i].OriginXZ, _dashes[i].FacingRad,
                        _dashes[i].Length, _dashes[i].HalfWidth, now, _dashes[i].EndSec,
                        backLengthYalms: _dashes[i].BackLen, id: _dashes[i].ActionId + (uint)i, dangerWeight: 7f, actionId: _dashes[i].ActionId));
                }
            }
            for (var i = 0; i < _circles.Length; i++)
            {
                if (_circles[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Circle(_circles[i].PosXZ, _circles[i].Radius,
                        now, _circles[i].EndSec, id: _circles[i].ActionId + (uint)i, dangerWeight: 6f, actionId: _circles[i].ActionId));
                }
            }
            if (_vulcanActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _vulcanOriginXZ,
                    DistanceYalms = 15f,
                    StartSec = now,
                    EndSec = _vulcanEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            if (_incinerateActive)
            {
                sink.SubmitHazard(HazardSpec.Cone(_incinerateOriginXZ, _incinerateFacingRad, 15f, 60f * DegToRad,
                    now, _incinerateEndSec, id: AidIncinerate, dangerWeight: 5f, actionId: AidIncinerate));
            }
            if (_hellfireActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidHellfire,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _hellfireEndSec,
                    Severity = 4,
                    HintCode = "uwu_hellfire"
                });
            }
            if (_infernalSurgeActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidInfernalSurge,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _infernalSurgeEndSec,
                    Severity = 3,
                    HintCode = "uwu_infernal_surge"
                });
            }
            if (_flamingCrushActive && world.TryFindActor(_flamingCrushTargetId, out var fc))
            {
                var forbiddenMask = _searingWindMask;
                if (world.TryFindPartySlot(fc.EntityId, out var fcSlot) && (uint)fcSlot < 8u)
                    forbiddenMask = forbiddenMask.Without(fcSlot);
                var stackMask = PartyBitMask.All8 & ~forbiddenMask;
                var selfSlot = world.PlayerSlot;

                if ((uint)selfSlot < 8u && forbiddenMask.Has(selfSlot))
                {
                    var hazStart = MathF.Max(now, _flamingCrushEndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(fc.PosXZ, 4f, hazStart, _flamingCrushEndSec,
                        certainty: HazardCertainty.DeterministicStatic, ownerEntityId: fc.EntityId,
                        id: AidFlamingCrush, dangerWeight: 4f, targetPartyMask: forbiddenMask, actionId: AidFlamingCrush));
                }
                else if (fc.EntityId == world.Player.EntityId)
                {
                    Span<ulong> excluded = stackalloc ulong[1];
                    excluded[0] = fc.EntityId;
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world, 4f, forbiddenMask, excluded, out var gatherCenter, out var gatherRadius))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gatherCenter,
                            RadiusYalms = gatherRadius,
                            TargetEntityId = 0UL,
                            TargetPartyMask = stackMask,
                            Weight = 5.5f,
                            StartSec = now,
                            EndSec = _flamingCrushEndSec,
                            IsMandatory = true
                        });
                    }
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = fc.PosXZ,
                        RadiusYalms = 3.2f,
                        TargetEntityId = fc.EntityId,
                        IsPartyStack = true,
                        TargetPartyMask = stackMask,
                        Weight = 5.5f,
                        StartSec = now,
                        EndSec = _flamingCrushEndSec,
                        IsMandatory = true
                    });
                }

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidFlamingCrush,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _flamingCrushEndSec,
                    Severity = 4,
                    HintCode = "uwu_flaming_crush"
                });
            }
            if (_searingWindMask.Bits != 0UL)
            {
                for (var i = 0; i < world.Party.Length && i < 8; i++)
                {
                    if (_searingWindMask.Has(i) && i != world.PlayerSlot)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(world.Party[i].PosXZ, 14f, now, now + 1.5f,
                            certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: world.Party[i].EntityId,
                            id: AidSearingWind + (uint)i, dangerWeight: 7f, actionId: AidSearingWind));
                    }
                }
            }
            if (_fettersMask.Bits != 0UL)
            {
                var selfSlot = world.PlayerSlot;
                if ((uint)selfSlot < 8u && _fettersMask.Has(selfSlot))
                {
                    for (var s = 0; s < 8; s++)
                    {
                        if (s == selfSlot || !_fettersMask.Has(s) || !world.TryGetPartyMember(s, out var partner) || !partner.IsAlive)
                            continue;
                        sink.SubmitCoupledBand(new CoupledBandSpec
                        {
                            RuleId = SidInfernalFetters,
                            Kind = CoupledBandKind.PairDistanceBand,
                            PartnerEntityId = partner.EntityId,
                            AnchorXZ = partner.PosXZ,
                            MinDistanceYalms = 0f,
                            MaxDistanceYalms = 10f,
                            StartSec = now,
                            EndSec = now + 2.5f,
                            Weight = 4.0f
                        });
                        break;
                    }
                }
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = SidInfernalFetters,
                    TargetPartyMask = _fettersMask,
                    TriggerAtSec = now + 2.0f,
                    Severity = 3,
                    HintCode = "uwu_infernal_fetters"
                });
            }
        }
    }

    // =========================================================================
    // 4. P3 Titan: Geocrush, EarthenFury, Busters, Weight, Upheaval, Bombs, Landslide, Tumult
    // =========================================================================
    private sealed class UwuP3TitanComponent : EncounterComponent
    {
        private struct ActiveCircle
        {
            public bool Active;
            public Vector2 PosXZ;
            public float Radius;
            public float EndSec;
            public uint ActionId;
        }

        private struct ActiveRect
        {
            public bool Active;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float BackLen;
            public float HalfWidth;
            public float EndSec;
            public uint ActionId;
        }

        private readonly ActiveCircle[] _circles = new ActiveCircle[16];
        private readonly ActiveRect[] _landslides = new ActiveRect[10];
        private int _geocrush2Count;
        private bool _earthenFuryActive;
        private float _earthenFuryEndSec;
        private bool _upheavalActive;
        private Vector2 _upheavalOriginXZ;
        private float _upheavalStartSec;
        private float _upheavalEndSec;
        private bool _busterActive;
        private Vector2 _busterOriginXZ;
        private float _busterFacingRad;
        private float _busterRange;
        private float _busterEndSec;
        private uint _busterAid;
        private bool _tumultActive;
        private float _tumultEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UwuP3TitanComponent(UwuEncounterScript module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_circles, 0, _circles.Length);
            Array.Clear(_landslides, 0, _landslides.Length);
            _geocrush2Count = 0;
            _earthenFuryActive = false;
            _upheavalActive = false;
            _busterActive = false;
            _tumultActive = false;
            ((UwuEncounterScript)Module).ClearArenaModifierSynced(ModIdGeocrush);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGeocrush1);
            sink.RegisterOwnedActionId(AidGeocrush2);
            sink.RegisterOwnedActionId(AidEarthenFury);
            sink.RegisterOwnedActionId(AidRockBuster);
            sink.RegisterOwnedActionId(AidMountainBuster);
            sink.RegisterOwnedActionId(AidWeightOfTheLand);
            sink.RegisterOwnedActionId(AidWeightOfTheLandAoe);
            sink.RegisterOwnedActionId(AidUpheaval);
            sink.RegisterOwnedActionId(AidBury);
            sink.RegisterOwnedActionId(AidBurst);
            sink.RegisterOwnedActionId(AidLandslideBoss);
            sink.RegisterOwnedActionId(AidLandslideHelper);
            sink.RegisterOwnedActionId(AidLandslideBossAwakened);
            sink.RegisterOwnedActionId(AidLandslideHelperAwakened);
            sink.RegisterOwnedActionId(AidTumult);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 3f;
            switch (cast.ActionId)
            {
                case AidGeocrush1:
                    AddCircle(caster.PosXZ, 18f, nowSec + dur, AidGeocrush1);
                    break;
                case AidGeocrush2:
                    AddCircle(caster.PosXZ, 24f, nowSec + dur, AidGeocrush2);
                    var shrinkBounds = ArenaBoundsSpec.Circle(ArenaCenterXZ, _geocrush2Count == 0 ? 16f : 12f);
                    ((UwuEncounterScript)Module).SetArenaModifierSynced(ModIdGeocrush, ModPrioGeocrush, ArenaModifierOp.ReplaceOuter, in shrinkBounds);
                    _geocrush2Count++;
                    break;
                case AidEarthenFury:
                    _earthenFuryActive = true;
                    _earthenFuryEndSec = nowSec + dur;
                    break;
                case AidWeightOfTheLandAoe:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 6f, nowSec + dur, AidWeightOfTheLandAoe);
                    break;
                case AidUpheaval:
                    _upheavalActive = true;
                    _upheavalOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _upheavalStartSec = nowSec;
                    _upheavalEndSec = nowSec + dur;
                    break;
                case AidBurst:
                    AddCircle(caster.PosXZ, 6.3f, nowSec + dur, AidBurst);
                    break;
                case AidLandslideBoss:
                case AidLandslideBossAwakened:
                    AddLandslide(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, 44.55f, 4.55f, nowSec + dur, cast.ActionId);
                    break;
                case AidLandslideHelper:
                case AidLandslideHelperAwakened:
                    AddLandslide(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, 40.5f, 0.5f, nowSec + dur, cast.ActionId);
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidRockBuster:
                    _busterActive = true;
                    _busterOriginXZ = caster.PosXZ;
                    _busterFacingRad = cast.RotationRad;
                    _busterRange = 10.55f;
                    _busterEndSec = nowSec + 1.2f;
                    _busterAid = AidRockBuster;
                    break;
                case AidMountainBuster:
                    _busterActive = true;
                    _busterOriginXZ = caster.PosXZ;
                    _busterFacingRad = cast.RotationRad;
                    _busterRange = 15.55f;
                    _busterEndSec = nowSec + 1.2f;
                    _busterAid = AidMountainBuster;
                    break;
                case AidBury:
                    AddCircle(caster.PosXZ, 4.3f, nowSec + 1.2f, AidBury);
                    break;
                case AidUpheaval:
                    _upheavalActive = false;
                    break;
                case AidEarthenFury:
                    _earthenFuryActive = false;
                    break;
                case AidTumult:
                    _tumultActive = true;
                    _tumultEndSec = nowSec + 2.5f;
                    break;
            }
        }

        private void AddCircle(Vector2 pos, float r, float endSec, uint aid)
        {
            for (var i = 0; i < _circles.Length; i++)
            {
                if (!_circles[i].Active)
                {
                    _circles[i] = new ActiveCircle { Active = true, PosXZ = pos, Radius = r, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        private void AddLandslide(Vector2 origin, float facing, float len, float backLen, float endSec, uint aid)
        {
            for (var i = 0; i < _landslides.Length; i++)
            {
                if (!_landslides[i].Active)
                {
                    _landslides[i] = new ActiveRect { Active = true, OriginXZ = origin, FacingRad = facing, Length = len, BackLen = backLen, HalfWidth = 3f, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = 0; i < _circles.Length; i++)
                if (_circles[i].Active && now > _circles[i].EndSec) _circles[i].Active = false;
            for (var i = 0; i < _landslides.Length; i++)
                if (_landslides[i].Active && now > _landslides[i].EndSec) _landslides[i].Active = false;
            if (_earthenFuryActive && now > _earthenFuryEndSec) _earthenFuryActive = false;
            if (_upheavalActive && now > _upheavalEndSec) _upheavalActive = false;
            if (_busterActive && now > _busterEndSec) _busterActive = false;
            if (_tumultActive && now > _tumultEndSec) _tumultActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < _circles.Length; i++)
            {
                if (_circles[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Circle(_circles[i].PosXZ, _circles[i].Radius,
                        now, _circles[i].EndSec, id: _circles[i].ActionId + (uint)i, dangerWeight: 6f, actionId: _circles[i].ActionId));
                }
            }
            for (var i = 0; i < _landslides.Length; i++)
            {
                if (_landslides[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Rect(_landslides[i].OriginXZ, _landslides[i].FacingRad,
                        _landslides[i].Length, _landslides[i].HalfWidth, now, _landslides[i].EndSec,
                        backLengthYalms: _landslides[i].BackLen, id: _landslides[i].ActionId + (uint)i, dangerWeight: 8f, actionId: _landslides[i].ActionId));
                }
            }
            if (_upheavalActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _upheavalOriginXZ,
                    DistanceYalms = 24f,
                    StartSec = _upheavalStartSec,
                    EndSec = _upheavalEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            if (_busterActive)
            {
                sink.SubmitHazard(HazardSpec.Cone(_busterOriginXZ, _busterFacingRad, _busterRange, 45f * DegToRad,
                    now, _busterEndSec, id: _busterAid, dangerWeight: 5f, actionId: _busterAid));
            }
            if (_earthenFuryActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidEarthenFury,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _earthenFuryEndSec,
                    Severity = 4,
                    HintCode = "uwu_earthen_fury"
                });
            }
            if (_tumultActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidTumult,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _tumultEndSec,
                    Severity = 3,
                    HintCode = "uwu_tumult"
                });
            }
        }
    }

    // =========================================================================
    // 5. P3 Titan Gaols (preserved queue contract + RockThrow/Fetters/Freefire)
    // =========================================================================
    private sealed class UwuGaolQueueComponent : EncounterComponent
    {
        private PartyBitMask _gaolTargets;
        private readonly ulong[] _pendingGaolIds = new ulong[8];
        private int _pendingGaolCount;
        private PartyBitMask _fetteredMask;
        private float _endSec;
        private float _impactEndSec;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UwuGaolQueueComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _gaolTargets = PartyBitMask.Empty;
            _pendingGaolCount = 0;
            _fetteredMask = PartyBitMask.Empty;
            _endSec = 0f;
            _impactEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGraniteGaol);
            sink.RegisterOwnedActionId(AidRockThrowBoss);
            sink.RegisterOwnedActionId(AidRockThrowHelper);
            sink.RegisterOwnedActionId(AidGraniteImpactLong);
            sink.RegisterOwnedActionId(AidGraniteImpactShort);
            sink.RegisterOwnedActionId(AidFreefireGaol);
        }

        private void RecordGaolTarget(in EncounterActor caster, in ActorCastInfo cast)
        {
            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            if (targetId != 0UL)
            {
                for (var i = 0; i < _pendingGaolCount; i++)
                {
                    if (_pendingGaolIds[i] == targetId)
                        return;
                }
                if (_pendingGaolCount < _pendingGaolIds.Length)
                    _pendingGaolIds[_pendingGaolCount++] = targetId;
                return;
            }

            if ((uint)caster.PartySlot < 8u)
                _gaolTargets = _gaolTargets.With(caster.PartySlot);
        }

        private void FlushPendingGaolTargets(in EncounterWorldView world)
        {
            for (var i = _pendingGaolCount - 1; i >= 0; i--)
            {
                if (world.TryFindPartySlot(_pendingGaolIds[i], out var slot) && (uint)slot < 8u)
                {
                    _gaolTargets = _gaolTargets.With(slot);
                    _pendingGaolIds[i] = _pendingGaolIds[--_pendingGaolCount];
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGraniteGaol)
            {
                _endSec = nowSec + 7.5f;
                RecordGaolTarget(in caster, in cast);
            }
            else if (cast.ActionId is AidGraniteImpactLong or AidGraniteImpactShort)
            {
                _impactEndSec = nowSec + (cast.DurationSec > 0f ? cast.DurationSec : 7f);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidRockThrowBoss or AidRockThrowHelper)
            {
                _endSec = nowSec + 5.5f;
                RecordGaolTarget(in caster, in cast);
            }
            else if (cast.ActionId == AidFreefireGaol)
            {
                _gaolTargets = PartyBitMask.Empty;
                _pendingGaolCount = 0;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidFetters && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _fetteredMask = _fetteredMask.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidFetters && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _fetteredMask = _fetteredMask.Without(actor.PartySlot);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (world.NowSec > _endSec + 0.5f && (_gaolTargets.Bits != 0UL || _pendingGaolCount > 0))
            {
                _gaolTargets = PartyBitMask.Empty;
                _pendingGaolCount = 0;
            }
            else if (_pendingGaolCount > 0)
            {
                FlushPendingGaolTargets(in world);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_pendingGaolCount > 0)
                FlushPendingGaolTargets(in world);

            if (_gaolTargets.Bits != 0UL && now <= _endSec)
            {
                var strategy = Module.ActiveStrategy;
                var gaolPrio = strategy.GetOption("p3.gaol_priority", "standard_roles");
                var useGame8 = string.Equals(gaolPrio, "game8", StringComparison.OrdinalIgnoreCase);
                Span<PartyPosition> roleOrder = stackalloc PartyPosition[8];
                if (useGame8)
                {
                    roleOrder[0] = PartyPosition.MT;
                    roleOrder[1] = PartyPosition.ST;
                    roleOrder[2] = PartyPosition.H1;
                    roleOrder[3] = PartyPosition.H2;
                    roleOrder[4] = PartyPosition.D1;
                    roleOrder[5] = PartyPosition.D2;
                    roleOrder[6] = PartyPosition.D3;
                    roleOrder[7] = PartyPosition.D4;
                }
                else
                {
                    var stratOrder = strategy.RolePriorityOrder;
                    for (var i = 0; i < 8; i++)
                        roleOrder[i] = i < stratOrder.Length ? stratOrder[i] : (PartyPosition)(i + 1);
                }

                var dirFromCenter = new Vector2(0f, -1f);
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == OidTitan && !a.IsDead)
                    {
                        var delta = a.PosXZ - ArenaCenterXZ;
                        if (delta.LengthSquared() > 9f)
                            dirFromCenter = Vector2.Normalize(delta);
                        break;
                    }
                }

                Span<PartyPosition> victimPos = stackalloc PartyPosition[3];
                Span<int> victimRank = stackalloc int[3];
                var victimCount = 0;
                for (var s = 0; s < 8 && victimCount < 3; s++)
                {
                    if (!_gaolTargets.Has(s) || !world.TryGetPartyMember(s, out var pm))
                        continue;
                    var rank = roleOrder.Length;
                    for (var r = 0; r < roleOrder.Length; r++)
                    {
                        if (roleOrder[r] == pm.PartyPosition)
                        {
                            rank = r;
                            break;
                        }
                    }
                    victimPos[victimCount] = pm.PartyPosition;
                    victimRank[victimCount] = rank;
                    victimCount++;
                }

                for (var i = 0; i < victimCount - 1; i++)
                {
                    for (var j = i + 1; j < victimCount; j++)
                    {
                        if (victimRank[j] < victimRank[i])
                        {
                            (victimRank[i], victimRank[j]) = (victimRank[j], victimRank[i]);
                            (victimPos[i], victimPos[j]) = (victimPos[j], victimPos[i]);
                        }
                    }
                }

                var slots = default(SlotCandidateBuffer8);
                for (var i = 0; i < 3; i++)
                {
                    var pref = i < victimCount && victimPos[i] != PartyPosition.None
                        ? victimPos[i]
                        : roleOrder[Math.Min(i, roleOrder.Length - 1)];
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = ArenaCenterXZ + (dirFromCenter * (13f - (i * 5.5f))),
                        CoreRadiusYalms = 2.0f,
                        PairGroupId = 1,
                        PreferredPosition = pref,
                        AllowedPositions = PartyPositionMask.All,
                        ForbiddenPartyMask = PartyBitMask.All8 & ~_gaolTargets,
                        IsVitalSlot = true,
                        UptimeAffinity = i == 0 ? SlotUptimeAffinity.MeleeMaxUptime : SlotUptimeAffinity.RangedFlex,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidGraniteGaol,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = 3,
                    Slots = slots,
                    ResolveAtSec = _endSec,
                    AllowedPartyMask = _gaolTargets
                });
            }

            if (_fetteredMask.Bits != 0UL)
            {
                for (var i = 0; i < world.Party.Length && i < 8; i++)
                {
                    if (_fetteredMask.Has(i) && i != world.PlayerSlot)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(world.Party[i].PosXZ, 6f, now, now + 1.5f,
                            certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: world.Party[i].EntityId,
                            id: AidFreefireGaol + (uint)i, dangerWeight: 6f, actionId: AidFreefireGaol));
                    }
                }
            }

            if (_impactEndSec > now)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidGraniteImpactShort,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _impactEndSec,
                    Severity = 5,
                    HintCode = "uwu_granite_gaol_impact"
                });
            }
        }
    }

    // =========================================================================
    // 6. P4 Intermission: Freefire, SelfDetonate, Blight, Dark, Ultima
    // =========================================================================
    private sealed class UwuP4IntermissionComponent : EncounterComponent
    {
        private bool _ultimaActive;
        private float _ultimaEndSec;
        private bool _darkActive;
        private float _darkEndSec;
        private bool _blightActive;
        private float _blightEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UwuP4IntermissionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _ultimaActive = false;
            _darkActive = false;
            _blightActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFreefireIntermission);
            sink.RegisterOwnedActionId(AidSelfDetonate);
            sink.RegisterOwnedActionId(AidBlight);
            sink.RegisterOwnedActionId(AidDark);
            sink.RegisterOwnedActionId(AidUltima);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 5f;
            if (cast.ActionId == AidUltima)
            {
                _ultimaActive = true;
                _ultimaEndSec = nowSec + dur;
                ((UwuEncounterScript)Module).ClearArenaModifierSynced(ModIdGeocrush);
            }
            else if (cast.ActionId == AidDark)
            {
                _darkActive = true;
                _darkEndSec = nowSec + dur;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBlight)
            {
                _blightActive = true;
                _blightEndSec = nowSec + 2.0f;
            }
            else if (cast.ActionId == AidUltima)
            {
                _ultimaActive = false;
            }
            else if (cast.ActionId == AidFreefireIntermission)
            {
                ((UwuEncounterScript)Module).ClearArenaModifierSynced(ModIdGeocrush);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_ultimaActive && now > _ultimaEndSec) _ultimaActive = false;
            if (_darkActive && now > _darkEndSec) _darkActive = false;
            if (_blightActive && now > _blightEndSec) _blightActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_ultimaActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidUltima,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _ultimaEndSec,
                    Severity = 5,
                    HintCode = "uwu_ultima_tank_lb3"
                });
            }
            if (_darkActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidDark,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _darkEndSec,
                    Severity = 5,
                    HintCode = "uwu_lahabrea_dark"
                });
            }
            if (_blightActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.HealCheck,
                    ActionOrStatusId = AidBlight,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _blightEndSec,
                    Severity = 5,
                    HintCode = "uwu_blight_heal"
                });
            }
        }
    }

    // =========================================================================
    // 7. P4/P5 Ultima: Predation, Annihilation, Suppression, Lasers, Aetheroplasm, Roulette
    // =========================================================================
    private sealed class UwuP4P5UltimaComponent : EncounterComponent
    {
        private struct ActiveRect
        {
            public bool Active;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float HalfWidth;
            public float EndSec;
            public uint ActionId;
        }

        private struct ActiveCircle
        {
            public bool Active;
            public Vector2 PosXZ;
            public float Radius;
            public float EndSec;
            public uint ActionId;
        }

        private readonly ActiveRect[] _lasers = new ActiveRect[10];
        private readonly ActiveCircle[] _circles = new ActiveCircle[12];
        private bool _tankPurgeActive;
        private float _tankPurgeEndSec;
        private bool _homingLaserActive;
        private ulong _homingLaserTargetId;
        private float _homingLaserEndSec;
        private bool _diffractiveActive;
        private Vector2 _diffractiveOriginXZ;
        private float _diffractiveFacingRad;
        private float _diffractiveEndSec;
        private bool _ceruleumActive;
        private Vector2 _ceruleumOriginXZ;
        private float _ceruleumEndSec;
        private bool _vulcanUltimaActive;
        private Vector2 _vulcanUltimaOriginXZ;
        private float _vulcanUltimaEndSec;
        private bool _aethericBoomActive;
        private float _aethericBoomEndSec;
        private bool _mistralConeActive;
        private Vector2 _mistralConeOriginXZ;
        private float _mistralConeFacingRad;
        private float _mistralConeEndSec;
        private PartyBitMask _viscousMask;
        private float _viscousEndSec;
        private float _suppressionEndSec;
        private float _enrageEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UwuP4P5UltimaComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lasers, 0, _lasers.Length);
            Array.Clear(_circles, 0, _circles.Length);
            _tankPurgeActive = false;
            _homingLaserActive = false;
            _diffractiveActive = false;
            _ceruleumActive = false;
            _vulcanUltimaActive = false;
            _aethericBoomActive = false;
            _mistralConeActive = false;
            _viscousMask = PartyBitMask.Empty;
            _viscousEndSec = 0f;
            _suppressionEndSec = 0f;
            _enrageEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTankPurge);
            sink.RegisterOwnedActionId(AidViscousAetheroplasmApply);
            sink.RegisterOwnedActionId(AidViscousAetheroplasmResolve);
            sink.RegisterOwnedActionId(AidViscousAetheroplasmTriple);
            sink.RegisterOwnedActionId(AidHomingLasers);
            sink.RegisterOwnedActionId(AidUltimatePredation);
            sink.RegisterOwnedActionId(AidCeruleumVent);
            sink.RegisterOwnedActionId(AidRadiantPlumeUltima);
            sink.RegisterOwnedActionId(AidLandslideUltima);
            sink.RegisterOwnedActionId(AidLandslideUltimaHelper);
            sink.RegisterOwnedActionId(AidUltimateAnnihilation);
            sink.RegisterOwnedActionId(AidAetheroplasm);
            sink.RegisterOwnedActionId(AidUltimateSuppression);
            sink.RegisterOwnedActionId(AidLightPillar);
            sink.RegisterOwnedActionId(AidLightPillarAoe);
            sink.RegisterOwnedActionId(AidMistralSongCone);
            sink.RegisterOwnedActionId(AidAetherochemicalLaserCenter);
            sink.RegisterOwnedActionId(AidAetherochemicalLaserRight);
            sink.RegisterOwnedActionId(AidAetherochemicalLaserLeft);
            sink.RegisterOwnedActionId(AidDiffractiveLaser);
            sink.RegisterOwnedActionId(AidVulcanBurstUltima);
            sink.RegisterOwnedActionId(AidAethericBoom);
            sink.RegisterOwnedActionId(AidAetheroplasmUltima);
            sink.RegisterOwnedActionId(AidFusionBurst);
            sink.RegisterOwnedActionId(AidEnrageSelectVictim);
            sink.RegisterOwnedActionId(AidSabik);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidViscousAetheroplasm && actor.PartySlot >= 0 && actor.PartySlot < 8)
            {
                _viscousMask = _viscousMask.With(actor.PartySlot);
                _viscousEndSec = nowSec + MathF.Max(1.0f, status.RemainingSec);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidViscousAetheroplasm && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _viscousMask = _viscousMask.Without(actor.PartySlot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 3f;
            switch (cast.ActionId)
            {
                case AidTankPurge:
                    _tankPurgeActive = true;
                    _tankPurgeEndSec = nowSec + dur;
                    break;
                case AidHomingLasers:
                    _homingLaserActive = true;
                    _homingLaserTargetId = cast.TargetEntityId;
                    _homingLaserEndSec = nowSec + dur;
                    break;
                case AidLandslideUltima:
                case AidLandslideUltimaHelper:
                    AddLaser(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, 46f, 3f, nowSec + dur, cast.ActionId);
                    break;
                case AidAetherochemicalLaserCenter:
                case AidAetherochemicalLaserRight:
                case AidAetherochemicalLaserLeft:
                    AddLaser(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, 46f, 4f, nowSec + dur, cast.ActionId);
                    break;
                case AidLightPillarAoe:
                    AddCircle(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 3f, nowSec + dur, AidLightPillarAoe);
                    break;
                case AidMistralSongCone:
                    _mistralConeActive = true;
                    _mistralConeOriginXZ = caster.PosXZ;
                    _mistralConeFacingRad = cast.RotationRad;
                    _mistralConeEndSec = nowSec + dur;
                    break;
                case AidAethericBoom:
                    _aethericBoomActive = true;
                    _aethericBoomEndSec = nowSec + dur;
                    break;
                case AidSuppression:
                case AidUltimateSuppression:
                    _suppressionEndSec = nowSec + 22f;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidTankPurge:
                    _tankPurgeActive = false;
                    break;
                case AidHomingLasers:
                    _homingLaserActive = false;
                    break;
                case AidCeruleumVent:
                    _ceruleumActive = true;
                    _ceruleumOriginXZ = caster.PosXZ;
                    _ceruleumEndSec = nowSec + 1.5f;
                    break;
                case AidDiffractiveLaser:
                    _diffractiveActive = true;
                    _diffractiveOriginXZ = caster.PosXZ;
                    _diffractiveFacingRad = cast.RotationRad;
                    _diffractiveEndSec = nowSec + 1.2f;
                    break;
                case AidVulcanBurstUltima:
                    _vulcanUltimaActive = true;
                    _vulcanUltimaOriginXZ = caster.PosXZ;
                    _vulcanUltimaEndSec = nowSec + 1.2f;
                    break;
                case AidAethericBoom:
                    _aethericBoomActive = false;
                    break;
                case AidEnrageSelectVictim:
                    _enrageEndSec = nowSec + 3.0f;
                    break;
                case AidAetheroplasm:
                case AidAetheroplasmUltima:
                    AddCircle(caster.PosXZ, cast.ActionId == AidAetheroplasm ? 6f : 8f, nowSec + 1.5f, cast.ActionId);
                    break;
            }
        }

        private void AddLaser(Vector2 origin, float facing, float len, float halfW, float endSec, uint aid)
        {
            for (var i = 0; i < _lasers.Length; i++)
            {
                if (!_lasers[i].Active)
                {
                    _lasers[i] = new ActiveRect { Active = true, OriginXZ = origin, FacingRad = facing, Length = len, HalfWidth = halfW, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        private void AddCircle(Vector2 pos, float r, float endSec, uint aid)
        {
            for (var i = 0; i < _circles.Length; i++)
            {
                if (!_circles[i].Active)
                {
                    _circles[i] = new ActiveCircle { Active = true, PosXZ = pos, Radius = r, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = 0; i < _lasers.Length; i++)
                if (_lasers[i].Active && now > _lasers[i].EndSec) _lasers[i].Active = false;
            for (var i = 0; i < _circles.Length; i++)
                if (_circles[i].Active && now > _circles[i].EndSec) _circles[i].Active = false;
            if (_tankPurgeActive && now > _tankPurgeEndSec) _tankPurgeActive = false;
            if (_homingLaserActive && now > _homingLaserEndSec) _homingLaserActive = false;
            if (_diffractiveActive && now > _diffractiveEndSec) _diffractiveActive = false;
            if (_ceruleumActive && now > _ceruleumEndSec) _ceruleumActive = false;
            if (_vulcanUltimaActive && now > _vulcanUltimaEndSec) _vulcanUltimaActive = false;
            if (_aethericBoomActive && now > _aethericBoomEndSec) _aethericBoomActive = false;
            if (_mistralConeActive && now > _mistralConeEndSec) _mistralConeActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            for (var i = 0; i < _lasers.Length; i++)
            {
                if (_lasers[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Rect(_lasers[i].OriginXZ, _lasers[i].FacingRad,
                        _lasers[i].Length, _lasers[i].HalfWidth, now, _lasers[i].EndSec,
                        id: _lasers[i].ActionId + (uint)i, dangerWeight: 7f, actionId: _lasers[i].ActionId));
                }
            }
            for (var i = 0; i < _circles.Length; i++)
            {
                if (_circles[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Circle(_circles[i].PosXZ, _circles[i].Radius,
                        now, _circles[i].EndSec, id: _circles[i].ActionId + (uint)i, dangerWeight: 6f, actionId: _circles[i].ActionId));
                }
            }
            if (_mistralConeActive)
            {
                sink.SubmitHazard(HazardSpec.Cone(_mistralConeOriginXZ, _mistralConeFacingRad, 21.7f, 75f * DegToRad,
                    now, _mistralConeEndSec, id: AidMistralSongCone, dangerWeight: 7f, actionId: AidMistralSongCone));
            }
            if (_ceruleumActive)
            {
                sink.SubmitHazard(HazardSpec.Circle(_ceruleumOriginXZ, 14f, now, _ceruleumEndSec,
                    id: AidCeruleumVent, dangerWeight: 6f, actionId: AidCeruleumVent));
            }
            if (_diffractiveActive)
            {
                sink.SubmitHazard(HazardSpec.Cone(_diffractiveOriginXZ, _diffractiveFacingRad, 18f, 45f * DegToRad,
                    now, _diffractiveEndSec, id: AidDiffractiveLaser, dangerWeight: 5f, actionId: AidDiffractiveLaser));
            }
            if (_vulcanUltimaActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _vulcanUltimaOriginXZ,
                    DistanceYalms = 15f,
                    StartSec = now,
                    EndSec = _vulcanUltimaEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            if (_aethericBoomActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = ArenaCenterXZ,
                    DistanceYalms = 10f,
                    StartSec = now,
                    EndSec = _aethericBoomEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            if (_tankPurgeActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidTankPurge,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _tankPurgeEndSec,
                    Severity = 4,
                    HintCode = "uwu_tank_purge"
                });
            }
            if (_homingLaserActive && world.TryFindActor(_homingLaserTargetId, out var hl))
            {
                sink.SubmitHazard(HazardSpec.Circle(hl.PosXZ, 4f, now, _homingLaserEndSec,
                    certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: hl.EntityId,
                    id: AidHomingLasers, dangerWeight: 5f, actionId: AidHomingLasers));
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidHomingLasers,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _homingLaserEndSec,
                    Severity = 4,
                    HintCode = "uwu_homing_lasers"
                });
            }
            if (_viscousMask.Bits != 0UL)
            {
                var vEnd = _viscousEndSec > now ? _viscousEndSec : now + 2.5f;
                for (var s = 0; s < 8; s++)
                {
                    if (!_viscousMask.Has(s) || !world.TryGetPartyMember(s, out var vt) || !vt.IsAlive)
                        continue;
                    if (vt.EntityId == world.Player.EntityId)
                    {
                        Span<ulong> excluded = stackalloc ulong[1];
                        excluded[0] = vt.EntityId;
                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 4.5f, PartyBitMask.Empty, excluded, out var gatherCenter, out var gatherRadius))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                IsPartyStack = true,
                                TargetPartyMask = PartyBitMask.All8,
                                Weight = 5.0f,
                                StartSec = now,
                                EndSec = vEnd,
                                IsMandatory = true
                            });
                        }
                    }
                    else
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = vt.PosXZ,
                            RadiusYalms = 3.2f,
                            TargetEntityId = vt.EntityId,
                            IsPartyStack = true,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 5.0f,
                            StartSec = now,
                            EndSec = vEnd,
                            IsMandatory = true
                        });
                    }
                    break;
                }
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidViscousAetheroplasmResolve,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = vEnd,
                    Severity = 4,
                    HintCode = "uwu_viscous_aetheroplasm"
                });
            }
            if (_suppressionEndSec > now)
            {
                var supRule = Module.ActiveStrategy.GetOption("p4.suppression_spread", "cn_wild");
                var isJp = string.Equals(supRule, "jp_game8", StringComparison.OrdinalIgnoreCase);
                var clockDir = PartyGroupHelper.GetStandardClockDirectionXZ(world.Player.PartyPosition);
                if (isJp)
                    clockDir = new Vector2(-clockDir.X, clockDir.Y);
                if ((uint)world.PlayerSlot < 8u)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = ArenaCenterXZ + (clockDir * 14f),
                        RadiusYalms = 2.5f,
                        TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                        Weight = 2.5f,
                        StartSec = now,
                        EndSec = _suppressionEndSec,
                        IsMandatory = false
                    });
                }
            }
            if (_enrageEndSec > now)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidEnrageSelectVictim,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _enrageEndSec,
                    Severity = 5,
                    HintCode = "uwu_enrage_sabik"
                });
            }

            var orbSlots = default(SlotCandidateBuffer8);
            var orbCount = 0;
            var hasUltimaOrb = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId is OidAetheroplasm or OidUltimaplasm && !a.IsDead)
                {
                    if (a.DataId == OidUltimaplasm)
                        hasUltimaOrb = true;
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x777300u + (uint)(i & 0xFF),
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = a.PosXZ,
                        RadiusYalms = a.DataId == OidAetheroplasm ? 6f : 8f,
                        Label = "ORB",
                        ExpiresAtSec = now + 1.0f
                    });
                    if (orbCount < 4)
                    {
                        orbSlots[orbCount] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)orbCount,
                            AnchorXZ = a.PosXZ,
                            CoreRadiusYalms = 3.0f,
                            AllowedPositions = PartyPositionMask.All,
                            IsVitalSlot = true,
                            MinSoakers = (byte)(a.DataId == OidUltimaplasm ? 2 : 1),
                            MaxSoakers = (byte)(a.DataId == OidUltimaplasm ? 4 : 2)
                        };
                        orbCount++;
                    }
                }
            }
            if (orbCount > 0)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = hasUltimaOrb ? AidFusionBurst : AidAetheroplasmUltima,
                    StageIndex = 1,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)orbCount,
                    Slots = orbSlots,
                    ResolveAtSec = now + 3.5f,
                    AllowedPartyMask = PartyBitMask.All8
                });
            }
        }
    }
}

/// <summary>Stateless ECS rule transformer resetting Geocrush bounds on P4 transitions.</summary>
public sealed class UwuArenaRuleTransformer : IDutyRuleTransformer
{
    public void Transform(ReadOnlySpan<MechEvent> events, MechWorld world, DutyEcsBlueprint blueprint)
    {
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if ((ev.Kind == MechEventKind.CastStarted && ev.Id == UwuEncounterScript.AidUltima)
                || (ev.Kind == MechEventKind.EventCast && ev.Id == UwuEncounterScript.AidFreefireIntermission))
            {
                var idx = world.ArenaModifiers.FindByModifierId(UwuEncounterScript.ModIdGeocrush);
                if (idx >= 0)
                    world.MarkDestroyBySlot(world.ArenaModifiers.DenseToSlot[idx]);
            }
        }
    }
}
