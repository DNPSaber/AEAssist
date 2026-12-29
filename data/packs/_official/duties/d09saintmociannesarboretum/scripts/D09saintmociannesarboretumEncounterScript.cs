using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D09saintmociannesarboretum;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 41 for duty 'd09saintmociannesarboretum' (Territory 511).
/// </summary>
public sealed class D09saintmociannesarboretumEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d09saintmociannesarboretum";
    public const uint MapTerritoryId = 511u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D09saintmociannesarboretumEncounterScript()
    {
        RegisterBoss(new D090MalboroTerraModule(), [0x141Fu]);
        RegisterBoss(new D091RoseGardenModule(), [0x142Fu]);
        RegisterBoss(new D090VelveteenAntModule(), [0x1423u]);
        RegisterBoss(new D092QueenHawkModule(), [0x1432u]);
        RegisterBoss(new D090TangledNarbrooiModule(), [0x142Au]);
        RegisterBoss(new D093BelladonnaModule(), [0x1434u]);
    }

    private sealed class D090MalboroTerraModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D090MalboroTerraModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D09SaintMociannesArboretum/D090MalboroTerra.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x141Fu, 10, isBoss: true);
            b.SimpleAoe(5355u, HazardShape.Cone, 6f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(4532u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class D091RoseGardenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D091RoseGardenModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -82.146f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D09SaintMociannesArboretum/D091RoseGarden.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -82.146f), 19.5f));
            b.Oid(0x142Fu, 10, isBoss: true);
            b.SimpleAoe(5333u, HazardShape.Cone, 24.775f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 5228u, HazardShape.Rect, 11.775f, 3.5f, activeOnlyDuringCast: false, originAtTarget: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2006584u, dropActionId: 0u));
        }
    }

    private sealed class D090VelveteenAntModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D090VelveteenAntModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D09SaintMociannesArboretum/D090VelveteenAnt.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x1423u, 10, isBoss: true);
            b.SimpleAoe(4526u, HazardShape.Rect, 9.08f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(417u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 2482u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 5370u, HazardShape.Cone, 7.5f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x1425u], originAtTarget: false));
        }
    }

    private sealed class D092QueenHawkModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D092QueenHawkModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D09SaintMociannesArboretum/D092QueenHawk.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x1432u, 10, isBoss: true);
            b.SimpleAoe(5243u, HazardShape.Rect, 50.5f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5240u, HazardShape.Rect, 51.08f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 0u, statusId: 152u, severity: 2, hintCode: "invincible");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002890u, dropActionId: 5237u));
            ActivatePersistentComponent(new CleaveComponent(this, 5236u, HazardShape.Rect, 8.4f, 2.5f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D090TangledNarbrooiModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D090TangledNarbrooiModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D09SaintMociannesArboretum/D090TangledNarbrooi.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x142Au, 10, isBoss: true);
            b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(4701u, HazardShape.Cone, 7.7f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5350u, HazardShape.Cone, 9f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5353u, HazardShape.Cone, 7.85f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class D093BelladonnaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D093BelladonnaModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D09SaintMociannesArboretum/D093Belladonna.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x1434u, 10, isBoss: true);
            b.SimpleAoe(5215u, HazardShape.Donut, 40f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 5219u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 5221u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 43u, 8f, durationSec: 3.1f, clearActionId: 5218u));
            ActivatePersistentComponent(new Gaze(this, 5216u, invertLookAt: false));
        }
    }
}
