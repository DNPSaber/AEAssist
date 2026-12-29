using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A11mateus;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 281 for duty 'a11mateus' (Territory 734).
/// </summary>
public sealed class A11mateusEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a11mateus";
    public const uint MapTerritoryId = 734u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A11mateusEncounterScript()
    {
        RegisterBoss(new A11MateusModule(), [0x1F9Bu]);
        RegisterBoss(new A12HashmalModule(), [0x1F83u]);
        RegisterBoss(new A13RofocaleModule(), [0x1FAFu]);
        RegisterBoss(new A14ArgathModule(), [0x1F97u]);
    }

    private sealed class A11MateusModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A11MateusModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-320f, 240f), 29.5f, 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A11Mateus/A11Mateus.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-320f, 240f), 29.5f, 29.5f));
            b.Oid(0x1F9Bu, 10, isBoss: true);
            b.SimpleAoe(9796u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9786u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9790u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9798u, HazardShape.Cone, 41f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9785u, HazardShape.Circle, 9.04f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9789u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TetherComponent(this, 8u, TetherMechanicKind.StretchTether, distanceYalms: 10f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 1.5f, actionId: 9792u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new CleaveComponent(this, 9799u, HazardShape.Cone, 16.5f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
            ActivatePersistentComponent(new CleaveComponent(this, 9794u, HazardShape.Cone, 11.8f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x1FA5u], originAtTarget: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 10045u, 5f));
        }
    }

    private sealed class A12HashmalModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A12HashmalModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-320f, -46f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A12Hashmal/A12Hashmal.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-320f, -46f), 29.5f));
            b.Oid(0x1F83u, 10, isBoss: true);
            b.SimpleAoe(9672u, HazardShape.Cone, 60.5f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9680u, HazardShape.Rect, 66f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9678u, HazardShape.Rect, 66f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9838u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9666u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9677u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9674u, HazardShape.Rect, 40.5f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9667u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9673u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9837u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9660u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9665u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9686u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9670u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9688u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1F84u, 0x1F85u, 0x1F86u], priority: 10));
            ActivatePersistentComponent(new StackWithCastComponent(this, 9682u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 9683u, 8f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 10f, 0.785f, actionId: 9687u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        }
    }

    private sealed class A13RofocaleModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A13RofocaleModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(106f, -191f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A13Rofocale/A13Rofocale.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(106f, -191f), 29.5f));
            b.Oid(0x1FAFu, 10, isBoss: true);
            b.SimpleAoe(9862u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9843u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9842u, HazardShape.Cone, 30f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9865u, HazardShape.Rect, 60f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10022u, HazardShape.Rect, 60f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9860u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9869u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9866u, HazardShape.Rect, 100f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9845u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10060u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9869u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9866u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 9856u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1FC3u], priority: 10));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 5f, actionId: 9844u, iconId: 23u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 5f, actionId: 9844u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class A14ArgathModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A14ArgathModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(106f, -386f), 25.5f, 25.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Alliance/A14Argath/A14Argath.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(106f, -386f), 25.5f, 25.5f));
            b.Oid(0x1F97u, 10, isBoss: true);
            b.StayMoveStatus(1424u, StatusFactPolarity.Freezing);
            b.SimpleAoe(9775u, HazardShape.Circle, 7.6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9772u, HazardShape.Cone, 60.5f, 0.131f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9778u, HazardShape.Rect, 61f, 5.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9770u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10003u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9767u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(9766u, HazardShape.Donut, 66f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9760u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9774u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9776u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 9767u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 9773u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1F99u, 0x1F9Au], priority: 10));
            ActivatePersistentComponent(new MisdirectionComponent(this, 1422u));
        }
    }
}
