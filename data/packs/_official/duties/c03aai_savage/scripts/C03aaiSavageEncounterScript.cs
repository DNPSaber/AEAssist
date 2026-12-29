using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.C03aaiSavage;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 980 for duty 'c03aai_savage' (Territory 1180).
/// </summary>
public sealed class C03aaiSavageEncounterScript : MultiBossEncounterScript
{
    public const string Key = "c03aai_savage";
    public const uint MapTerritoryId = 1180u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public C03aaiSavageEncounterScript()
    {
        RegisterBoss(new C030SKiwakinModule(), [0x40D2u]);
        RegisterBoss(new C030SSnipperModule(), [0x40D3u]);
        RegisterBoss(new C030SRayModule(), [0x40D6u]);
        RegisterBoss(new C030SMonkModule(), [0x40D5u]);
        RegisterBoss(new C031SKetudukeModule(), [0x40A3u]);
        RegisterBoss(new C030SWoodGolemModule(), [0x40DAu]);
        RegisterBoss(new C030SIslekeeperModule(), [0x40DBu]);
        RegisterBoss(new C032SLalaModule(), [0x40DCu]);
        RegisterBoss(new C033SStaticeModule(), [0x4065u]);
    }

    private sealed class C030SKiwakinModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030SKiwakinModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Kiwakin.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f));
            b.Oid(0x40D2u, 10, isBoss: true);
            b.SimpleAoe(35785u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35768u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x40CEu], priority: 10));
            ActivatePersistentComponent(new StackWithCastComponent(this, 35788u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 35940u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class C030SSnipperModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030SSnipperModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Snipper.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f));
            b.Oid(0x40D3u, 10, isBoss: true);
            b.SimpleAoe(35785u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35768u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x40CEu], priority: 10));
            ActivatePersistentComponent(new StackWithCastComponent(this, 35788u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 35940u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class C030SRayModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030SRayModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Ray.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f));
            b.Oid(0x40D6u, 10, isBoss: true);
            b.SimpleAoe(35789u, HazardShape.Donut, 60f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35774u, HazardShape.Donut, 60f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35790u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35775u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35915u, HazardShape.Rect, 15f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35773u, HazardShape.Rect, 15f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x40CEu], priority: 10));
        }
    }

    private sealed class C030SMonkModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030SMonkModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Monk.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f));
            b.Oid(0x40D5u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x40CEu], priority: 10));
        }
    }

    private sealed class C031SKetudukeModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C031SKetudukeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C031Ketuduke/C031Ketuduke.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f));
            b.Oid(0x40A3u, 10, isBoss: true);
            b.SimpleAoe(35563u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35537u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class C030SWoodGolemModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030SWoodGolemModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030WoodGolem.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f));
            b.Oid(0x40DAu, 10, isBoss: true);
            b.SimpleAoe(35796u, HazardShape.Rect, 12f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35777u, HazardShape.Rect, 12f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 35795u, 4f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 35917u, 4f));
        }
    }

    private sealed class C030SIslekeeperModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030SIslekeeperModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Islekeeper.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f));
            b.Oid(0x40DBu, 10, isBoss: true);
            b.SimpleAoe(35900u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35951u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithCastComponent(this, 35898u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 35781u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class C032SLalaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C032SLalaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 0f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C032Lala/C032Lala.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 0f), 20f, 20f));
            b.Oid(0x40DCu, 10, isBoss: true);
            b.SimpleAoe(35814u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34959u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35835u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34980u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35840u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34985u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 35839u, 8f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 34984u, 8f));
        }
    }

    private sealed class C033SStaticeModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C033SStaticeModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-200f, 0f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C033Statice/C033Statice.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-200f, 0f), 20f));
            b.Oid(0x4065u, 10, isBoss: true);
            b.SimpleAoe(35177u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35148u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35187u, HazardShape.Donut, 12f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35158u, HazardShape.Donut, 12f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 35179u, 13f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 35150u, 13f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new ForcedMarchComponent(this, 3538u, backwardStatusId: 3539u, leftStatusId: 3540u, rightStatusId: 3541u, marchDistanceYalms: 12f));
        }
    }
}
