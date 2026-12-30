using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06emeraldweapon;

/// <summary>
/// Verified encounter script for Castrum Marinum Normal ('t06emeraldweapon', T934 / CFC 762).
/// Built from local Lumina geometry, planmap.lgb, and BossModReborn CFC 762 cross-check.
/// No dedicated FFLogs normal zone exists; zero unverified MapEffect/Icon/Tether IDs are fabricated.
/// Strictly isolated from Ex7 Emerald Weapon (T935) exclusive IDs (0x3041u, 21873-21974, 23507u).
/// Shared SE IDs verified in both T06 and Ex7: 20503u, 20504u, 23298u.
/// </summary>
public sealed class T06emeraldweaponEncounterScript : EcsEncounterModule
{
    public const string Key = "t06emeraldweapon";
    public const uint MapTerritoryId = 934u;

    // Verified T06 Normal Boss OID (Ex7 boss is 0x3041u).
    public const uint OidBoss = 0x303Au; // 12346 The Emerald Weapon (Normal)

    // Verified T06 Normal AoE actions with exact Lumina geometry and cast durations.
    public const uint AidTertiusTerminusEstOne = 19262u;   // 11.0s, Circle 5, Omen 1
    public const uint AidEmeraldBeamDonutOuter = 20380u;   // 5.0s, Donut 30/7, Omen 228
    public const uint AidSearingRay = 20381u;              // 6.0s, Cone 25x0.524, Omen 3
    public const uint AidPulseWaveOuter = 20503u;          // 2.8s, Donut 25/20, Omen 319 (shared with Ex7)
    public const uint AidPulseWaveInner = 20504u;          // 2.8s, Donut 20/15, Omen 318 (shared with Ex7)
    public const uint AidPhotonStreamCircle = 21812u;      // 3.0s, Circle 12, Omen 1
    public const uint AidPhotonStreamDonutInner = 21814u;  // 3.0s, Donut 17/10, Omen 307
    public const uint AidPhotonStreamDonutOuter = 21816u;  // 3.0s, Donut 23/16, Omen 308
    public const uint AidEmeraldCrushA = 21820u;           // 7.0s, Circle 6 + radial KB 18y (stopAtWall)
    public const uint AidEmeraldCrushB = 21821u;           // 7.0s, Circle 6 + radial KB 18y (stopAtWall)
    public const uint AidSidescatheA = 21823u;             // 4.0s, Rect 50x12.5, Omen 2
    public const uint AidSidescatheB = 21824u;             // 4.0s, Rect 50x12.5, Omen 2
    public const uint AidSidescatheC = 21825u;             // 4.0s, Rect 50x12.5, Omen 2
    public const uint AidSidescatheD = 21826u;             // 4.0s, Rect 50x12.5, Omen 2
    public const uint AidPulseLaser = 21832u;              // 3.0s, Rect 50x3, Omen 2
    public const uint AidEmeraldShot = 21844u;             // 5.0s, TankBuster (CT=1)
    public const uint AidOptimizedUltimaA = 21845u;        // 5.0s, Raidwide (ER=40)
    public const uint AidVolleyFire = 21855u;              // 2.0s, Rect 50x2.5, Omen 2
    public const uint AidTerminusEstTwoCross = 21866u;     // 7.0s, Cross 25x5, Omen 188
    public const uint AidTerminusEstThreeCircle = 21868u;  // 3.0s, Circle 5, Omen 1
    public const uint AidTerminusEstThreeCross = 21869u;   // 7.0s, Cross 25x5, Omen 188
    public const uint AidDivideEtImpera = 21871u;          // 6.0s, Cone 40x0.262, Omen 105
    public const uint AidDisruptThought = 23298u;          // 4.0s, Raidwide shell (shared with Ex7)
    public const uint AidMagitekMagnetismA = 23301u;       // 5.0s, Mitigation hint (manually registered)
    public const uint AidMagitekMagnetismB = 23302u;       // 5.0s, Mitigation hint (manually registered)
    public const uint AidOptimizedUltimaB = 23311u;        // 5.0s, Raidwide (ER=40)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T06emeraldweaponEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Circular arena r=20 verified by planmap.lgb LVD_zone_01 TriggerBoxShapeCylinder (r=20).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(OidBoss, 10, isBoss: true);

        // Explicit Lumina durations on all 20 SimpleAoe rules (fixes prior 4.0s default truncation/inflation).
        b.SimpleAoe(AidTerminusEstTwoCross, HazardShape.Cross, 25f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidTerminusEstThreeCross, HazardShape.Cross, 25f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidTerminusEstThreeCircle, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidTertiusTerminusEstOne, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 11.0f);
        b.SimpleAoe(AidVolleyFire, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.0f);
        b.SimpleAoe(AidDivideEtImpera, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidPulseLaser, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidSidescatheA, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidSidescatheB, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidSidescatheC, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidSidescatheD, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidEmeraldCrushA, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidEmeraldCrushB, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 7.0f);
        b.SimpleAoe(AidSearingRay, HazardShape.Cone, 25f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6.0f);
        b.SimpleAoe(AidEmeraldBeamDonutOuter, HazardShape.Donut, 30f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidPulseWaveOuter, HazardShape.Donut, 25f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.8f);
        b.SimpleAoe(AidPulseWaveInner, HazardShape.Donut, 20f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.8f);
        b.SimpleAoe(AidPhotonStreamDonutOuter, HazardShape.Donut, 23f, 16f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidPhotonStreamDonutInner, HazardShape.Donut, 17f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidPhotonStreamCircle, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);

        // Combat hints. Note: Mitigation visual IDs 23301u/23302u are manually registered in EmeraldWeaponOwnershipComponent.
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidMagitekMagnetismA, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidMagitekMagnetismB, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidEmeraldShot, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidOptimizedUltimaA, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidOptimizedUltimaB, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDisruptThought, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, AidEmeraldCrushA, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new KnockbackComponent(this, AidEmeraldCrushB, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new EmeraldWeaponOwnershipComponent(this));
    }

    /// <summary>
    /// Manually registers Mitigation visual IDs (23301u/23302u; CombatHintsComponent skips Mitigation)
    /// and verified T06 CT=1 boss cast/transition shells from Lumina action block 21813-21867.
    /// </summary>
    private sealed class EmeraldWeaponOwnershipComponent : EncounterComponent
    {
        public EmeraldWeaponOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // CombatHintsComponent does not auto-register Mitigation visual IDs.
            sink.RegisterOwnedActionId(AidMagitekMagnetismA);
            sink.RegisterOwnedActionId(AidMagitekMagnetismB);

            // Verified T06 CT=1 cast/transition shells (0 Ex7 overlap).
            sink.RegisterOwnedActionId(21813u); // Divide et Impera shell (5.0s)
            sink.RegisterOwnedActionId(21815u); // Divide et Impera shell (5.0s)
            sink.RegisterOwnedActionId(21817u); // Divide et Impera shell (5.0s)
            sink.RegisterOwnedActionId(21818u); // Split shell (3.0s)
            sink.RegisterOwnedActionId(21819u); // Split shell (3.0s)
            sink.RegisterOwnedActionId(21830u); // Pulse Laser shell (2.8s)
            sink.RegisterOwnedActionId(21831u); // Pulse Laser shell (2.8s)
            sink.RegisterOwnedActionId(21848u); // Change Attribute shell (5.0s)
            sink.RegisterOwnedActionId(21849u); // Legion Phantasmal shell (5.0s)
            sink.RegisterOwnedActionId(21850u); // Rank and File shell (4.0s)
            sink.RegisterOwnedActionId(21851u); // Divide et Impera shell (5.0s)
            sink.RegisterOwnedActionId(21854u); // Fire! command shell (3.0s -> 21855u)
            sink.RegisterOwnedActionId(21858u); // Terminus Est I shell (7.0s -> 19262u)
            sink.RegisterOwnedActionId(21863u); // Terminus Est II shell (5.0s -> 21866u)
            sink.RegisterOwnedActionId(21867u); // Terminus Est III shell (5.0s -> 21868/21869u)
        }
    }
}
