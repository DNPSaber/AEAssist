using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E12edenspromise;

/// <summary>
/// Verified ECS encounter script for Eden's Promise: Eternity Normal ('e12edenspromise', T945 / CFC 758).
/// Built from offline Lumina geometry, planmap.lgb, and 3 independent FFLogs v2 normal kill logs (diff=100).
/// Strictly isolated from E12S savage-only IDs (22668+).
/// </summary>
public sealed class E12edenspromiseEncounterScript : EcsEncounterModule
{
    public const string Key = "e12edenspromise";
    public const uint MapTerritoryId = 945u;

    // Verified E12N actors (3/3 FFLogs normal kills).
    public const uint OidBoss = 0x308Du;             // 12429 Eden's Promise (Normal)
    public const uint OidBossAdd = 0x308Eu;          // 12430 Eden's Promise helper
    public const uint OidBombBoulder = 0x308Fu;      // 12431 bomb boulder (22637, 10y)
    public const uint OidTitanicBomb = 0x3090u;      // 12432 titanic bomb boulder (22639, 22y)
    public const uint OidLissomSculpture = 0x3091u;  // 12433 lissom sculpture (adds priority, 22661)
    public const uint OidChiseledSculpture = 0x3092u;// 12434 chiseled sculpture (adds priority, 22665)
    public const uint OidBeastlySculpture = 0x3093u; // 12435 beastly sculpture (adds priority, 22667)

    // Verified E12N hazardous and hint actions.
    public const uint AidTempCurrentStored = 20013u;     // 7.0s, Rect 40x40 (Leviathan stored)
    public const uint AidFlameflowStored = 20014u;       // 7.0s, Cone 40y 150 deg (Ifrit stored)
    public const uint AidFierceTempestStored = 20015u;   // 7.0s, Cone 40y 45 deg (Garuda stored)
    public const uint AidJudgmentJoltStored = 20016u;    // 7.0s, Circle 10y (Ramuh stored)
    public const uint AidTempCurrent = 22620u;           // 7.0s, Rect 40x40 (Leviathan)
    public const uint AidFlameflow = 22621u;             // 7.0s, Cone 40y 150 deg (Ifrit)
    public const uint AidFierceTempest = 22622u;         // 7.0s, Cone 40y 45 deg (Garuda)
    public const uint AidJudgmentJolt = 22623u;          // 7.0s, Circle 10y (Ramuh)
    public const uint AidDiamondDust = 22628u;           // 5.0s, Raidwide + applies Thin Ice (911)
    public const uint AidShivaCenterIce = 22630u;        // 6.0s, Circle 20y (Omen 119)
    public const uint AidIcicleFirst = 22631u;           // 5.0s, Spread 5y (HM 96)
    public const uint AidDriftIceStack = 22632u;         // 5.0s, Stack 6y (Shiva)
    public const uint AidIcicleSecond = 22633u;          // 5.0s, Spread 5y (HM 96)
    public const uint AidEarthenFury = 22634u;           // 5.0s, Raidwide
    public const uint AidBombExplosionSmall = 22637u;    // 6.0s, Circle 10y
    public const uint AidBombExplosionLarge = 22639u;    // 6.0s, Circle 22y (72-78k unmitigated)
    public const uint AidWeightOfEarthStack = 22640u;    // 5.0s, Stack 6y (Titan)
    public const uint AidMaleficium = 22642u;            // 4.0s, Raidwide
    public const uint AidFormlessJudgment = 22643u;      // 5.0s, Dual Tankbuster (HM 218)
    public const uint AidRapturousReachLeft = 22647u;    // 5.0s, Cone 40y 210 deg (Omen 128)
    public const uint AidRapturousReachRight = 22648u;   // 5.0s, Cone 40y 210 deg (Omen 128)
    public const uint AidParadiseLost = 22655u;          // 7.0s, Raidwide
    public const uint AidEarthShaker = 22661u;           // 3.0s, Cone 60y 30 deg (HM 40, source 12433)
    public const uint AidPalmOfPartingKb = 22665u;       // 5.5s, Directional knockback 15y (Omen 229)
    public const uint AidLaserEyeKb = 22667u;            // 6.5s, Radial knockback 12y (Omen 203)

    // Verified E12N headmarkers (HM 62 is intentionally left to AutoHazardSensor universal stack for adds 22662).
    public const uint IconEarthShaker = 40u;        // 0x0028 -> 22661
    public const uint IconIcicleSpread = 96u;       // 0x0060 -> 22631 / 22633 (36 hits / 3 pulls)
    public const uint IconFormlessJudgment = 218u;  // 0x00DA -> 22643 dual TB (16 hits / 3 pulls)

    // Verified E12N status (Diamond Dust floor ice).
    public const uint StatusThinIce = 911u;

    // Verified E12N NPC-to-NPC tethers (suppresses generic 2y capsule wall noise).
    public const uint TetherAdds = 17u; // 0x0011 -> 12434 -> 12439

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E12edenspromiseEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(71.305f, -23.178f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Phase 1 arena center (71.305, -23.178), r=20 matches planmap.lgb LVD_maprange_01 (71.33, -23.18).
        // Phase 2 adds platforms and Phase 3 (0, -75) are documented in evidence pending combat-log-v1 transition flags.
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(71.305f, -23.178f), 20f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidBossAdd, 5, isBoss: false);
        b.Oid(OidBombBoulder, 6, isBoss: false);
        b.Oid(OidTitanicBomb, 7, isBoss: false);
        b.Oid(OidLissomSculpture, 9, isBoss: false);
        b.Oid(OidChiseledSculpture, 9, isBoss: false);
        b.Oid(OidBeastlySculpture, 9, isBoss: false);

        // Explicit Lumina cast durations (fixing SimpleAoe 4.0s default truncation).
        // Action 22660 (Omen 129, 8s line 40x6) is intentionally left unowned for AutoHazardSensor.
        b.SimpleAoe(AidShivaCenterIce, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidBombExplosionLarge, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidBombExplosionSmall, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidRapturousReachRight, HazardShape.Cone, 40f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidRapturousReachLeft, HazardShape.Cone, 40f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidFierceTempest, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidFierceTempestStored, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidFlameflow, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidFlameflowStored, HazardShape.Cone, 40f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidTempCurrent, HazardShape.Rect, 40f, 40f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidTempCurrentStored, HazardShape.Rect, 40f, 40f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidJudgmentJolt, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidJudgmentJoltStored, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);

        // Raidwides and Tankbuster hints.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiamondDust, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEarthenFury, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidParadiseLost, statusId: 0u, severity: 4, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidFormlessJudgment, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidMaleficium, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(
            this, [OidLissomSculpture, OidChiseledSculpture, OidBeastlySculpture], priority: 10));

        // Explicit 5.0s Lumina durations on Shiva/Titan stacks and spreads; HM 96 owned to suppress generic 5y circles.
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidDriftIceStack, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidIcicleSecond, 5f, suppressHeadmarkerId: IconIcicleSpread, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidIcicleFirst, 5f, suppressHeadmarkerId: IconIcicleSpread, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidWeightOfEarthStack, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));

        // Diamond Dust ice floor (Status 911 Thin Ice, verified 16 events across 8 players).
        ActivatePersistentComponent(new ThinIceComponent(this, StatusThinIce));

        // Adds phase knockbacks (radial 12y and directional 15y).
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidLaserEyeKb, 12f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidPalmOfPartingKb, 15f, isRadial: false, ignoreImmunity: false, isDrawIn: false));

        // Earth Shaker (22661, HM 40) is cast by lissom sculpture (0x3091), not PrimaryBoss.
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Cone, 60f, 0.262f, actionId: AidEarthShaker, iconId: IconEarthShaker,
            tetherId: 0u, isTankBuster: false, defaultDurationSec: 3.0f)
        {
            IconSourceDataId = OidLissomSculpture
        });

        // Explicit ownership for CombatHint IDs, HM 218, all 7 NPC-to-NPC tethers (17, 140-145), and non-hazard shells.
        ActivatePersistentComponent(new EdensPromiseOwnershipComponent(this));
    }

    /// <summary>
    /// Explicitly registers CombatHint action IDs, tankbuster headmarker 218, NPC-to-NPC tethers
    /// (17, 140-145), and verified non-hazard E12N cast shells/instant resolves (3/3 FFLogs kills).
    /// Clean Omen action 22660 and universal stack HM 62 stay unowned for AutoHazardSensor.
    /// </summary>
    private sealed class EdensPromiseOwnershipComponent : EncounterComponent
    {
        public EdensPromiseOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Belt-and-suspenders registration for CombatHint action IDs.
            sink.RegisterOwnedActionId(AidDiamondDust);
            sink.RegisterOwnedActionId(AidEarthenFury);
            sink.RegisterOwnedActionId(AidParadiseLost);
            sink.RegisterOwnedActionId(AidFormlessJudgment);
            sink.RegisterOwnedActionId(AidMaleficium);

            // Verified E12N non-hazard cast shells and instant resolve helpers (3/3 FFLogs kills).
            sink.RegisterOwnedActionId(19232u); // Adds helper shell (0s)
            sink.RegisterOwnedActionId(19233u); // Adds helper shell (0s)
            sink.RegisterOwnedActionId(19234u); // Adds helper shell (0s)
            sink.RegisterOwnedActionId(19235u); // Adds helper shell (0s)
            sink.RegisterOwnedActionId(19267u); // Adds Obliteration shell (8s)
            sink.RegisterOwnedActionId(19268u); // Adds Palm of Parting shell (5s)
            sink.RegisterOwnedActionId(19271u); // Adds Laser Eye shell (5s)
            sink.RegisterOwnedActionId(19272u); // Adds Paradise Lost shell (5s)
            sink.RegisterOwnedActionId(20012u); // Stored Release shell (7s)
            sink.RegisterOwnedActionId(22617u); // Cast recall shell (0s)
            sink.RegisterOwnedActionId(22618u); // Cast helper resolve (0s, ER=40)
            sink.RegisterOwnedActionId(22619u); // Release shell (7s)
            sink.RegisterOwnedActionId(22624u); // Stock shell (5s)
            sink.RegisterOwnedActionId(22625u); // Cast shell (7s)
            sink.RegisterOwnedActionId(22626u); // Junction Shiva shell (3s)
            sink.RegisterOwnedActionId(22627u); // Junction Titan shell (3s)
            sink.RegisterOwnedActionId(22629u); // Diamond Dust instant resolve (0s, ER=60)
            sink.RegisterOwnedActionId(22635u); // Earthen Fury instant resolve (0s, ER=60)
            sink.RegisterOwnedActionId(22636u); // Landslide bomb spawn helper (0s, ER=4)
            sink.RegisterOwnedActionId(22638u); // Landslide large bomb spawn helper (0s, ER=4)
            sink.RegisterOwnedActionId(22641u); // Helper shell (0s)
            sink.RegisterOwnedActionId(22644u); // Formless Judgment instant TB hit (0s)
            sink.RegisterOwnedActionId(22645u); // Formless Judgment instant TB hit (0s)
            sink.RegisterOwnedActionId(22646u); // Formless Judgment instant TB hit (0s)
            sink.RegisterOwnedActionId(22649u); // Helper shell (0s)
            sink.RegisterOwnedActionId(22650u); // Eternal Oblivion adds shell (7s)
            sink.RegisterOwnedActionId(22651u); // Eternal Oblivion adds shell (7s)
            sink.RegisterOwnedActionId(22652u); // Eternal Oblivion adds shell (7s)
            sink.RegisterOwnedActionId(22653u); // Eternal Oblivion adds shell (7s)
            sink.RegisterOwnedActionId(22654u); // Paradise Lost boss cast shell (5s)
            sink.RegisterOwnedActionId(22662u); // Adds stack resolve paired with HM 62 (0s, ER=6)
            sink.RegisterOwnedActionId(22663u); // Palm of Parting shell (5s)
            sink.RegisterOwnedActionId(22664u); // Palm of Parting shell (5s)
            sink.RegisterOwnedActionId(22666u); // Laser Eye shell (5s)

            // Tankbuster headmarker for Formless Judgment (22643).
            sink.RegisterOwnedHeadmarkerId(IconFormlessJudgment);

            // NPC-to-NPC tethers (adds tether 17 and primal crystal tethers 140-145).
            sink.RegisterOwnedTetherId(TetherAdds);
            for (var tid = 140u; tid <= 145u; tid++)
                sink.RegisterOwnedTetherId(tid);
        }
    }
}
