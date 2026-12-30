using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O12nomegamf;

/// <summary>
/// Encounter script for Alphascape V4.0 (o12nomegamf, Territory 801, CFC 590).
/// Verified against 3 CN FFLogs v2 clears (Zone 24 / Enc 59 / diff=100), Lumina action tables, and bg.lgb/planmap.lgb.
/// </summary>
public sealed class O12nomegamfEncounterScript : EcsEncounterModule
{
    public const string Key = "o12nomegamf";
    public const uint MapTerritoryId = 801u;

    // Actor OIDs (verified in 3/3 FFLogs clears).
    public const uint OidOmegaM = 0x247Bu;        // 9339 Omega-M
    public const uint OidOmegaF = 0x247Cu;        // 9340 Omega-F
    public const uint OidVisualHelper = 0x18D6u;  // 6358 Visual helper caster (13085, 13088)

    // Action IDs (strictly O12N: 13041..13094, 13202..13205, 13516; O12S 13040, 13060, 13095..13165, 13195..13201, 13207+ excluded).
    public const uint AidDischarger = 13046u;          // instant, CT=2, ER=100 raidwide
    public const uint AidSwordAction = 13055u;         // 4.0s, CT=2, ER=10, Omen=1
    public const uint AidShieldComboG = 13056u;        // 4.0s, CT=10, ER=40 donut, Omen=211
    public const uint AidBlizzardIII = 13059u;         // 3.0s, CT=11, ER=40, XA=10 cross, Omen=188
    public const uint AidBladeComboBA = 13062u;        // 3.0s, CT=12, ER=80, XA=36 rect, Omen=2
    public const uint AidBladeComboBB = 13063u;        // 3.0s, CT=12, ER=80, XA=36 rect, Omen=2
    public const uint AidFloodlight = 13065u;          // 3.0s, CT=2, ER=6, targetArea=true, Omen=1
    public const uint AidSpotlightA = 13066u;          // 5.0s, CT=2, ER=6 stack (HM 62)
    public const uint AidSuperliminalFire = 13070u;    // 5.0s, CT=2, ER=5 spread (HM 96)
    public const uint AidSolarRayA = 13071u;           // 5.0s, CT=1 tankbuster
    public const uint AidSolarRayB = 13072u;           // 5.0s, CT=1 tankbuster
    public const uint AidLaserShowerA = 13073u;        // 4.0s, CT=2, ER=100 raidwide
    public const uint AidLaserShowerB = 13074u;        // 4.0s, CT=2, ER=100 raidwide
    public const uint AidElectricSlideStack = 13075u;  // instant, CT=2, ER=6 stack (HM 62)
    public const uint AidRush = 13076u;                // instant, CT=2, ER=6 solo hit (HM 139)
    public const uint AidLaserShowerPhase = 13079u;    // 55.0s, CT=2, ER=100 raidwide/mitigation
    public const uint AidSpotlightB = 13082u;          // 5.0s, CT=2, ER=6 stack (HM 62)
    public const uint AidCosmoMemoryM = 13083u;        // 5.0s, CT=1 raidwide shell
    public const uint AidCosmoMemoryF = 13084u;        // 5.0s, CT=1 raidwide shell
    public const uint AidCosmoMemoryHit = 13085u;      // 1.2s, CT=2, ER=100 raidwide hit
    public const uint AidOpticalLaserF = 13088u;       // 5.0s, CT=12, ER=100, XA=16 rect, Omen=2
    public const uint AidBladeDanceA = 13089u;         // 5.0s, CT=1 tankbuster
    public const uint AidBladeDanceB = 13090u;         // 5.0s, CT=1 tankbuster
    public const uint AidSagittariusArrow = 13091u;    // 5.0s, CT=12, ER=100, XA=10 rect, Omen=2
    public const uint AidMeteor = 13093u;              // 5.0s, CT=2, ER=100 proximity bait (HM 87, helper caster)
    public const uint AidDefenseProgramM = 13202u;     // 3.0s, CT=2, ER=100
    public const uint AidDefenseProgramF = 13203u;     // 3.0s, CT=2, ER=100

    // Headmarker, Tether & Status IDs (all verified in 3/3 FFLogs clears).
    public const uint IconStack = 62u;                 // 0x003E -> 13066/13082/13075 (5.1..5.6s)
    public const uint IconMeteor = 87u;                // 0x0057 -> 13093 (5.0s cast, dual tank proximity)
    public const uint IconSpread = 96u;                // 0x0060 -> 13070 (5.0s cast / 5.6s dmg)
    public const uint IconRush = 139u;                 // 0x008B -> 13076 (5.1s cast / 5.8s dmg)
    public const uint TetherResonance = 12u;           // 0x000C Omega-M -> Omega-F resonance link
    public const uint StatusDefenseProgramM = 1660u;   // Invulnerable to attacks against Omega-M
    public const uint StatusDefenseProgramF = 1661u;   // Invulnerable to attacks against Omega-F

    // Arena verified via bg.lgb z3of_a1_flo01/02.mdl (hw=20,hl=20) and 3/3 FFLogs player envelopes (maxR=17.97..19.26, beyond20.1=0).
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O12nomegamfEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidOmegaM, 10, isBoss: true);
        b.Oid(OidOmegaF, 11, isBoss: true);
        b.Oid(OidVisualHelper, 12, isBoss: false);

        // Explicit Lumina cast durations (fixes old default 4.0s errors on 3.0s and 5.0s casts).
        b.SimpleAoe(AidSagittariusArrow, HazardShape.Rect, 100f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidOpticalLaserF, HazardShape.Rect, 100f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidShieldComboG, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidBladeComboBB, HazardShape.Rect, 80f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidBladeComboBA, HazardShape.Rect, 80f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidBlizzardIII, HazardShape.Cross, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidSwordAction, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidFloodlight, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);

        b.CombatHint(CombatHintKind.Mitigation, actionId: AidLaserShowerPhase, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDischarger, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLaserShowerA, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLaserShowerB, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLaserShowerPhase, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDefenseProgramM, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDefenseProgramF, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCosmoMemoryM, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCosmoMemoryF, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCosmoMemoryHit, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidSolarRayA, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidSolarRayB, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidBladeDanceA, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidBladeDanceB, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Circle, 10f, 0f, actionId: AidMeteor, iconId: IconMeteor,
            tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.2f));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidSuperliminalFire, 5f, suppressHeadmarkerId: IconSpread, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconRush, 6f, durationSec: 5.5f, clearActionId: AidRush));
        ActivatePersistentComponent(new OmegaStackComponent(this));
        ActivatePersistentComponent(new InvincibleStatusComponent(this, StatusDefenseProgramM, "defense_program_m"));
        ActivatePersistentComponent(new InvincibleStatusComponent(this, StatusDefenseProgramF, "defense_program_f"));
        ActivatePersistentComponent(new OmegaOwnershipComponent(this));
    }

    /// <summary>
    /// Handles HM 62 party stacks across all three O12N resolves (13066, 13082 cast and 13075 instant Electric Slide).
    /// Zero allocations, clears immediately on any matching EventCast.
    /// </summary>
    private sealed class OmegaStackComponent : EncounterComponent
    {
        private const float StackRadiusYalms = 6f;
        private const float DefaultDurationSec = 5.5f;

        private ulong _targetId;
        private float _startSec;
        private float _endSec;

        public OmegaStackComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _targetId = 0UL;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconStack);
            sink.RegisterOwnedActionId(AidSpotlightA);
            sink.RegisterOwnedActionId(AidSpotlightB);
            sink.RegisterOwnedActionId(AidElectricSlideStack);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconStack || targetEntityId == 0UL)
                return;
            _targetId = targetEntityId;
            _startSec = nowSec;
            _endSec = nowSec + DefaultDurationSec;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSpotlightA && cast.ActionId != AidSpotlightB)
                return;
            var tgt = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            if (tgt == 0UL)
                return;
            _targetId = tgt;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSpotlightA || cast.ActionId == AidSpotlightB || cast.ActionId == AidElectricSlideStack)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_targetId != 0UL && world.NowSec > _endSec + 1.0f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_targetId == 0UL)
                return;

            Vector2 pos;
            if (_targetId == world.Player.EntityId)
            {
                if (world.Player.IsDead)
                    return;
                pos = world.Player.PosXZ;
            }
            else if (world.TryFindActor(_targetId, out var target) && !target.IsDead)
            {
                pos = target.PosXZ;
            }
            else
            {
                return;
            }

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = pos,
                RadiusYalms = MathF.Max(1f, StackRadiusYalms * 0.8f),
                TargetEntityId = _targetId,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 5f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = true,
                IsPartyStack = true
            });
        }
    }

    /// <summary>
    /// Registers verified non-hazard O12N cast shells/instant echoes and Resonance tether 12
    /// (suppresses spurious 2y AutoHazardSensor capsule wall between Omega-M and Omega-F).
    /// </summary>
    private sealed class OmegaOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedActionIds =
        [
            13041u, 13042u, 13043u, 13044u, 13045u, 13047u, 13048u, 13049u, 13050u,
            13051u, 13052u, 13053u, 13054u, 13057u, 13058u, 13061u, 13064u,
            13067u, 13068u, 13069u, 13078u, 13080u, 13081u, 13086u, 13087u, 13092u,
            13204u, 13205u, 13516u
        ];

        public OmegaOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedActionIds.Length; i++)
                sink.RegisterOwnedActionId(OwnedActionIds[i]);
            sink.RegisterOwnedTetherId(TetherResonance);
        }
    }
}
