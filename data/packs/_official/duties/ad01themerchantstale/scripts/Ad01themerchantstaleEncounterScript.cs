using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ad01themerchantstale;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1084 for duty 'ad01themerchantstale' (Territory 1316).
/// </summary>
public sealed class Ad01themerchantstaleEncounterScript : MultiBossEncounterScript
{
    public const string Key = "ad01themerchantstale";
    public const uint MapTerritoryId = 1316u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ad01themerchantstaleEncounterScript()
    {
        RegisterBoss(new PariOfPlentyModule(), [0x4A6Du]);
        RegisterBoss(new Ad012DaryaTheSeamaidModule(), [0x4A94u]);
        RegisterBoss(new Ad013LoneSwordmasterModule(), [0x4B17u]);
    }

    private sealed class PariOfPlentyModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public PariOfPlentyModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-760f, -805f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Advanced/Ad01TheMerchantsTale/Ad011PariofPlenty/Ad011PariofPlenty.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-760f, -805f), 20f, 20f));
            b.Oid(0x4A6Du, 10, isBoss: true);
            b.SimpleAoe(45526u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45487u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45462u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45461u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45429u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45428u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45499u, HazardShape.Cross, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(47397u, HazardShape.Cross, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45043u, HazardShape.Cross, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45490u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45481u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45516u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45520u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4A6Eu], priority: -1, kind: PriorityTargetKind.Forbidden, reasonCode: "pointless_add"));
            ActivatePersistentComponent(new StackWithIconComponent(this, 318u, 45528u, 6f, durationSec: 3f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2015008u, dropActionId: 0u));
            ActivatePersistentComponent(new StackTogetherComponent(this, 0u, statusId: 4616u, radiusYalms: 15f, durationSec: 5f, resolveActionId: 0u));
            ActivatePersistentComponent(new TetherComponent(this, 84u, TetherMechanicKind.InterceptTether,
                actionId: 45475u, tanksOnlyIntercept: false)
            { InterceptBlockedStatusId = 3619u });
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 45518u, 4f));
            ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains, distanceYalms: 20f));
        }
    }

    private sealed class Ad012DaryaTheSeamaidModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Ad012DaryaTheSeamaidModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(375f, 530f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Advanced/Ad01TheMerchantsTale/Ad012DaryaTheSeamaid/Ad012DaryaTheSeamaid.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(375f, 530f), 20f, 20f));
            b.Oid(0x4A94u, 10, isBoss: true);
            b.SimpleAoe(45835u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45827u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 45837u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ForcedMarchComponent(this, 2161u, backwardStatusId: 2162u, leftStatusId: 2163u, rightStatusId: 2164u, marchDistanceYalms: 18f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 47089u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 45811u, 15f));
            ActivatePersistentComponent(new KnockbackComponent(this, 45820u, 25f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new TetherComponent(this, 25u, TetherMechanicKind.StretchTether, distanceYalms: 30f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 45816u, 15f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 70f, 3f, actionId: 45836u, iconId: 471u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class Ad013LoneSwordmasterModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Ad013LoneSwordmasterModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(170f, -815f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Advanced/Ad01TheMerchantsTale/Ad013LoneSwordmaster/Ad013LoneSwordmaster.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(170f, -815f), 20f, 20f));
            b.Oid(0x4B17u, 10, isBoss: true);
            b.SimpleAoe(46683u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(47762u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46673u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46671u, HazardShape.Cross, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46747u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46667u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46669u, HazardShape.Cross, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46680u, HazardShape.Rect, 80f, 40f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 46646u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48136u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46681u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TetherComponent(this, 20u, TetherMechanicKind.StretchTether, distanceYalms: 30f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 46676u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2015091u, dropActionId: 0u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 46655u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        }
    }
}
