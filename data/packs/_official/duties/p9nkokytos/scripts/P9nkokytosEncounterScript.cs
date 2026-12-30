using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P9nkokytos;

/// <summary>
/// Verified encounter script for Anabaseios: The Ninth Circle Normal ('p9nkokytos', T1147 / CFC 936).
/// Built from local Lumina geometry and FFLogs v2 normal kill logs (diff=100, 3 independent pulls).
/// Strictly isolated from p9skokytos savage-only IDs.
/// </summary>
public sealed class P9nkokytosEncounterScript : EcsEncounterModule
{
    public const string Key = "p9nkokytos";
    public const uint MapTerritoryId = 1147u;

    // Verified P9N Boss & Add OIDs (from FFLogs 8HBt2gqrGfzFwnJM#4 and CYdKcrbjN4W13Jfv#2).
    public const uint OidBoss = 0x3ED5u;          // 16085 Kokytos (Normal)
    public const uint OidComet = 0x3ED6u;         // 16086 Comet
    public const uint OidFireSphere = 0x3FCDu;    // 16333 Fire Sphere
    public const uint OidIceSphere = 0x3FCEu;     // 16334 Ice Sphere
    public const uint OidBileVoidzone = 2013313u; // Beastly Bile persistent puddle (6y)

    // Verified P9N core actions.
    public const uint AidGluttonysAugur = 33046u;        // Raidwide cast warning (5s)
    public const uint AidGluttonysAugurResolve = 33047u; // Raidwide resolve hit (ER=60)
    public const uint AidFireSmall = 33054u;             // Spread (7s, ER=6, HM 452)
    public const uint AidBlizzardLarge = 33055u;         // Donut (7s, 30/14, Omen 488)
    public const uint AidFireLarge = 33056u;             // Spread (7s, ER=12, HM 453)
    public const uint AidBlizzardSmall = 33057u;         // Donut (7s, 30/8, Omen 489)
    public const uint AidArchaicRockbreakerCenter = 33064u; // Center circle (5s, ER=6, Omen 109)
    public const uint AidShockwave = 33065u;             // Raidwide after 33064 (ER=60)
    public const uint AidArchaicRockbreakerWave = 33066u;   // Expanding rock circles (7s, ER=8, Omen 1)
    public const uint AidArchaicDemolish = 33072u;      // Dual stack (8.5s, ER=6, HM 100)
    public const uint AidAscendantFist = 33073u;         // Single tankbuster (5s, HM 218)
    public const uint AidCharybdis = 33075u;             // Spread (8s, ER=6, HM 101)
    public const uint AidCometImpact = 33077u;           // Comet proximity (8s, ER=60, core 15y, Omen 152)
    public const uint AidCometBurst = 33078u;            // Comet explosion (6s, ER=10, Omen 1)
    public const uint AidBeastlyLeapResolve = 33079u;    // Proximity raidwide resolve (ER=60)
    public const uint AidBeastlyRoar = 33080u;           // Raidwide + radial knockback 10y (4s, Omen 203)
    public const uint AidGluttonousRampage = 33081u;     // Dual tankbuster warning (8s, HM 314, TH 57/1)
    public const uint AidGluttonousBite = 33082u;        // Dual tankbuster hits (instant, 2 tanks)
    public const uint AidEclipticMeteorWarning = 33083u; // Ecliptic Meteor warning (7s)
    public const uint AidBeastlyBile = 33086u;           // Spread dropping 6y voidzone (7s, ER=6, HM 375)
    public const uint AidPulverizingPounce = 33087u;     // Party stack (5s, ER=6, HM 161)
    public const uint AidGlobalSpell = 33089u;           // Raidwide cast warning (6s)
    public const uint AidGlobalSpellResolve = 33090u;    // Raidwide resolve hit (ER=60)
    public const uint AidBeastlyLeapProximity = 33094u;  // Proximity drop (13s, ER=60, core 15y, Omen 152)
    public const uint AidEclipticMeteorResolve = 33160u; // Shared P9N/P9S Ecliptic Meteor resolve (1s, 3/3 P9N logs)
    public const uint AidFireOrbSmall = 34530u;          // Sphere explosion (7s, ER=8, no Omen)
    public const uint AidFireOrbLarge = 34531u;          // Sphere explosion (7s, ER=16, no Omen)
    public const uint AidIceOrbSmall = 34532u;           // Sphere shatter (7s, ER=8, no Omen)
    public const uint AidIceOrbLarge = 34533u;           // Sphere shatter (7s, ER=16, no Omen)

    // Verified Headmarker & Tether IDs (from FFLogs 8HBt2gqrGfzFwnJM#4 & CYdKcrbjN4W13Jfv#2).
    public const uint IconArchaicDemolish = 100u;     // 0x0064 -> 33072 dual stack
    public const uint IconCharybdis = 101u;           // 0x0065 -> 33075 spread
    public const uint IconPulverizingPounce = 161u;   // 0x00A1 -> 33087 party stack
    public const uint IconAscendantFistTb = 218u;     // 0x00DA -> 33073 single tankbuster
    public const uint IconGluttonousRampageTb = 314u; // 0x013A -> 33081/33082 dual tankbuster
    public const uint IconBeastlyBile = 375u;         // 0x0177 -> 33086 voidzone spread
    public const uint IconFireSmall = 452u;           // 0x01C4 -> 33054 fire spread (6y)
    public const uint IconFireLarge = 453u;           // 0x01C5 -> 33056 fire spread (12y)

    public const uint TetherGluttonousFollowup = 1u;  // 0x0001 -> tank re-acquire/charge tether during 33081/33082
    public const uint TetherGluttonousPrey = 57u;     // 0x0039 -> tank prey tether paired with HM 314

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P9nkokytosEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Circular arena r=20 verified by both FFLogs live envelopes (hw=17.17..17.91, hl=17.00..17.02).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidComet, 6, isBoss: false);
        b.Oid(OidFireSphere, 5, isBoss: false);
        b.Oid(OidIceSphere, 5, isBoss: false);

        // Explicit Lumina cast durations (avoiding SimpleAoe 4.0s default truncation).
        // Omen-telegraphed actions 33070 (Omen 107), 33098 (Omen 220), and 34599-34602 (Omen 493-496)
        // are intentionally left out of ownership so AutoHazardSensor handles them natively.
        b.SimpleAoe(AidIceOrbLarge, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidIceOrbSmall, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidFireOrbLarge, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidFireOrbSmall, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidCometBurst, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidCometImpact, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.0f);
        b.SimpleAoe(AidBeastlyLeapProximity, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 13.0f);
        b.SimpleAoe(AidArchaicRockbreakerWave, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidArchaicRockbreakerCenter, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBlizzardLarge, HazardShape.Donut, 30f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidBlizzardSmall, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);

        // Tankbusters and Raidwides.
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidAscendantFist, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidGluttonousRampage, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidGluttonousBite, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidGluttonysAugur, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidGluttonysAugurResolve, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidShockwave, statusId: 0u, severity: 2, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBeastlyLeapResolve, statusId: 0u, severity: 3, hintCode: "proximity_aoe");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBeastlyRoar, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEclipticMeteorWarning, statusId: 0u, severity: 5, hintCode: "ecliptic_meteor");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEclipticMeteorResolve, statusId: 0u, severity: 5, hintCode: "ecliptic_meteor");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidGlobalSpell, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidGlobalSpellResolve, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Stacks with paired verified headmarkers and exact Lumina cast durations.
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidPulverizingPounce, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: IconPulverizingPounce, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidArchaicDemolish, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: IconArchaicDemolish, defaultDurationSec: 8.5f));

        // Spreads with paired verified headmarkers and exact Lumina cast durations.
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidBeastlyBile, 6f, suppressHeadmarkerId: IconBeastlyBile, defaultDurationSec: 7.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidCharybdis, 6f, suppressHeadmarkerId: IconCharybdis, defaultDurationSec: 8.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidFireLarge, 12f, suppressHeadmarkerId: IconFireLarge, defaultDurationSec: 7.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidFireSmall, 6f, suppressHeadmarkerId: IconFireSmall, defaultDurationSec: 7.0f));

        // Persistent Beastly Bile puddle tracked directly via spawned EventObj 2013313.
        ActivatePersistentComponent(new VoidzoneComponent(
            this, 6f, entityDataId: OidBileVoidzone, dropActionId: 0u));

        // Beastly Roar radial knockback (10y).
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidBeastlyRoar, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));

        // Gluttonous Rampage prey tether (57 -> stretch away from Boss during 33081/33082).
        ActivatePersistentComponent(new TetherComponent(
            this, TetherGluttonousPrey, TetherMechanicKind.StretchTether,
            distanceYalms: 18f, durationSec: 12f, actionId: AidGluttonousRampage));

        // Explicit ownership for CombatHint IDs, non-hazard cast shells, TB headmarkers (218/314), and follow-up tether (1).
        ActivatePersistentComponent(new KokytosOwnershipComponent(this));
    }

    /// <summary>
    /// Explicitly owns CombatHint action IDs, non-hazard cast shells, tankbuster headmarkers (218/314),
    /// and the follow-up tank tether (1). Clean Omen actions (33070, 33098, 34599-34602) stay unowned for AutoHazardSensor.
    /// </summary>
    private sealed class KokytosOwnershipComponent : EncounterComponent
    {
        public KokytosOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // CombatHint action IDs (CombatHintsComponent does not auto-register Mitigation visual IDs).
            sink.RegisterOwnedActionId(AidGluttonysAugur);
            sink.RegisterOwnedActionId(AidGluttonysAugurResolve);
            sink.RegisterOwnedActionId(AidShockwave);
            sink.RegisterOwnedActionId(AidAscendantFist);
            sink.RegisterOwnedActionId(AidBeastlyLeapResolve);
            sink.RegisterOwnedActionId(AidGluttonousBite);
            sink.RegisterOwnedActionId(AidEclipticMeteorWarning);
            sink.RegisterOwnedActionId(AidGlobalSpell);
            sink.RegisterOwnedActionId(AidGlobalSpellResolve);
            sink.RegisterOwnedActionId(AidEclipticMeteorResolve);

            // Non-hazard cast shells and instant resolve helpers verified across P9N live logs.
            sink.RegisterOwnedActionId(33048u); // Soul Surge / Devour Soul phase switch shell
            sink.RegisterOwnedActionId(33049u); // Devour Soul phase switch shell
            sink.RegisterOwnedActionId(33050u); // Devour Soul phase switch shell
            sink.RegisterOwnedActionId(33053u); // Dualspell cast shell
            sink.RegisterOwnedActionId(33058u); // Dualspell visual fire shell
            sink.RegisterOwnedActionId(33059u); // Dualspell visual ice shell
            sink.RegisterOwnedActionId(33060u); // Soul release shell
            sink.RegisterOwnedActionId(33061u); // Soul release shell
            sink.RegisterOwnedActionId(33062u); // Soul release shell
            sink.RegisterOwnedActionId(33068u); // Swinging Kick follow-up resolve after 33098 (0 dmg in logs; inner radius unverified)
            sink.RegisterOwnedActionId(33071u); // Archaic Demolish boss cast shell paired with 33072
            sink.RegisterOwnedActionId(33074u); // Charybdis boss cast shell paired with 33075
            sink.RegisterOwnedActionId(33076u); // Comet boss cast shell paired with 33077
            sink.RegisterOwnedActionId(33084u); // Ecliptic Meteor helper shell paired with 33160
            sink.RegisterOwnedActionId(33085u); // Beastly Bile boss shell (2s prior to 33086 resolve)
            sink.RegisterOwnedActionId(33091u); // Cracked comet burst shell
            sink.RegisterOwnedActionId(33092u); // Phase transition shell
            sink.RegisterOwnedActionId(33102u); // Fire boss cast shell paired with 33056
            sink.RegisterOwnedActionId(33103u); // Blizzard boss cast shell paired with 33057
            sink.RegisterOwnedActionId(34529u); // Fire/Ice summoning boss cast shell

            // Tankbuster headmarkers and follow-up charge tether.
            sink.RegisterOwnedHeadmarkerId(IconAscendantFistTb);
            sink.RegisterOwnedHeadmarkerId(IconGluttonousRampageTb);
            sink.RegisterOwnedTetherId(TetherGluttonousFollowup);
        }
    }
}
