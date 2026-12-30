using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A5nratfinxtwinkledinks;

/// <summary>
/// Encounter script for Alexander - The Fist of the Son (Normal, A5N, Territory 520 / CFC 136).
/// Verified against FFLogs CN Zone 9 Enc 22 (3 clears, diff=100), Lumina Action/Status tables, and planmap.lgb.
/// Strictly isolated from A5S Savage action IDs (5794-5809).
/// </summary>
public sealed class A5nratfinxtwinkledinksEncounterScript : EcsEncounterModule
{
    public const string Key = "a5nratfinxtwinkledinks";
    public const uint MapTerritoryId = 520u;

    private const uint OidBoss = 0x14E9u;         // 5353 Ratfinx Twinkledinks
    private const uint OidArenaHelper = 0x019Au;  // 410 arena center helper at (0, -190)
    private const uint OidBomb = 0x14EAu;         // 5354 super-sized bomb
    private const uint OidChimera = 0x14EDu;      // 5357 goblin chimera
    private const uint OidCobra = 0x14EFu;        // 5359 oiled cobra

    private const uint AidSteelScales = 5517u;    // Cobra self-buff cast (3.0s, CT=1, ER=0)
    private const uint AidBombsAway = 5520u;      // Boss bomb spawn cast (2.0s, CT=1, ER=0)
    private const uint AidBigBurst = 5521u;       // Bomb explosion (0.0s, CT=2, ER=35, no Omen)
    private const uint AidBoost = 5522u;          // Boss Boost raidwide telegraph (6.0s, CT=1, ER=0)
    private const uint AidShockwaveToss = 5523u;  // Boost raidwide resolve x4 (0.0s, CT=2, ER=50)
    private const uint AidFlameBreath = 5524u;    // Chimera cleave (0.0s, CT=3, ER=6, half-angle unverified)
    private const uint AidGobjab = 5525u;         // Boss single-target tank hit (0.0s, CT=1, R=10)
    private const uint AidGobstraight = 5526u;    // Boss instant line cleave (0.0s, CT=4, ER=40, XA=4 -> hw=2)
    private const uint AidGoblixer = 5528u;       // Boss self-transform (0.0s, CT=1, ER=0)
    private const uint AidHelper1599 = 5529u;     // Helper 410 instant event (CT=1, ER=0)
    private const uint AidWearOff = 5531u;        // Boss self-dispel (0.0s, CT=1, ER=0)
    private const uint AidShockTherapyCast = 5532u;    // Boss Shock Therapy cast (3.0s, CT=1, ER=0)
    private const uint AidShockTherapyResolve = 5533u; // Helper 410 Shock Therapy hit (0.0s, CT=2, ER=45)
    private const uint AidGlupgloop = 5534u;      // Boss Glupgloop ground circle (3.0s, CT=2, ER=8, Omen=1)
    private const uint AidHelper1687 = 5767u;     // Helper 410 instant event (CT=1, ER=0)

    private const uint IconGlupgloop = 23u;       // Headmarker 23 -> 5534 begincast +5.1s, cast end +8.1s
    private const uint EobjGlupgloopPuddle = 2004363u;

    private static readonly uint[] GobstraightBossOids = [OidBoss];

    private static readonly CombatHintRule[] RaidwideHintRules =
    [
        new CombatHintRule
        {
            Kind = CombatHintKind.Raidwide,
            ActionId = AidBoost,
            ResolveActionId = AidShockwaveToss,
            StatusId = 0u,
            Severity = 4,
            HintCode = "raidwide_boost"
        },
        new CombatHintRule
        {
            Kind = CombatHintKind.Raidwide,
            ActionId = AidShockTherapyCast,
            ResolveActionId = AidShockTherapyResolve,
            StatusId = 0u,
            Severity = 3,
            HintCode = "raidwide_shock_therapy"
        }
    ];

    private static readonly uint[] VerifiedAuxiliaryActionIds =
    [
        AidSteelScales,
        AidBombsAway,
        AidBigBurst,
        AidShockwaveToss,
        AidFlameBreath,
        AidGobjab,
        AidGoblixer,
        AidHelper1599,
        AidWearOff,
        AidShockTherapyResolve,
        AidHelper1687
    ];

    // Arena center (0, -190) verified by helper 410 Shock Therapy origin, planmap.lgb LVD_gimmick_03
    // (outer walls +/-22, 4 syringe pads +/-16 r=4), and 3 FFLogs clears (players X [-19.52,19.48],
    // Z [-209.52,-173.28]; bombs Z up to -170.21).
    private static ArenaBoundsSpec CreateArenaBounds() =>
        ArenaBoundsSpec.Rect(new Vector2(0f, -190f), 19.5f, 19.5f, 0f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A5nratfinxtwinkledinksEncounterScript()
        : base(CreateArenaBounds())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(CreateArenaBounds());
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidArenaHelper, 10, isBoss: false);
        b.Oid(OidBomb, 10, isBoss: false);
        b.Oid(OidChimera, 10, isBoss: false);
        b.Oid(OidCobra, 10, isBoss: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Glupgloop ground puddle (Lumina cast=3.0s, ER=8, TargetArea=true) and HM 23 bait (FFLogs +8.1s to resolve).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidGlupgloop,
            HazardShape.Circle,
            8f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Circle,
            8f,
            0f,
            actionId: AidGlupgloop,
            iconId: IconGlupgloop,
            tetherId: 0u,
            isTankBuster: false,
            defaultDurationSec: 8.1f));
        ActivatePersistentComponent(new VoidzoneComponent(
            this,
            8f,
            entityDataId: EobjGlupgloopPuddle,
            dropActionId: 0u));

        // Gobstraight instant frontal line cleave (Lumina CT=4, ER=40, XA=4 -> halfWidth=2).
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidGobstraight,
            HazardShape.Rect,
            40f,
            2f,
            activeOnlyDuringCast: false,
            enemyOids: GobstraightBossOids,
            originAtTarget: false,
            activeWhileCasting: false));

        // Both Boost (5522 -> 5523) and Shock Therapy (5532 -> 5533) use Raidwide so CombatHintsComponent
        // registers their telegraph ActionIds in OwnedActionIds (Mitigation does not register ownership).
        ActivatePersistentComponent(new CombatHintsComponent(this, RaidwideHintRules));

        // Register verified non-hazard / instant A5N action IDs so AutoHazardSensor does not misfire.
        ActivatePersistentComponent(new RatfinxOwnershipComponent(this, VerifiedAuxiliaryActionIds));
    }

    /// <summary>Registers verified A5N non-hazard and instant action IDs in the sink ownership bucket.</summary>
    private sealed class RatfinxOwnershipComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;

        public RatfinxOwnershipComponent(EncounterModule module, uint[] actionIds)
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
