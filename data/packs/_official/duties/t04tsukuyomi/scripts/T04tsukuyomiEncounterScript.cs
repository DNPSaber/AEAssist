using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T04tsukuyomi;

/// <summary>
/// Encounter script for Castrum Fluminis Normal ('t04tsukuyomi', T778 / CFC 537).
/// Verified against offline Lumina action geometry, planmap.lgb envelope, and existing BMR baseline.
/// No independent FFLogs normal zone exists; runtime-only signals (Moonlit/Moonshadowed MapEffect,
/// Lunacy headmarker/repeat count, exact knockback/tethers) are intentionally unfabricated pending combat-log-v1.
/// Strictly isolated from EX4 Tsukuyomi (T779 / CFC 538: OID 0x2211, actions 11194-11233/11439/11472/11954).
/// </summary>
public sealed class T04tsukuyomiEncounterScript : EcsEncounterModule
{
    public const string Key = "t04tsukuyomi";
    public const uint MapTerritoryId = 778u;

    // Verified T04 Tsukuyomi normal boss and add OIDs.
    public const uint OidBoss = 0x2210u;

    // Verified T04 AoE ActionIds (Lumina geometries & cast durations).
    public const uint AidSpearOfUnderworld = 11239u; // 3.0s, CT=3, cone 70/0.785, Omen=4
    public const uint AidTsukiNoMaiogi = 11245u;     // 5.0s, CT=2, circle 10, Omen=192 (maxCasts=7)
    public const uint AidBrightBlade = 11257u;       // 3.0s, CT=3, cone 70/1.833, Omen=128
    public const uint AidDarkBlade = 11258u;         // 3.0s, CT=3, cone 70/1.833, Omen=128
    public const uint AidLunarHalo = 11379u;         // 4.0s, CT=10, donut 16/4, Omen=189
    public const uint AidZenosCleaveA = 11436u;      // 1.7s, CT=3, cone 39/0.654, Omen=0
    public const uint AidZenosCleaveB = 11437u;      // 2.1s, CT=3, cone 39/0.654, Omen=0

    // Verified T04 TankBuster / LineStack / Stack ActionIds.
    public const uint AidTormentA = 11235u;          // 4.0s, CT=3, cone 15/0.654 tankbuster
    public const uint AidLeadOfUnderworld = 11238u;  // 5.0s, CT=4, line stack 70x4 (helper 11441)
    public const uint AidLeadHelper = 11441u;        // 0.0s, CT=1, R=100 SE line-stack helper
    public const uint AidLunacyStack = 11259u;       // 5.0s, CT=2, circle 6 stack (Omen=0)
    public const uint AidLunacyRepeat = 11260u;      // 0.0s, CT=2, circle 6 repeat resolve
    public const uint AidTormentB = 11955u;          // 4.0s, CT=3, cone 15/0.654 tankbuster

    // Verified T04 Raidwide ActionIds.
    public const uint AidReprimand = 11234u;         // 4.0s, CT=2, ER=100
    public const uint AidSootResolve = 11242u;       // 0.0s, CT=2, ER=100 (paired with 11243)
    public const uint AidSoot = 11243u;              // 20.0s, CT=2, ER=100
    public const uint AidNightbloom = 11246u;        // 6.0s, CT=2, ER=100
    public const uint AidLunarRise = 11255u;         // 5.0s, CT=2, ER=100
    public const uint AidNightfallBeauty = 11256u;   // 5.0s, CT=2, ER=100
    public const uint AidNightbloomRepeat = 11440u;  // 4.0s, CT=2, ER=60
    public const uint AidDanceOfTheDead = 11897u;    // 0.0s, CT=2, ER=100

    // Verified T04 CT=1 / transition warning shells.
    public const uint AidNightfallGunShell = 11236u;   // 4.0s, CT=1
    public const uint AidNightfallSpearShell = 11237u; // 4.0s, CT=1
    public const uint AidNightSmokeA = 11240u;         // 4.0s, CT=1
    public const uint AidNightSmokeB = 11241u;         // 0.0s, CT=1
    public const uint AidZashikiAsobi = 11244u;        // 4.0s, CT=1 fan spawn shell for 11245
    public const uint AidCompressedBlade = 11247u;     // 0.0s, CT=2, ER=100 transition resolve
    public const uint AidBladeWave = 11248u;           // 0.0s, CT=2, ER=100 transition resolve
    public const uint AidTsukuyomiShell = 11249u;      // 4.0s, CT=1 transition shell
    public const uint AidMoonfallRainShell = 11250u;   // 4.0s, CT=1
    public const uint AidMoonFragmentShell = 11251u;   // 0.0s, CT=1
    public const uint AidCrescentShell = 11253u;       // 0.0s, CT=1
    public const uint AidNightbloomShell = 11438u;     // 0.0s, CT=1

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T04tsukuyomiEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Circular arena r=20 (BMR baseline; fits inside planmap.lgb LVD_maprange_01 hw=22, hl=22).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(OidBoss, 10, isBoss: true);

        // Explicit Lumina cast durations (fixing SimpleAoe 4.0s default truncation/inflation).
        // Clean Omen=1 circles 11252 (ER=20) and 11254 (ER=22) are intentionally left to AutoHazardSensor.
        b.SimpleAoe(AidDarkBlade, HazardShape.Cone, 70f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidBrightBlade, HazardShape.Cone, 70f, 1.833f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidLunarHalo, HazardShape.Donut, 16f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidZenosCleaveB, HazardShape.Cone, 39f, 0.654f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.1f);
        b.SimpleAoe(AidZenosCleaveA, HazardShape.Cone, 39f, 0.654f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 1.7f);
        b.SimpleAoe(AidSpearOfUnderworld, HazardShape.Cone, 70f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2244u, 0x2245u, 0x224Bu, 0x224Au, 0x2246u, 0x2247u], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2242u], priority: 10));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, AidLeadOfUnderworld, lengthYalms: 70f, halfWidthYalms: 4f, durationSec: 5.0f, castActionId: AidLeadHelper));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidLunacyStack, 6f, repeatActionId: AidLunacyRepeat, repeatCount: 1, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 15f, 0.654f, actionId: AidTormentB, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 15f, 0.654f, actionId: AidTormentA, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidTsukiNoMaiogi, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f, maxCasts: 7));
        ActivatePersistentComponent(new CombatHintsComponent(
            this,
            [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidSoot, ResolveActionId = AidSootResolve, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidDanceOfTheDead, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidNightfallBeauty, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidLunarRise, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidNightbloomRepeat, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidNightbloom, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidReprimand, Severity = 3, HintCode = "raidwide" }
            ]));
        ActivatePersistentComponent(new TsukuyomiOwnershipComponent(this));
    }

    /// <summary>
    /// Claims ownership of verified T04 Lumina CT=1 warning shells and transition resolves
    /// without fabricating any unverified runtime headmarker, tether, or MapEffect IDs.
    /// </summary>
    private sealed class TsukuyomiOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedShellActions =
        [
            AidNightfallGunShell,
            AidNightfallSpearShell,
            AidNightSmokeA,
            AidNightSmokeB,
            AidZashikiAsobi,
            AidCompressedBlade,
            AidBladeWave,
            AidTsukuyomiShell,
            AidMoonfallRainShell,
            AidMoonFragmentShell,
            AidCrescentShell,
            AidNightbloomShell
        ];

        public TsukuyomiOwnershipComponent(EncounterModule module)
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
