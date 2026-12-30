using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T17bigkeep;

/// <summary>
/// Encounter script for Battle in the Big Keep / t17bigkeep (Territory 396 / CFC 85).
/// Verified against CN Lumina (3314..3339, 3349..3353, 3381..3383, 3476, 3512..3513),
/// planmap.lgb dual arenas ((-128,0) inside LVD_maprange_02; (-25.56,0) hw=22),
/// and preserved BMR CFC 85 semantics. Strictly isolated from t16gilgamesh and t05yojimbo.
/// </summary>
public sealed class T17bigkeepEncounterScript : MultiBossEncounterScript
{
    public const string Key = "t17bigkeep";
    public const uint MapTerritoryId = 396u;

    // Verified dual arenas from planmap.lgb
    public static readonly Vector2 Stage1CenterXZ = new(-128f, 0f);
    public const float Stage1RadiusYalms = 23f;
    public static readonly Vector2 Stage2CenterXZ = new(-25.6f, 0f);
    public const float Stage2RadiusYalms = 21.5f;

    // Boss OIDs (strictly excludes t16gilgamesh 0xB07u and t05yojimbo 0x25FDu/0x25FFu)
    public const uint OidGilgameshP1 = 0xE24u; // 3620
    public const uint OidGilgameshP2 = 0xE25u; // 3621

    // Stage 1 (Gilgamesh & Enkidu) Lumina-verified ActionIds
    public const uint AidAeroII = 3316u;          // 0xCF4 1.0s Circle ER=4 spread
    public const uint AidMissile = 3320u;         // 0xCF8 3.0s Circle ER=6 spread
    public const uint AidSonicBoom = 3321u;       // 0xCF9 3.0s Cone ER=40 Omen=49
    public const uint AidWhirlwindP1 = 3381u;     // 0xD35 3.0s Circle ER=6 Omen=1
    public const uint AidBitterEndCleaveP1 = 3382u; // 0xD36 instant Cone ER=8 Omen=0
    public const uint AidParadamant = 3383u;      // 0xD37 2.5s Circle ER=6 Omen=1
    public const uint AidBitterEndCast = 3476u;   // 0xD94 3.0s Cone ER=8 Omen=4

    // Stage 2 (Gilgamesh Solo) Lumina-verified ActionIds
    public const uint AidMasamune = 3325u;        // 0xCFD 0.7s Charge Rect XA=8
    public const uint AidElectro = 3327u;         // 0xCFF 2.0s Circle ER=8 Omen=1
    public const uint AidDragonFire = 3329u;      // 0xD01 3.0s Rect ER=40 XA=4 Omen=2
    public const uint AidDragonBreath = 3330u;    // 0xD02 3.0s Circle ER=6 Omen=1
    public const uint AidGetsuP2 = 3338u;         // 0xD0A 2.0s Raidwide ER=22 Omen=74
    public const uint AidHanaP2 = 3339u;          // 0xD0B 2.5s DonutSector ER=8 Omen=75
    public const uint AidWhirlwindP2 = 3349u;     // 0xD15 3.0s Circle ER=6 Omen=1
    public const uint AidBitterEndCleaveP2 = 3350u; // 0xD16 instant Cone ER=8 Omen=0
    public const uint AidGetsuP2Alt = 3512u;      // 0xDB8 2.0s Raidwide ER=22 Omen=74
    public const uint AidHanaP2Alt = 3513u;       // 0xDB9 2.5s DonutSector ER=8 Omen=75

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T17bigkeepEncounterScript()
    {
        RegisterBoss(new T17GilgameshEnkiduModule(), [OidGilgameshP1]);
        RegisterBoss(new T17GilgameshModule(), [OidGilgameshP2]);
    }

    private sealed class T17GilgameshEnkiduModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public T17GilgameshEnkiduModule()
            : base(ArenaBoundsSpec.Circle(Stage1CenterXZ, Stage1RadiusYalms))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(Stage1CenterXZ, Stage1RadiusYalms));
            b.Oid(OidGilgameshP1, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Explicit SimpleAoeComponent durations & origins aligned to CN Lumina
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidParadamant, HazardShape.Circle, 6f,
                originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidSonicBoom, HazardShape.Cone, 41.5f, 0.785f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidWhirlwindP1, HazardShape.Circle, 8f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidBitterEndCast, HazardShape.Cone, 10f, 0.785f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));

            // Explicit SpreadFromCast durations (fixes default 5.0s -> 3.0s / 1.0s)
            ActivatePersistentComponent(new SpreadFromCastComponent(this, AidMissile, 6f, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, AidAeroII, 4f, defaultDurationSec: 1.0f));

            // Untelegraphed frontal cleave scoped strictly to Stage 1 boss OID
            ActivatePersistentComponent(new CleaveComponent(
                this, AidBitterEndCleaveP1, HazardShape.Cone, 10f, 0.785f,
                activeOnlyDuringCast: false, enemyOids: [OidGilgameshP1], originAtTarget: false));

            ActivatePersistentComponent(new Stage1OwnershipComponent(this));
        }
    }

    private sealed class T17GilgameshModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public T17GilgameshModule()
            : base(ArenaBoundsSpec.Circle(Stage2CenterXZ, Stage2RadiusYalms))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(Stage2CenterXZ, Stage2RadiusYalms));
            b.Oid(OidGilgameshP2, 10, isBoss: true);

            b.CombatHint(CombatHintKind.Raidwide, actionId: AidGetsuP2, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidGetsuP2Alt, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Explicit SimpleAoeComponent durations & origins aligned to CN Lumina
            // (fixes default 4.0s -> 0.7s charge, 2.0s electro, 2.5s hana, 3.0s lines/circles)
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidMasamune, HazardShape.Rect, 20f, 4f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 0.7f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidDragonBreath, HazardShape.Circle, 7.5f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidDragonFire, HazardShape.Rect, 41.5f, 2f,
                originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidElectro, HazardShape.Circle, 8f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidHanaP2, HazardShape.DonutSector, 8.5f, 4f, 0.785f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidHanaP2Alt, HazardShape.DonutSector, 8.5f, 4f, 0.785f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidWhirlwindP2, HazardShape.Circle, 8f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));

            // Untelegraphed frontal cleave scoped strictly to Stage 2 boss OID
            ActivatePersistentComponent(new CleaveComponent(
                this, AidBitterEndCleaveP2, HazardShape.Cone, 10f, 0.785f,
                activeOnlyDuringCast: false, enemyOids: [OidGilgameshP2], originAtTarget: false));

            ActivatePersistentComponent(new Stage2OwnershipComponent(this));
        }
    }

    /// <summary>Registers verified Stage 1 non-hazard shells and unavoidable pulses.</summary>
    private sealed class Stage1OwnershipComponent : EncounterComponent
    {
        public Stage1OwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(3314u); // Silk
            sink.RegisterOwnedActionId(3315u); // Gale shell
            sink.RegisterOwnedActionId(3317u); // Kamaitachi shell
            sink.RegisterOwnedActionId(3318u); // Gust
            sink.RegisterOwnedActionId(3319u); // Turbulence
            sink.RegisterOwnedActionId(3322u); // White Wind
            sink.RegisterOwnedActionId(3323u); // Chicken Song
            sink.RegisterOwnedActionId(3324u); // Grand Entrance
            sink.RegisterOwnedActionId(3353u); // Tiny Song
        }
    }

    /// <summary>Registers verified Stage 2 non-hazard shells and single-target actions.</summary>
    private sealed class Stage2OwnershipComponent : EncounterComponent
    {
        public Stage2OwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(3326u); // Shock shell
            sink.RegisterOwnedActionId(3328u); // Dragon shell
            sink.RegisterOwnedActionId(3331u); // Dragon Rise shell
            sink.RegisterOwnedActionId(3332u); // Dragon's Eye
            sink.RegisterOwnedActionId(3333u); // Sword Dance shell
            sink.RegisterOwnedActionId(3335u); // Capture
            sink.RegisterOwnedActionId(3336u); // Setsugekka shell
        }
    }
}
