using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D19haukkemanorhard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 19 for duty 'd19haukkemanorhard' (Territory 350).
/// </summary>
public sealed class D19haukkemanorhardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d19haukkemanorhard";
    public const uint MapTerritoryId = 350u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D19haukkemanorhardEncounterScript()
    {
        RegisterBoss(new D191ManorJesterModule(), [0x96Cu]);
        RegisterBoss(new D192AshModule(), [0x96Fu]);
        RegisterBoss(new D193HalicarnassusModule(), [0x973u]);
    }

    private sealed class D191ManorJesterModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D191ManorJesterModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D19HaukkeManorHard/D191ManorJester.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x96Cu, 10, isBoss: true);
            b.SimpleAoe(1698u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1699u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 1697u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 1696u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class D192AshModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D192AshModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-2f, 0.5f), 19f, 9.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D19HaukkeManorHard/D192Ash.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-2f, 0.5f), 19f, 9.5f, 0f));
            b.Oid(0x96Fu, 10, isBoss: true);
            b.SimpleAoe(1709u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1708u, HazardShape.Rect, 35f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1706u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1704u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2418u, dropActionId: 0u));
            ActivatePersistentComponent(new CleaveComponent(this, 1701u, HazardShape.Cone, 9.5f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D193HalicarnassusModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D193HalicarnassusModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(20.5f, -3.4f), new Vector2(21.4f, -14.6f), new Vector2(16.1f, -14.8f), new Vector2(5.5f, -14.8f), new Vector2(-3.6f, -15.2f), new Vector2(-16.1f, -13.6f), new Vector2(-22.3f, -13.4f), new Vector2(-22.3f, -10.5f), new Vector2(-20.8f, 19.2f), new Vector2(-15f, 18.2f), new Vector2(-13.1f, 23.4f), new Vector2(8.1f, 23.4f), new Vector2(8.5f, 21.4f), new Vector2(17.2f, 20.5f), new Vector2(16.7f, 8.7f), new Vector2(20.6f, 3.2f) }])))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D19HaukkeManorHard/D193Halicarnassus.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(20.5f, -3.4f), new Vector2(21.4f, -14.6f), new Vector2(16.1f, -14.8f), new Vector2(5.5f, -14.8f), new Vector2(-3.6f, -15.2f), new Vector2(-16.1f, -13.6f), new Vector2(-22.3f, -13.4f), new Vector2(-22.3f, -10.5f), new Vector2(-20.8f, 19.2f), new Vector2(-15f, 18.2f), new Vector2(-13.1f, 23.4f), new Vector2(8.1f, 23.4f), new Vector2(8.5f, 21.4f), new Vector2(17.2f, 20.5f), new Vector2(16.7f, 8.7f), new Vector2(20.6f, 3.2f) }])));
            b.Oid(0x973u, 10, isBoss: true);
            b.SimpleAoe(1724u, HazardShape.Circle, 9.8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1716u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1717u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(854u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1714u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 1762u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1720u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1721u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1722u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1719u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 1008u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 1842u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 1715u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 1715u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }
}
