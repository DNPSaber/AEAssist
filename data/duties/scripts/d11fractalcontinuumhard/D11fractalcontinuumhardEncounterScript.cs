using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D11fractalcontinuumhard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 285 for duty 'd11fractalcontinuumhard' (Territory 743).
/// </summary>
public sealed class D11fractalcontinuumhardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d11fractalcontinuumhard";
    public const uint MapTerritoryId = 743u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D11fractalcontinuumhardEncounterScript()
    {
        RegisterBoss(new D112TheUltimaWarriorModule(), [0x20C4u]);
        RegisterBoss(new D111MotherbitModule(), [0x20C6u]);
        RegisterBoss(new D113TheUltimaBeastModule(), [0x20C8u]);
    }

    private sealed class D112TheUltimaWarriorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D112TheUltimaWarriorModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-340f, 250f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D11FractalContinuumHard/D112TheUltimaWarrior.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-340f, 250f), 19.5f));
            b.Oid(0x20C4u, 10, isBoss: true);
            b.SimpleAoe(10130u, HazardShape.Rect, 43f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10132u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 10131u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 70u, 5f, durationSec: 5.1f, clearActionId: 10135u));
            ActivatePersistentComponent(new StackWithCastComponent(this, 10133u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new KnockbackComponent(this, 10132u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        }
    }

    private sealed class D111MotherbitModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D111MotherbitModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -350f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D11FractalContinuumHard/D111Motherbit.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -350f), 19.5f, 19.5f));
            b.Oid(0x20C6u, 10, isBoss: true);
            b.SimpleAoe(10152u, HazardShape.Rect, 46.2f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10150u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2003393u, dropActionId: 0u));
        }
    }

    private sealed class D113TheUltimaBeastModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D113TheUltimaBeastModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, 300f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D11FractalContinuumHard/D113TheUltimaBeast.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 300f), 19.5f));
            b.Oid(0x20C8u, 10, isBoss: true);
            b.SimpleAoe(10173u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10159u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10160u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10157u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(10158u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 10163u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 10162u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 10.5f, entityDataId: 2009275u, dropActionId: 0u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 15f, 0f, actionId: 10168u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 28u, 6f, durationSec: 6.5f, clearActionId: 10169u));
        }
    }
}
