using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D07neverreap;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 33 for duty 'd07neverreap' (Territory 420).
/// </summary>
public sealed class D07neverreapEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d07neverreap";
    public const uint MapTerritoryId = 420u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D07neverreapEncounterScript()
    {
        RegisterBoss(new D071NunyenuncModule(), [0xF6Bu]);
        RegisterBoss(new D072CanuVanuModule(), [0xF82u]);
        RegisterBoss(new D073WaukkeonModule(), [0xF83u]);
    }

    private sealed class D071NunyenuncModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D071NunyenuncModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(53.25f, 222.1f), 19.95f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D07Neverreap/D071Nunyenunc.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(53.25f, 222.1f), 19.95f));
            b.Oid(0xF6Bu, 10, isBoss: true);
            b.SimpleAoe(3885u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3883u, HazardShape.Rect, 8.8f, 1.5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xF81u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xF80u], priority: 10));
        }
    }

    private sealed class D072CanuVanuModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D072CanuVanuModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(170.65f, -9.4f), 19.45f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D07Neverreap/D072CanuVanu.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(170.65f, -9.4f), 19.45f));
            b.Oid(0xF82u, 10, isBoss: true);
            b.SimpleAoe(4985u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(4111u, HazardShape.Cone, 10.6f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 273u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 4112u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xEC8u], priority: 10));
        }
    }

    private sealed class D073WaukkeonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D073WaukkeonModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(171.55f, -342.35f), 20.35f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D07Neverreap/D073Waukkeon.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(171.55f, -342.35f), 20.35f));
            b.Oid(0xF83u, 10, isBoss: true);
            b.SimpleAoe(4117u, HazardShape.Cone, 13.4f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 4116u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x10DBu], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xF85u], priority: 10));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 3972u, dropActionId: 0u));
            ActivatePersistentComponent(new KnockbackComponent(this, 4116u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }
}
