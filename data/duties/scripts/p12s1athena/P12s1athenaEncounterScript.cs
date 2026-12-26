using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P12s1athena;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 943 for duty 'p12s1athena' (Territory 1154).
/// </summary>
public sealed class P12s1athenaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "p12s1athena";
    public const uint MapTerritoryId = 1154u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P12s1athenaEncounterScript()
    {
        RegisterBoss(new P12S1AthenaModule(), [0x3F2Bu]);
        RegisterBoss(new P12S2PallasAthenaModule(), [0x3F35u]);
    }

    private sealed class P12S1AthenaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P12S1AthenaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P12S1Athena/P12S1Athena.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
            b.Oid(0x3F2Bu, 10, isBoss: true);
            b.SimpleAoe(33518u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33546u, HazardShape.Cross, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33547u, HazardShape.Cross, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33539u, HazardShape.Rect, 120f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Unnatural Enchainment platform destruction (Sample: rect 5 forward, 5 back, halfWidth 10)
            b.SimpleAoe(33504u, HazardShape.Rect, 5f, 10f, 5f, AoeOriginSource.CastLocation, defaultDurationSec: 8.2f);
            // Palladion platform destruction (rect 10 forward, 10 back, halfWidth 20)
            b.SimpleAoe(33529u, HazardShape.Rect, 10f, 20f, 10f, AoeOriginSource.CastLocation, defaultDurationSec: 4f);
            // Trinity of Souls (direct and inverse orders, range 60 180-deg cones)
            b.SimpleAoe(33505u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 10f);
            b.SimpleAoe(33506u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 10f);
            b.SimpleAoe(33507u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2.6f);
            b.SimpleAoe(33508u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2.6f);
            b.SimpleAoe(33509u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2.6f);
            b.SimpleAoe(33510u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2.6f);
            b.SimpleAoe(33511u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 10f);
            b.SimpleAoe(33512u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 10f);
            b.SimpleAoe(33513u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2.6f);
            b.SimpleAoe(33514u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2.6f);
            b.SimpleAoe(33515u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2.6f);
            b.SimpleAoe(33516u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2.6f);
            // Wing cue headmarkers for Trinity of Souls
            b.Icon(421u, 1101, 60f, 10f);
            b.Icon(422u, 1102, 60f, 10f);
            b.Icon(423u, 1103, 60f, 10f);
            b.Icon(424u, 1104, 60f, 10f);
            b.Icon(425u, 1105, 60f, 10f);
            b.Icon(426u, 1106, 60f, 10f);
            b.Icon(431u, 1107, 60f, 10f);
            b.Icon(432u, 1108, 60f, 10f);
            b.Icon(433u, 1109, 60f, 10f);
            b.Icon(434u, 1110, 60f, 10f);

            // White Flame visual + line bait (range 100 width 4 -> halfWidth 2)
            b.CombatHint(CombatHintKind.Raidwide, actionId: 33519u, severity: 2, hintCode: "white_flame_visual");
            b.SimpleAoe(33520u, HazardShape.Rect, 100f, 2f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            // Engravement of Souls lines, impacts, glows, spreads, and raids
            b.SimpleAoe(33544u, HazardShape.Rect, 100f, 3f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
            b.SimpleAoe(33545u, HazardShape.Rect, 100f, 3f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3f);
            b.SimpleAoe(33531u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 33524u, severity: 4, hintCode: "ultima_blade");
            // Dialogos visual indicators + tankbusters
            b.CombatHint(CombatHintKind.TankBuster, actionId: 33534u, severity: 4, hintCode: "apodialogos");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 33535u, severity: 4, hintCode: "peridialogos");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 33536u, severity: 4, hintCode: "apodialogos_aoe");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 33537u, severity: 4, hintCode: "peridialogos_aoe");
            // Engravement of Souls status debuffs
            b.Status(3576u, 1201); // UmbralTilt
            b.Status(3577u, 1202); // AstralTilt
            b.Status(3578u, 1203); // HeavensflameSoul (spread 6y)
            b.Status(3579u, 1204); // UmbralbrightSoul (light tower drop 3y)
            b.Status(3580u, 1205); // AstralbrightSoul (dark tower drop 3y)
            b.Status(3581u, 1206); // UmbralstrongSoul (light ray)
            b.Status(3582u, 1207); // AstralstrongSoul (dark ray)
            b.Status(3583u, 1208); // QuarteredSoul (plus)
            b.Status(3584u, 1209); // XMarkedSoul (cross)
            // Palladion limit cut order icons (1-8)
            b.Icon(336u, 1301, 6f, 20f, isStack: true);
            b.Icon(337u, 1302, 6f, 20f, isStack: true);
            b.Icon(338u, 1303, 6f, 20f, isStack: true);
            b.Icon(339u, 1304, 6f, 20f, isStack: true);
            b.Icon(437u, 1305, 6f, 20f, isStack: true);
            b.Icon(438u, 1306, 6f, 20f, isStack: true);
            b.Icon(439u, 1307, 6f, 20f, isStack: true);
            b.Icon(440u, 1308, 6f, 20f, isStack: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TowerComponent(this, 33554u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new TowerComponent(this, 33550u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new TowerComponent(this, 33551u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002922u, dropActionId: 33526u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 2.5f, actionId: 33532u, isTankBuster: true, defaultDurationSec: 5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 2.5f, actionId: 33533u, isTankBuster: true, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 3f, actionId: 33521u, tetherId: 233u, defaultDurationSec: 9f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 3f, actionId: 33522u, tetherId: 234u, defaultDurationSec: 9f));
            ActivatePersistentComponent(new TetherComponent(this, 232u, TetherMechanicKind.StretchTether, distanceYalms: 10f, durationSec: 8.2f));
            ActivatePersistentComponent(new TetherComponent(this, 250u, TetherMechanicKind.StretchTether, distanceYalms: 20f, durationSec: 9f));
            ActivatePersistentComponent(new TetherComponent(this, 251u, TetherMechanicKind.StretchTether, distanceYalms: 20f, durationSec: 9f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 33538u, 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33542u, 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33548u, 3f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33549u, 3f));
        }
    }

    private sealed class P12S2PallasAthenaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P12S2PallasAthenaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 95f), 20f, 15f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P12S2PallasAthena/P12S2PallasAthena.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 95f), 20f, 15f, 0f));
            b.Oid(0x3F35u, 10, isBoss: true);
            b.SimpleAoe(33613u, HazardShape.Donut, 30f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33584u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33576u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33587u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33596u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Crush Helm multi-hit tankbuster with dispellable vuln
            b.CombatHint(CombatHintKind.TankBuster, actionId: 33560u, severity: 3, hintCode: "crush_helm_first");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 33561u, severity: 5, hintCode: "crush_helm_rest");
            // Palladian Grasp half-arena rect tankbuster (20 forward, 20 back, halfWidth 7.5)
            b.CombatHint(CombatHintKind.TankBuster, actionId: 33562u, severity: 5, hintCode: "palladian_grasp");
            b.SimpleAoe(33564u, HazardShape.Rect, 20f, 7.5f, 20f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            b.SimpleAoe(33565u, HazardShape.Rect, 20f, 7.5f, 20f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            // Missing Link chain failure
            b.CombatHint(CombatHintKind.Raidwide, actionId: 34182u, severity: 5, hintCode: "missing_link");
            // Geocentrism lines, donut, circle
            b.CombatHint(CombatHintKind.Raidwide, actionId: 33577u, severity: 2, hintCode: "geocentrism_v");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 33578u, severity: 2, hintCode: "geocentrism_c");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 33579u, severity: 2, hintCode: "geocentrism_h");
            b.SimpleAoe(33580u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 7.6f);
            b.SimpleAoe(33581u, HazardShape.Donut, 7f, 3f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 7.6f);
            b.SimpleAoe(33620u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 7.6f);
            // Palladian Ray baited 30-degree cones (half-angle 15 deg = 0.262 rad)
            b.SimpleAoe(33572u, HazardShape.Cone, 100f, 0.262f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            b.SimpleAoe(33573u, HazardShape.Cone, 100f, 0.262f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            // Ekpyrosis proximity AoEs (falloff 19y)
            b.SimpleAoe(33569u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 7f);
            b.SimpleAoe(34435u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 7f);
            // Caloric Theory initial fire icon
            b.Icon(303u, 2303, 4f, 8f, isStack: true);
            // Pangenesis / Caloric Theory status debuffs
            b.Status(3576u, 2201); // UmbralTilt
            b.Status(3577u, 2202); // AstralTilt
            b.Status(3590u, 2203); // Pyrefaction
            b.Status(3591u, 2204); // Atmosfaction
            b.Status(3592u, 2205); // Entropifaction
            b.Status(3593u, 2206); // UnstableFactor
            b.Status(3594u, 2207); // CriticalFactor
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains, distanceYalms: 20f));
            ActivatePersistentComponent(new TetherComponent(this, 1u, TetherMechanicKind.InterceptTether, distanceYalms: 12f));
            ActivatePersistentComponent(new TetherComponent(this, 84u, TetherMechanicKind.StretchTether, distanceYalms: 20f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 22u, 1f, durationSec: 3.1f, clearActionId: 33582u));
            ActivatePersistentComponent(new WildChargeComponent(this, 33608u, halfWidthYalms: 3f, lengthYalms: 20f));
            ActivatePersistentComponent(new ExaflareComponent(this, 33567u, 33568u, radiusYalms: 6f, stepDistanceYalms: 8f, intervalSec: 2.1f, totalExplosions: 5));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33570u, 6f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 33594u, 4f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33595u, 7f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 33597u, 4f, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33598u, 7f, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 34706u, 7f, defaultDurationSec: 8f));
            ActivatePersistentComponent(new TowerComponent(this, 33603u, defaultRadiusYalms: 3f, defaultMinSoakers: 2, defaultMaxSoakers: 2));
            ActivatePersistentComponent(new TowerComponent(this, 33604u, defaultRadiusYalms: 3f, defaultMinSoakers: 2, defaultMaxSoakers: 2));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33607u, 20f));
        }
    }
}
