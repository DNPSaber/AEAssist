using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T02lakshmi;

/// <summary>
/// Verified encounter script for Emanation Normal ('t02lakshmi', T719 / CFC 263).
/// Built from local Lumina geometry, bg.lgb/planmap.lgb collision cylinders, and BossModReborn CFC 263 cross-check.
/// No dedicated FFLogs normal zone exists; zero unverified MapEffect/Icon/Tether IDs are fabricated.
/// Strictly isolated from Ex2 Lakshmi (T720) exclusive IDs (0x1C8Eu, 8516-8543).
/// Shared SE ID verified in both T02 and Ex2: 9613u (Inner Demons).
/// </summary>
public sealed class T02lakshmiEncounterScript : EcsEncounterModule
{
    public const string Key = "t02lakshmi";
    public const uint MapTerritoryId = 719u;

    // Verified T02 Normal OIDs (BMR CFC 263; Ex2 boss is 0x1C8Eu).
    public const uint OidBoss = 0x1E20u;            // Lakshmi (Normal)
    public const uint OidAddKshatriya = 0x1E22u;    // Dreaming Kshatriya
    public const uint OidCrossVoidzone = 2008940u;  // Persistent puddle

    // Verified T02 Normal actions with exact Lumina durations and geometry.
    public const uint AidStotramA = 9347u;          // 3.0s, Raidwide (ER=40)
    public const uint AidDivineDenialKb = 9349u;    // 8.0s, radial knockback 6.5y (Omen 1, Vril phase)
    public const uint AidPallOfLightStack = 9361u;  // 5.0s, Stack 7y (ER=7, Omen 0)
    public const uint AidPullOfLightA = 9362u;      // 5.0s, TankBuster (CT=1)
    public const uint AidPullOfLightB = 9363u;      // 5.0s, TankBuster (CT=1)
    public const uint AidStotramSlow = 9373u;       // 5.0s, Raidwide (ER=40)
    public const uint AidStotramB = 9374u;          // 3.0s, Raidwide (ER=40)
    public const uint AidJagannath = 9026u;         // Instant, Raidwide shell
    public const uint AidTailSlap = 9612u;          // Add instant cleave Cone 7x1.047
    public const uint AidInnerDemons = 9613u;       // 4.0s, Gaze (VFX=25) + Circle 7 (ER=6 + hitbox 1, shared with Ex2)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T02lakshmiEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Circular arena centered at (0,0), r=20 verified by bg.lgb corner pillar collision cylinders
        // at (+-23.3, +-23.3) and env_location / LVD_gimmick_00 centered at (0,0).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(OidBoss, 10, isBoss: true);

        // Inner Demons (9613u): 4.0s Circle 7 (paired with Gaze component below).
        b.SimpleAoe(AidInnerDemons, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);

        // Combat hints (TankBuster + Raidwide).
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidPullOfLightB, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidPullOfLightA, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidStotramB, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidStotramSlow, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidJagannath, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidStotramA, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: OidCrossVoidzone, dropActionId: 0u));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidPallOfLightStack, 7f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new KnockbackComponent(this, AidDivineDenialKb, 6.5f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new Gaze(this, AidInnerDemons, invertLookAt: false));
        ActivatePersistentComponent(new CleaveComponent(this, AidTailSlap, HazardShape.Cone, 7f, 1.047f, activeOnlyDuringCast: false, enemyOids: [OidAddKshatriya], originAtTarget: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidAddKshatriya], priority: 10));
        ActivatePersistentComponent(new LakshmiOwnershipComponent(this));
    }

    /// <summary>
    /// Explicitly owns verified T02 Lakshmi CT=1 cast/phase shells from Lumina action block 9345-9357
    /// (zero overlap with Ex2 8516-8543).
    /// </summary>
    private sealed class LakshmiOwnershipComponent : EncounterComponent
    {
        public LakshmiOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(9345u); // Vril (instant shell)
            sink.RegisterOwnedActionId(9346u); // Vril (3.0s shell)
            sink.RegisterOwnedActionId(9348u); // Chanchala (3.0s phase buff shell)
            sink.RegisterOwnedActionId(9350u); // Hand of Grace (7.0s shell)
            sink.RegisterOwnedActionId(9351u); // Hand of Beauty (7.0s shell)
            sink.RegisterOwnedActionId(9352u); // Alluring Arm (7.0s shell)
            sink.RegisterOwnedActionId(9353u); // Alluring Embrace arrow shell
            sink.RegisterOwnedActionId(9354u); // Alluring Embrace arrow shell
            sink.RegisterOwnedActionId(9357u); // Aetherial absorption shell
        }
    }
}
