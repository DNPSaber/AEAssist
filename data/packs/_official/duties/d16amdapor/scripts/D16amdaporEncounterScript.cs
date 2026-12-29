using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D16amdapor;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 14 for duty 'd16amdapor' (Territory 167).
/// </summary>
public sealed class D16amdaporEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d16amdapor";
    public const uint MapTerritoryId = 167u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D16amdaporEncounterScript()
    {
        RegisterBoss(new D161PsycheflayerModule(), [0x5D1u]);
        RegisterBoss(new D162DemonWallModule(), [0x283u]);
        RegisterBoss(new D163AnantabogaModule(), [0x5CCu]);
    }

    private sealed class D161PsycheflayerModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D161PsycheflayerModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-29f, 0f), 40f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D16Amdapor/D161Psycheflayer.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-29f, 0f), 40f));
            b.Oid(0x5D1u, 10, isBoss: true);
            b.SimpleAoe(1087u, HazardShape.Circle, 30.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1086u, HazardShape.Rect, 12.76f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1084u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1088u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 1079u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 1078u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 1085u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 1083u, HazardShape.Circle, 5f, 0f, activeOnlyDuringCast: false, originAtTarget: true));
        }
    }

    private sealed class D162DemonWallModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D162DemonWallModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(200f, -131f), 10f, 21f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D16Amdapor/D162DemonWall.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(200f, -131f), 10f, 21f, 0f));
            b.Oid(0x283u, 10, isBoss: true);
            b.SimpleAoe(1046u, HazardShape.Rect, 50f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1045u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 1047u, 20f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
        }
    }

    private sealed class D163AnantabogaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D163AnantabogaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(10f, 0f), 25f, 25f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D16Amdapor/D163Anantaboga.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(10f, 0f), 25f, 25f));
            b.Oid(0x5CCu, 10, isBoss: true);
            b.SimpleAoe(1077u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(1073u, HazardShape.Cone, 35.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(584u, HazardShape.Cone, 11.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 11.5f, entityDataId: 1486u, dropActionId: 0u));
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 1074u, 100f, [], mode: LineOfSightMode.Radial));
            ActivatePersistentComponent(new CleaveComponent(this, 1072u, HazardShape.Cone, 11.5f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        }
    }
}
