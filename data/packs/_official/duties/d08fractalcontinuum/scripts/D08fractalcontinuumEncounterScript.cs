using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D08fractalcontinuum;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 35 for duty 'd08fractalcontinuum' (Territory 430).
/// </summary>
public sealed class D08fractalcontinuumEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d08fractalcontinuum";
    public const uint MapTerritoryId = 430u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D08fractalcontinuumEncounterScript()
    {
        RegisterBoss(new D080ClockworkDreadnaughtModule(), [0x1020u]);
        RegisterBoss(new D080ManikinConjurerModule(), [0x101Du]);
        RegisterBoss(new D081PhantomRayModule(), [0x1012u]);
        RegisterBoss(new D080FlawlessNagaModule(), [0x1023u]);
        RegisterBoss(new D082MinotaurModule(), [0x1013u]);
        RegisterBoss(new D080VioletControlUnitModule(), [0x1E990Fu]);
        RegisterBoss(new D080EmeraldControlUnitModule(), [0x1E990Eu]);
        RegisterBoss(new D080CrimsonControlUnitModule(), [0x1E9910u]);
        RegisterBoss(new D083TheCuratorModule(), [0x1018u]);
    }

    private sealed class D080ClockworkDreadnaughtModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D080ClockworkDreadnaughtModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D080ClockworkDreadnaught.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x1020u, 10, isBoss: true);
            b.SimpleAoe(4556u, HazardShape.Cone, 11f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class D080ManikinConjurerModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D080ManikinConjurerModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D080ManikinConjurer.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x101Du, 10, isBoss: true);
            b.SimpleAoe(1135u, HazardShape.Rect, 30.5f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(720u, HazardShape.Cone, 6.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class D081PhantomRayModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D081PhantomRayModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(121.858f, 45.368f), 19.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D081PhantomRay.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(121.858f, 45.368f), 19.5f));
            b.Oid(0x1012u, 10, isBoss: true);
            b.SimpleAoe(3968u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3965u, HazardShape.Cone, 30.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 3962u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class D080FlawlessNagaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D080FlawlessNagaModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D080FlawlessNaga.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x1023u, 10, isBoss: true);
            b.SimpleAoe(3027u, HazardShape.Cone, 7.35f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2144u, HazardShape.Circle, 9.7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2145u, HazardShape.Donut, 30f, 7.7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 3028u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 4555u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 2145u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 2144u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 2143u, HazardShape.Cone, 9.7f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x1024u], originAtTarget: false));
        }
    }

    private sealed class D082MinotaurModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D082MinotaurModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-160.632f, 91.323f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D082Minotaur.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-160.632f, 91.323f), 19.5f));
            b.Oid(0x1013u, 10, isBoss: true);
            b.SimpleAoe(3971u, HazardShape.Cone, 44f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3970u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3969u, HazardShape.Cone, 9f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 3972u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        }
    }

    private sealed class D080VioletControlUnitModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D080VioletControlUnitModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D080VioletControlUnit.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x1E990Fu, 10, isBoss: true);
        }
    }

    private sealed class D080EmeraldControlUnitModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D080EmeraldControlUnitModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D080EmeraldControlUnit.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x1E990Eu, 10, isBoss: true);
            b.SimpleAoe(3987u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1427u, HazardShape.Rect, 33f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3988u, HazardShape.Rect, 42f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 4135u, dropActionId: 0u));
        }
    }

    private sealed class D080CrimsonControlUnitModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D080CrimsonControlUnitModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D080CrimsonControlUnit.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x1E9910u, 10, isBoss: true);
            b.SimpleAoe(3987u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3988u, HazardShape.Rect, 42f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2705u, HazardShape.Rect, 5.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2706u, HazardShape.Cone, 7.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 4549u, HazardShape.Circle, 6f, 0f, activeOnlyDuringCast: false, enemyOids: [0x1029u], originAtTarget: true));
        }
    }

    private sealed class D083TheCuratorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D083TheCuratorModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -350f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D083TheCurator.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -350f), 19.5f, 19.5f));
            b.Oid(0x1018u, 10, isBoss: true);
            b.SimpleAoe(3985u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 723u, severity: 4, hintCode: "cleanse");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 3977u, HazardShape.Cone, 16.5f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
