using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T05rubyweapon;

/// <summary>
/// Verified ECS encounter script for Cinder Drift Normal ('t05rubyweapon', T897 / CFC 717).
/// Built from offline Lumina geometry, planmap.lgb, and BMR baseline cross-checked against ex4rubyweapon (T912).
/// Strictly isolated from ex4rubyweapon extreme-only IDs (0x2CE2, 19121, 19134, 19145-19245, 19716-19717, 20072, 20144-20145).
/// </summary>
public sealed class T05rubyweaponEncounterScript : EcsEncounterModule
{
    public const string Key = "t05rubyweapon";
    public const uint MapTerritoryId = 897u;

    // Verified Normal boss OID (distinct from EX4 0x2CE2u).
    public const uint OidBoss = 0x2CDCu; // 11484 The Ruby Weapon (Normal)

    // Verified T05 Normal hazardous and hint actions (Lumina 19089-19144, 19714-19715, 20011, 20071).
    public const uint AidRavensclaw = 19091u;        // 7.0s, Circle 8y (Omen 1)
    public const uint AidBurstLarge = 19092u;        // 0.5s, Circle 8y (Omen 0)
    public const uint AidBurstSmall = 19093u;        // 0.5s, Circle 6y (Omen 0)
    public const uint AidLiquefaction = 19094u;      // 4.0s, Mitigation hint (CT=1, manual ownership)
    public const uint AidUndermine = 19095u;         // 4.0s, Mitigation hint (CT=6, manual ownership)
    public const uint AidRubyDynamo = 19104u;        // 5.0s, Donut 40 / 8.5 (Omen 279)
    public const uint AidRavensflight = 19105u;      // 8.0s, Mitigation hint (CT=1, manual ownership)
    public const uint AidOptimizedUltimaP1 = 19112u; // 4.0s, Raidwide (ER=40)
    public const uint AidOptimizedUltimaP2 = 19113u; // 15.0s, Mitigation hint (ER=40, manual ownership)
    public const uint AidScreech = 19124u;           // 1.5s, Circle 8y (Omen 0)
    public const uint AidBradamante = 19132u;        // 5.0s, Rect 40x6 -> hw=3 (Omen 2)
    public const uint AidRubyClaw = 19135u;          // 4.0s, Tankbuster
    public const uint AidRubyFlare = 19137u;         // 4.0s, Raidwide (ER=40)
    public const uint AidHomingLasers = 19139u;      // 5.0s, Spread 6y (HM 139)
    public const uint AidHighPowerLasers = 19141u;   // 5.5s, Stack 6y (HM 62)
    public const uint AidRubyRay = 19142u;           // 5.0s, Rect 40x17 -> hw=8.5 (Omen 0)
    public const uint AidStamp = 19143u;             // 5.0s, Tankbuster
    public const uint AidOutrage = 19144u;           // 7.0s, Raidwide (ER=40)
    public const uint AidBurstDelayed = 19714u;      // 6.7s, Circle 6y (Omen 1)
    public const uint AidBurstFast = 19715u;         // 1.2s, Circle 6y (Omen 1)
    public const uint AidLanding = 20011u;           // 6.0s, Mitigation hint (Omen 251, manual ownership)
    public const uint AidMeteorStream = 20071u;      // 0s resolve, Spread 4y (HM 224; distinct from EX4 20072u)

    // Verified T05 Normal headmarkers (BMR CFC 717 baseline; zero fabricated icons/tethers/MapEffects).
    public const uint IconStack = 62u;         // -> 19141 High-powered Homing Lasers (5.5s)
    public const uint IconHomingLaser = 139u;  // -> 19139 Homing Lasers (5.0s)
    public const uint IconMeteorStream = 224u; // -> 20071 Meteor Stream (4.1s)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T05rubyweaponEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Circular arena r=20 sits between planmap.lgb LVD_cmn_base_01 (r=19) and LVD_maprange_01 (r=22).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(OidBoss, 10, isBoss: true);

        // Explicit Lumina cast durations (fixing SimpleAoe 4.0s default truncation/bloat).
        // Clean Omen actions 19089/19098/19101-19103 and Omen 27 decay 19123 stay unowned for AutoHazardSensor.
        b.SimpleAoe(AidScreech, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 1.5f);
        b.SimpleAoe(AidBradamante, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidRubyDynamo, HazardShape.Donut, 40f, 8.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidBurstDelayed, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.7f);
        b.SimpleAoe(AidBurstFast, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 1.2f);
        b.SimpleAoe(AidBurstSmall, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 0.5f);
        b.SimpleAoe(AidBurstLarge, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 0.5f);
        b.SimpleAoe(AidRavensclaw, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidRubyRay, HazardShape.Rect, 40f, 8.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);

        // Hints (all 5 Mitigation visual IDs are manually registered in RubyWeaponOwnershipComponent).
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidLanding, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidRavensflight, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidUndermine, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidLiquefaction, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidRubyClaw, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidStamp, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidOptimizedUltimaP2, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRubyFlare, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidOutrage, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidOptimizedUltimaP1, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconMeteorStream, 4f, durationSec: 4.1f, clearActionId: AidMeteorStream));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconStack, AidHighPowerLasers, 6f, durationSec: 5.5f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconHomingLaser, 6f, durationSec: 4.9f, clearActionId: AidHomingLasers));
        ActivatePersistentComponent(new RubyWeaponOwnershipComponent(this));
    }

    /// <summary>
    /// Manually registers all 5 Mitigation visual IDs (CombatHintsComponent skips Mitigation),
    /// belt-and-suspenders TankBuster/Raidwide IDs, and verified T05 Normal CastType=1 cast shells.
    /// </summary>
    private sealed class RubyWeaponOwnershipComponent : EncounterComponent
    {
        public RubyWeaponOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Mitigation visual IDs (not auto-registered by CombatHintsComponent).
            sink.RegisterOwnedActionId(AidLanding);
            sink.RegisterOwnedActionId(AidRavensflight);
            sink.RegisterOwnedActionId(AidUndermine);
            sink.RegisterOwnedActionId(AidLiquefaction);
            sink.RegisterOwnedActionId(AidOptimizedUltimaP2);

            // Belt-and-suspenders registration for TankBuster / Raidwide hint IDs.
            sink.RegisterOwnedActionId(AidRubyClaw);
            sink.RegisterOwnedActionId(AidStamp);
            sink.RegisterOwnedActionId(AidRubyFlare);
            sink.RegisterOwnedActionId(AidOutrage);
            sink.RegisterOwnedActionId(AidOptimizedUltimaP1);

            // Verified T05 Normal CastType=1 cast shells and instant helpers (all strictly < 19145).
            sink.RegisterOwnedActionId(19090u); // Flexiclaw shell (3s)
            sink.RegisterOwnedActionId(19096u); // Cut and Run shell (0.9s)
            sink.RegisterOwnedActionId(19097u); // Helicoclaw shell (6s)
            sink.RegisterOwnedActionId(19100u); // Claw dash shell (5s)
            sink.RegisterOwnedActionId(19114u); // Meteor Project shell (3s)
            sink.RegisterOwnedActionId(19115u); // Meteor Project shell (3s)
            sink.RegisterOwnedActionId(19116u); // Meteor Project shell (3s)
            sink.RegisterOwnedActionId(19120u); // Magitek Comet shell (3s)
            sink.RegisterOwnedActionId(19126u); // Magitek Comet II shell (3s)
            sink.RegisterOwnedActionId(19127u); // Meteor helper shell (0s)
            sink.RegisterOwnedActionId(19128u); // Meteor helper shell (0s)
            sink.RegisterOwnedActionId(19131u); // Bradamante boss cast shell paired with 19132 (4s)
            sink.RegisterOwnedActionId(19133u); // Negative Persona shell (3s)
            sink.RegisterOwnedActionId(19136u); // Ruby Claw follow-up hit (0s)
            sink.RegisterOwnedActionId(19138u); // Homing Lasers boss cast shell paired with 19139 (4s)
            sink.RegisterOwnedActionId(19140u); // High-powered Homing Lasers boss cast shell paired with 19141 (5s)
        }
    }
}
