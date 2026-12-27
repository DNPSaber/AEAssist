using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D08stigma;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 784 for duty 'd08stigma' (Territory 986).
/// </summary>
public sealed class D08stigmaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d08stigma";
    public const uint MapTerritoryId = 986u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D08stigmaEncounterScript()
    {
        RegisterBoss(new D081ProtoOmegaModule(), [0x3417u]);
        RegisterBoss(new D082ArchLambdaModule(), [0x3416u]);
        RegisterBoss(new D083Stigma4Module(), [0x3428u]);
    }

    private sealed class D081ProtoOmegaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D081ProtoOmegaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-144f, -136f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Dungeon/D08Stigma/D081ProtoOmega.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-144f, -136f), 20f, 20f));
            b.Oid(0x3417u, 10, isBoss: true);
            b.SimpleAoe(25376u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(25377u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(25379u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 25387u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5.1f, clearActionId: 25385u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 13336u, dropActionId: 0u));
            ActivatePersistentComponent(new KnockbackComponent(this, 25386u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new StackWithCastComponent(this, 25386u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class D082ArchLambdaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D082ArchLambdaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Dungeon/D08Stigma/D082ArchLambda.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
            b.Oid(0x3416u, 10, isBoss: true);
            b.SimpleAoe(25519u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(25521u, HazardShape.Rect, 41f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(25518u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 25525u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25524u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class D083Stigma4Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D083Stigma4Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 2.5f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Dungeon/D08Stigma/D083Stigma4.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 2.5f), 20f, 20f));
            b.Oid(0x3428u, 10, isBoss: true);
            b.SimpleAoe(25645u, HazardShape.Rect, 20f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(25642u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(25643u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(26873u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(25646u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(25652u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(25650u, HazardShape.Donut, 60f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25654u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25647u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25644u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25648u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ForcedMarchComponent(this, 1958u, backwardStatusId: 1959u, leftStatusId: 1960u, rightStatusId: 1961u, marchDistanceYalms: 12f));
        }
    }
}
