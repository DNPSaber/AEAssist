using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D08strayboroughdeadwalk;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 981 for duty 'd08strayboroughdeadwalk' (Territory 1204).
/// </summary>
public sealed class D08strayboroughdeadwalkEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d08strayboroughdeadwalk";
    public const uint MapTerritoryId = 1204u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D08strayboroughdeadwalkEncounterScript()
    {
        RegisterBoss(new D082JackInThePotModule(), [0x41CAu]);
        RegisterBoss(new D083TrUmereiModule(), [0x421Fu]);
        RegisterBoss(new D081HisRoyalHeadnessLeonoggIModule(), [0x4183u]);
    }

    private sealed class D082JackInThePotModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D082JackInThePotModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(17f, -170f), 19.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Dungeon/D08StrayboroughDeadwalk/D082JackInThePot.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(17f, -170f), 19.5f));
            b.Oid(0x41CAu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 36726u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36725u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class D083TrUmereiModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D083TrUmereiModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(148f, -433f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Dungeon/D08StrayboroughDeadwalk/D083Trumerei.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(148f, -433f), 19.5f, 19.5f));
            b.Oid(0x421Fu, 10, isBoss: true);
            b.SimpleAoe(37147u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(37139u, HazardShape.Rect, 50f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(37133u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 37168u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37340u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 5));
            ActivatePersistentComponent(new LineStackComponent(this, 0u, 37143u, lengthYalms: 80f, halfWidthYalms: 2.5f, durationSec: 5f, castActionId: 37144u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 37146u, 8f));
            ActivatePersistentComponent(new TetherComponent(this, 20u, TetherMechanicKind.StretchTether, distanceYalms: 10f));
        }
    }

    private sealed class D081HisRoyalHeadnessLeonoggIModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D081HisRoyalHeadnessLeonoggIModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 150f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Dungeon/D08StrayboroughDeadwalk/D081HisRoyalHeadnessLeonoggI.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 150f), 19.5f));
            b.Oid(0x4183u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36529u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36531u, HazardShape.Cone, 20f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));
            ActivatePersistentComponent(new ChasingAoeComponent(this, 39686u, 39687u, 4f, intervalSec: 1.6f, numHits: 5, iconId: 197u, tetherId: 0u, initialDelaySec: 0f, moveDistanceYalms: 3f, shape: HazardShape.Circle, param2: 0f));
        }
    }
}
