using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D09saintmociannesarboretum;

/// <summary>
/// Encounter script for Saint Mocianne's Arboretum (Territory 511, CFC 41).
/// Arena bounds verified against planmap.lgb LVD_maprange_01/02; durations, origins,
/// headmarker 43u, and tether 47u verified against CN Lumina and FFLogs v2 (diff=10).
/// Excludes all Saint Mocianne's Arboretum (Hard) IDs.
/// </summary>
public sealed class D09saintmociannesarboretumEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d09saintmociannesarboretum";
    public const uint MapTerritoryId = 511u;

    // Non-overlapping corridor and boss bounds from planmap.lgb LVD_maprange_02.
    private static readonly ArenaBoundsSpec Trash1Bounds = ArenaBoundsSpec.Rect(new Vector2(67.5f, 49.5f), 88f, 112f);
    private static readonly ArenaBoundsSpec Boss1Bounds = ArenaBoundsSpec.Circle(new Vector2(0f, -82.146f), 19.5f);
    private static readonly ArenaBoundsSpec Trash2Bounds = ArenaBoundsSpec.Rect(new Vector2(-134f, -139f), 114f, 111f);
    private static readonly ArenaBoundsSpec Boss2Bounds = ArenaBoundsSpec.Circle(new Vector2(-267.99f, -134f), 19.7f);
    private static readonly ArenaBoundsSpec Trash3Bounds = ArenaBoundsSpec.Rect(new Vector2(-136f, -6.75f), 115f, 94.7f);
    private static readonly ArenaBoundsSpec Boss3Bounds = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f);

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
            : base(Trash1Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D09SaintMociannesArboretum/D090MalboroTerra.cs
            b.BaseArena(Trash1Bounds);
            b.Oid(0x141Fu, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5355u, HazardShape.Cone, 5f, 0.524f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4532u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
        }
    }

    private sealed class D091RoseGardenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D091RoseGardenModule()
            : base(Boss1Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D09SaintMociannesArboretum/D091RoseGarden.cs
            b.BaseArena(Boss1Bounds);
            b.Oid(0x142Fu, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5333u, HazardShape.Cone, 24.775f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CleaveComponent(this, 5228u, HazardShape.Rect, 11.775f, 3.5f, activeOnlyDuringCast: false, originAtTarget: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2006584u, dropActionId: 0u));
        }
    }

    private sealed class D090VelveteenAntModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D090VelveteenAntModule()
            : base(Trash2Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D09SaintMociannesArboretum/D090VelveteenAnt.cs
            b.BaseArena(Trash2Bounds);
            b.Oid(0x1423u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 2482u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4526u, HazardShape.Rect, 9.08f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 417u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new CleaveComponent(this, 5370u, HazardShape.Cone, 7.5f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x1425u], originAtTarget: false));
        }
    }

    private sealed class D092QueenHawkModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D092QueenHawkModule()
            : base(Boss2Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D09SaintMociannesArboretum/D092QueenHawk.cs
            b.BaseArena(Boss2Bounds);
            b.Oid(0x1432u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 0u, statusId: 152u, severity: 2, hintCode: "invincible");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5243u, HazardShape.Rect, 50.5f, 7f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5240u, HazardShape.Rect, 51.08f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002890u, dropActionId: 5237u));
            ActivatePersistentComponent(new CleaveComponent(this, 5236u, HazardShape.Rect, 8.4f, 2.5f, activeOnlyDuringCast: false, originAtTarget: false));
            ActivatePersistentComponent(new QueenHawkGuardTetherOwnershipComponent(this));
        }

        /// <summary>
        /// Owns FFLogs-verified Knight Hawk (0x1433) to Queen Hawk (0x1432) guard tether 47u
        /// so AutoHazardSensor does not emit generic 2y capsule walls across the arena.
        /// </summary>
        private sealed class QueenHawkGuardTetherOwnershipComponent : EncounterComponent
        {
            private const uint TetherGuard = 47u;

            public QueenHawkGuardTetherOwnershipComponent(EncounterModule module) : base(module) { }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(TetherGuard);
            }
        }
    }

    private sealed class D090TangledNarbrooiModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D090TangledNarbrooiModule()
            : base(Trash3Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D09SaintMociannesArboretum/D090TangledNarbrooi.cs
            b.BaseArena(Trash3Bounds);
            b.Oid(0x142Au, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4701u, HazardShape.Cone, 7.7f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5350u, HazardShape.Cone, 9f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5353u, HazardShape.Cone, 7.85f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
        }
    }

    private sealed class D093BelladonnaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D093BelladonnaModule()
            : base(Boss3Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D09SaintMociannesArboretum/D093Belladonna.cs
            b.BaseArena(Boss3Bounds);
            b.Oid(0x1434u, 10, isBoss: true);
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
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5215u, HazardShape.Donut, 40f, 9f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 43u, 8f, durationSec: 3.1f, clearActionId: 5218u));
            ActivatePersistentComponent(new Gaze(this, 5216u, invertLookAt: false));
        }
    }
}
