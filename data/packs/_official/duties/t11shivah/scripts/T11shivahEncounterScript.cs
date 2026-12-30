using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T11shivah;

/// <summary>
/// Encounter script for The Akh Afah Amphitheatre (Hard) (t11shivah, Territory 377, CFC 79).
/// Cross-checked against CN client Lumina action block (2451..2468), statuses (604/905),
/// existing BMR CFC 79 stub, EX6 Shiva blacklist (ex6shiva, Territory 378), and E8 Shiva exclusion.
/// No standalone FFLogs Normal Trial Zone; planmap.lgb has no MapRange/EventRange boxes (radius 20y
/// corroborated by Lumina 2457u/2464u ER=20 and matching ex6shiva).
/// </summary>
public sealed class T11shivahEncounterScript : EcsEncounterModule
{
    public const string Key = "t11shivah";
    public const uint MapTerritoryId = 377u;

    // Actor OID (preserved from BMR CFC 79; EX6 0xD01..0xD03u strictly excluded).
    public const uint OidShiva = 0xC1Cu;

    // Action IDs (verified contiguous CN Lumina block 2451..2468; EX6 3040..3051 strictly excluded).
    public const uint AidIcebrand = 2454u;           // 0.0s, CT=3, er=12, Omen=0 (Sword frontal cleave)
    public const uint AidHailstorm = 2456u;          // 3.0s, CT=2, r=100, er=6 (resolves HM 29u)
    public const uint AidPermafrost = 2457u;         // 1.0s, CT=2, er=20, Omen=59 (full-arena ice floor; left unowned)
    public const uint AidIcicleImpact = 2462u;       // 5.0s, CT=2, er=10, Omen=58 (up to 5 concurrent circles)
    public const uint AidGlacierBash = 2465u;        // 3.0s, CT=3, r=8, er=8, Omen=0 (frontal stun cone)
    public const uint AidDiamondDust = 2466u;        // 9.0s, CT=5, er=60 (shared Raidwide transition)

    // Headmarker ID (preserved from BMR CFC 79; EX6 HM 26u excluded).
    public const uint IconHailstorm = 29u;           // -> 2456u

    // Status IDs verified in CN Lumina:
    // 604 = Thin Ice (slide when moving; legacy BMR misclassified as NoMovement).
    // 905 = Freezing (4 stacks -> Deep Freeze; NOT NoMovement, removed).
    public const uint StatusThinIce = 604u;

    // r1fc planmap.lgb contains no MapRange/EventRange boxes; Circle(0,0,20f) matches Lumina
    // 2457u Permafrost (ER=20) and 2464u Heavenly Strike (ER=20) plus sibling ex6shiva.
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T11shivahEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidShiva, 10, isBoss: true);
        // Raidwide 2466u is registered in OwnedActionIds by CombatHintsComponent.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiamondDust, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Glacier Bash (2465u): fixes legacy b.SimpleAoe default 4.0s and CastLocation origin (Lumina 3.0s, CT=3).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidGlacierBash,
            HazardShape.Cone,
            10f,
            1.047f,
            0f,
            AoeOriginSource.SourceActor,
            isChargeRect: false,
            defaultDurationSec: 3.0f));
        // Icicle Impact (2462u): fixes legacy default 4.0s truncation (Lumina castSec = 5.0s).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidIcicleImpact,
            HazardShape.Circle,
            10f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 5.0f,
            maxCasts: 5));
        // Scope Icebrand (2454u) cleave to OidShiva so adds do not emit fake 14y cones.
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidIcebrand,
            HazardShape.Cone,
            14f,
            1.047f,
            activeOnlyDuringCast: false,
            enemyOids: [OidShiva],
            originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this,
            IconHailstorm,
            6f,
            durationSec: 3.1f,
            clearActionId: AidHailstorm));
        // Thin Ice (604u): replaces legacy bogus StayMoveStatus(NoMovement).
        ActivatePersistentComponent(new ThinIceComponent(this, StatusThinIce, slideDistanceYalms: 10f, stopAtWall: true));
        ActivatePersistentComponent(new ShivaHardOwnershipComponent(this));
    }

    /// <summary>
    /// Owns verified Shiva (Hard) stance/shell/instant actions from CN Lumina block 2451..2468.
    /// Auto-attacks (2458, 2459, 2463) and full-arena Omen=59 floor warning (2457) remain unowned.
    /// </summary>
    private sealed class ShivaHardOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedActionIds =
        [
            2451u, 2452u, 2453u, 2455u,
            2460u, 2461u, 2464u, 2467u, 2468u
        ];

        public ShivaHardOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedActionIds.Length; i++)
                sink.RegisterOwnedActionId(OwnedActionIds[i]);
        }
    }
}
