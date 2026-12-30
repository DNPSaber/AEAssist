using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A10nlamebrix;

/// <summary>
/// Encounter script for Alexander - The Breath of the Creator (Normal, A10N, Territory 581 / CFC 187).
/// Verified against FFLogs CN Zone 12 Enc 31 (3 clears, diff=100), Lumina Action tables, and planmap.lgb.
/// Strictly isolated from A10S Savage-only action and actor IDs (FFLogs Zone 13 Enc 35).
/// </summary>
public sealed class A10nlamebrixEncounterScript : EcsEncounterModule
{
    public const string Key = "a10nlamebrix";
    public const uint MapTerritoryId = 581u;

    private const uint OidBoss = 0x1802u;           // 6146 Lamebrix Soulfix
    private const uint OidSteamRoller = 0x1803u;    // 6147 Gobpress R-VI add
    private const uint OidIceLauncher = 0x1804u;    // 6148 Ice Arrow Launcher trap
    private const uint OidHelper = 0x1807u;         // 6151 invisible helper

    private const uint AidGoblinRushHit = 6679u;    // Boss instant tank hit (CT=1, R=50)
    private const uint AidSingleCharge = 6807u;     // Boss Single Charge cast (4.3s, shared SE ID)
    private const uint AidBrighteyesTrigger = 6812u;// Boss instant trigger (shared SE ID)
    private const uint AidHelper1aa2 = 6818u;       // Boss helper target area (shared SE ID)
    private const uint AidTriggerTrapA = 6832u;     // Boss trap button cast (2.8s, shared SE ID)
    private const uint AidTriggerTrapB = 6833u;     // Boss trap button cast (2.8s, shared SE ID)
    private const uint AidSteamRoller = 6836u;      // Helper 6151 Steam Roller (14.7s, CT=4, ER=15, XA=20)
    private const uint AidHelper1ab8 = 6840u;       // Helper instant (shared SE ID)
    private const uint AidHelper1ab9 = 6841u;       // Helper instant (shared SE ID)
    private const uint AidTrapHammer = 6854u;       // Helper trap instant (CT=2, ER=4)
    private const uint AidTrapFrostArrow = 6855u;   // Ice launcher trap instant (CT=4, ER=50, XA=4)
    private const uint AidTrapBlade = 6856u;        // Helper trap instant (CT=4, ER=10, XA=4)
    private const uint AidSteamRollerAdd = 6857u;   // Add 6147 paired cast (14.0s, CT=1)
    private const uint AidSteamRollerFollow = 6858u;// Helper instant follow-up (CT=4, ER=23, XA=20)
    private const uint AidGobflowFlurry = 6859u;    // Boss instant raidwide after 6807 (CT=2, ER=50)
    private const uint AidGobflowCyclone = 6860u;   // Boss instant pbAoE after 6807 (CT=2, ER=8)
    private const uint AidBrighteyesResolve = 6861u;// Helper instant spread hit (CT=2, ER=4)
    private const uint AidGobskinStack = 6862u;     // Boss stack AoE (5.0s, CT=2, ER=6, HM 62)
    private const uint AidGoblinRushTb = 6863u;     // Boss TankBuster cast (5.0s, CT=1)
    private const uint AidGobflowQuake = 6864u;     // Boss instant raidwide (CT=2, ER=50)
    private const uint AidGobflowVacuumSlash = 6865u;// Boss instant line bait (CT=4, ER=50, XA=4, HM 23 + T57)
    private const uint AidIlluminatiCannon = 6866u; // Boss hand cannon (3.0s, CT=4, ER=50, XA=6, Omen=2)
    private const uint AidVacuumSlashEcho = 7629u;  // Helper 6151 simultaneous echo of 6865

    private const uint IconPreyBait = 23u;          // HM 23 + Tether 57 -> 6865 (+6.7..6.8s)
    private const uint IconBrighteyesSpread = 25u;  // HM 25 -> 6861 (+5.0..5.1s)
    private const uint IconStack = 62u;             // HM 62 -> 6862 (+5.1s)
    private const uint TetherPreyBait = 57u;        // Tether 57 from boss 6146 -> player

    private static readonly uint[] SteamRollerAddOids = [OidSteamRoller];

    private static readonly CombatHintRule[] HintRules =
    [
        new CombatHintRule
        {
            Kind = CombatHintKind.TankBuster,
            ActionId = AidGoblinRushTb,
            StatusId = 0u,
            Severity = 4,
            HintCode = "tankbuster_goblinrush"
        }
    ];

    private static readonly uint[] VerifiedAuxiliaryActionIds =
    [
        AidGoblinRushHit,
        AidSingleCharge,
        AidBrighteyesTrigger,
        AidHelper1aa2,
        AidTriggerTrapA,
        AidTriggerTrapB,
        AidHelper1ab8,
        AidHelper1ab9,
        AidTrapHammer,
        AidTrapFrostArrow,
        AidTrapBlade,
        AidSteamRollerAdd,
        AidSteamRollerFollow,
        AidGobflowFlurry,
        AidGobflowCyclone,
        AidGobflowQuake,
        AidVacuumSlashEcho
    ];

    // Confirmed real origin-centered arena: planmap.lgb LVD_zone_0102/LVD_gimmick_0102 walls at
    // X=+/-10, Z=+/-20; 3 FFLogs clears clamp players at X max=+9.48, Z=[-19.52, +19.46].
    private static ArenaBoundsSpec CreateArenaBounds() =>
        ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 9.5f, 19.5f, 0f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A10nlamebrixEncounterScript()
        : base(CreateArenaBounds())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(CreateArenaBounds());
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidSteamRoller, 10, isBoss: false);
        b.Oid(OidIceLauncher, 10, isBoss: false);
        b.Oid(OidHelper, 10, isBoss: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Steam Roller (Lumina 14.7s, CT=4, ER=15, XA=20) - explicit duration avoids 4.0s default truncation.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidSteamRoller,
            HazardShape.Rect,
            15.5f,
            10f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 14.7f));

        // Illuminati Hand Cannon (Lumina 3.0s, CT=4, ER=50, XA=6, Omen=2).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidIlluminatiCannon,
            HazardShape.Rect,
            51.8f,
            3f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));

        // Gobflow Vacuum Slash line bait (HM 23 + Tether 57 -> 6865 in 6.7-6.8s across 3/3 clears).
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Rect,
            51.8f,
            2f,
            actionId: AidGobflowVacuumSlash,
            iconId: IconPreyBait,
            tetherId: TetherPreyBait,
            isTankBuster: false,
            defaultDurationSec: 6.8f));

        // Brighteyes spread markers (HM 25 -> 6861 in 5.0-5.1s across 12/12 occurrences).
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this,
            IconBrighteyesSpread,
            4f,
            durationSec: 5.1f,
            clearActionId: AidBrighteyesResolve));

        // Stack marker (HM 62 -> 6862, ER=6, cast=5.0s, +5.1s from HM 62).
        ActivatePersistentComponent(new StackWithIconComponent(
            this,
            IconStack,
            AidGobskinStack,
            6f,
            durationSec: 5.1f));

        ActivatePersistentComponent(new AddsPriorityComponent(this, SteamRollerAddOids, priority: 10));
        ActivatePersistentComponent(new CombatHintsComponent(this, HintRules));
        ActivatePersistentComponent(new LamebrixOwnershipComponent(this, VerifiedAuxiliaryActionIds));
    }

    /// <summary>Registers verified A10N auxiliary, trap, and instant action IDs in the sink ownership bucket.</summary>
    private sealed class LamebrixOwnershipComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;

        public LamebrixOwnershipComponent(EncounterModule module, uint[] actionIds)
            : base(module)
        {
            _actionIds = actionIds;
        }

        public override void Reset()
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
        }
    }
}
