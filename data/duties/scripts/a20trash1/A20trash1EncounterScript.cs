using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A20trash1;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 102 for duty 'a20trash1' (Territory 372).
/// </summary>
public sealed class A20trash1EncounterScript : MultiBossEncounterScript
{
    public const string Key = "a20trash1";
    public const uint MapTerritoryId = 372u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A20trash1EncounterScript()
    {
        RegisterBoss(new A21ScyllaModule(), [0xBC1u]);
        RegisterBoss(new A22GlasyaModule(), [0xBD7u]);
        RegisterBoss(new A23AmonModule(), [0xBE0u]);
        RegisterBoss(new A24XandeModule(), [0xBDBu]);
        RegisterBoss(new A20Trash1Module(), [0xBCCu]);
        RegisterBoss(new A20Trash2Module(), [0xBCEu]);
        RegisterBoss(new A20Trash3Module(), [0xBD3u]);
    }

    private sealed class A21ScyllaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A21ScyllaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -191f), 39f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A21Scylla/A21Scylla.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -191f), 39f));
            b.Oid(0xBC1u, 10, isBoss: true);
            b.SimpleAoe(2329u, HazardShape.Cone, 8.75f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(2331u, HazardShape.Donut, 12f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2330u, HazardShape.Rect, 61f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2321u, HazardShape.Circle, 6.75f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2317u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xBC2u], priority: -1));
        }
    }

    private sealed class A22GlasyaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A22GlasyaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -200f), 30f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A22Glasya/A22Glasya.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -200f), 30f));
            b.Oid(0xBD7u, 10, isBoss: true);
            b.SimpleAoe(2346u, HazardShape.Cone, 12f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(2353u, HazardShape.Cone, 64f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2348u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class A23AmonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A23AmonModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -200f), 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A23Amon/A23Amon.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -200f), 30f));
            b.Oid(0xBE0u, 10, isBoss: true);
            b.SimpleAoe(2379u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(2383u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2384u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1875u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2382u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xBE6u, 0xBE7u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xBE3u, 0xBE4u], priority: 10));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 2441u, 60f, [0xBE1u], mode: LineOfSightMode.Radial));
        }
    }

    private sealed class A24XandeModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A24XandeModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-400f, -200f), 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A24Xande/A24Xande.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-400f, -200f), 30f));
            b.Oid(0xBDBu, 10, isBoss: true);
            b.SimpleAoe(2358u, HazardShape.Rect, 64f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2356u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2357u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2355u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xBDCu, 0xBDDu], priority: 10));
            ActivatePersistentComponent(new StackWithIconComponent(this, 317u, 2367u, 6f, durationSec: 7.1f));
        }
    }

    private sealed class A20Trash1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A20Trash1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(-1.3f, 40f), 16f, 30f, 0f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A20Trash/A20Trash1.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-1.3f, 40f), 16f, 30f, 0f));
            b.Oid(0xBCCu, 10, isBoss: true);
            b.SimpleAoe(2334u, HazardShape.Cone, 13.45f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(2333u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(446u, HazardShape.Cone, 17f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2375u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class A20Trash2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A20Trash2Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -192f), 37f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A20Trash/A20Trash2.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -192f), 37f));
            b.Oid(0xBCEu, 10, isBoss: true);
            b.Oid(0xBD6u, 10, isBoss: true);
            b.SimpleAoe(1725u, HazardShape.Rect, 7.5f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(1875u, HazardShape.Cone, 6.9f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 2340u, 5f));
        }
    }

    private sealed class A20Trash3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A20Trash3Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -200f), 29f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Alliance/A20Trash/A20Trash3.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -200f), 29f));
            b.Oid(0xBD3u, 10, isBoss: true);
            b.Oid(0xBD5u, 10, isBoss: true);
            b.SimpleAoe(2341u, HazardShape.Rect, 37f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(2448u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(618u, HazardShape.Cone, 7.56f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 55f, 10f, actionId: 2342u, iconId: 18u, tetherId: 0u, isTankBuster: false));
        }
    }
}
