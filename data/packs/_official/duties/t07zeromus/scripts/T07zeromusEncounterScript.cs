using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07zeromus;

/// <summary>
/// Hand-verified encounter script for The Abyssal Fracture Normal ('t07zeromus', T1168 / CFC 964).
/// Built from Lumina geometry (35566-35642, 36131-36147, status 2657), existing CFC 964 anchors,
/// and community cross-checks. Adds missing no-Omen Chasmic Nails cones (35628-35632),
/// Dark Matter tankbuster hint (35638/35639), Nostalgia 7-hit raidwide hints (35612-35618),
/// Abyssal Nox heal check (35592), exact 5.0s Flow rect (35606), Flare tower (35603, Omen 453),
/// and leaves Omen-backed casts to AutoHazardSensor.
/// Zero EX-exclusive IDs (ex7zeromus).
/// </summary>
public sealed class T07zeromusEncounterScript : EcsEncounterModule
{
    public const string Key = "t07zeromus";
    public const uint MapTerritoryId = 1168u;

    // Verified Normal boss OID (metadata.json primaryActorOid=16462; zero EX OIDs).
    public const uint OidBoss = 0x404Eu;
    public const uint OidVoidBioBubble = 16556u;

    // Verified Normal ActionIds (Lumina 35566-35642, 36131-36147; zero ex7zeromus IDs).
    public const uint AidSableThreadShell = 35566u;
    public const uint AidSableThreadCharge = 35570u;   // 60x6y line stack wild charge (0s, Omen=0)
    public const uint AidFracturedShell1 = 35571u;
    public const uint AidFracturedShell2 = 35572u;
    public const uint AidFracturedHit = 35574u;
    public const uint AidAbyssalNoxCast = 35575u;      // Raidwide -> 1 HP + Doom
    public const uint AidVisceralShell1 = 35579u;
    public const uint AidVisceralShell2 = 35582u;
    public const uint AidBigBang = 35587u;             // Raidwide (10s)
    public const uint AidBigCrunch = 35588u;           // Raidwide (10s)
    public const uint AidAbyssalNoxResolve = 35592u;   // 1 HP + Doom heal check (ER=60, 0s)
    public const uint AidMeteorImpactShell = 35595u;
    public const uint AidMeteorImpactProx = 35601u;    // Proximity AoE (Omen 152, ER=40)
    public const uint AidFlareShell = 35602u;          // Flare tower shell (7s)
    public const uint AidFlareTower = 35603u;          // Shared tower (ER=5, 8s, Omen=453)
    public const uint AidProminenceSpine = 35606u;     // No-Omen 60x5y rect (5.0s)
    public const uint AidVoidBioShell = 35607u;
    public const uint AidDimensionalSurge = 35609u;    // Raidwide (6s)
    public const uint AidNostalgiaShell = 35610u;      // Multi-hit raidwide shell (5s)
    public const uint AidNostalgiaSubShell = 35611u;
    public const uint AidNostalgiaBury1 = 35612u;
    public const uint AidNostalgiaBury2 = 35613u;
    public const uint AidNostalgiaBury3 = 35614u;
    public const uint AidNostalgiaBury4 = 35615u;
    public const uint AidNostalgiaRoar1 = 35616u;
    public const uint AidNostalgiaRoar2 = 35617u;
    public const uint AidNostalgiaPrimalRoar = 35618u;
    public const uint AidChasmicNailsShell = 35622u;
    public const uint AidChasmicNailsTele1 = 35623u;   // Omen 520 40-deg telegraph (owned to avoid duplicate cone)
    public const uint AidChasmicNailsTele2 = 35624u;
    public const uint AidChasmicNailsTele3 = 35625u;
    public const uint AidChasmicNailsTele4 = 35626u;
    public const uint AidChasmicNailsTele5 = 35627u;
    public const uint AidChasmicNailsHit1 = 35628u;    // No-Omen 60y 40-deg cone (7.7s)
    public const uint AidChasmicNailsHit2 = 35629u;    // No-Omen 60y 40-deg cone (8.4s)
    public const uint AidChasmicNailsHit3 = 35630u;    // No-Omen 60y 40-deg cone (9.1s)
    public const uint AidChasmicNailsHit4 = 35631u;    // No-Omen 60y 40-deg cone (9.8s)
    public const uint AidChasmicNailsHit5 = 35632u;    // No-Omen 60y 40-deg cone (10.5s)
    public const uint AidDarkMatterShell = 35638u;     // Tankbuster shell (4s)
    public const uint AidDarkMatterHit = 35639u;       // Tankbuster resolve (ER=8, 0s)
    public const uint AidNoxFirst = 36137u;            // Chasing AoE first hit (10y)
    public const uint AidNoxRepeat = 36131u;           // Chasing AoE repeat hit (10y)

    // Verified Normal icon and status IDs.
    public const uint IconNoxChasing = 197u;
    public const uint SidAccelerationBomb = 2657u;

    private const float ChasmicNailHalfAngleRad = 0.349066f; // 40 deg / 2

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07zeromusEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Omen-backed casts (35573, 35578, 35580, 35581, 35583, 35584, 35586, 35589, 35633, 35634,
        // 35635, 35637, 36134, 36144, 36147) are intentionally left to AutoHazardSensor
        // (eliminating wrong 4.0s default durations on 5.7-16s casts).
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.StayMoveStatus(SidAccelerationBomb, StatusFactPolarity.Pyretic);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAbyssalNoxCast, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.HealCheck, actionId: AidAbyssalNoxResolve, statusId: 0u, severity: 4, hintCode: "abyssal_nox_heal");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBigBang, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBigCrunch, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMeteorImpactProx, statusId: 0u, severity: 3, hintCode: "proximity_aoe");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFlareShell, statusId: 0u, severity: 3, hintCode: "flare_tower");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDimensionalSurge, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidNostalgiaShell, statusId: 0u, severity: 4, hintCode: "nostalgia");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidNostalgiaBury1, statusId: 0u, severity: 3, hintCode: "nostalgia_bury");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidNostalgiaBury2, statusId: 0u, severity: 3, hintCode: "nostalgia_bury");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidNostalgiaBury3, statusId: 0u, severity: 3, hintCode: "nostalgia_bury");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidNostalgiaBury4, statusId: 0u, severity: 3, hintCode: "nostalgia_bury");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidNostalgiaRoar1, statusId: 0u, severity: 4, hintCode: "nostalgia_roar");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidNostalgiaRoar2, statusId: 0u, severity: 4, hintCode: "nostalgia_roar");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidNostalgiaPrimalRoar, statusId: 0u, severity: 4, hintCode: "nostalgia_primal_roar");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidDarkMatterShell, statusId: 0u, severity: 4, hintCode: "dark_matter");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Prominence Spine: no-Omen 60x5y rect (exact 5.0s Lumina duration).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidProminenceSpine, HazardShape.Rect, 60f, 5f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));

        // Chasmic Nails: 5 staggered no-Omen 40-deg cones (Lumina 7.7/8.4/9.1/9.8/10.5s, Omen 520=40 deg).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidChasmicNailsHit1, HazardShape.Cone, 60f, ChasmicNailHalfAngleRad, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.7f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidChasmicNailsHit2, HazardShape.Cone, 60f, ChasmicNailHalfAngleRad, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.4f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidChasmicNailsHit3, HazardShape.Cone, 60f, ChasmicNailHalfAngleRad, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9.1f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidChasmicNailsHit4, HazardShape.Cone, 60f, ChasmicNailHalfAngleRad, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9.8f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidChasmicNailsHit5, HazardShape.Cone, 60f, ChasmicNailHalfAngleRad, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10.5f));

        // Nox chasing AoE (10y, 1.55s interval, 3 hits, icon 197).
        ActivatePersistentComponent(new ChasingAoeComponent(
            this, AidNoxFirst, AidNoxRepeat, 10f,
            intervalSec: 1.55f, numHits: 3, iconId: IconNoxChasing, tetherId: 0u,
            initialDelaySec: 0f, moveDistanceYalms: 2.5f, shape: HazardShape.Circle, param2: 0f));

        // Flare shared tower (5y, Omen 453:share_trap01k1).
        ActivatePersistentComponent(new TowerComponent(
            this, AidFlareTower, defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 8));

        // Void Bio toxic bubbles.
        ActivatePersistentComponent(new VoidzoneComponent(this, 2.2f, entityDataId: OidVoidBioBubble, dropActionId: 0u));

        // Sable Thread line stack wild charge (60x6y).
        var sableCharge = new WildChargeComponent(this, AidSableThreadCharge, 6f, lengthYalms: 60f, iconId: 0u);
        sableCharge.SetPlayerRole(0, WildChargePlayerRole.Target);
        sableCharge.SetPlayerRole(1, WildChargePlayerRole.Share);
        ActivatePersistentComponent(sableCharge);

        ActivatePersistentComponent(new ZeromusOwnershipComponent(this));
    }

    private sealed class ZeromusOwnershipComponent : EncounterComponent
    {
        public ZeromusOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSableThreadShell);
            sink.RegisterOwnedActionId(AidFracturedShell1);
            sink.RegisterOwnedActionId(AidFracturedShell2);
            sink.RegisterOwnedActionId(AidFracturedHit);
            sink.RegisterOwnedActionId(AidVisceralShell1);
            sink.RegisterOwnedActionId(AidVisceralShell2);
            sink.RegisterOwnedActionId(AidMeteorImpactShell);
            sink.RegisterOwnedActionId(AidVoidBioShell);
            sink.RegisterOwnedActionId(AidNostalgiaSubShell);
            sink.RegisterOwnedActionId(AidChasmicNailsShell);
            sink.RegisterOwnedActionId(AidChasmicNailsTele1);
            sink.RegisterOwnedActionId(AidChasmicNailsTele2);
            sink.RegisterOwnedActionId(AidChasmicNailsTele3);
            sink.RegisterOwnedActionId(AidChasmicNailsTele4);
            sink.RegisterOwnedActionId(AidChasmicNailsTele5);
            sink.RegisterOwnedActionId(AidDarkMatterHit);
        }
    }
}
