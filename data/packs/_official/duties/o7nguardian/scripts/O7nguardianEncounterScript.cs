using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O7nguardian;

/// <summary>
/// Verified ECS encounter script for Sigmascape V3.0 Normal ('o7nguardian', T750 / CFC 288).
/// Built from offline Lumina geometry, planmap.lgb (Box hw=25, hl=25), and 3 independent FFLogs v2
/// normal kill logs (diff=100). Strictly isolated from O7S savage-only IDs (10098+, 10685-10686).
/// </summary>
public sealed class O7nguardianEncounterScript : EcsEncounterModule
{
    public const string Key = "o7nguardian";
    public const uint MapTerritoryId = 750u;

    // Verified O7N actors (3/3 FFLogs normal kills).
    public const uint OidBoss = 0x20CBu;       // 8395 Guardian (Normal)
    public const uint OidAirForce = 0x20CCu;   // 8396 Air Force add
    public const uint OidMissile = 0x20CDu;    // 8397 Missile
    public const uint OidDadaluma = 0x20CEu;   // 8398 Dadaluma add
    public const uint OidUltros = 0x20CFu;     // 8399 Ultros add
    public const uint OidTentacle = 0x20D0u;   // 8400 Tentacle
    public const uint OidBibliotaph = 0x20EFu; // 8431 Bibliotaph add

    // Verified O7N hazardous and hint actions.
    public const uint AidDiffractiveCone = 10047u;    // 3.0s, Cone 63.5y 90 deg (Omen 4)
    public const uint AidInk = 10077u;                // 3.0s, Circle 8y (Omen 1)
    public const uint AidTentacle = 10079u;           // 3.0s, Circle 8y (Omen 1)
    public const uint AidWallop = 10080u;             // 3.0s, Rect 57.2x5 (Omen 2)
    public const uint AidDiffractiveCircle = 10081u;  // 2.0s, Circle 10y (Omen 1)
    public const uint AidShockwaveKb = 10086u;        // 2.0s, Radial knockback (17.7y measured, 20y conservative)
    public const uint AidAuraCannon = 10087u;         // 3.0s, Rect 62.7x5 (Omen 2)
    public const uint AidMagitekRay = 10091u;         // 3.0s, Rect 44.2x3 (Omen 0)
    public const uint AidArmAndHammer = 10092u;       // 4.0s, Tankbuster
    public const uint AidDiffractivePlasma = 10094u;  // 4.0s, Raidwide (ER=60)
    public const uint AidMainCannon = 10097u;         // 3.0s, Circle 18y proximity core (Omen 27)
    public const uint AidAbyssalDrain = 10687u;       // 4.0s, Raidwide (Omen 187)
    public const uint AidMagicBurst = 10688u;         // 4.0s, Circle 15y (Omen 1)

    // Verified O7N headmarker and NPC-to-NPC tethers (3/3 FFLogs normal kills).
    public const uint IconMissilePrey = 30u; // 0x001E -> 10093 Missile (5.13-5.21s lead)
    public const uint TetherHelperA = 17u;   // 0x0011 -> NPC(8395) -> NPC(6358)
    public const uint TetherHelperB = 69u;   // 0x0045 -> NPC(6358) -> NPC(8395)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O7nguardianEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Real square arena verified by planmap.lgb LVD_Maprange_01 (Box hw=25, hl=25)
        // and 3/3 FFLogs player envelopes ([-19.32..18.66] x [-19.93..19.87]).
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidAirForce, 9, isBoss: false);
        b.Oid(OidMissile, 5, isBoss: false);
        b.Oid(OidDadaluma, 9, isBoss: false);
        b.Oid(OidUltros, 9, isBoss: false);
        b.Oid(OidTentacle, 6, isBoss: false);
        b.Oid(OidBibliotaph, 9, isBoss: false);

        // Explicit Lumina cast durations (fixing SimpleAoe 4.0s default bloat).
        b.SimpleAoe(AidMainCannon, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidMagicBurst, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidAuraCannon, HazardShape.Rect, 62.7f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidDiffractiveCone, HazardShape.Cone, 63.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidMagitekRay, HazardShape.Rect, 44.2f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidWallop, HazardShape.Rect, 57.2f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidTentacle, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidInk, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidDiffractiveCircle, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.0f);

        // Raidwides and Tankbuster hints.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAbyssalDrain, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidArmAndHammer, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDiffractivePlasma, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(
            this, [OidAirForce, OidDadaluma, OidUltros, OidBibliotaph], priority: 10));

        // Shockwave (10086): verified radial knockback (17.6-17.7y measured; keeps conservative 20y).
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidShockwaveKb, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));

        // Explicit ownership for CombatHints, HM 30 (Missile prey), NPC tethers 17/69, and non-hazard shells.
        ActivatePersistentComponent(new GuardianOwnershipComponent(this));
    }

    /// <summary>
    /// Explicitly registers CombatHint action IDs, Missile headmarker 30, NPC-to-NPC tethers 17/69,
    /// and verified O7N non-hazard cast shells/instant resolves (3/3 FFLogs kills).
    /// </summary>
    private sealed class GuardianOwnershipComponent : EncounterComponent
    {
        public GuardianOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Belt-and-suspenders registration for CombatHint action IDs.
            sink.RegisterOwnedActionId(AidAbyssalDrain);
            sink.RegisterOwnedActionId(AidArmAndHammer);
            sink.RegisterOwnedActionId(AidDiffractivePlasma);

            // Verified O7N non-hazard cast shells and instant resolve helpers (3/3 FFLogs kills).
            sink.RegisterOwnedActionId(10066u); // Load Demon Simulation shell (15s)
            sink.RegisterOwnedActionId(10076u); // Load shell (5s)
            sink.RegisterOwnedActionId(10078u); // Load Tentacle Simulation shell (3s)
            sink.RegisterOwnedActionId(10082u); // Arm Bombs shell (3s)
            sink.RegisterOwnedActionId(10083u); // Dimensional Wave instant raidwide (0s, ER=50)
            sink.RegisterOwnedActionId(10084u); // Load Missile Simulation shell (3s)
            sink.RegisterOwnedActionId(10085u); // Bomb instant explosion (0s, ER=3)
            sink.RegisterOwnedActionId(10089u); // Super Chakra Burst instant (0s, ER=60)
            sink.RegisterOwnedActionId(10090u); // Chakra Burst tower resolve (0s, ER=3)
            sink.RegisterOwnedActionId(10093u); // Missile prey hit paired with HM 30 (0s)
            sink.RegisterOwnedActionId(10095u); // Materialize shell (4s)
            sink.RegisterOwnedActionId(10096u); // Chain Cannon instant (0s, ER=8)
            sink.RegisterOwnedActionId(10551u); // Helper instant shell (0s)
            sink.RegisterOwnedActionId(10552u); // Helper instant shell (0s)
            sink.RegisterOwnedActionId(10720u); // Helper instant shell (0s)
            sink.RegisterOwnedActionId(10721u); // Helper instant shell (0s)
            sink.RegisterOwnedActionId(10758u); // Helper instant shell (0s)
            sink.RegisterOwnedActionId(11072u); // Minor explosion instant (0s, ER=6)

            // Missile prey headmarker (suppresses generic 5y circle noise).
            sink.RegisterOwnedHeadmarkerId(IconMissilePrey);

            // Boss-to-helper NPC tethers (suppresses generic 2y capsule wall noise).
            sink.RegisterOwnedTetherId(TetherHelperA);
            sink.RegisterOwnedTetherId(TetherHelperB);
        }
    }
}
