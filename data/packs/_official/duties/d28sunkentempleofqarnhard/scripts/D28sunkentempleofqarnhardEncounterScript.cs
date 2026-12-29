using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D28sunkentempleofqarnhard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 26 for duty 'd28sunkentempleofqarnhard' (Territory 367).
/// </summary>
public sealed class D28sunkentempleofqarnhardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d28sunkentempleofqarnhard";
    public const uint MapTerritoryId = 367u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D28sunkentempleofqarnhardEncounterScript()
    {
        RegisterBoss(new D281DamagedAdjudicatorModule(), [0xCD4u]);
        RegisterBoss(new D282SabotenderEmperatrizModule(), [0xD14u]);
        RegisterBoss(new D283VicegerentToTheWardenModule(), [0xD15u]);
    }

    private sealed class D281DamagedAdjudicatorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D281DamagedAdjudicatorModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-44.5f, -0.75f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D28SunkenTempleOfQarnHard/D281DamagedAdjudicator.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-44.5f, -0.75f), 19f));
            b.Oid(0xCD4u, 10, isBoss: true);
            b.SimpleAoe(2898u, HazardShape.Rect, 41.35f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: 3324u, dropActionId: 0u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 9f, 0f, actionId: 2899u, iconId: 22u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xCFDu], priority: 10));
            ActivatePersistentComponent(new CleaveComponent(this, 2897u, HazardShape.Cone, 9.35f, 0.524f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D282SabotenderEmperatrizModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D282SabotenderEmperatrizModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(238f, -19.5f), new Vector2(247.5f, -17f), new Vector2(253f, -12.5f), new Vector2(255.5f, -8.5f), new Vector2(255f, 9.5f), new Vector2(247.5f, 17f), new Vector2(242f, 19f), new Vector2(234f, 19f), new Vector2(228.5f, 17f), new Vector2(223f, 12.5f), new Vector2(220.5f, 8.5f), new Vector2(221f, -9.5f), new Vector2(228.5f, -17f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D28SunkenTempleOfQarnHard/D282SabotenderEmperatriz.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(238f, -19.5f), new Vector2(247.5f, -17f), new Vector2(253f, -12.5f), new Vector2(255.5f, -8.5f), new Vector2(255f, 9.5f), new Vector2(247.5f, 17f), new Vector2(242f, 19f), new Vector2(234f, 19f), new Vector2(228.5f, 17f), new Vector2(223f, 12.5f), new Vector2(220.5f, 8.5f), new Vector2(221f, -9.5f), new Vector2(228.5f, -17f) }])));
            b.Oid(0xD14u, 10, isBoss: true);
            b.SimpleAoe(3106u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(3104u, HazardShape.Circle, 10.8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 3105u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD13u, 0xD12u, 0xD11u], priority: 10));
        }
    }

    private sealed class D283VicegerentToTheWardenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D283VicegerentToTheWardenModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(115f, 0f), 19f, 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D28SunkenTempleOfQarnHard/D283VicegerentToTheWarden.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(115f, 0f), 19f, 19f));
            b.Oid(0xD15u, 10, isBoss: true);
            b.SimpleAoe(3110u, HazardShape.Rect, 44.6f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 1.5f, entityDataId: 3386u, dropActionId: 0u, moveHintLength: 4f));
        }
    }
}
