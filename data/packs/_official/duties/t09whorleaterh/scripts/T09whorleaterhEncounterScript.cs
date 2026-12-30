using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T09whorleaterh;

/// <summary>
/// Encounter script for The Whorleater (Hard, t09whorleaterh, Territory 281 / CFC 72).
/// Verified against local Lumina Action tables (1854-1879), bg.lgb/planmap.lgb (o1fa_a1_stge1.pcb
/// at origin), and Wiki semantics. Strictly isolated from Whorleater Extreme/duplicate IDs (2083-2203).
/// </summary>
public sealed class T09whorleaterhEncounterScript : EcsEncounterModule
{
    public const string Key = "t09whorleaterh";
    public const uint MapTerritoryId = 281u;

    private const uint OidBoss = 0xA67u;            // Leviathan

    private const uint AidDrawIn = 1854u;           // Instant single-target (CT=1, R=40)
    private const uint AidAquaBreath = 1855u;       // Instant cone/pbAoE (CT=5, ER=10)
    private const uint AidTailWhip = 1856u;         // Instant tail sweep (CT=5, ER=10)
    private const uint AidScaleDarts = 1857u;       // Instant ranged (CT=1, R=50)
    private const uint AidWaterspoutShell = 1858u;  // Instant trigger (CT=1, R=50)
    private const uint AidWaterspoutHit = 1859u;    // Instant puddle hit (CT=2, ER=4, TA=true)
    private const uint AidBodySlam = 1860u;         // Instant slam line (CT=4, ER=30, XA=10)
    private const uint AidSpinningDiveA = 1861u;    // Instant dive line (CT=4, ER=46, XA=16)
    private const uint AidBindShot = 1862u;         // Instant bind (CT=1, R=50)
    private const uint AidBilgePuncture = 1863u;    // Instant cone (CT=3, ER=8)
    private const uint AidAquaOrb = 1864u;          // Waterspout cast (2.5s, CT=2, ER=5, Omen=1, TA=true)
    private const uint AidDreadstorm = 1865u;       // Dreadstorm cast (3.0s, CT=2, ER=6, Omen=1, TA=true)
    private const uint AidDreadWash = 1866u;        // Sahagin raidwide cast (3.5s, CT=5, ER=40, Omen=0)
    private const uint AidTidalRoarShell = 1867u;   // Tidal Roar trigger (CT=1)
    private const uint AidTidalRoarHit = 1868u;     // Tidal Roar raidwide (CT=5, ER=60)
    private const uint AidSpinningDiveB = 1869u;    // Instant dive line (CT=4, ER=46, XA=16)
    private const uint AidDrainAether = 1870u;      // Gyre Spume drain (CT=1, R=50)
    private const uint AidSplash = 1871u;           // Gyre Spume death raidwide (CT=5, ER=50)
    private const uint AidTidalWave = 1872u;        // Ultimate raidwide (CT=5, ER=60)
    private const uint AidGrandFall = 1873u;        // Grand Fall circle (3.0s, CT=2, ER=8, Omen=44, TA=true)
    private const uint AidDreadTideShell = 1876u;   // Dread Tide trigger (CT=1, R=50)
    private const uint AidDreadTideA = 1877u;       // Dread Tide splash (CT=2, ER=2, TA=true)
    private const uint AidDreadTideB = 1878u;       // Dread Tide splash (CT=2, ER=3, TA=true)
    private const uint AidDreadTideC = 1879u;       // Dread Tide splash (CT=2, ER=4, TA=true)

    private const uint EobjAquaOrbPuddle = 2003504u;
    private const uint EobjDreadstormPuddle = 2003505u;

    private static readonly CombatHintRule[] HintRules =
    [
        new CombatHintRule
        {
            Kind = CombatHintKind.Raidwide,
            ActionId = AidDreadWash,
            StatusId = 0u,
            Severity = 3,
            HintCode = "raidwide_dreadwash"
        }
    ];

    private static readonly uint[] VerifiedAuxiliaryActionIds =
    [
        AidDrawIn,
        AidAquaBreath,
        AidTailWhip,
        AidScaleDarts,
        AidWaterspoutShell,
        AidWaterspoutHit,
        AidBodySlam,
        AidSpinningDiveA,
        AidBindShot,
        AidBilgePuncture,
        AidTidalRoarShell,
        AidTidalRoarHit,
        AidSpinningDiveB,
        AidDrainAether,
        AidSplash,
        AidTidalWave,
        AidDreadTideShell,
        AidDreadTideA,
        AidDreadTideB,
        AidDreadTideC
    ];

    // Confirmed real origin-centered barge deck: bg.lgb o1fa_a1_stge1.pcb at (0,0,0), 29y x 39y deck.
    private static ArenaBoundsSpec CreateArenaBounds() =>
        ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 14.5f, 19.5f, 0f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T09whorleaterhEncounterScript()
        : base(CreateArenaBounds())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(CreateArenaBounds());
        b.Oid(OidBoss, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Grand Fall (Lumina cast=3.0s, ER=8, Omen=44, TA=true) - fixes default 4.0s inflation.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidGrandFall, HazardShape.Circle, 8f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));

        // Incoming cast telegraphs paired with VoidzoneComponent (dropActionId suppresses AutoHazardSensor,
        // so explicit SimpleAoeComponent restores both pre-impact telegraphs and fixes 1865 radius 5->6f).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidAquaOrb, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new VoidzoneComponent(
            this, 5f, entityDataId: EobjAquaOrbPuddle, dropActionId: AidAquaOrb));

        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidDreadstorm, HazardShape.Circle, 6f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new VoidzoneComponent(
            this, 6f, entityDataId: EobjDreadstormPuddle, dropActionId: AidDreadstorm));

        // Dread Wash (1866u, 3.5s, CT=5, ER=40, Omen=0) is not interruptible by standard role actions (stun/kill).
        ActivatePersistentComponent(new CombatHintsComponent(this, HintRules));

        // Register verified instant/non-hazard T09W actions so AutoHazardSensor does not misfire.
        ActivatePersistentComponent(new WhorleaterOwnershipComponent(this, VerifiedAuxiliaryActionIds));
    }

    /// <summary>Registers verified T09W instant and non-hazard action IDs in the sink ownership bucket.</summary>
    private sealed class WhorleaterOwnershipComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;

        public WhorleaterOwnershipComponent(EncounterModule module, uint[] actionIds)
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
