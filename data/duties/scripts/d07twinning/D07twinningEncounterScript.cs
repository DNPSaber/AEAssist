using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D07twinning;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 655 for duty 'd07twinning' (Territory 840).
/// </summary>
public sealed class D07twinningEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d07twinning";
    public const uint MapTerritoryId = 840u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D07twinningEncounterScript()
    {
        RegisterBoss(new D071AlphaZaghnalModule(), [0x27D1u]);
        RegisterBoss(new D072MithridatesModule(), [0x2803u]);
        RegisterBoss(new D073TheTycoonModule(), [0x2805u]);
    }

    private sealed class D071AlphaZaghnalModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D071AlphaZaghnalModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, 285f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Dungeon/D07Twinning/D071AlphaZaghnal.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, 285f), 19.5f, 19.5f));
            b.Oid(0x27D1u, 10, isBoss: true);
            b.SimpleAoe(15717u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 15716u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2001141u, dropActionId: 0u));
            ActivatePersistentComponent(new StackWithCastComponent(this, 15715u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class D072MithridatesModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D072MithridatesModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(200f, 68f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Dungeon/D07Twinning/D072Mithridates.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(200f, 68f), 20f));
            b.Oid(0x2803u, 10, isBoss: true);
            b.SimpleAoe(15852u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 15853u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 15855u, 5f));
        }
    }

    private sealed class D073TheTycoonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D073TheTycoonModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -329f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Dungeon/D07Twinning/D073TheTycoon.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -329f), 20f));
            b.Oid(0x2805u, 10, isBoss: true);
            b.SimpleAoe(15866u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 15867u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 15868u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 17306u, 5f));
        }
    }
}
