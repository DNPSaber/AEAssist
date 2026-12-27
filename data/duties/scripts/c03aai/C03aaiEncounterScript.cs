using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.C03aai;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 979 for duty 'c03aai' (Territory 1179).
/// </summary>
public sealed class C03aaiEncounterScript : MultiBossEncounterScript
{
    public const string Key = "c03aai";
    public const uint MapTerritoryId = 1179u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public C03aaiEncounterScript()
    {
        RegisterBoss(new C030NKiwakinModule(), [0x40C8u]);
        RegisterBoss(new C030NSnipperModule(), [0x40C9u]);
        RegisterBoss(new C030NRayModule(), [0x40CCu]);
        RegisterBoss(new C030NMonkModule(), [0x40CBu]);
        RegisterBoss(new C031NKetudukeModule(), [0x409Cu]);
        RegisterBoss(new C030NWoodGolemModule(), [0x40D0u]);
        RegisterBoss(new C030NIslekeeperModule(), [0x40D1u]);
        RegisterBoss(new C032NLalaModule(), [0x403Eu]);
        RegisterBoss(new C033NStaticeModule(), [0x405Du]);
    }

    private sealed class C030NKiwakinModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030NKiwakinModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Kiwakin.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f));
            b.Oid(0x40C8u, 10, isBoss: true);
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

    private sealed class C030NSnipperModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030NSnipperModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Snipper.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f));
            b.Oid(0x40C9u, 10, isBoss: true);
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

    private sealed class C030NRayModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030NRayModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Ray.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f));
            b.Oid(0x40CCu, 10, isBoss: true);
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

    private sealed class C030NMonkModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030NMonkModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Monk.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 100f), 20f, 30f, 0f));
            b.Oid(0x40CBu, 10, isBoss: true);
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

    private sealed class C031NKetudukeModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C031NKetudukeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C031Ketuduke/C031Ketuduke.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f));
            b.Oid(0x409Cu, 10, isBoss: true);
            b.SimpleAoe(35563u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35537u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class C030NWoodGolemModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030NWoodGolemModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030WoodGolem.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f));
            b.Oid(0x40D0u, 10, isBoss: true);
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

    private sealed class C030NIslekeeperModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C030NIslekeeperModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C030Trash/C030Islekeeper.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 128f), 30f, 30f));
            b.Oid(0x40D1u, 10, isBoss: true);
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

    private sealed class C032NLalaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C032NLalaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 0f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C032Lala/C032Lala.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 0f), 20f, 20f));
            b.Oid(0x403Eu, 10, isBoss: true);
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

    private sealed class C033NStaticeModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public C033NStaticeModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-200f, 0f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Criterion/C03AAI/C033Statice/C033Statice.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-200f, 0f), 20f));
            b.Oid(0x405Du, 10, isBoss: true);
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
