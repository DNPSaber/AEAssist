using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D19haukkemanorhard;

/// <summary>
/// Encounter script for Haukke Manor (Hard) (Territory 350, CFC 19).
/// Boss 1 arena bounds verified against T350 planmap.lgb and bg.lgb BG_B1F_bigroom;
/// SimpleAoe durations and origins verified against CN Lumina.
/// Excludes all normal Haukke Manor (d06haukke) IDs.
/// </summary>
public sealed class D19haukkemanorhardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d19haukkemanorhard";
    public const uint MapTerritoryId = 350u;

    // B1F big room verified from BG_B1F_bigroom collision boxes (x=[-23.05,23.02], z=[-18.82,18.57])
    // and LVD_bnpc_mboss_03 (-20.80, 0.04).
    private static readonly ArenaBoundsSpec Boss1Bounds = ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 22.5f, 17.5f, 0f);
    private static readonly ArenaBoundsSpec Boss2Bounds = ArenaBoundsSpec.Rect(new Vector2(-2f, 0.5f), 19f, 9.5f, 0f);
    private static readonly ArenaBoundsSpec Boss3Bounds = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([
        new Vector2[]
        {
            new(20.5f, -3.4f), new(21.4f, -14.6f), new(16.1f, -14.8f), new(5.5f, -14.8f),
            new(-3.6f, -15.2f), new(-16.1f, -13.6f), new(-22.3f, -13.4f), new(-22.3f, -10.5f),
            new(-20.8f, 19.2f), new(-15f, 18.2f), new(-13.1f, 23.4f), new(8.1f, 23.4f),
            new(8.5f, 21.4f), new(17.2f, 20.5f), new(16.7f, 8.7f), new(20.6f, 3.2f)
        }
    ]));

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
            : base(Boss1Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D19HaukkeManorHard/D191ManorJester.cs
            b.BaseArena(Boss1Bounds);
            b.Oid(0x96Cu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1699u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 1697u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 1696u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1698u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2f));
        }
    }

    private sealed class D192AshModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D192AshModule()
            : base(Boss2Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D19HaukkeManorHard/D192Ash.cs
            b.BaseArena(Boss2Bounds);
            b.Oid(0x96Fu, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1709u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1708u, HazardShape.Rect, 35f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1706u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1704u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 1f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2418u, dropActionId: 0u));
            ActivatePersistentComponent(new CleaveComponent(this, 1701u, HazardShape.Cone, 9.5f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }

    private sealed class D193HalicarnassusModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D193HalicarnassusModule()
            : base(Boss3Bounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D19HaukkeManorHard/D193Halicarnassus.cs
            b.BaseArena(Boss3Bounds);
            b.Oid(0x973u, 10, isBoss: true);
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

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1724u, HazardShape.Circle, 9.8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1716u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1717u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 854u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1714u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
        }
    }
}
