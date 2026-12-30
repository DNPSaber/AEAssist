using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E05ramuh;

/// <summary>
/// Verified ECS encounter script for Eden's Verse: Fulmination Normal ('e05ramuh', T902 / CFC 715).
/// Built from offline Lumina geometry and 3 independent FFLogs v2 normal kill logs (diff=100).
/// Strictly isolated from E5S savage-only IDs (19365-19402, 19404, 19699, 20027, 20039, 20046).
/// </summary>
public sealed class E05ramuhEncounterScript : EcsEncounterModule
{
    public const string Key = "e05ramuh";
    public const uint MapTerritoryId = 902u;

    // Verified E5N actors (3/3 FFLogs normal kills).
    public const uint OidBoss = 0x2D02u;        // 11522 Ramuh (Normal)
    public const uint OidStormcloud = 0x2D03u;  // 11523 Stormcloud (8y voidzone emitter)
    public const uint OidWillOfRamuh = 0x2D05u; // 11525 Will of Ramuh (center knockback charge)
    public const uint OidWillOfIxion = 0x2D06u; // 11526 Will of Ixion (side lane charges)

    // Verified E5N hazardous and hint actions.
    public const uint AidJudgmentJolt = 19343u;          // Tall spear AoE (7.0s, ER=22, 999k unmitigated)
    public const uint AidDeadlyDischarge = 19347u;       // Will of Ramuh center lane (4.5s, 40x4) + 10y split L/R knockback
    public const uint AidGallop = 19351u;                // Will of Ixion no-Omen charge (4.5s, 50x5 -> hw=2.5)
    public const uint AidJudgmentVolts = 19353u;         // Raidwide resolve (6.5s, ER=100, Surge Protection check)
    public const uint AidDivineJudgmentVolts = 19354u;   // Empowered raidwide resolve (6.5s, ER=100)
    public const uint AidLightningBolt = 19356u;         // Stormcloud instant pulse (0s, ER=8, every ~3.08s x8)
    public const uint AidShockStrike = 19361u;           // Thunderstorm circle (2.5s, ER=3, Omen 1)
    public const uint AidCripplingBlow = 19363u;         // Tankbuster (5.0s, MT)
    public const uint AidVoltStrike = 19698u;            // Empowered thunderstorm circle (2.5s, ER=5, Omen 1)
    public const uint AidImpact = 20026u;                // Stratospear drop circle (2.5s, ER=3, Omen 1)

    // Verified E5N headmarker (3/3 FFLogs normal kills, 4 markers per fight).
    public const uint IconStormcloud = 110u; // 0x006E -> 2 players drop Stormcloud (11523) ~10.1s later

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E05ramuhEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 14.5f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Arena verified by 3/3 FFLogs player bounds (X=[81.51..119.31], Z=[85.86..114.33])
        // and planmap.lgb LVD_maprange_01 (halfWidth=21, halfLength=16).
        // Off-platform adds spawn at (100, 81/119) for Will of Ramuh and (75/125, 87.5..112.5) for Will of Ixion.
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 14.5f, 0f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidStormcloud, 6, isBoss: false);
        b.Oid(OidWillOfRamuh, 7, isBoss: false);
        b.Oid(OidWillOfIxion, 7, isBoss: false);

        // Explicit Lumina cast durations (fixing SimpleAoe 4.0s default truncation/bloat).
        b.SimpleAoe(AidVoltStrike, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.5f);
        b.SimpleAoe(AidShockStrike, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.5f);
        b.SimpleAoe(AidGallop, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.5f);
        b.SimpleAoe(AidDeadlyDischarge, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.5f);
        b.SimpleAoe(AidJudgmentJolt, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidImpact, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.5f);

        // Raidwides and Tankbuster hints.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDivineJudgmentVolts, statusId: 0u, severity: 4, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidJudgmentVolts, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidCripplingBlow, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Stormcloud (11523) persistent 8y hazard tracked via entity creation and refreshed by 19356 pulses (~3.08s cadence).
        ActivatePersistentComponent(new VoidzoneComponent(
            this, 8f, entityDataId: OidStormcloud, dropActionId: AidLightningBolt, dropDurationSec: 4.0f));

        // Stormcloud placement headmarker (110 / 0x006E): players spread 8y for ~10.1s until first 19356 pulse spawns clouds.
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconStormcloud, radiusYalms: 8f, durationSec: 10.5f, clearActionId: AidLightningBolt));

        // Deadly Discharge (19347): verified 10.0y split left/right knockback away from Will of Ramuh center line (x=100).
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidDeadlyDischarge, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false, isSplitLeftRight: true));

        // Explicit ownership for CombatHint IDs and CastType=1 non-hazard cast shells verified across 3/3 E5N pulls.
        ActivatePersistentComponent(new RamuhOwnershipComponent(this));
    }

    /// <summary>
    /// Explicitly registers CombatHint action IDs and verified CastType=1 non-hazard E5N cast shells.
    /// </summary>
    private sealed class RamuhOwnershipComponent : EncounterComponent
    {
        public RamuhOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Belt-and-suspenders registration for CombatHint action IDs.
            sink.RegisterOwnedActionId(AidJudgmentVolts);
            sink.RegisterOwnedActionId(AidDivineJudgmentVolts);
            sink.RegisterOwnedActionId(AidCripplingBlow);

            // Verified E5N CastType=1 non-hazard cast shells and helper events (3/3 FFLogs kills).
            sink.RegisterOwnedActionId(19341u); // Stratospear Summons shell (4s)
            sink.RegisterOwnedActionId(19342u); // Judgment Jolt boss cast shell paired with 19343 (6s)
            sink.RegisterOwnedActionId(19344u); // Fury's Bolt boss buff cast (3s, status 2231)
            sink.RegisterOwnedActionId(19345u); // Tribunal Summons boss cast shell (4s)
            sink.RegisterOwnedActionId(19346u); // Deadly Discharge Will of Ramuh cast shell paired with 19347 (4s)
            sink.RegisterOwnedActionId(19350u); // Gallop Will of Ixion cast shell paired with 19351 (4s)
            sink.RegisterOwnedActionId(19352u); // Judgment Volts boss cast shell paired with 19353 (6s)
            sink.RegisterOwnedActionId(19355u); // Stormcloud Summons boss cast shell paired with HM 110 (3s)
            sink.RegisterOwnedActionId(19360u); // Thunderstorm boss cast shell paired with 19361 (5s)
            sink.RegisterOwnedActionId(19403u); // Instant boss phase helper event (0s, fired before Stratospear Summons)
            sink.RegisterOwnedActionId(20066u); // Divine Judgment Volts boss cast shell paired with 19354 (6s)
        }
    }
}
