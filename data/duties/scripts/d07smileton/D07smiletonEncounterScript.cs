using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D07smileton;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 794 for duty 'd07smileton' (Territory 976).
/// </summary>
public sealed class D07smiletonEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d07smileton";
    public const uint MapTerritoryId = 976u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D07smiletonEncounterScript()
    {
        RegisterBoss(new D071FaceModule(), [0x34CFu]);
        RegisterBoss(new D072FrameworkerModule(), [0x34D1u]);
        RegisterBoss(new D073BigCheeseModule(), [0x34D3u]);
    }

    private sealed class D071FaceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D071FaceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-45f, -20f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Dungeon/D07Smileton/D071Face.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-45f, -20f), 20f, 20f));
            b.Oid(0x34CFu, 10, isBoss: true);
            b.SimpleAoe(26424u, HazardShape.Rect, 60f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 26434u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 26435u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 26432u, 5f));
            ActivatePersistentComponent(new KnockbackComponent(this, 27742u, 8f, isRadial: false, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        }
    }

    private sealed class D072FrameworkerModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D072FrameworkerModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(64f, -112f), 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Dungeon/D07Smileton/D072Frameworker.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(64f, -112f), 20f));
            b.Oid(0x34D1u, 10, isBoss: true);
            b.SimpleAoe(26441u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(26439u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(26438u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 26437u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class D073BigCheeseModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D073BigCheeseModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-22f, -44f), 14.5f, 10f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Dungeon/D07Smileton/D073BigCheese.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-22f, -44f), 14.5f, 10f, 0f));
            b.Oid(0x34D3u, 10, isBoss: true);
            b.SimpleAoe(26445u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(26447u, HazardShape.Rect, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(26448u, HazardShape.Rect, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 26449u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 14543u, dropActionId: 0u));
            ActivatePersistentComponent(new StackWithCastComponent(this, 26451u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 26453u, 6f));
        }
    }
}
