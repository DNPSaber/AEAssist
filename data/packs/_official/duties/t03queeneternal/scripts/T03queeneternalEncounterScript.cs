using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T03queeneternal;

/// <summary>
/// The Interphos (Normal) / Queen Eternal (t03queeneternal, Territory 1202, CFC 984).
/// Covers Lumina and combat-log-v1 verified normal-mode mechanics:
/// Legitimate Force 2-hit cleave pairs (36638-36641 -> 36642/36643),
/// Aethertithe 3-sector MapEffect 0x00 cones (36657/36658/36659),
/// Waltz of the Regalia immediate 1.0s laser rects (36632) and Divide and Conquer HM 521 line beams (36637),
/// Earth phase connected rect platform and Castellation wall gaps (MapEffect 0x03 -> 36614-36618),
/// Absolute Authority Flare (HM 327 -> 39518), Heel stack (HM 55 -> 39519/39520),
/// delayed Status 4130 (NoMovement only inside final 1.5s), and Status 3815 petrifaction hint/gaze.
/// Unverified Extreme (ex71) IDs are intentionally excluded.
/// </summary>
public sealed class T03queeneternalEncounterScript : EcsEncounterModule
{
    public const string Key = "t03queeneternal";
    public const uint MapTerritoryId = 1202u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public static readonly Vector2 BossHomeXZ = new(100f, 80f);
    public const float ArenaHalfExtentYalms = 20f;
    private const float DegToRad = MathF.PI / 180f;

    // Verified normal-mode Boss OID.
    public const uint OidBoss = 0x41C0u;

    // Verified normal-mode Action IDs (Lumina cn sqpack + combat-log-v1).
    public const uint AidProsecutionOfWar = 36602u;        // TankBuster (5s)
    public const uint AidRoyalDomain = 36603u;             // Raidwide (5s, ER=100)
    public const uint AidAethertitheVisual = 36604u;       // Raidwide telegraph (3s)
    public const uint AidAethertitheTick = 36605u;         // Instant raidwide DoT (ER=100)
    public const uint AidVirtualShiftA = 36606u;           // Raidwide (5s, ER=100)
    public const uint AidVirtualShiftB = 36607u;           // Raidwide (5s, ER=100)
    public const uint AidVirtualShiftC = 36608u;           // Raidwide (5s, ER=100)
    public const uint AidDownburstVisual = 36609u;         // Knockback telegraph (6s)
    public const uint AidDownburst = 36610u;               // Radial KB 10y + Raidwide (6s, Omen 424)
    public const uint AidPowerfulGustVisual = 36611u;      // Directional KB telegraph (6s)
    public const uint AidPowerfulGust = 36612u;            // Directional KB 20y + Raidwide (6s, Omen 229)
    public const uint AidCastellationVisual = 36613u;      // Wall telegraph (3s)
    public const uint AidBesiegement1 = 36614u;            // Instant CT=12 ER=60 XA=4
    public const uint AidBesiegement2 = 36615u;            // Instant CT=12 ER=60 XA=8
    public const uint AidBesiegement3 = 36616u;            // Instant CT=12 ER=60 XA=10
    public const uint AidBesiegement4 = 36617u;            // Instant CT=12 ER=60 XA=12
    public const uint AidBesiegement5 = 36618u;            // Instant CT=12 ER=60 XA=18
    public const uint AidAbsoluteAuthorityTick = 36619u;   // Heel/authority trigger marker
    public const uint AidAbsoluteAuthorityRaid1 = 36620u;  // Raidwide pulse
    public const uint AidAbsoluteAuthorityRaid2 = 36621u;  // Raidwide pulse
    public const uint AidAbsoluteAuthorityCircle = 36622u; // Circle 8y (3.8s, Omen 1)
    public const uint AidAbsoluteAuthorityKnock = 36624u;  // Authority phase resolve
    public const uint AidAbsoluteAuthorityVisual = 36626u; // Ultimate telegraph (13s)
    public const uint AidAbsoluteAuthorityFinish = 36627u; // Authority phase finish
    public const uint AidAbsoluteAuthorityPulse = 36628u;  // Raidwide pulse
    public const uint AidWaltzLaunch = 36629u;             // Waltz launch
    public const uint AidWaltzRecall = 36630u;             // Waltz recall
    public const uint AidWaltzDrop = 36631u;               // Waltz bait drop marker
    public const uint AidWaltzOfTheRegalia = 36632u;       // Rect 14x2 (1s real, 0.7s client)
    public const uint AidBrutalCrown = 36633u;             // Donut 60/5 (8s, Omen 247)
    public const uint AidRuthlessRegalia = 36634u;         // Instant CT=12 ER=100 XA=12
    public const uint AidDivideAndConquerVisual = 36636u;  // Telegraph (5s)
    public const uint AidDivideAndConquer = 36637u;        // Instant CT=12 ER=100 XA=5 (HM 521)
    public const uint AidLegitimateForce1 = 36638u;        // West -> West (36642)
    public const uint AidLegitimateForce2 = 36639u;        // West -> East (36643)
    public const uint AidLegitimateForce3 = 36640u;        // East -> East (36643)
    public const uint AidLegitimateForce4 = 36641u;        // East -> West (36642)
    public const uint AidLegitimateForceFollow1 = 36642u;  // Instant CT=12 ER=60 XA=30 (West)
    public const uint AidLegitimateForceFollow2 = 36643u;  // Instant CT=12 ER=60 XA=30 (East)
    public const uint AidBanishmentRayVisual = 36644u;     // Banishment ray telegraph
    public const uint AidBanishmentRayTick = 36645u;       // Banishment ray raidwide tick
    public const uint AidRoyalBanishment = 36647u;         // Cone 100, 15-deg half-angle (3.5s, Omen 452)
    public const uint AidDawnResolve = 36651u;             // Raidwide (9.5s, ER=60)
    public const uint AidAethertitheConeR = 36657u;        // Instant CT=13 ER=100 (-55 deg)
    public const uint AidAethertitheConeC = 36658u;        // Instant CT=13 ER=100 (0 deg)
    public const uint AidAethertitheConeL = 36659u;        // Instant CT=13 ER=100 (+55 deg)
    public const uint AidAbsoluteAuthorityFlare = 39518u;  // Instant ER=100 bait (HM 327)
    public const uint AidAbsoluteAuthorityHeelOk = 39519u; // Heel stack success (HM 55)
    public const uint AidAbsoluteAuthorityHeelFail = 39520u; // Heel stack fail (HM 55)
    public const uint AidAbsoluteAuthorityStart = 39531u;  // Ultimate raidwide start
    public const uint AidCrownPowerDonut = 40059u;         // Donut 70/6 (5s, Omen 360)

    // Verified normal-mode Status IDs.
    public const uint SidAuthorityPetrifaction = 3815u;    // Gaze/petrifaction countdown
    public const uint SidAuthorityNoMovement = 4130u;      // Stop moving only (Acceleration Bomb)

    // Verified normal-mode Headmarker & Tether IDs.
    public const uint IconRuthlessRegalia = 1u;
    public const uint IconAuthorityHeel = 55u;
    public const uint IconAccelerationCountdown = 75u;
    public const uint IconPetrifactionCountdown = 179u;
    public const uint IconFlareBait = 327u;
    public const uint IconDivideAndConquer = 521u;
    public const uint TidRuthlessRegaliaA = 270u;
    public const uint TidRuthlessRegaliaB = 271u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T03queeneternalEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms));
        b.Oid(OidBoss, 10, isBoss: true);

        b.SimpleAoe(AidRoyalBanishment, HazardShape.Cone, 100f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.5f);
        b.SimpleAoe(AidCrownPowerDonut, HazardShape.Donut, 70f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidAbsoluteAuthorityCircle, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.8f);
        b.SimpleAoe(AidBrutalCrown, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPowerfulGust, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDownburst, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVirtualShiftA, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVirtualShiftB, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVirtualShiftC, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRoyalDomain, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAethertitheVisual, statusId: 0u, severity: 3, hintCode: "aethertithe");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAethertitheTick, statusId: 0u, severity: 2, hintCode: "aethertithe_tick");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAbsoluteAuthorityVisual, statusId: 0u, severity: 3, hintCode: "absolute_authority");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAbsoluteAuthorityStart, statusId: 0u, severity: 3, hintCode: "absolute_authority");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAbsoluteAuthorityRaid1, statusId: 0u, severity: 2, hintCode: "absolute_authority");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAbsoluteAuthorityRaid2, statusId: 0u, severity: 2, hintCode: "absolute_authority");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAbsoluteAuthorityPulse, statusId: 0u, severity: 2, hintCode: "absolute_authority");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBanishmentRayTick, statusId: 0u, severity: 2, hintCode: "banishment_ray");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDawnResolve, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidProsecutionOfWar, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidDownburstVisual, statusId: 0u, severity: 3, hintCode: "downburst");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidPowerfulGustVisual, statusId: 0u, severity: 3, hintCode: "powerful_gust");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidCastellationVisual, statusId: 0u, severity: 3, hintCode: "castellation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidDivideAndConquerVisual, statusId: 0u, severity: 3, hintCode: "divide_and_conquer");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ArenaChangesComponent(this));
        ActivatePersistentComponent(new LegitimateForceComponent(this));
        ActivatePersistentComponent(new AethertitheComponent(this));
        ActivatePersistentComponent(new WaltzOfTheRegaliaComponent(this));
        ActivatePersistentComponent(new DivideAndConquerComponent(this));
        ActivatePersistentComponent(new CastellationComponent(this));
        ActivatePersistentComponent(new AbsoluteAuthorityComponent(this));
        ActivatePersistentComponent(new KnockbackComponent(this, AidPowerfulGust, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, AidDownburst, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new NormalOwnershipComponent(this));
    }

    /// <summary>
    /// Registers verified visual/telegraph/auxiliary IDs so AutoHazardSensor does not invent fake generic circles.
    /// </summary>
    private sealed class NormalOwnershipComponent : EncounterComponent
    {
        public NormalOwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDownburstVisual);
            sink.RegisterOwnedActionId(AidPowerfulGustVisual);
            sink.RegisterOwnedActionId(AidRuthlessRegalia);
            sink.RegisterOwnedActionId(AidBanishmentRayVisual);
            sink.RegisterOwnedActionId(AidBanishmentRayTick);
            sink.RegisterOwnedHeadmarkerId(IconRuthlessRegalia);
            sink.RegisterOwnedTetherId(TidRuthlessRegaliaA);
            sink.RegisterOwnedTetherId(TidRuthlessRegaliaB);
        }
    }

    /// <summary>
    /// Tracks Legitimate Force 2-hit half-room cleaves (36638-36641 -> instant 36642 West / 36643 East ~3.1s later).
    /// First hit uses a delayed snapshot so it does not preempt Earth Castellation walls.
    /// </summary>
    private sealed class LegitimateForceComponent : EncounterComponent
    {
        private const float HalfRoomLengthYalms = 60f;
        private const float HalfRoomHalfWidthYalms = 15f;
        private const float DefaultFirstDurationSec = 8.0f;
        private const float FollowDelaySec = 3.1f;

        private bool _firstActive;
        private uint _firstActionId;
        private Vector2 _firstOriginXZ;
        private float _firstEndSec;

        private bool _secondActive;
        private uint _secondActionId;
        private Vector2 _secondOriginXZ;
        private float _secondEndSec;

        public LegitimateForceComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _firstActive = false;
            _firstActionId = 0u;
            _firstOriginXZ = Vector2.Zero;
            _firstEndSec = 0f;
            _secondActive = false;
            _secondActionId = 0u;
            _secondOriginXZ = Vector2.Zero;
            _secondEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLegitimateForce1);
            sink.RegisterOwnedActionId(AidLegitimateForce2);
            sink.RegisterOwnedActionId(AidLegitimateForce3);
            sink.RegisterOwnedActionId(AidLegitimateForce4);
            sink.RegisterOwnedActionId(AidLegitimateForceFollow1);
            sink.RegisterOwnedActionId(AidLegitimateForceFollow2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidLegitimateForce1 or AidLegitimateForce2 or AidLegitimateForce3 or AidLegitimateForce4))
                return;

            var firstEast = cast.ActionId is AidLegitimateForce3 or AidLegitimateForce4;
            var secondEast = cast.ActionId is AidLegitimateForce2 or AidLegitimateForce3;
            var bossPos = caster.PosXZ.LengthSquared() > 1f ? caster.PosXZ : BossHomeXZ;

            _firstActive = true;
            _firstActionId = cast.ActionId;
            _firstOriginXZ = cast.HasLocation
                ? cast.LocationXZ
                : bossPos + new Vector2(firstEast ? 15f : -15f, -10f);
            _firstEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultFirstDurationSec;

            _secondActive = true;
            _secondActionId = secondEast ? AidLegitimateForceFollow2 : AidLegitimateForceFollow1;
            _secondOriginXZ = bossPos + new Vector2(secondEast ? 15f : -15f, -10f);
            _secondEndSec = _firstEndSec + FollowDelaySec;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidLegitimateForce1 or AidLegitimateForce2 or AidLegitimateForce3 or AidLegitimateForce4)
            {
                _firstActive = false;
                if (_secondActive && _secondEndSec < nowSec + 1.5f)
                    _secondEndSec = nowSec + FollowDelaySec;
            }
            else if (cast.ActionId is AidLegitimateForceFollow1 or AidLegitimateForceFollow2)
            {
                _secondActive = false;
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidLegitimateForce1 or AidLegitimateForce2 or AidLegitimateForce3 or AidLegitimateForce4)
            {
                _firstActive = false;
                _secondActive = false;
            }
            else if (cast.ActionId is AidLegitimateForceFollow1 or AidLegitimateForceFollow2)
            {
                _secondActive = false;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidLegitimateForce1 or AidLegitimateForce2 or AidLegitimateForce3 or AidLegitimateForce4)
            {
                _firstActive = false;
                if (_secondActive && _secondEndSec < nowSec + 1.5f)
                    _secondEndSec = nowSec + FollowDelaySec;
            }
            else if (cast.ActionId is AidLegitimateForceFollow1 or AidLegitimateForceFollow2)
            {
                _secondActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_firstActive && world.NowSec > _firstEndSec + 0.8f)
                _firstActive = false;
            if (_secondActive && world.NowSec > _secondEndSec + 0.8f)
                _secondActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_firstActive)
            {
                var end1 = MathF.Max(world.NowSec + 0.15f, _firstEndSec);
                var start1 = MathF.Max(world.NowSec, end1 - 0.45f);
                sink.SubmitHazard(HazardSpec.Rect(
                    _firstOriginXZ, 0f, HalfRoomLengthYalms, HalfRoomHalfWidthYalms,
                    start1, end1, id: _firstActionId, dangerWeight: 3.5f, actionId: _firstActionId));

                if (_secondActive)
                {
                    var end2 = MathF.Max(end1 + 0.5f, _secondEndSec);
                    var start2 = MathF.Max(world.NowSec, end2 - 0.45f);
                    sink.SubmitFutureHazard(HazardSpec.Rect(
                        _secondOriginXZ, 0f, HalfRoomLengthYalms, HalfRoomHalfWidthYalms,
                        start2, end2, id: _secondActionId, dangerWeight: 3.5f, actionId: _secondActionId));
                }
            }
            else if (_secondActive)
            {
                var end2 = MathF.Max(world.NowSec + 0.15f, _secondEndSec);
                var start2 = MathF.Max(world.NowSec, end2 - 0.45f);
                sink.SubmitHazard(HazardSpec.Rect(
                    _secondOriginXZ, 0f, HalfRoomLengthYalms, HalfRoomHalfWidthYalms,
                    start2, end2, id: _secondActionId, dangerWeight: 3.5f, actionId: _secondActionId));
            }
        }
    }

    /// <summary>
    /// Tracks Aethertithe 3-sector 70-degree cones signalled by MapEffect index 0x00 (~5.15s lead).
    /// 0x04000100 -> -55 deg (36657), 0x08000100 -> 0 deg (36658), 0x10000100 -> +55 deg (36659).
    /// </summary>
    private sealed class AethertitheComponent : EncounterComponent
    {
        private const float ConeRadiusYalms = 100f;
        private const float ConeHalfAngleRad = 35f * DegToRad;
        private const float ConeLeadSec = 5.15f;

        private bool _active;
        private uint _actionId;
        private float _facingRad;
        private float _endSec;

        public AethertitheComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _actionId = 0u;
            _facingRad = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAethertitheVisual);
            sink.RegisterOwnedActionId(AidAethertitheTick);
            sink.RegisterOwnedActionId(AidAethertitheConeR);
            sink.RegisterOwnedActionId(AidAethertitheConeC);
            sink.RegisterOwnedActionId(AidAethertitheConeL);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x00)
                return;

            switch (mapEffect.State)
            {
                case 0x04000100u:
                    _active = true;
                    _actionId = AidAethertitheConeR;
                    _facingRad = -55f * DegToRad;
                    _endSec = mapEffect.ObservedAtSec + ConeLeadSec;
                    break;
                case 0x08000100u:
                    _active = true;
                    _actionId = AidAethertitheConeC;
                    _facingRad = 0f;
                    _endSec = mapEffect.ObservedAtSec + ConeLeadSec;
                    break;
                case 0x10000100u:
                    _active = true;
                    _actionId = AidAethertitheConeL;
                    _facingRad = 55f * DegToRad;
                    _endSec = mapEffect.ObservedAtSec + ConeLeadSec;
                    break;
                case 0x00080004u:
                    _active = false;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidAethertitheConeR or AidAethertitheConeC or AidAethertitheConeL)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var endSec = MathF.Max(world.NowSec + 0.15f, _endSec);
            var startSec = MathF.Max(world.NowSec, endSec - 3.5f);
            sink.SubmitHazard(HazardSpec.Cone(
                BossHomeXZ, _facingRad, ConeRadiusYalms, ConeHalfAngleRad,
                startSec, endSec, id: _actionId, dangerWeight: 3.5f, actionId: _actionId));
        }
    }

    /// <summary>
    /// Tracks Waltz of the Regalia (36632) rects with immediate activation and 1.0s floor duration
    /// to compensate for the client displaying 700ms instead of the real 1.0s server snapshot window.
    /// </summary>
    private sealed class WaltzOfTheRegaliaComponent : EncounterComponent
    {
        private const int MaxRects = 12;
        private const float LengthYalms = 14.5f;
        private const float HalfWidthYalms = 2.3f;

        private struct RectEntry
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly RectEntry[] _rects = new RectEntry[MaxRects];
        private int _count;

        public WaltzOfTheRegaliaComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_rects, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWaltzLaunch);
            sink.RegisterOwnedActionId(AidWaltzRecall);
            sink.RegisterOwnedActionId(AidWaltzDrop);
            sink.RegisterOwnedActionId(AidWaltzOfTheRegalia);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidWaltzOfTheRegalia)
                return;
            if (_count >= MaxRects)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = MathF.Max(cast.EndSec + 0.30f, nowSec + 1.00f);
            _rects[_count++] = new RectEntry
            {
                CasterId = caster.EntityId,
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                EndSec = endSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWaltzOfTheRegalia)
                RemoveByCaster(caster.EntityId);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWaltzOfTheRegalia)
                RemoveByCaster(caster.EntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWaltzOfTheRegalia)
                RemoveByCaster(caster.EntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _rects[i].EndSec + 0.35f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var r = ref _rects[i];
                var endSec = MathF.Max(world.NowSec + 0.15f, r.EndSec);
                sink.SubmitHazard(HazardSpec.Rect(
                    r.OriginXZ, r.FacingRad, LengthYalms, HalfWidthYalms,
                    world.NowSec, endSec,
                    id: HazardSpec.InstanceId(AidWaltzOfTheRegalia, r.CasterId != 0UL ? r.CasterId : (ulong)(i + 1)),
                    dangerWeight: 3.0f, actionId: AidWaltzOfTheRegalia));
            }
        }

        private void RemoveByCaster(ulong casterId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_rects[i].CasterId == casterId)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_rects, index + 1, _rects, index, rem);
            _rects[--_count] = default;
        }
    }

    /// <summary>
    /// Tracks Divide and Conquer (HM 521 -> 36637) bait line lasers from Boss to targeted players
    /// so AutoHazardSensor does not emit misleading 5y spread circles.
    /// </summary>
    private sealed class DivideAndConquerComponent : EncounterComponent
    {
        private const int MaxMarks = 8;
        private const float LineLengthYalms = 100f;
        private const float LineHalfWidthYalms = 2.5f;
        private const float LeadSec = 3.1f;

        private struct MarkEntry
        {
            public ulong TargetId;
            public float EndSec;
        }

        private readonly MarkEntry[] _marks = new MarkEntry[MaxMarks];
        private int _count;

        public DivideAndConquerComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_marks, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDivideAndConquerVisual);
            sink.RegisterOwnedActionId(AidDivideAndConquer);
            sink.RegisterOwnedHeadmarkerId(IconDivideAndConquer);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconDivideAndConquer)
                return;

            var resolvedId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (resolvedId == 0UL)
                return;

            for (var i = 0; i < _count; i++)
            {
                if (_marks[i].TargetId == resolvedId)
                {
                    _marks[i].EndSec = nowSec + LeadSec;
                    return;
                }
            }
            if (_count < MaxMarks)
                _marks[_count++] = new MarkEntry { TargetId = resolvedId, EndSec = nowSec + LeadSec };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDivideAndConquer)
                return;

            if (cast.TargetEntityId != 0UL)
            {
                RemoveByTarget(cast.TargetEntityId);
                return;
            }
            for (var i = _count - 1; i >= 0; i--)
            {
                if (nowSec >= _marks[i].EndSec - 0.8f)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _marks[i].EndSec + 0.4f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var origin = BossHomeXZ;
            Span<EncounterActor> bosses = stackalloc EncounterActor[2];
            if (world.FindActorsByDataId(OidBoss, bosses) > 0 && bosses[0].PosXZ.LengthSquared() > 1f)
                origin = bosses[0].PosXZ;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var m = ref _marks[i];
                if (!world.TryFindActor(m.TargetId, out var tgt) || tgt.IsDead)
                    continue;

                var facing = MechanicsMath.FacingBetween(origin, tgt.PosXZ);
                var endSec = MathF.Max(world.NowSec + 0.15f, m.EndSec);
                var startSec = MathF.Max(world.NowSec, endSec - 0.5f);
                var isSelf = m.TargetId == world.Player.EntityId;
                sink.SubmitHazard(HazardSpec.Rect(
                    origin, facing, LineLengthYalms, LineHalfWidthYalms,
                    startSec, endSec,
                    certainty: isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: m.TargetId,
                    id: HazardSpec.InstanceId(AidDivideAndConquer, m.TargetId),
                    dangerWeight: 2.5f,
                    actionId: AidDivideAndConquer));
            }
        }

        private void RemoveByTarget(ulong targetId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_marks[i].TargetId == targetId)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_marks, index + 1, _marks, index, rem);
            _marks[--_count] = default;
        }
    }

    /// <summary>
    /// Tracks Earth-phase Castellation walls (MapEffect index 0x03 -> instant Besiegement 36614-36618 ~6.75s later).
    /// </summary>
    private sealed class CastellationComponent : EncounterComponent
    {
        private const int MaxWalls = 4;
        private const float WallLengthYalms = 60f;
        private const float WallLeadSec = 6.75f;

        private struct WallEntry
        {
            public Vector2 OriginXZ;
            public float HalfWidth;
            public uint ActionId;
        }

        private readonly WallEntry[] _walls = new WallEntry[MaxWalls];
        private int _count;
        private float _endSec;

        public CastellationComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_walls, 0, _count);
            _count = 0;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCastellationVisual);
            sink.RegisterOwnedActionId(AidBesiegement1);
            sink.RegisterOwnedActionId(AidBesiegement2);
            sink.RegisterOwnedActionId(AidBesiegement3);
            sink.RegisterOwnedActionId(AidBesiegement4);
            sink.RegisterOwnedActionId(AidBesiegement5);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x03)
                return;

            switch (mapEffect.State)
            {
                case 0x08000400u:
                    _count = 3;
                    _walls[0] = new WallEntry { OriginXZ = new Vector2(116f, 80f), HalfWidth = 4f, ActionId = AidBesiegement2 };
                    _walls[1] = new WallEntry { OriginXZ = new Vector2(101f, 80f), HalfWidth = 9f, ActionId = AidBesiegement5 };
                    _walls[2] = new WallEntry { OriginXZ = new Vector2(85f, 80f), HalfWidth = 5f, ActionId = AidBesiegement3 };
                    _endSec = mapEffect.ObservedAtSec + WallLeadSec;
                    break;
                case 0x00200010u:
                case 0x00800040u:
                    _count = 4;
                    _walls[0] = new WallEntry { OriginXZ = new Vector2(116f, 80f), HalfWidth = 4f, ActionId = AidBesiegement2 };
                    _walls[1] = new WallEntry { OriginXZ = new Vector2(105f, 80f), HalfWidth = 5f, ActionId = AidBesiegement3 };
                    _walls[2] = new WallEntry { OriginXZ = new Vector2(94f, 80f), HalfWidth = 4f, ActionId = AidBesiegement2 };
                    _walls[3] = new WallEntry { OriginXZ = new Vector2(84f, 80f), HalfWidth = 4f, ActionId = AidBesiegement2 };
                    _endSec = mapEffect.ObservedAtSec + WallLeadSec;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidBesiegement1 or AidBesiegement2 or AidBesiegement3 or AidBesiegement4 or AidBesiegement5)
            {
                _count = 0;
                _endSec = 0f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_count > 0 && world.NowSec > _endSec + 0.5f)
            {
                _count = 0;
                _endSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var endSec = MathF.Max(world.NowSec + 0.15f, _endSec);
            var startSec = MathF.Max(world.NowSec, endSec - 4.0f);
            for (var i = 0; i < _count; i++)
            {
                ref readonly var w = ref _walls[i];
                sink.SubmitHazard(HazardSpec.Rect(
                    w.OriginXZ, 0f, WallLengthYalms, w.HalfWidth,
                    startSec, endSec, id: w.ActionId ^ (uint)(i + 1), dangerWeight: 4.5f, actionId: w.ActionId));
            }
        }
    }

    /// <summary>
    /// Integrates Absolute Authority Flare (HM 327 -> 39518), Heel stack (HM 55 -> 39519/39520),
    /// delayed Status 4130 NoMovement (active only during the final 1.5s so players can resolve Flare/Heel),
    /// and Status 3815 petrifaction hint/gaze.
    /// </summary>
    private sealed class AbsoluteAuthorityComponent : EncounterComponent
    {
        private const int MaxMarks = 8;
        private const float FlareDurationSec = 6.35f;
        private const float FlareRadiusYalms = 15f;
        private const float FlareStayOutsideRadiusYalms = 16f;
        private const float HeelDurationSec = 5.2f;
        private const float HeelStackRadiusYalms = 1.8f;
        private const float AccelStopLeadSec = 1.5f;
        private const float DefaultAccelEventSec = 15.0f;
        private const float GazeStopLeadSec = 2.0f;

        private struct MarkEntry
        {
            public ulong TargetId;
            public float EndSec;
        }

        private readonly MarkEntry[] _flares = new MarkEntry[MaxMarks];
        private int _flareCount;
        private readonly MarkEntry[] _heels = new MarkEntry[MaxMarks];
        private int _heelCount;

        private bool _accelActive;
        private float _accelEndSec;
        private bool _petriActive;
        private float _petriEndSec;

        public AbsoluteAuthorityComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_flares, 0, _flareCount);
            _flareCount = 0;
            Array.Clear(_heels, 0, _heelCount);
            _heelCount = 0;
            _accelActive = false;
            _accelEndSec = 0f;
            _petriActive = false;
            _petriEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityTick);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityRaid1);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityRaid2);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityKnock);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityVisual);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityFinish);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityPulse);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityFlare);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityHeelOk);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityHeelFail);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityStart);
            sink.RegisterOwnedHeadmarkerId(IconFlareBait);
            sink.RegisterOwnedHeadmarkerId(IconAuthorityHeel);
            sink.RegisterOwnedHeadmarkerId(IconAccelerationCountdown);
            sink.RegisterOwnedHeadmarkerId(IconPetrifactionCountdown);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            var resolvedId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (resolvedId == 0UL)
                return;

            if (iconId == IconFlareBait)
                UpsertMark(_flares, ref _flareCount, resolvedId, nowSec + FlareDurationSec);
            else if (iconId == IconAuthorityHeel)
                UpsertMark(_heels, ref _heelCount, resolvedId, nowSec + HeelDurationSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAbsoluteAuthorityFlare)
                RemoveMark(_flares, ref _flareCount, cast.TargetEntityId);
            else if (cast.ActionId is AidAbsoluteAuthorityHeelOk or AidAbsoluteAuthorityHeelFail)
                RemoveMark(_heels, ref _heelCount, cast.TargetEntityId);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsLocalPlayer)
                return;

            if (status.StatusId == SidAuthorityNoMovement)
            {
                _accelActive = true;
                _accelEndSec = nowSec + (status.RemainingSec > 0.05f ? status.RemainingSec : DefaultAccelEventSec);
            }
            else if (status.StatusId == SidAuthorityPetrifaction)
            {
                _petriActive = true;
                _petriEndSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsLocalPlayer)
                return;

            if (status.StatusId == SidAuthorityNoMovement)
                _accelActive = false;
            else if (status.StatusId == SidAuthorityPetrifaction)
                _petriActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            PruneMarks(_flares, ref _flareCount, world.NowSec, 0.35f);
            PruneMarks(_heels, ref _heelCount, world.NowSec, 0.35f);
            if (_accelActive && world.NowSec > _accelEndSec + 0.25f)
                _accelActive = false;
            if (_petriActive && world.NowSec > _petriEndSec + 0.25f)
                _petriActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

            // 1. Flare baits (HM 327 -> 39518): emit 15y circles for allied baits, StayOutside non-flare group for self.
            var selfHasFlare = false;
            var selfFlareEnd = 0f;
            for (var i = 0; i < _flareCount; i++)
            {
                ref readonly var f = ref _flares[i];
                if (f.TargetId == selfId)
                {
                    selfHasFlare = true;
                    selfFlareEnd = f.EndSec;
                    continue;
                }
                if (!world.TryFindActor(f.TargetId, out var tgt) || tgt.IsDead)
                    continue;

                var endSec = MathF.Max(world.NowSec + 0.15f, f.EndSec);
                var startSec = MathF.Max(world.NowSec, endSec - 0.5f);
                sink.SubmitHazard(HazardSpec.Circle(
                    tgt.PosXZ, FlareRadiusYalms, startSec, endSec,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: f.TargetId,
                    id: HazardSpec.InstanceId(AidAbsoluteAuthorityFlare, f.TargetId),
                    dangerWeight: 3.5f,
                    actionId: AidAbsoluteAuthorityFlare));
            }

            if (selfHasFlare)
            {
                var sumXZ = Vector2.Zero;
                var nonFlareCount = 0;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var ally = world.Party[i];
                    if (ally.EntityId == selfId || ally.IsDead || ContainsMark(_flares, _flareCount, ally.EntityId))
                        continue;
                    sumXZ += ally.PosXZ;
                    nonFlareCount++;
                }

                var groupCenter = nonFlareCount > 0 ? sumXZ / nonFlareCount : ArenaCenterXZ;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StayOutside,
                    TargetXZ = groupCenter,
                    RadiusYalms = FlareStayOutsideRadiusYalms,
                    TargetPartyMask = selfMask,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = MathF.Max(world.NowSec + 0.25f, selfFlareEnd),
                    IsMandatory = true
                });
            }
            else if (TryGetMarkEnd(_heels, _heelCount, selfId, out var selfHeelEnd))
            {
                // 2. Heel stack (HM 55 -> 39519/39520): move to nearest living non-flare ally.
                var bestDistSq = float.MaxValue;
                var bestAllyId = 0UL;
                var bestAllyPos = Vector2.Zero;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    var ally = world.Party[i];
                    if (ally.EntityId == selfId || ally.IsDead || ContainsMark(_flares, _flareCount, ally.EntityId))
                        continue;
                    var dSq = Vector2.DistanceSquared(world.Player.PosXZ, ally.PosXZ);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestAllyId = ally.EntityId;
                        bestAllyPos = ally.PosXZ;
                    }
                }

                if (bestAllyId != 0UL)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = bestAllyPos,
                        RadiusYalms = HeelStackRadiusYalms,
                        TargetEntityId = bestAllyId,
                        TargetPartyMask = selfMask,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = MathF.Max(world.NowSec + 0.25f, selfHeelEnd),
                        IsMandatory = true
                    });
                }
            }

            // 3. Delayed Status 4130 (NoMovement): only enforce stillness inside the final 1.5s.
            var hasAccelSnap = world.TryGetStatus(selfId, SidAuthorityNoMovement, out var accelSnap);
            if (hasAccelSnap || _accelActive)
            {
                var rem = hasAccelSnap && accelSnap.RemainingSec > 0.01f
                    ? accelSnap.RemainingSec
                    : MathF.Max(0f, _accelEndSec - world.NowSec);
                if (rem <= AccelStopLeadSec + 1e-3f)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Acceleration,
                        ActionId = SidAuthorityNoMovement,
                        OriginXZ = world.Player.PosXZ,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + MathF.Max(0.1f, rem),
                        TargetPartyMask = selfMask
                    });
                }
            }

            // 4. Status 3815 petrifaction mitigation hint + gaze avoidance toward allied carriers near resolve.
            if (_petriActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = SidAuthorityPetrifaction,
                    TargetEntityId = selfId,
                    TargetPartyMask = selfMask,
                    TriggerAtSec = MathF.Max(world.NowSec, _petriEndSec),
                    Severity = 3,
                    HintCode = "petrifaction_gaze"
                });
            }

            for (var i = 0; i < world.Party.Length; i++)
            {
                var ally = world.Party[i];
                if (ally.EntityId == selfId || ally.IsDead)
                    continue;
                if (!world.TryGetStatus(ally.EntityId, SidAuthorityPetrifaction, out var gazeSnap)
                    || gazeSnap.RemainingSec > GazeStopLeadSec)
                    continue;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Gaze,
                    ActionId = SidAuthorityPetrifaction,
                    SourceEntityId = ally.EntityId,
                    OriginXZ = ally.PosXZ,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + MathF.Max(0.1f, gazeSnap.RemainingSec),
                    TargetPartyMask = selfMask
                });
            }
        }

        private static void UpsertMark(MarkEntry[] arr, ref int count, ulong targetId, float endSec)
        {
            for (var i = 0; i < count; i++)
            {
                if (arr[i].TargetId == targetId)
                {
                    arr[i].EndSec = endSec;
                    return;
                }
            }
            if (count < arr.Length)
                arr[count++] = new MarkEntry { TargetId = targetId, EndSec = endSec };
        }

        private static void RemoveMark(MarkEntry[] arr, ref int count, ulong targetId)
        {
            if (targetId == 0UL)
                return;
            for (var i = count - 1; i >= 0; i--)
            {
                if (arr[i].TargetId == targetId)
                {
                    var rem = count - i - 1;
                    if (rem > 0)
                        Array.Copy(arr, i + 1, arr, i, rem);
                    arr[--count] = default;
                    return;
                }
            }
        }

        private static void PruneMarks(MarkEntry[] arr, ref int count, float nowSec, float graceSec)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (nowSec > arr[i].EndSec + graceSec)
                {
                    var rem = count - i - 1;
                    if (rem > 0)
                        Array.Copy(arr, i + 1, arr, i, rem);
                    arr[--count] = default;
                }
            }
        }

        private static bool ContainsMark(MarkEntry[] arr, int count, ulong targetId)
        {
            for (var i = 0; i < count; i++)
            {
                if (arr[i].TargetId == targetId)
                    return true;
            }
            return false;
        }

        private static bool TryGetMarkEnd(MarkEntry[] arr, int count, ulong targetId, out float endSec)
        {
            for (var i = 0; i < count; i++)
            {
                if (arr[i].TargetId == targetId)
                {
                    endSec = arr[i].EndSec;
                    return true;
                }
            }
            endSec = 0f;
            return false;
        }
    }

    private sealed class ArenaChangesComponent : EncounterComponent
    {
        private const ushort ModIdArena = 10;
        private const short ModPrioArena = 20;
        private static readonly ArenaBoundsSpec DefaultSquare = ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms);
        // Verified normal-mode Earth platform is a connected 24x16 rect (X in [88,112], Z in [86,102]), NOT ex71 split islands.
        private static readonly ArenaBoundsSpec EarthArena = ArenaBoundsSpec.Rect(new Vector2(100f, 94f), 12f, 8f);
        private static readonly ArenaBoundsSpec XArena = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(
        [
            [new Vector2(87.5f, 80f), new Vector2(112.5f, 80f), new Vector2(112.5f, 85f), new Vector2(87.5f, 85f)],
            [new Vector2(87.5f, 100f), new Vector2(112.5f, 100f), new Vector2(112.5f, 105f), new Vector2(87.5f, 105f)],
            MakeRotatedRect(new Vector2(100f, 92.5f), 15f, 2.5f, 45f * DegToRad),
            MakeRotatedRect(new Vector2(100f, 92.5f), 2.5f, 15f, 45f * DegToRad)
        ]));

        private bool _earthActive;

        public ArenaChangesComponent(EncounterModule module) : base(module) { }

        private static Vector2[] MakeRotatedRect(Vector2 center, float halfW, float halfL, float rad)
        {
            var (sin, cos) = MathF.SinCos(rad);
            var rx = new Vector2(cos, -sin) * halfW;
            var rz = new Vector2(sin, cos) * halfL;
            return [center - rx - rz, center + rx - rz, center + rx + rz, center - rx + rz];
        }

        public override void Reset()
        {
            _earthActive = false;
            Module.ClearArenaModifier(ModIdArena);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if ((mapEffect.Index == 0x01 && mapEffect.State == 0x00040004u)
                || (mapEffect.Index == 0x02 && mapEffect.State == 0x00080004u))
            {
                _earthActive = false;
                Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in DefaultSquare);
            }
            else if (mapEffect.State == 0x00020001u)
            {
                if (mapEffect.Index == 0x02)
                {
                    _earthActive = true;
                    Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in EarthArena);
                }
                else if (mapEffect.Index == 0x00 && !_earthActive)
                {
                    Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in XArena);
                }
            }
        }
    }
}
