using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D11fractalcontinuumhard;

/// <summary>
/// Encounter script for The Fractal Continuum (Hard) (d11fractalcontinuumhard, Territory 743, CFC 285).
/// Verified against FFLogs v2 CN (Zone 14 / Enc 4515 / diff=10, fights k4HXbj2AaM6JzPnC#2 and t13TgDv8qkpzLMaQ#10),
/// CN Lumina (10125..10185), planmap.lgb LVD_maprange_01, and BMR CFC 285.
/// Strictly isolated from normal mode d08fractalcontinuum (T430 / C35).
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
        // Verified inside planmap.lgb MR 7180937 ((-339.85, 251.42), hw=21, hl=22.65).
        private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(-340f, 250f), 19.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D112TheUltimaWarriorModule()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D11FractalContinuumHard/D112TheUltimaWarrior.cs
            b.BaseArena(BaseBounds);
            b.Oid(0x20C4u, 10, isBoss: true);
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
            // CN Lumina + FFLogs: 10130u castSec=4.0, CT=4, er=40, xa=6, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 10130u, HazardShape.Rect, 43f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 70u, 5f, durationSec: 5.1f, clearActionId: 10135u));
            ActivatePersistentComponent(new StackWithCastComponent(this, 10133u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new KnockbackComponent(this, 10132u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        }
    }

    private sealed class D111MotherbitModule : EcsEncounterModule
    {
        // Verified inside planmap.lgb MR 7180747 ((-0.05, -352.42), hw=29.2, hl=34.45).
        private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Rect(new Vector2(0f, -350f), 19.5f, 19.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D111MotherbitModule()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D11FractalContinuumHard/D111Motherbit.cs
            b.BaseArena(BaseBounds);
            b.Oid(0x20C6u, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // CN Lumina + FFLogs: 10152u cast=2.5s CT=4 ta=false -> SourceActor; 10150u cast=3.0s CT=2 ta=true -> CastLocation.
            // 10153u (FFLogs 16/16, cast=8.0s, ER=45 > 44, Omen=0) is an AutoHazardSensor blind spot.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 10152u, HazardShape.Rect, 46.2f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 10153u, HazardShape.Rect, 45f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 8.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 10150u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2003393u, dropActionId: 0u));
            ActivatePersistentComponent(new MotherbitTetherOwnershipComponent(this));
        }

        /// <summary>
        /// Owns verified NPC-to-NPC Motherbit tethers from FFLogs (73u 60x, 60u 2x) to prevent generic capsule walls.
        /// </summary>
        private sealed class MotherbitTetherOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(60u);
                sink.RegisterOwnedTetherId(73u);
            }
        }
    }

    private sealed class D113TheUltimaBeastModule : EcsEncounterModule
    {
        // Verified inside planmap.lgb MR 7181167 ((0, 299.52), hw=22, hl=22).
        private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(0f, 300f), 19.5f);

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D113TheUltimaBeastModule()
            : base(BaseBounds)
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/Dungeon/D11FractalContinuumHard/D113TheUltimaBeast.cs
            b.BaseArena(BaseBounds);
            b.Oid(0x20C8u, 10, isBoss: true);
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
            // CN Lumina + FFLogs: explicit durations fix 2.0s-3.0s truncations on legacy b.SimpleAoe defaults (4.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 10173u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 10159u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 10160u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 10157u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 10158u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 10.5f, entityDataId: 2009275u, dropActionId: 0u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 15f, 0f, actionId: 10168u, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 28u, 6f, durationSec: 6.5f, clearActionId: 10169u));
        }
    }
}
