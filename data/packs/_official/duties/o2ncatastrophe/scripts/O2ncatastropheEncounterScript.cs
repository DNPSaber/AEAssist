using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O2ncatastrophe;

/// <summary>
/// Verified ECS encounter script for Deltascape V2.0 Normal ('o2ncatastrophe', T692 / CFC 253).
/// Built from offline Lumina geometry, planmap.lgb (Cylinder r=20 at (0,0)), and 3 independent FFLogs v2
/// normal kill logs (diff=100). Strictly isolated from O2S savage-only IDs.
/// </summary>
public sealed class O2ncatastropheEncounterScript : EcsEncounterModule
{
    public const string Key = "o2ncatastrophe";
    public const uint MapTerritoryId = 692u;

    // Verified O2N actors (3/3 FFLogs normal kills).
    public const uint OidBoss = 0x1E5Du;              // 7773 Catastrophe (Normal)
    public const uint OidPotentPetrosphere = 0x1E5Eu; // 7774 Potent Petrosphere (gold orb, 9475)
    public const uint OidPetrosphere = 0x1E5Fu;       // 7775 Petrosphere (purple orb, 9491)
    public const uint OidFleshyMember = 0x1F4Cu;      // 8012 Fleshy Member (tentacle)

    // Verified O2N hazardous and hint actions.
    public const uint AidMinus100Gs = 9471u;          // 8.0s, Mitigation hint (manual ownership required)
    public const uint Aid100Gs = 9467u;               // 3.0s, Mitigation hint (manual ownership required)
    public const uint AidGravitationalBurst = 9478u;  // 0s resolve, ER=7y stack paired with HM 113 (5.12s lead)
    public const uint AidDemonEye = 9485u;            // 5.0s, Gaze (VFX=25)
    public const uint AidParanormalWave = 9486u;      // 0s instant cleave, Cone 10y 120 deg
    public const uint AidEvilsphere = 9487u;          // 5.0s, Tankbuster
    public const uint AidGravitationalWave = 9488u;   // 3.0s, Raidwide (ER=50)
    public const uint AidEarthquakeLong = 9490u;      // 5.0s, Raidwide cast -> 9493 (avg 8.9k unmitigated)
    public const uint AidEarthquakeLongHit = 9493u;   // 0s instant resolve for 9490 (ER=50)
    public const uint AidManiacalProbe = 9616u;       // 3.0s, Circle 4y (Omen 144)

    // Verified O2N headmarker (3/3 FFLogs normal kills; 0 tethers observed).
    public const uint IconGravitationalBurst = 113u;  // 0x0071 -> 9478 (5.12s lead)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O2ncatastropheEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Real circular arena verified by planmap.lgb LVD_maprange_01 (Cylinder center=(0,0) r=20)
        // and 3/3 FFLogs live envelopes ([-17.02..16.98] x [-19.00..18.84]).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidPotentPetrosphere, 5, isBoss: false);
        b.Oid(OidPetrosphere, 5, isBoss: false);
        b.Oid(OidFleshyMember, 6, isBoss: false);

        // Explicit Lumina cast duration (fixing SimpleAoe 4.0s default bloat from 3.0s).
        b.SimpleAoe(AidManiacalProbe, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);

        // Hints (both Mitigation visual IDs are manually registered in CatastropheOwnershipComponent).
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidEvilsphere, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidMinus100Gs, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: Aid100Gs, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidGravitationalWave, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEarthquakeLong, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // HM 113 -> 9478 (5.12s measured lead, bumped from 5.2f to 5.5f for safety margin).
        ActivatePersistentComponent(new StackWithIconComponent(this, IconGravitationalBurst, AidGravitationalBurst, 7f, durationSec: 5.5f));
        ActivatePersistentComponent(new CleaveComponent(this, AidParanormalWave, HazardShape.Cone, 10f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new Gaze(this, AidDemonEye, invertLookAt: false));
        ActivatePersistentComponent(new CatastropheOwnershipComponent(this));
    }

    /// <summary>
    /// Manually registers both Mitigation visual IDs (CombatHintsComponent skips Mitigation),
    /// belt-and-suspenders TankBuster/Raidwide IDs, and verified O2N non-hazard cast shells/instant resolves.
    /// </summary>
    private sealed class CatastropheOwnershipComponent : EncounterComponent
    {
        public CatastropheOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Mitigation visual IDs (not auto-registered by CombatHintsComponent).
            sink.RegisterOwnedActionId(AidMinus100Gs);
            sink.RegisterOwnedActionId(Aid100Gs);

            // Belt-and-suspenders registration for TankBuster / Raidwide IDs.
            sink.RegisterOwnedActionId(AidEvilsphere);
            sink.RegisterOwnedActionId(AidGravitationalWave);
            sink.RegisterOwnedActionId(AidEarthquakeLong);
            sink.RegisterOwnedActionId(AidEarthquakeLongHit);

            // Verified O2N CastType=1 cast shells and instant resolve helpers (3/3 FFLogs kills).
            sink.RegisterOwnedActionId(9378u); // Epicenter boss cast shell (3s)
            sink.RegisterOwnedActionId(9381u); // Main Quake instant resolve (0s, ER=17)
            sink.RegisterOwnedActionId(9468u); // 100 Gs instant pulse (0s)
            sink.RegisterOwnedActionId(9472u); // -100 Gs instant resolve (0s)
            sink.RegisterOwnedActionId(9473u); // -100 Gs instant resolve (0s)
            sink.RegisterOwnedActionId(9474u); // Antilight boss cast shell (3s)
            sink.RegisterOwnedActionId(9475u); // Potent Petrosphere instant explosion (0s, ER=15)
            sink.RegisterOwnedActionId(9476u); // Gravitational Manipulation shell (5s)
            sink.RegisterOwnedActionId(9477u); // Gravitational Manipulation instant (0s)
            sink.RegisterOwnedActionId(9482u); // Gravitational Distortion instant (0s)
            sink.RegisterOwnedActionId(9489u); // Earthquake shell (0s)
            sink.RegisterOwnedActionId(9491u); // Petrosphere instant explosion (0s, ER=15)
            sink.RegisterOwnedActionId(9492u); // Earthquake instant raidwide (0s, ER=50)
            sink.RegisterOwnedActionId(9494u); // Demon Eye instant gaze hit (0s, ER=100)
            sink.RegisterOwnedActionId(9615u); // Maniacal Probe boss cast shell (5s)
        }
    }
}
