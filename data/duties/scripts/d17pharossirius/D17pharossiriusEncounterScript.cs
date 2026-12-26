using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D17pharossirius;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 17 for duty 'd17pharossirius' (Territory 160).
/// </summary>
public sealed class D17pharossiriusEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d17pharossirius";
    public const uint MapTerritoryId = 160u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D17pharossiriusEncounterScript()
    {
        RegisterBoss(new D171SymondTheUnsinkableModule(), [0x8FBu]);
        RegisterBoss(new D172ZuModule(), [0x8F4u]);
        RegisterBoss(new D173TyrantModule(), [0x918u]);
        RegisterBoss(new D174SirenModule(), [0x8EFu]);
    }

    private sealed class D171SymondTheUnsinkableModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D171SymondTheUnsinkableModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(42f, -56f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D17PharosSirius/D171SymondTheUnsinkable.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(42f, -56f), 20f));
            b.Oid(0x8FBu, 10, isBoss: true);
            b.SimpleAoe(1502u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1542u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1499u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1498u, HazardShape.Rect, 50f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 1502u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 15f, entityDataId: 2003034u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 12f, entityDataId: 2003033u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: 2003032u, dropActionId: 0u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x8FCu], priority: 10));
        }
    }

    private sealed class D172ZuModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D172ZuModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D17PharosSirius/D172Zu.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22f));
            b.Oid(0x8F4u, 10, isBoss: true);
            b.SimpleAoe(1488u, HazardShape.Cone, 9f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(1494u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1491u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1543u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x8F7u], priority: -1));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x8F8u], priority: -1));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2296u, dropActionId: 0u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x8F5u, 0x8F6u], priority: 10));
        }
    }

    private sealed class D173TyrantModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D173TyrantModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D17PharosSirius/D173Tyrant.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
            b.Oid(0x918u, 10, isBoss: true);
            b.SimpleAoe(1674u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1672u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x91Au], priority: 10));
        }
    }

    private sealed class D174SirenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        private static readonly ArenaBoundsSpec BmrArena = ArenaBoundsSpec.CustomMultiDiff(new Vector2(0f, 0f), 25f, 0f, [ArenaCutout.Rect(new Vector2(17.54f, -17.54f), 1.2f, 0.8f, 2.34258f), ArenaCutout.Rect(new Vector2(6.42f, -23.95f), 1.2f, 0.8f, 2.90772f), ArenaCutout.Rect(new Vector2(-6.42f, -23.95f), 1.2f, 0.8f, -2.87124f), ArenaCutout.Rect(new Vector2(-17.54f, -17.54f), 1.2f, 0.8f, -2.34258f), ArenaCutout.Rect(new Vector2(-23.95f, -6.42f), 1.2f, 0.8f, -1.83207f), ArenaCutout.Rect(new Vector2(-23.95f, 6.42f), 1.2f, 0.8f, -1.30952f), ArenaCutout.Rect(new Vector2(-17.54f, 17.54f), 1.2f, 0.8f, -0.78697f), ArenaCutout.Rect(new Vector2(-6.42f, 23.95f), 1.2f, 0.8f, -0.27489f), ArenaCutout.Rect(new Vector2(6.42f, 23.95f), 1.2f, 0.8f, 0.26180f), ArenaCutout.Rect(new Vector2(17.54f, 17.54f), 1.2f, 0.8f, 0.79657f), ArenaCutout.Rect(new Vector2(25.38f, -5.63f), 0.75f, 0.75f, 0f), ArenaCutout.Rect(new Vector2(25.38f, 5.63f), 0.75f, 0.75f, 0f)]);

        public D174SirenModule()
            : base(BmrArena)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D17PharosSirius/D174Siren.cs
            b.BaseArena(BmrArena);
            b.Oid(0x8EFu, 10, isBoss: true);
            b.SimpleAoe(1658u, HazardShape.Rect, 3f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1484u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1487u, HazardShape.Donut, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1482u, HazardShape.Cone, 7f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1485u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x8F1u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x8F0u], priority: 10));
        }
    }
}
