using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07zurvan;

/// <summary>
/// Encounter script for Containment Bay Z1T9 (t07zurvan, Territory 637, CFC 223).
/// Cross-checked against CN client Lumina action tables (7710..7744), planmap.lgb/bg.lgb terrain,
/// existing BMR CFC 223 stub, and EX7 Zurvan blacklist (ex7zurvan, Territory 638).
/// No standalone FFLogs Normal Trial Zone; no unverified runtime MapEffect/Icon/Tether IDs added.
/// </summary>
public sealed class T07zurvanEncounterScript : EcsEncounterModule
{
    public const string Key = "t07zurvan";
    public const uint MapTerritoryId = 637u;

    // Actor OIDs (preserved from BMR CFC 223; EX7 0x1930..0x1936u strictly excluded).
    public const uint OidZurvan = 0x1996u;           // 6550 Boss (Zurvan Normal)
    public const uint OidWitAdd = 0x1997u;           // 6551 Normal add (Metal Cutter / Flare)

    // Action IDs (verified in CN Lumina Normal block 7710..7744; EX7 7247..7283 and 7743 strictly excluded).
    // Clean Omen/Gaze actions 7721 (Omen=15 270deg cone), 7722 (Omen=1 r=15), 7734 (VFX=25 gaze),
    // and 7740 (Omen=129 line) are intentionally left unowned for AutoHazardSensor.
    public const uint AidFlareStar = 7711u;          // 3.6s, CT=2, r=100, er=6, Omen=39
    public const uint AidSoarCharge1 = 7714u;        // 4.0s, CT=8, r=100, xa=10, Omen=130
    public const uint AidSoarCharge2 = 7715u;        // 4.0s, CT=8, r=100, xa=10, Omen=130
    public const uint AidFlameHalberd = 7716u;       // 0.0s, CT=2, er=12 (resolves HM 44u)
    public const uint AidDemonicDive = 7717u;        // 0.0s, CT=2, er=7 (resolves HM 62u)
    public const uint AidCiclicleDonut = 7723u;      // 5.0s, CT=2, er=20, Omen=108 (donut)
    public const uint AidSouthernCross = 7725u;      // 3.0s, CT=2, er=6, Omen=1
    public const uint AidMeracydianMeteor = 7731u;   // 20.0s, CT=2, er=100, Omen=0 (Mitigation; manually owned)
    public const uint AidComet = 7732u;              // 2.0s, CT=2, er=4, Omen=1
    public const uint AidTyrfing = 7735u;            // 3.0s, CT=1, r=100 (TankBuster)
    public const uint AidAddFlare = 7737u;           // 0.0s, CT=2, er=5 (OidWitAdd)
    public const uint AidAddMetalCutter = 7738u;     // 0.0s, CT=3, er=30 (OidWitAdd)
    public const uint AidWaveCannonNoOmen = 7741u;   // 5.0s, CT=4, er=50, xa=10, Omen=0 (AutoHazardSensor blind spot)
    public const uint AidMetalCutter = 7744u;        // 0.0s, CT=3, er=30 (OidZurvan cleave; EX7 uses 7743u)

    // Headmarker IDs (preserved from BMR CFC 223).
    public const uint IconFlameHalberd = 44u;        // -> 7716u
    public const uint IconDemonicDiveStack = 62u;    // -> 7717u

    // Voidzone EventObj DataIds (preserved from BMR CFC 223; shared with EX7 layout).
    public const uint VoidzoneDataId1 = 2007716u;    // 8y
    public const uint VoidzoneDataId2 = 2007717u;    // 5y
    public const uint VoidzoneDataId3 = 2007718u;    // 6y

    // Verified real origin-centered circular arena (NOT a placeholder):
    // planmap.lgb LVD_maprange_01 Box (0,0,0) hw=30 hl=30, LVD_planmap_01 Cylinders centered (0,0),
    // bg.lgb SE_a2fg_col02 centered (0,0), matching ex7zurvan Circle(0,0,20f).
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07zurvanEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidZurvan, 10, isBoss: true);
        // TankBuster 7735u is registered by CombatHintsComponent; Mitigation 7731u is manually owned in ZurvanOwnershipComponent.
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidTyrfing, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidMeracydianMeteor, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent fixes legacy b.SimpleAoe default 4.0s durations (Lumina castSec verified).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidWaveCannonNoOmen,
            HazardShape.Rect,
            55.3f,
            5f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidComet,
            HazardShape.Circle,
            4f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 2.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidSouthernCross,
            HazardShape.Circle,
            6f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidCiclicleDonut,
            HazardShape.Donut,
            20f,
            10f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidSoarCharge1,
            HazardShape.Rect,
            20f,
            5f,
            0f,
            AoeOriginSource.SourceActor,
            isChargeRect: true,
            defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidSoarCharge2,
            HazardShape.Rect,
            20f,
            5f,
            0f,
            AoeOriginSource.SourceActor,
            isChargeRect: true,
            defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidFlareStar,
            HazardShape.Circle,
            6f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 3.6f));

        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: VoidzoneDataId3, dropActionId: 0u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: VoidzoneDataId2, dropActionId: 0u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: VoidzoneDataId1, dropActionId: 0u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconFlameHalberd, 12f, durationSec: 5.1f, clearActionId: AidFlameHalberd));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconDemonicDiveStack, AidDemonicDive, 7f, durationSec: 5.2f));
        ActivatePersistentComponent(new CleaveComponent(this, AidAddFlare, HazardShape.Circle, 5f, 0f, activeOnlyDuringCast: false, enemyOids: [OidWitAdd], originAtTarget: true));
        ActivatePersistentComponent(new CleaveComponent(this, AidAddMetalCutter, HazardShape.Cone, 35.3f, 0.785f, activeOnlyDuringCast: false, enemyOids: [OidWitAdd], originAtTarget: false));
        // Scope boss Metal Cutter (7744u) to OidZurvan so add-phase enemies do not emit fake 37.4y cones.
        ActivatePersistentComponent(new CleaveComponent(this, AidMetalCutter, HazardShape.Cone, 37.4f, 0.785f, activeOnlyDuringCast: false, enemyOids: [OidZurvan], originAtTarget: false));
        ActivatePersistentComponent(new ZurvanOwnershipComponent(this));
    }

    /// <summary>
    /// Manually owns Mitigation hint 7731u (skipped by CombatHintsComponent.RegisterOwnedIds)
    /// plus verified Normal 7710..7739 non-hazard/transition/follow-up shell actions from CN Lumina.
    /// Auto-attack 7742u and clean Omen/Gaze actions (7721, 7722, 7734, 7740) remain unowned.
    /// </summary>
    private sealed class ZurvanOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedActionIds =
        [
            7710u, 7712u, 7713u, 7718u, 7719u, 7720u, 7724u,
            7726u, 7727u, 7728u, 7729u, 7730u,
            AidMeracydianMeteor,
            7736u, 7739u
        ];

        public ZurvanOwnershipComponent(EncounterModule module)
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
