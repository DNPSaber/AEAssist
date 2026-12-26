using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D14hullbreakerislehard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 172 for duty 'd14hullbreakerislehard' (Territory 557).
/// </summary>
public sealed class D14hullbreakerislehardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d14hullbreakerislehard";
    public const uint MapTerritoryId = 557u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D14hullbreakerislehardEncounterScript()
    {
        RegisterBoss(new D141SanguineSirensModule(), [0x1638u]);
        RegisterBoss(new D142YmirModule(), [0x1643u]);
        RegisterBoss(new D143SlafyrsynModule(), [0x1646u]);
    }

    private sealed class D141SanguineSirensModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D141SanguineSirensModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(219.7f, -14.15f), 22.3f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D14HullbreakerIsleHard/D141SanguineSirens.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(219.7f, -14.15f), 22.3f));
            b.Oid(0x1638u, 10, isBoss: true);
            b.SimpleAoe(1003u, HazardShape.Circle, 5.55f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6109u, HazardShape.Cone, 6.55f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6112u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6110u, HazardShape.Rect, 40.55f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1641u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1639u, 0x163Bu, 0x163Eu], priority: 10));
        }
    }

    private sealed class D142YmirModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D142YmirModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-80.55f, -123.65f), 19.15f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D14HullbreakerIsleHard/D142Ymir.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-80.55f, -123.65f), 19.15f));
            b.Oid(0x1643u, 10, isBoss: true);
            b.Oid(0x1644u, 10, isBoss: true);
            b.SimpleAoe(6116u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6123u, HazardShape.Cone, 9f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6119u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6124u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 67u, 6f, durationSec: 5.4f, clearActionId: 6121u));
            ActivatePersistentComponent(new TetherComponent(this, 50u, TetherMechanicKind.Chains, distanceYalms: 20f));
        }
    }

    private sealed class D143SlafyrsynModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D143SlafyrsynModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-353.55f, 56.55f), 19.95f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Dungeon/D14HullbreakerIsleHard/D143Slafyrsyn.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-353.55f, 56.55f), 19.95f));
            b.Oid(0x1646u, 10, isBoss: true);
            b.SimpleAoe(6135u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6133u, HazardShape.Cone, 8.6f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(6132u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6129u, HazardShape.Cone, 20.6f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 1107u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6137u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 6135u, iconId: 1u, tetherId: 0u, isTankBuster: false));
        }
    }
}
