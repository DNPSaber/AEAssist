using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06rathalos;

/// <summary>
/// Verified ECS encounter script for The Great Hunt Normal ('t06rathalos', T761 / CFC 474).
/// Built from offline Lumina action/status dumps, planmap.lgb / bg.lgb terrain collision boxes
/// (Circle (100,100) r=24.5f), and BMR baseline cross-checked against ex5rathalos (T762).
/// Strictly isolated from EX5 extreme-only IDs (0x212F-0x2134, 10323-10344, 11530-11531).
/// </summary>
public sealed class T06rathalosEncounterScript : EcsEncounterModule
{
    public const string Key = "t06rathalos";
    public const uint MapTerritoryId = 761u;

    // Verified Normal actor OIDs (distinct from EX5 0x212F-0x2134).
    public const uint OidBoss = 0x2129u;          // 8489 Rathalos (Normal)
    public const uint OidAddSteppeSheep = 0x212Cu;
    public const uint OidAddCoeurl = 0x212Du;
    public const uint OidAddExtra = 0x212Bu;
    public const uint OidAddGarula = 0x212Eu;
    public const uint OidAddCleave = 0x212Au;

    // Verified T06 Normal action IDs (Lumina 10345-10367, 11450, plus paired Normal 11532-11533).
    public const uint AidSpreadFlamingRecoil = 10350u; // 5.0s, CT=2, ER=5, spread
    public const uint AidStackFireball = 10358u;       // 5.0s, CT=2, ER=5, ground fireball stack
    public const uint AidStackFireballAir = 11532u;    // 3.0s, CT=2, ER=5, Normal counterpart of EX5 11530
    public const uint AidLullaby = 10363u;             // 3.0s, CT=5, ER=3, Omen=1
    public const uint AidHeadbutt = 10364u;            // 2.5s, CT=4, ER=3, XA=3, Omen=2
    public const uint AidWideBlaster = 10365u;         // 5.5s, CT=13, ER=31, Omen=5
    public const uint AidHeaveCleave = 10366u;         // 0s, CT=3, ER=9, Cleave on 0x212A
    public const uint AidRushCharge = 10367u;          // 2.0s, CT=8, XA=8, Omen=2 charge rect

    // Verified fireball puddle drop action IDs and persistent object OID.
    public const uint AidFireballDrop = 11450u;        // 0s, CT=2, ER=5
    public const uint AidFireballAirDrop = 11533u;     // 0s, CT=2, ER=5, Normal counterpart of EX5 11531
    public const uint OidFirePuddle = 2005287u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T06rathalosEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Real circular arena confirmed by planmap.lgb LVD_maprange_01 (Cylinder center=(100,99.06) r=26.5),
        // LVD_gimmick_00_common (r=24 / r=18), bg.lgb (11 pushPlayerOut boxes at 24.02-26.68y from (100,100)),
        // and ex5rathalos parity.
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 24.5f));
        b.Oid(OidBoss, 10, isBoss: true);

        // Explicit Lumina cast durations (fixing SimpleAoe 4.0s default bloat on 10363/10364/10367
        // and fixing 1.5s early truncation on 10365 Wide Blaster).
        // Clean Omen=194 action 10359 (Roundhouse Kick, 3.0s, CT=13, ER=8) stays unowned for AutoHazardSensor.
        b.SimpleAoe(AidLullaby, HazardShape.Circle, 3.7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidRushCharge, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true, defaultDurationSec: 2.0f);
        b.SimpleAoe(AidWideBlaster, HazardShape.Cone, 31f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.5f);
        b.SimpleAoe(AidHeadbutt, HazardShape.Rect, 4.92f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.5f);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(
            this, [OidAddSteppeSheep, OidAddCoeurl, OidAddExtra, OidAddGarula, OidAddCleave], priority: 10));
        ActivatePersistentComponent(new VoidzoneComponent(
            this, 5f, entityDataId: OidFirePuddle, dropActionId: AidFireballDrop, dropActionIds: [AidFireballAirDrop]));
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidStackFireball, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new StackWithCastComponent(
            this, AidStackFireballAir, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new CleaveComponent(
            this, AidHeaveCleave, HazardShape.Cone, 13f, 1.047f, activeOnlyDuringCast: false, enemyOids: [OidAddCleave], originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidSpreadFlamingRecoil, 5f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new RathalosOwnershipComponent(this));
    }

    /// <summary>
    /// Registers verified T06 Normal non-hazard shells, CT=1 hits, and instant full-arena raidwides
    /// strictly inside the Normal 10345-10357 block. Zero fabricated headmarkers, tethers, or MapEffects.
    /// </summary>
    private sealed class RathalosOwnershipComponent : EncounterComponent
    {
        public RathalosOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(10345u); // Roar (0s, CT=5, ER=15, no omen)
            sink.RegisterOwnedActionId(10351u); // Lanolin (2.5s, CT=1, sheep buff shell)
            sink.RegisterOwnedActionId(10353u); // Seismic Howl (0s, CT=1, add shell)
            sink.RegisterOwnedActionId(10355u); // Claw (0s, CT=1, melee hit)
            sink.RegisterOwnedActionId(10356u); // Roar (0s, CT=5, ER=50, raidwide, Normal counterpart of EX5 10333)
            sink.RegisterOwnedActionId(10357u); // King of the Skies (0s, CT=2, ER=50, ultimate, Normal counterpart of EX5 10334)
        }
    }
}
