using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A20detector;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1058 for duty 'a20detector' (Territory 1304).
/// </summary>
public sealed class A20detectorEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a20detector";
    public const uint MapTerritoryId = 1304u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A20detectorEncounterScript()
    {
        RegisterBoss(new A20JaggedyEaredJackModule(), [0x4875u]);
        RegisterBoss(new A21FaithboundKirinModule(), [0x493Cu]);
        RegisterBoss(new A20DetectorModule(), [0x4880u]);
        RegisterBoss(new A22UltimaOmegaModule(), [0x4919u]);
        RegisterBoss(new A20KrakenModule(), [0x4885u]);
        RegisterBoss(new A23KamlanautModule(), [0x48F8u]);
        RegisterBoss(new A24EaldnarcheModule(), [0x460Fu]);
    }

    private sealed class A20JaggedyEaredJackModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A20JaggedyEaredJackModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(611.44f, 804.31f), 33.19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A20Trash/A20JaggedyEaredJack.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(611.44f, 804.31f), 33.19f));
            b.Oid(0x4875u, 10, isBoss: true);
            b.SimpleAoe(43554u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class A21FaithboundKirinModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A21FaithboundKirinModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-850f, 780f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A21FaithboundKirin/A21FaithboundKirin.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-850f, 780f), 29.5f));
            b.Oid(0x493Cu, 10, isBoss: true);
            b.SimpleAoe(44416u, HazardShape.Rect, 60f, 9f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44417u, HazardShape.Rect, 60f, 9f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44418u, HazardShape.Rect, 60f, 9f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44419u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44424u, HazardShape.Donut, 60f, 12f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44337u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44434u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44450u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44445u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44461u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44439u, HazardShape.Donut, 30f, 14f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44455u, HazardShape.Donut, 30f, 14f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44435u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44436u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44451u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44452u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44446u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44447u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44462u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44463u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44438u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44449u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44454u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44464u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44441u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44442u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44457u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44458u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44443u, HazardShape.Rect, 60f, 16f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44444u, HazardShape.Rect, 60f, 16f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44459u, HazardShape.Rect, 60f, 16f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44460u, HazardShape.Rect, 60f, 16f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44421u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44422u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44794u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44795u, HazardShape.Rect, 60f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44432u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44431u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44495u, HazardShape.Rect, 5f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45180u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43288u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45044u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45045u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44490u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44420u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44480u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44477u, statusId: 0u, severity: 5, hintCode: "enrage");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44478u, statusId: 0u, severity: 5, hintCode: "enrage");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 44491u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 44479u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 45178u, 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 43287u, 6f));
        }
    }

    private sealed class A20DetectorModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A20DetectorModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(650f, 400f), 18.72f, 23.5f, 0f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A20Trash/A20Detector.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(650f, 400f), 18.72f, 23.5f, 0f));
            b.Oid(0x4880u, 10, isBoss: true);
            b.SimpleAoe(43559u, HazardShape.Cone, 50f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43576u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 43559u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class A22UltimaOmegaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A22UltimaOmegaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(800f, 800f), 20f, 23.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A22UltimaOmega/A22UltimaOmega.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(800f, 800f), 20f, 23.5f, 0f));
            b.Oid(0x4919u, 10, isBoss: true);
            b.SimpleAoe(44338u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44298u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44299u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44300u, HazardShape.Rect, 48f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44301u, HazardShape.Rect, 48f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44312u, HazardShape.Rect, 48f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44329u, HazardShape.Cone, 50f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44330u, HazardShape.Cone, 50f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(45174u, HazardShape.Rect, 12f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44324u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44303u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44335u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44295u, HazardShape.Rect, 40f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45037u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(45036u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 44305u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44331u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44315u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44335u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44303u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 45192u, 6f));
            ActivatePersistentComponent(new KnockbackComponent(this, 45190u, 25f, isRadial: false, ignoreImmunity: false, isDrawIn: true));
        }
    }

    private sealed class A20KrakenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A20KrakenModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-846.53f, -851.815f), 28.04f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A20Trash/A20Kraken.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-846.53f, -851.815f), 28.04f));
            b.Oid(0x4885u, 10, isBoss: true);
            b.SimpleAoe(43792u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(43567u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43568u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43562u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43570u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(43569u, HazardShape.Cone, 20f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 43566u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 43575u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 43791u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
        }
    }

    private sealed class A23KamlanautModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A23KamlanautModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-200f, 150f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A23Kam'lanaut/A23Kam'lanaut.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-200f, 150f), 29.5f));
            b.Oid(0x48F8u, 10, isBoss: true);
            b.SimpleAoe(44204u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(45065u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44209u, HazardShape.Cone, 80f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44205u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44206u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44207u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44208u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44218u, HazardShape.Rect, 120f, 6.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44203u, HazardShape.Rect, 120f, 6.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44182u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44183u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44179u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44180u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44181u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44184u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44188u, HazardShape.Cone, 40f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44189u, HazardShape.Cone, 40f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44185u, HazardShape.Cone, 40f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44186u, HazardShape.Cone, 40f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44187u, HazardShape.Cone, 40f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44190u, HazardShape.Cone, 40f, 0.873f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44216u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44194u, HazardShape.Rect, 80f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44195u, HazardShape.Rect, 80f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44191u, HazardShape.Rect, 80f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44192u, HazardShape.Rect, 80f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44193u, HazardShape.Rect, 80f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44196u, HazardShape.Rect, 80f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44200u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44201u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44197u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44198u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44199u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44202u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44221u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44211u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44212u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44213u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 5f, actionId: 44220u, iconId: 613u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 44222u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 44224u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 44223u, 5f));
        }
    }

    private sealed class A24EaldnarcheModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A24EaldnarcheModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(800f, -800f), 24f, 24f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A24Eald'narche/A24Eald'narche.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(800f, -800f), 24f, 24f));
            b.Oid(0x460Fu, 10, isBoss: true);
            b.SimpleAoe(44372u, HazardShape.Rect, 4f, 12f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44373u, HazardShape.Rect, 4f, 12f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44375u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44376u, HazardShape.Rect, 70f, 35f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44406u, HazardShape.Rect, 16f, 8f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44408u, HazardShape.Rect, 16f, 8f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(44385u, HazardShape.Rect, 70f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44341u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44384u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44386u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44390u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44388u, HazardShape.Rect, 16f, 24f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44389u, HazardShape.Rect, 16f, 24f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44401u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44382u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44366u, HazardShape.Donut, 70f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44365u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44367u, HazardShape.Rect, 70f, 68f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44368u, HazardShape.Rect, 70f, 68f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(44379u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 3463u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 3466u, severity: 4, hintCode: "cleanse");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44397u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 44399u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TetherComponent(this, 6u, TetherMechanicKind.StretchTether, distanceYalms: 8f));
            ActivatePersistentComponent(new KnockbackComponent(this, 44395u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
            ActivatePersistentComponent(new VoidzoneComponent(this, 3f, entityDataId: 18747u, dropActionId: 0u));
            ActivatePersistentComponent(new StackWithIconComponent(this, 608u, 44404u, 5f, durationSec: 5.1f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 466u, 6f, durationSec: 5.1f, clearActionId: 44381u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 44400u, 5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 44370u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [44391u, 44392u, 44393u, 44394u], [0f, 8f, 16f, 24f], [8f, 16f, 24f, 36f], intervalSec: 2f));
        }
    }
}
