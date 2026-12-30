using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O5nphantomtrain;

/// <summary>
/// Verified encounter script for Sigmascape V1.0 Normal ('o5nphantomtrain', T748 / CFC 286).
/// Built from local Lumina geometry, planmap.lgb arena bounds, and 3 FFLogs v2 normal kills (diff=100, Zone 20 / Enc 47).
/// Strictly isolated from o5sphantomtrain savage-only IDs (OID 0x2141, actions 10413/10417-10424/10428-10430).
/// </summary>
public sealed class O5nphantomtrainEncounterScript : EcsEncounterModule
{
    public const string Key = "o5nphantomtrain";
    public const uint MapTerritoryId = 748u;

    // Verified O5N Actor DataIds (FFLogs fhwGqkDTMNVL69Hp#3 & existing BMR baseline).
    public const uint OidBoss = 0x213Eu;            // 8510 Phantom Train
    public const uint OidGhost = 0x213Fu;           // 8511 Ghost (4y voidzone + TH 1 + 10412)
    public const uint OidPutridPassenger = 0x2140u; // 8512 Putrid Passenger
    public const uint OidDoomChimney = 0x2148u;     // Doom Chimney add
    public const uint OidAddExtraA = 0x2174u;       // Existing BMR add priority target
    public const uint OidAddExtraB = 0x214Du;       // Existing BMR add priority target
    public const uint OidAddExtraC = 0x21E8u;       // Existing BMR add priority target
    public const uint OidWrothGhost = 0x21ABu;      // 8619 Wroth Ghost (casts 10414)

    // Verified O5N Tankbuster, Raidwide, Proximity, and Spread ActionIds.
    public const uint AidDoomStrike = 10403u;       // 3.5s, CT=1 tankbuster (4,875 dmg)
    public const uint AidSaintlyBeam = 10410u;      // 0.0s, CT=2, ER=6, Omen=0, HM 1 (+11.17s)
    public const uint AidAcidRainResolve = 10411u;  // 0.0s, CT=2, ER=50 instant raidwide resolve for 10427
    public const uint AidHeadOnProximity = 10415u;  // 7.8s, CT=2, ER=50, Omen=27 proximity raidwide
    public const uint AidDiabolicLight = 10426u;    // 5.0s, CT=2, ER=50, Omen=27 proximity raidwide
    public const uint AidAcidRain = 10427u;         // 3.0s, CT=1 -> resolves as 10411

    // Verified O5N non-hazard cast shells and instant resolve events.
    public const uint AidHeadOnWarning = 10404u;       // 7.0s, CT=1 warning shell for 10415
    public const uint AidDiabolicWhistle = 10405u;     // 1.5s, CT=1 spawn/phase whistle
    public const uint AidDiabolicHeadlamp = 10406u;    // 5.0s, CT=1 warning shell for 10416
    public const uint AidPhaseEventA = 10407u;         // 0.0s, CT=1 event marker
    public const uint AidPhaseEventB = 10408u;         // 0.0s, CT=1 event marker
    public const uint AidDiabolicChimney = 10409u;     // 0.0s, CT=1 passenger car phase trigger
    public const uint AidPossess = 10412u;             // 0.0s, CT=2, ER=3 ghost grab into compartment
    public const uint AidHeadlampResolve = 10416u;     // 0.0s, CT=4, 50x3 line resolve (Omen=2, instant)
    public const uint AidDiabolicWind = 10425u;        // 0.0s, CT=2, ER=5 instant gust hit
    public const uint AidSaintlyBeamShell = 10431u;    // 0.0s, CT=1 paired boss shell for 10410
    public const uint AidHelperEventA = 10836u;        // 0.0s, CT=1 helper marker
    public const uint AidHelperEventB = 10837u;        // 0.0s, CT=1 helper marker
    public const uint AidHeadlampTargetMark = 10989u;  // 0.0s, CT=1 target marker for 10406/10416

    // Verified Headmarker & Tether IDs (FFLogs fhwGqkDTMNVL69Hp#3).
    public const uint IconSaintlyBeam = 1u;     // 0x0001 -> 10410 spread (+11.17s)
    public const uint IconGhostPrey = 70u;      // 0x0046 -> Ghost/Wind prey marker (6 hits in live pull)
    public const uint TetherGhostGrab = 1u;     // 0x0001 -> Ghost (8511) -> Player

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O5nphantomtrainEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 4f), 10f, 20f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Train car bounds verified by planmap.lgb (LVD_gimmick_hard inner walls at x=+-10.1, LVD_maprange_01 hl=19.95, rot=0).
        // Clean Omen line 10414 (Encircling/Blocking ghost, 4.0s, CT=12, 8x5, Omen=2) is intentionally left to AutoHazardSensor.
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 4f), 10f, 20f, 0f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidGhost, 4, isBoss: false);
        b.Oid(OidPutridPassenger, 7, isBoss: false);
        b.Oid(OidDoomChimney, 8, isBoss: false);
        b.Oid(OidWrothGhost, 8, isBoss: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidAddExtraA], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidDoomChimney, OidAddExtraC, OidAddExtraB], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidPutridPassenger], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: OidGhost, dropActionId: 0u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconSaintlyBeam, 6f, durationSec: 11.2f, clearActionId: AidSaintlyBeam));
        ActivatePersistentComponent(new CombatHintsComponent(
            this,
            [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidDoomStrike, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidAcidRain, ResolveActionId = AidAcidRainResolve, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidHeadOnProximity, Severity = 3, HintCode = "proximity_aoe" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidDiabolicLight, Severity = 3, HintCode = "proximity_aoe" }
            ]));
        ActivatePersistentComponent(new PhantomTrainOwnershipComponent(this));
    }

    /// <summary>
    /// Claims ownership of verified non-hazard cast shells, headmarker 70, and ghost tether 1
    /// so AutoHazardSensor does not emit spurious 5y circles or 2y capsule walls across the train car.
    /// </summary>
    private sealed class PhantomTrainOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedShellActions =
        [
            AidHeadOnWarning,
            AidDiabolicWhistle,
            AidDiabolicHeadlamp,
            AidPhaseEventA,
            AidPhaseEventB,
            AidDiabolicChimney,
            AidPossess,
            AidHeadlampResolve,
            AidDiabolicWind,
            AidSaintlyBeamShell,
            AidHelperEventA,
            AidHelperEventB,
            AidHeadlampTargetMark
        ];

        public PhantomTrainOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedShellActions.Length; i++)
                sink.RegisterOwnedActionId(OwnedShellActions[i]);
            sink.RegisterOwnedHeadmarkerId(IconGhostPrey);
            sink.RegisterOwnedTetherId(TetherGhostGrab);
        }
    }
}
