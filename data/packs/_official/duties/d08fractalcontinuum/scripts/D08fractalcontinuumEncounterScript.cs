using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D08fractalcontinuum;

/// <summary>
/// Encounter script for duty 'd08fractalcontinuum' (The Fractal Continuum, Territory 430 / CFC 35).
/// Verified against CN Lumina, planmap.lgb LVD_MapRange_01, and FFLogs v2 (Zone 2 / Enc 4501 / diff=10).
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
        // planmap.lgb MR 5868322/5868323 (east of Boss 1 X_max=141.36) + FFLogs (228.8, 68.5)
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Rect(new Vector2(204f, 100f), 60f, 52f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D080ClockworkDreadnaughtModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D080ClockworkDreadnaught.cs
            b.BaseArena(Bounds);
            b.Oid(0x1020u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4556u, HazardShape.Cone, 11f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        }
    }

    private sealed class D080ManikinConjurerModule : EcsEncounterModule
    {
        // planmap.lgb MR 5868324 (east of Boss 1 X_max=141.36) + FFLogs X=[202.0,221.0] Z=[18.8,28.1]
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Rect(new Vector2(194f, 28f), 50f, 45f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D080ManikinConjurerModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D080ManikinConjurer.cs
            b.BaseArena(Bounds);
            b.Oid(0x101Du, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1135u, HazardShape.Rect, 30.5f, 1f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 720u, HazardShape.Cone, 6.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
        }
    }

    private sealed class D081PhantomRayModule : EcsEncounterModule
    {
        // planmap.lgb MR 5868325 cylinder (122.0, 45.1) r=24.4 + FFLogs X=[112.5,130.8] Z=[35.9,54.8]
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Circle(new Vector2(121.858f, 45.368f), 19.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D081PhantomRayModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D081PhantomRay.cs
            b.BaseArena(Bounds);
            b.Oid(0x1012u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 3962u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3968u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3965u, HazardShape.Cone, 30.5f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        }
    }

    private sealed class D080FlawlessNagaModule : EcsEncounterModule
    {
        // planmap.lgb MR 5868328..5868331 (west of Boss 2 X_min=-180.13) + FFLogs X=[-345.9,-337.5] Z=[102.3,125.6]
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Rect(new Vector2(-285f, 110f), 82f, 70f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D080FlawlessNagaModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D080FlawlessNaga.cs
            b.BaseArena(Bounds);
            b.Oid(0x1023u, 10, isBoss: true);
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
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3027u, HazardShape.Cone, 7.35f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2144u, HazardShape.Circle, 9.7f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2145u, HazardShape.Donut, 30f, 7.7f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new CleaveComponent(this, 2143u, HazardShape.Cone, 9.7f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x1024u], originAtTarget: false));
        }
    }

    private sealed class D082MinotaurModule : EcsEncounterModule
    {
        // planmap.lgb MR 5868333 cylinder (-160.9, 89.9) r=27.7 + FFLogs X=[-162.1,-155.1] Z=[80.9,102.2]
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Circle(new Vector2(-160.632f, 91.323f), 19.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D082MinotaurModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D082Minotaur.cs
            b.BaseArena(Bounds);
            b.Oid(0x1013u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Action 3975u (Omen 30, 20y circle, 11s cast) is left to AutoHazardSensor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3971u, HazardShape.Cone, 44f, 0.524f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3970u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3969u, HazardShape.Cone, 9f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new KnockbackComponent(this, 3972u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        }
    }

    private sealed class D080VioletControlUnitModule : EcsEncounterModule
    {
        // planmap.lgb MR 5868335 cylinder (-2.5, -196.7) r=92.0 (south of Boss 3 Z_max=-330.5)
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Rect(new Vector2(-2.5f, -196.7f), 92f, 92f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D080VioletControlUnitModule()
            : base(Bounds)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D080VioletControlUnit.cs
            b.BaseArena(Bounds);
            b.Oid(0x1E990Fu, 10, isBoss: true);
        }
    }

    private sealed class D080EmeraldControlUnitModule : EcsEncounterModule
    {
        // East wing verified via FFLogs (1427u @ 725..741s paired with 3988u at (117.8..134.7, -437.4..-409.7)); planmap.lgb MR 5868337.
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Rect(new Vector2(119.5f, -417.4f), 84f, 84f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D080EmeraldControlUnitModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D080EmeraldControlUnit.cs
            b.BaseArena(Bounds);
            b.Oid(0x1E990Eu, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3987u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1427u, HazardShape.Rect, 33f, 6f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3988u, HazardShape.Rect, 42f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 4135u, dropActionId: 0u));
        }
    }

    private sealed class D080CrimsonControlUnitModule : EcsEncounterModule
    {
        // West wing verified via FFLogs (2706u @ 784s paired with 3988u at (-122.3..-135.4, -437.1..-411.4)); planmap.lgb MR 5868336.
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Rect(new Vector2(-116.4f, -414.5f), 84f, 84f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D080CrimsonControlUnitModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D080CrimsonControlUnit.cs
            b.BaseArena(Bounds);
            b.Oid(0x1E9910u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3987u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3988u, HazardShape.Rect, 42f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2705u, HazardShape.Rect, 5.5f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2706u, HazardShape.Cone, 7.5f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CleaveComponent(this, 4549u, HazardShape.Circle, 6f, 0f, activeOnlyDuringCast: false, enemyOids: [0x1029u], originAtTarget: true));
        }
    }

    private sealed class D083TheCuratorModule : EcsEncounterModule
    {
        // planmap.lgb MR 5868338 cylinder (1.1, -349.7) r=34.0 + FFLogs X=[-15.1,15.1] Z=[-364.8,-334.6]
        private static readonly ArenaBoundsSpec Bounds = ArenaBoundsSpec.Rect(new Vector2(0f, -350f), 19.5f, 19.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D083TheCuratorModule()
            : base(Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D08FractalContinuum/D083TheCurator.cs
            b.BaseArena(Bounds);
            b.Oid(0x1018u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 3981u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 723u, severity: 4, hintCode: "cleanse");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3985u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CleaveComponent(this, 3977u, HazardShape.Cone, 16.5f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
