using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A21famfrit;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 550 for duty 'a21famfrit' (Territory 776).
/// </summary>
public sealed class A21famfritEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a21famfrit";
    public const uint MapTerritoryId = 776u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A21famfritEncounterScript()
    {
        RegisterBoss(new A21FamfritModule(), [0x225Au]);
        RegisterBoss(new A22BeliasModule(), [0x22A4u]);
        RegisterBoss(new A23Construct7Module(), [0x225Du]);
        RegisterBoss(new A24YiazmatModule(), [0x2253u]);
    }

    private sealed class A21FamfritModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A21FamfritModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-200f, 70f), 35f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A21Famfrit/A21Famfrit.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-200f, 70f), 35f));
            b.Oid(0x225Au, 10, isBoss: true);
            b.SimpleAoe(11350u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11334u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11347u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 11326u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11325u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11349u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x225Cu], priority: 10));
            ActivatePersistentComponent(new StackTogetherComponent(this, 55u, statusId: 0u, radiusYalms: 3f, durationSec: 5.1f, resolveActionId: 0u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5.2f, clearActionId: 11333u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 8795u, dropActionId: 0u, moveHintLength: 4f));
            ActivatePersistentComponent(new KnockbackComponent(this, 11344u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        }
    }

    private sealed class A22BeliasModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A22BeliasModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-200f, -541f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A22Belias/A22Belias.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-200f, -541f), 30f, 30f));
            b.Oid(0x22A4u, 10, isBoss: true);
            b.SimpleAoe(11485u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11487u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11488u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11490u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11484u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11496u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 11483u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x22A5u], priority: 10));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: 0u, iconId: 102u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class A23Construct7Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A23Construct7Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(800f, -141f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A23Construct7/A23Construct7.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(800f, -141f), 30f, 30f));
            b.Oid(0x225Du, 10, isBoss: true);
            b.StayMoveStatus(1384u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(11369u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11550u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11366u, HazardShape.Rect, 104.2f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11362u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11361u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11357u, HazardShape.Cross, 100f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11356u, HazardShape.Rect, 104.5f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11372u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11364u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11464u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11612u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11613u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 11377u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 11354u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 4.3f, entityDataId: 8799u, dropActionId: 0u, moveHintLength: 6f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 8798u, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 138u, 10f, durationSec: 5f, clearActionId: 11367u));
            ActivatePersistentComponent(new StackWithCastComponent(this, 11365u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class A24YiazmatModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A24YiazmatModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(800f, -400f), 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A24Yiazmat/A24Yiazmat.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(800f, -400f), 30f));
            b.Oid(0x2253u, 10, isBoss: true);
            b.SimpleAoe(9843u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9842u, HazardShape.Cone, 30f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11320u, HazardShape.Rect, 40.8f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11300u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11313u, HazardShape.Donut, 60f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(11305u, HazardShape.Cone, 60f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11308u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11299u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11306u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 11318u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 11302u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2254u, 0x2257u, 0x2255u], priority: 10));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 11315u, 5f, durationSec: 5.4f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 8793u, dropActionId: 0u, moveHintLength: 5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 11598u, 5f));
        }
    }
}
