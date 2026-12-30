using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T08asura;

/// <summary>
/// Encounter script for 't08asura' (The Gilded Araya Normal, T1136 / C944).
/// Grounded in Lumina CN action rows (35966-36023) and planmap.lgb LVD_maprange_01 cylinder prior.
/// No dedicated FFLogs zone exists for this normal trial; unverified Six-Bladed Khadga cone angles
/// (35977-35982), Face of Wrath/Delight instant resolves (36006-36007), and runtime HM/Tether IDs
/// are NOT fabricated and are tracked in the evidence dossier for live combat-log confirmation.
/// AutoHazardSensor retains Omen-backed 35991, 36005, 36011-36013, 36015, and 36016.
/// </summary>
public sealed class T08asuraEncounterScript : EcsEncounterModule
{
    public const string Key = "t08asura";
    public const uint MapTerritoryId = 1136u;

    // Arena: circular platform centered at (100, 100) with radius 20y.
    // Confirmed by planmap.lgb LVD_maprange_01 TriggerBoxShapeCylinder (halfWidthX=20)
    // and outermost Asuri Chakra ring 35999 (Omen 479: gl_sircle_2018w, outer=20y).
    private static readonly ArenaBoundsSpec BaseArenaBounds =
        ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f);

    // Boss DataId (Asura).
    private const uint OidAsura = 0x409Bu; // 16539

    // Iconography (boss & giant outer Manusya clone mirrored attacks).
    private const uint AidCloneCircleTelegraph = 35969u; // CT=2, ER=10, Omen=1, 5.0s
    private const uint AidCloneCircleGiant = 35970u;     // CT=2, ER=60, Omen=1, 4.0s
    private const uint AidCloneDonutTelegraph = 35971u;  // CT=10, ER=40, Omen=250 (40/8), 5.0s
    private const uint AidCloneDonutGiant = 35972u;      // CT=10, ER=96, Omen=111 (96/48), 4.0s
    private const uint AidCloneLineTelegraph = 35973u;   // CT=12, ER=50, XA=6 -> hw=3, Omen=2, 5.0s
    private const uint AidCloneLineGiant = 35974u;       // CT=12, ER=100, XA=28 -> hw=14, Omen=2, 4.0s

    // Asuri Chakra (concentric rings, all 6.0s casts in Lumina).
    private const uint AidChakraCenter = 35994u;         // Circle 5y, Omen=1, 6.0s
    private const uint AidChakraRing1 = 35995u;          // Donut 8/6y, Omen=475, 6.0s
    private const uint AidChakraRing2 = 35996u;          // Donut 11/9y, Omen=476, 6.0s
    private const uint AidChakraRing3 = 35997u;          // Donut 14/12y, Omen=477, 6.0s
    private const uint AidChakraRing4 = 35998u;          // Donut 17/15y, Omen=478, 6.0s
    private const uint AidChakraRing5 = 35999u;          // Donut 20/18y, Omen=479, 6.0s

    // Clone lines, Myriad Aspects cones, Cutting Jewel TB, Skyward spread, raidwides.
    private const uint AidPhantomLine = 35993u;          // CT=12, ER=20, XA=6 -> hw=3, Omen=2, 3.0s
    private const uint AidMyriadAspectsA = 36020u;       // CT=13, ER=40, Omen=105 (30-deg cone), 4.0s
    private const uint AidMyriadAspectsB = 36021u;       // CT=13, ER=40, Omen=105 (30-deg cone), 6.0s
    private const uint AidCuttingJewelTb = 36000u;       // CT=2, ER=4, 5.0s single-target TB
    private const uint AidSkywardSpread = 36003u;        // CT=2, ER=5, 5.0s spread
    private const uint AidLowerRealm = 36001u;           // CT=2, ER=40, 5.0s raidwide
    private const uint AidEphemerality = 35990u;         // CT=2, ER=20, 5.0s raidwide

    // Verified CastType=1 controller / animation / visual IDs (35966-36023).
    private static readonly uint[] ControllerActionIds =
    [
        35966u, 35967u, 35968u, 35975u,
        35976u, // Six-Bladed Khadga 13.0s controller
        35983u, 35984u, 35985u, 35986u, 35987u, 35988u, 35989u, // Face of Wrath/Delight controllers
        35992u, 36002u, 36004u,
        36008u, 36009u, 36010u, 36014u,
        36017u, 36018u, 36019u,
        36022u, 36023u
    ];

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T08asuraEncounterScript()
        : base(BaseArenaBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseArenaBounds);
        b.Oid(OidAsura, 10, isBoss: true);

        // Omen-backed lines, circles, and donuts with verified Lumina cast durations.
        b.SimpleAoe(AidPhantomLine, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidCloneLineGiant, HazardShape.Rect, 100f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidCloneLineTelegraph, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidCloneDonutGiant, HazardShape.Donut, 96f, 48f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidCloneDonutTelegraph, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidCloneCircleGiant, HazardShape.Circle, 60f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidCloneCircleTelegraph, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);

        // Asuri Chakra concentric rings (all 6.0s in Lumina, previously defaulted to 4.0s).
        b.SimpleAoe(AidChakraRing5, HazardShape.Donut, 20f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidChakraRing4, HazardShape.Donut, 17f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidChakraRing3, HazardShape.Donut, 14f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidChakraRing2, HazardShape.Donut, 11f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidChakraRing1, HazardShape.Donut, 8f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidChakraCenter, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);

        // Raidwide mitigation hints (auto-registered as owned by CombatHintsComponent).
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidLowerRealm, statusId: 0u, severity: 3, hintCode: "lower_realm");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEphemerality, statusId: 0u, severity: 3, hintCode: "ephemerality");

        // Unowned on purpose: 35991 (9y Omen 1), 36005 (2y Omen 1), 36011-36013 (180-deg Omen 61),
        // 36015 (Omen 490 ikari), and 36016 (Omen 491 warai) are handled natively by AutoHazardSensor.
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this,
            AidSkywardSpread,
            5f,
            defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidMyriadAspectsA,
            HazardShape.Cone,
            40f,
            0.262f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 4.0f,
            maxCasts: 6,
            riskyWithSecondsLeft: 12f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidMyriadAspectsB,
            HazardShape.Cone,
            40f,
            0.262f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 6.0f,
            maxCasts: 6,
            riskyWithSecondsLeft: 12f));
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Circle,
            4f,
            0f,
            actionId: AidCuttingJewelTb,
            iconId: 0u,
            tetherId: 0u,
            isTankBuster: true,
            defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new T08AsuraOwnershipComponent(this));
    }

    /// <summary>
    /// Explicitly registers verified CastType=1 controller/visual ActionIds belonging to Asura.
    /// Does NOT fabricate unverified geometry for instant Six-Bladed Khadga (35977-35982)
    /// or Face of Wrath/Delight resolves (36006-36007).
    /// </summary>
    private sealed class T08AsuraOwnershipComponent : EncounterComponent
    {
        public T08AsuraOwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < ControllerActionIds.Length; i++)
                sink.RegisterOwnedActionId(ControllerActionIds[i]);
        }
    }
}
