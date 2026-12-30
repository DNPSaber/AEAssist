using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E01edenprime;

/// <summary>
/// Verified encounter script for Eden's Gate: Resurrection Normal ('e01edenprime', T849 / CFC 653).
/// Built from local Lumina geometry, planmap.lgb arena bounds, and 3 independent FFLogs v2 normal kills (diff=100, Zone 29 / Enc 65).
/// Preserves all contracts verified by RaidArenaTests.E01EdenPrimeHandlesPureLightCleaveTetherSpreadVoidzoneAndHints.
/// Strictly isolated from E1S savage-only IDs (15750-15761, 17646-17660).
/// </summary>
public sealed class E01edenprimeEncounterScript : EcsEncounterModule
{
    public const string Key = "e01edenprime";
    public const uint MapTerritoryId = 849u;

    // Verified E1N Actor & EventObj DataIds (FFLogs AxMzNWt8qDT4jKB7#3).
    public const uint OidBoss = 0x2499u;          // 9369 Eden Prime
    public const uint OidGuardian = 0x249Au;      // 9370 Guardian of Paradise (add)
    public const uint OidEden = 0x249Du;          // 9373 Eden (cutscene stasis)
    public const uint OidViceVoidzone = 2010656u; // Vice of Apathy persistent puddle (5y)

    // Verified E1N AoE / Cleave / Tankbuster / Raidwide ActionIds.
    public const uint AidEdensGravity = 15764u;       // 4.0s, CT=2, ER=60 raidwide
    public const uint AidEdensFlare = 15767u;         // 4.0s, CT=10, donut 60/5, Omen=247
    public const uint AidDimensionalShift = 15772u;   // 4.0s, CT=2, ER=60 raidwide
    public const uint AidPureBeam = 15774u;           // 3.0s, CT=12, rect 60x2, Omen=2
    public const uint AidParadiseLost = 15776u;       // 3.0s, CT=2, circle 6, Omen=1
    public const uint AidSpearOfParadise = 15777u;    // 5.0s, CT=1 tankbuster (hit 1)
    public const uint AidHeavensunder = 15778u;       // 0.0s, CT=1 tankbuster (hit 2, +1.47s)
    public const uint AidPureLight = 15779u;          // 10.5s, CT=12, rect 60x30 (XA=60), Omen=0
    public const uint AidFragorMaximus = 15780u;      // 5.0s, CT=2, ER=60 raidwide
    public const uint AidEternalBreath = 15781u;      // 0.0s, CT=2, ER=60 cutscene raidwide resolve
    public const uint AidManaSlice = 15782u;          // 0.0s, CT=3 add cleave (cone 15/0.785)
    public const uint AidManaBurst = 15783u;          // 4.0s, CT=2, ER=60 interruptible add raidwide
    public const uint AidParadisalDive = 15785u;      // 5.0s, CT=2, ER=60 proximity/raidwide, Omen=27
    public const uint AidViceOfVanity = 17639u;       // 0.0s, CT=4, rect 100x3 (XA=6), Omen=0, HM 172 + TH 17
    public const uint AidViceOfApathy = 17640u;       // 0.0s, CT=2, ER=6, Omen=0, HM 28 (drops 2010656)
    public const uint AidEdensFireIII = 17643u;       // 5.0s, CT=2, ER=5, Omen=0, HM 96
    public const uint AidEdensBlizzardIII = 17644u;   // 5.0s, CT=2, circle 10, Omen=1
    public const uint AidEdensThunderIII = 17645u;    // 5.0s, CT=4, rect 40x5 (XA=10), Omen=2

    // Verified E1N non-hazard cast shells and event resolves.
    public const uint AidPureBeamWarning = 15773u;        // 6.0s, CT=1 boss warning shell
    public const uint AidParadiseLostWarning = 15775u;    // 3.0s, CT=1 boss warning shell
    public const uint AidPrimevalStasis = 15930u;         // 0.0s, CT=2, ER=80 cutscene stasis (9373 Eden)
    public const uint AidViceAndVirtueTankShell = 17636u; // 6.0s, CT=1 boss shell for 17639
    public const uint AidViceAndVirtueDpsShell = 17637u;  // 6.0s, CT=1 boss shell for 17640
    public const uint AidDeltaAttackShell = 17642u;       // 4.5s, CT=1 boss shell for 17643/17644/17645
    public const uint AidVoidzoneGravityTick = 17663u;    // 0.0s, CT=2, ER=5 puddle step-in damage hit
    public const uint AidBossRepositionMarker = 18051u;   // 0.0s, CT=7, ER=1 boss reposition/event marker

    // Verified Headmarker & Tether IDs (all 3/3 headmarkers and 1/1 tether across 3 kills).
    public const uint IconViceOfApathy = 28u;   // 0x001C -> 17640 DPS spread (+6.17s)
    public const uint IconEdensFireIII = 96u;   // 0x0060 -> 17643 party spread (+4.96s)
    public const uint IconViceOfVanity = 172u;  // 0x00AC -> 17639 tank line bait (+6.88s)
    public const uint TetherViceOfVanity = 17u; // 0x0011 -> Player -> Boss (9369)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E01edenprimeEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Playable inner square arena verified by 3 FFLogs envelopes (82.0..119.7) and planmap.lgb (hw=21).
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 19.5f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidGuardian, 8, isBoss: false);
        b.Oid(OidEden, 4, isBoss: false);

        // Explicit Lumina cast durations (fixing SimpleAoe 4.0s default truncation/inflation).
        b.SimpleAoe(AidParadiseLost, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidPureBeam, HazardShape.Rect, 60f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidEdensThunderIII, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidEdensBlizzardIII, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidEdensFlare, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidParadisalDive, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidPureLight, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 10.5f);

        // Tankbusters, Raidwides, and Interruptible Add Cast (preserving RaidArenaTests contracts).
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidSpearOfParadise, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidHeavensunder, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDimensionalShift, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidManaBurst, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Interrupt, actionId: AidManaBurst, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEdensGravity, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidFragorMaximus, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEternalBreath, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidParadisalDive, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconEdensFireIII, 5f, durationSec: 5.0f, clearActionId: AidEdensFireIII));
        ActivatePersistentComponent(new CleaveComponent(this, AidManaSlice, HazardShape.Cone, 15f, 0.785f, activeOnlyDuringCast: false, enemyOids: [OidGuardian], originAtTarget: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidGuardian], priority: 10));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 100f, 3f, actionId: AidViceOfVanity, iconId: IconViceOfVanity, tetherId: TetherViceOfVanity, isTankBuster: true, defaultDurationSec: 8.5f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: OidViceVoidzone));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconViceOfApathy, 5f, durationSec: 6.5f, clearActionId: AidViceOfApathy));
        ActivatePersistentComponent(new EdenPrimeOwnershipComponent(this));
    }

    /// <summary>
    /// Claims ownership of verified non-hazard cast shells and event resolves so AutoHazardSensor
    /// does not emit spurious primitives for warning shells or cutscene/puddle marker casts.
    /// </summary>
    private sealed class EdenPrimeOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedShellActions =
        [
            AidPureBeamWarning,
            AidParadiseLostWarning,
            AidPrimevalStasis,
            AidViceAndVirtueTankShell,
            AidViceAndVirtueDpsShell,
            AidDeltaAttackShell,
            AidVoidzoneGravityTick,
            AidBossRepositionMarker
        ];

        public EdenPrimeOwnershipComponent(EncounterModule module)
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
