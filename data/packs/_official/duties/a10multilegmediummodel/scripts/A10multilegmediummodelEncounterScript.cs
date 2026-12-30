using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A10multilegmediummodel;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 700 for duty 'a10multilegmediummodel' (Territory 882).
/// </summary>
public sealed class A10multilegmediummodelEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a10multilegmediummodel";
    public const uint MapTerritoryId = 882u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A10multilegmediummodelEncounterScript()
    {
        RegisterBoss(new A11CommandModelModule(), [0x2C61u]);
        RegisterBoss(new A10MultiLegMediumModelModule(), [0x2C7Du]);
        RegisterBoss(new A12HobbesModule(), [0x2C2Bu]);
        RegisterBoss(new A13GoliathTankModule(), [0x2C7Eu]);
        RegisterBoss(new A13MarxEngelsModule(), [0x2557u]);
        RegisterBoss(new A14WalkingFortressModule(), [0x2C74u]);
    }

    private sealed class A11CommandModelModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A11CommandModelModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-500f, 0f), 24f, 24f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A11CommandModel/A11CommandModel.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-500f, 0f), 24f, 24f));
            b.Oid(0x2C61u, 10, isBoss: true);
            b.SimpleAoe(18682u, HazardShape.Rect, 70f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18636u, HazardShape.Rect, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18635u, HazardShape.Rect, 30f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18633u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18616u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18627u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18639u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 18638u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 11363u, dropActionId: 0u, moveHintLength: 3.5f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 11365u, dropActionId: 0u, moveHintLength: 4f));
            ActivatePersistentComponent(new KnockbackComponent(this, 18627u, 8f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        }
    }

    private sealed class A10MultiLegMediumModelModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10MultiLegMediumModelModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-627f, -287f), 19.5f, 24.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A10Trash/A10MultiLegMediumModel.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-627f, -287f), 19.5f, 24.5f, 0f));
            b.Oid(0x2C7Du, 10, isBoss: true);
            b.SimpleAoe(18715u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18718u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 11385u, dropActionId: 0u, moveHintLength: 4f));
        }
    }

    private sealed class A12HobbesModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A12HobbesModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-805f, -270f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A12Hobbes/A12Hobbes.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-805f, -270f), 20f));
            b.Oid(0x2C2Bu, 10, isBoss: true);
            b.SimpleAoe(18450u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18887u, HazardShape.Donut, 19f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18449u, HazardShape.Donut, 19f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18886u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18448u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18885u, HazardShape.Cone, 20f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18447u, HazardShape.Cone, 20f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18438u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18437u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Platforms(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 18453u, 8f));
            var wc_18440 = new WildChargeComponent(this, 18440u, 4f, lengthYalms: 60f, iconId: 0u);
            wc_18440.SetPlayerRole(0, WildChargePlayerRole.Target);
            wc_18440.SetPlayerRole(1, WildChargePlayerRole.Ignore);
            wc_18440.SetPlayerRole(2, WildChargePlayerRole.Share);
            wc_18440.SetPlayerRole(3, WildChargePlayerRole.Ignore);
            ActivatePersistentComponent(wc_18440);
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 18460u, iconId: 0u, tetherId: 84u, isTankBuster: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2010854u, dropActionId: 18443u));
        }

        private sealed class Platforms(EncounterModule module) : EncounterComponent(module)
        {
            private static readonly Vector2[] Centers = [new(-831f, -225f), new(-805f, -270f), new(-779f, -225f)];

            public override void Reset() => Module.ClearArenaModifier(1);

            public override void Update(in EncounterWorldView world)
            {
                if (world.Player.EntityId == 0)
                    return;
                var nearest = Centers[0];
                for (var i = 1; i < Centers.Length; i++)
                    if (Vector2.DistanceSquared(world.Player.PosXZ, Centers[i]) < Vector2.DistanceSquared(world.Player.PosXZ, nearest))
                        nearest = Centers[i];
                if (Module.CurrentBounds.CenterXZ != nearest)
                    Module.SetArenaModifier(1, 10, ArenaModifierOp.ReplaceWithIsland, ArenaBoundsSpec.Circle(nearest, 20f));
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (byte i = 0; i < Centers.Length; i++)
                    sink.SubmitPlatformIsland(new PlatformIslandSpec
                    {
                        IslandId = i,
                        Bounds = ArenaBoundsSpec.Circle(Centers[i], 20f),
                        ElevationY = world.Player.PositionYalms.Y,
                        IsWalkableNow = true
                    });
            }
        }
    }

    private sealed class A13GoliathTankModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A13GoliathTankModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-780f, 555f), 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A13GoliathTank/A13GoliathTank.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-780f, 555f), 30f));
            b.Oid(0x2C7Eu, 10, isBoss: true);
            b.SimpleAoe(18752u, HazardShape.Cone, 48f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18747u, HazardShape.Rect, 85f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18753u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class A13MarxEngelsModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A13MarxEngelsModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(900f, 670f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A13Engels/A13Engels.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(900f, 670f), 30f, 30f));
            b.Oid(0x2557u, 10, isBoss: true);
            b.SimpleAoe(18263u, HazardShape.Cone, 30f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18228u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18251u, HazardShape.Rect, 20f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18255u, HazardShape.Rect, 30f, 30f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18684u, HazardShape.Rect, 30f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18247u, HazardShape.Rect, 15f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18252u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18241u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18261u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2C0Au, 0x2C09u], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 18263u, HazardShape.Cone, 30f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x2C07u], originAtTarget: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2C08u, 0x2C07u], priority: 10));
            ActivatePersistentComponent(new ChasingAoeComponent(this, 18230u, 18231u, 6f, intervalSec: 1f, numHits: 4, iconId: 197u, tetherId: 0u, initialDelaySec: 0f, moveDistanceYalms: 5.5f, shape: HazardShape.Circle, param2: 0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2010824u, dropActionId: 18233u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 23u, 8f, durationSec: 9.1f, clearActionId: 18233u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 18260u, 6f));
        }
    }

    private sealed class A14WalkingFortressModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A14WalkingFortressModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(900f, 427f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A14WalkingFortress/A14WalkingFortress.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(900f, 427f), 30f, 30f));
            b.Oid(0x2C74u, 10, isBoss: true);
            b.SimpleAoe(19079u, HazardShape.Rect, 12f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(19077u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18665u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18644u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18656u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(18804u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(19060u, HazardShape.Rect, 90f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18668u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 18672u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 0u, statusId: 775u, severity: 2, hintCode: "invincible");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 18677u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 18678u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithCastComponent(this, 18675u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2C76u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2C77u], priority: 10));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 18681u, 6f));
        }
    }
}
