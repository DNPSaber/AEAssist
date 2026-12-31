using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O11nomega;

/// <summary>
/// Verified encounter script for Alphascape V3.0 Normal ('o11nomega', T800 / CFC 589).
/// Built from local Lumina geometry, planmap.lgb arena bounds, and 3 independent FFLogs v2 normal kills (diff=100, Zone 24 / Enc 58).
/// </summary>
public sealed class O11nomegaEncounterScript : EcsEncounterModule
{
    public const string Key = "o11nomega";
    public const uint MapTerritoryId = 800u;

    // Verified O11N Actor & EventObj DataIds (FFLogs NKZxWMCcLjrJ2GXy#12 & existing BMR baseline).
    public const uint OidBoss = 0x2477u;            // 9335 Omega
    public const uint OidLevelChecker = 0x2479u;    // 9337 Level Checker
    public const uint OidRocketPunch = 0x2596u;     // 9622 Rocket Punch
    public const uint OidFlameVoidzone = 2002331u;  // Persistent 6y flame puddle

    // Verified O11N AoE ActionIds (Lumina geometries & cast durations).
    public const uint AidFlameThrowerCone = 12925u;     // 4.0s, CT=3, cone 60.5/0.262, Omen=105
    public const uint AidStarboardWaveA = 12929u;       // 5.0s, CT=3, cone 66.75/1.833, Omen=128
    public const uint AidStarboardWaveB = 12930u;       // 3.0s, CT=3, cone 66.75/1.833, Omen=128
    public const uint AidLarboardWaveA = 12931u;        // 5.0s, CT=3, cone 66.75/1.833, Omen=128
    public const uint AidLarboardWaveB = 12932u;        // 3.0s, CT=3, cone 66.75/1.833, Omen=128
    public const uint AidRocketPunchRush = 13724u;      // 7.0s, CT=4, rect 57x7.5, Omen=2
    public const uint AidReformat = 13737u;             // 3.0s, CT=10, donut 20/10, Omen=111
    public const uint AidReset = 13738u;                // 3.0s, CT=2, circle 12, Omen=1

    // Verified O11N Spread / Stack / Bait / Tether / Raidwide ActionIds.
    public const uint AidForceQuit = 12922u;            // 24.0s, CT=2, ER=80 raidwide/enrage check
    public const uint AidDeltaAttack = 12923u;          // 30.0s, CT=4, ER=100 raidwide
    public const uint AidBallisticImpact = 12927u;      // 0.0s, CT=2, circle 6, HM 101 (+8.10s)
    public const uint AidBlaster = 12928u;              // 0.0s, CT=2, circle 15, TH 84 (+8.39s)
    public const uint AidElectricSlide = 12933u;        // 5.0s, CT=2, circle 6 stack, HM 62
    public const uint AidAtomicRay = 12934u;            // 4.0s, CT=2, ER=80 raidwide
    public const uint AidMustardBomb = 12935u;          // 5.0s, CT=2, circle 5 tankbuster spread

    // Verified O11N non-hazard cast shells and instant resolve events.
    public const uint AidPeripheralSynthesis = 12912u;  // 3.0s, CT=1
    public const uint AidProgramLoop = 12915u;          // 4.0s, CT=1
    public const uint AidStorageViolation = 12920u;     // 0.0s, CT=2, ER=3 tower soak tick
    public const uint AidCriticalStorageViol = 12921u;  // 0.0s, CT=2, ER=80 tower miss raidwide
    public const uint AidFlameThrowerShell = 12924u;    // 4.0s, CT=1 boss shell for 12925
    public const uint AidBallisticMissileShell = 12926u;// 0.0s, CT=1 boss shell for HM 101/12927
    public const uint AidExecutableShell = 13736u;      // 5.0s, CT=1 Level Checker shell
    public const uint AidRocketPunchInstant = 13830u;   // 0.0s, CT=12, rect 8x5 instant helper hit

    // Verified Headmarker & Tether IDs (all 2/2 headmarkers and 1/1 tether across 3 kills).
    public const uint IconElectricSlide = 62u;          // 0x003E -> 12933 party stack
    public const uint IconBallisticImpact = 101u;       // 0x0065 -> 12927 spread (+8.10s)
    public const uint TetherBlaster = 84u;              // 0x0054 -> Omega (9335) -> Player (+8.39s -> 12928)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O11nomegaEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Verified square arena hw=20, hl=20 from planmap.lgb LVD_GIMMICK_00 and 3 FFLogs envelopes (80.52..120.00).
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidLevelChecker, 8, isBoss: false);
        b.Oid(OidRocketPunch, 7, isBoss: false);

        // Explicit Lumina cast durations (fixing SimpleAoe 4.0s default truncation/inflation).
        b.SimpleAoe(AidReformat, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidReset, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidRocketPunchRush, HazardShape.Rect, 57f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidFlameThrowerCone, HazardShape.Cone, 60.5f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidStarboardWaveA, HazardShape.Cone, 66.75f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidStarboardWaveB, HazardShape.Cone, 66.75f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidLarboardWaveA, HazardShape.Cone, 66.75f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidLarboardWaveB, HazardShape.Cone, 66.75f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Fixed legacy bug where ActionId 12928 was passed as TetherId; real tether is 84 (0x0054) -> 12928 (15y circle).
        ActivatePersistentComponent(new TetherComponent(
            this,
            TetherBlaster,
            TetherMechanicKind.InterceptTether,
            distanceYalms: 15f,
            durationSec: 9.0f,
            tanksOnlyIntercept: true,
            actionId: AidBlaster,
            aoeShape: HazardShape.Circle,
            aoeParam1: 15f,
            untetherGraceSec: 0.35f));

        ActivatePersistentComponent(new StackWithCastComponent(
            this,
            AidElectricSlide,
            6f,
            isDonutStack: false,
            donutInnerRadiusYalms: 0f,
            suppressHeadmarkerId: IconElectricSlide,
            defaultDurationSec: 5.0f));

        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: OidFlameVoidzone, dropActionId: 0u));

        // Live logs show +8.10s..+8.12s from HM 101 to 12927 impact (previous 5.0s expired ~3.1s early).
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Circle,
            6f,
            0f,
            actionId: AidBallisticImpact,
            iconId: IconBallisticImpact,
            tetherId: 0u,
            isTankBuster: false,
            centerAtTarget: true,
            defaultDurationSec: 8.5f));

        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidMustardBomb, 5f, defaultDurationSec: 5.0f));

        ActivatePersistentComponent(new CombatHintsComponent(
            this,
            [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidMustardBomb, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidDeltaAttack, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidForceQuit, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidAtomicRay, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidCriticalStorageViol, Severity = 3, HintCode = "raidwide" }
            ]));

        ActivatePersistentComponent(new OmegaOwnershipComponent(this));
    }

    /// <summary>
    /// Claims ownership of verified non-hazard cast shells and instant resolve events observed in live O11N pulls.
    /// </summary>
    private sealed class OmegaOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedShellActions =
        [
            AidPeripheralSynthesis,
            AidProgramLoop,
            AidStorageViolation,
            AidFlameThrowerShell,
            AidBallisticMissileShell,
            AidExecutableShell,
            AidRocketPunchInstant
        ];

        public OmegaOwnershipComponent(EncounterModule module)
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
        }
    }
}
