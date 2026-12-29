using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Theshiftingaltarsofuznair;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 586 for duty 'theshiftingaltarsofuznair' (Territory 794).
/// </summary>
public sealed class TheshiftingaltarsofuznairEncounterScript : MultiBossEncounterScript
{
    public const string Key = "theshiftingaltarsofuznair";
    public const uint MapTerritoryId = 794u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public TheshiftingaltarsofuznairEncounterScript()
    {
        RegisterBoss(new AltarDullahanModule(), [0x2533u]);
        RegisterBoss(new AltarTotemModule(), [0x2534u]);
        RegisterBoss(new AltarSkateneModule(), [0x2535u]);
        RegisterBoss(new AltarBeastModule(), [0x2536u]);
        RegisterBoss(new AltarKelpieModule(), [0x2537u]);
        RegisterBoss(new HatiModule(), [0x2538u]);
        RegisterBoss(new AltarChimeraModule(), [0x2539u]);
        RegisterBoss(new TheWingedModule(), [0x253Du]);
        RegisterBoss(new TheOlderOneModule(), [0x253Fu]);
        RegisterBoss(new TheGreatGoldWhiskerModule(), [0x2541u]);
        RegisterBoss(new AltarMandragoraModule(), [0x2542u]);
        RegisterBoss(new AltarAiravataModule(), [0x2543u]);
        RegisterBoss(new AltarArachneModule(), [0x253Bu]);
        RegisterBoss(new AltarDiresaurModule(), [0x253Au]);
    }

    private sealed class AltarDullahanModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AltarDullahanModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/AltarDullahan.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2533u, 10, isBoss: true);
            b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13644u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13477u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13316u, HazardShape.Cone, 11.8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 13314u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 8599u, HazardShape.Cone, 9.42f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2545u], originAtTarget: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 13314u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new StackWithCastComponent(this, 13315u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class AltarTotemModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AltarTotemModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/AltarTotem.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2534u, 10, isBoss: true);
            b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13739u, HazardShape.Rect, 45.06f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13453u, HazardShape.Circle, 11.06f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13454u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13451u, HazardShape.Cone, 13.06f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 8599u, HazardShape.Cone, 9.42f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2545u], originAtTarget: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2009275u, dropActionId: 13452u));
        }
    }

    private sealed class AltarSkateneModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AltarSkateneModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/AltarSkatene.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2535u, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13309u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13310u, HazardShape.Circle, 12.48f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 13311u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 13312u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 8599u, HazardShape.Cone, 9.42f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2545u], originAtTarget: false));
        }
    }

    private sealed class AltarBeastModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AltarBeastModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/AltarBeast.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2536u, 10, isBoss: true);
            b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13740u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13260u, HazardShape.Rect, 49.6f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13262u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13261u, HazardShape.Cone, 34.6f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13259u, HazardShape.Cone, 12.6f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 8599u, HazardShape.Cone, 9.42f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2545u], originAtTarget: false));
            ActivatePersistentComponent(new Gaze(this, 13263u, invertLookAt: false));
        }
    }

    private sealed class AltarKelpieModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AltarKelpieModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/AltarKelpie.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2537u, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13442u, HazardShape.Rect, 49.4f, 22f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13439u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 13440u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 13438u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 8599u, HazardShape.Cone, 9.42f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2545u], originAtTarget: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 13440u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        }
    }

    private sealed class HatiModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public HatiModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/Hati.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2538u, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13362u, HazardShape.Rect, 45.4f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13361u, HazardShape.Circle, 15.4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13741u, HazardShape.Rect, 18f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13363u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13360u, HazardShape.Donut, 40f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class AltarChimeraModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AltarChimeraModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/AltarChimera.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2539u, 10, isBoss: true);
            b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13742u, HazardShape.Cone, 8.07f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13392u, HazardShape.Cone, 11.92f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13395u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13394u, HazardShape.Circle, 9.92f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13393u, HazardShape.Cone, 11.92f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 13395u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 13394u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 8599u, HazardShape.Cone, 9.42f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2545u], originAtTarget: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002332u, dropActionId: 13396u));
        }
    }

    private sealed class TheWingedModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public TheWingedModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/TheWinged.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x253Du, 10, isBoss: true);
            b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13381u, HazardShape.Rect, 40.5f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13379u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13377u, HazardShape.Cone, 43.36f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13376u, HazardShape.Rect, 11.36f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 13380u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 8599u, HazardShape.Cone, 9.42f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2545u], originAtTarget: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 13377u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        }
    }

    private sealed class TheOlderOneModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public TheOlderOneModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/TheOlderOne.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x253Fu, 10, isBoss: true);
            b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13391u, HazardShape.Circle, 10.72f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13390u, HazardShape.Rect, 41.72f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13388u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13386u, HazardShape.Cone, 45.06f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 13385u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 13389u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 8599u, HazardShape.Cone, 9.42f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2545u], originAtTarget: false));
        }
    }

    private sealed class TheGreatGoldWhiskerModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public TheGreatGoldWhiskerModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/TheGreatGoldWhisker.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2541u, 10, isBoss: true);
            b.SimpleAoe(13365u, HazardShape.Circle, 12.4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 13366u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 13364u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class AltarMandragoraModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AltarMandragoraModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/AltarMandragora.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2542u, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13368u, HazardShape.Cone, 22.85f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13369u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 13370u, statusId: 0u, severity: 3, hintCode: "mitigation");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 13367u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class AltarAiravataModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AltarAiravataModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/AltarAiravata.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x2543u, 10, isBoss: true);
            b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13375u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13373u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13372u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 13371u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 8599u, HazardShape.Cone, 9.42f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2545u], originAtTarget: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 30f, 1.047f, actionId: 13374u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        }
    }

    private sealed class AltarArachneModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AltarArachneModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/AltarArachne.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x253Bu, 10, isBoss: true);
            b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13344u, HazardShape.Donut, 30f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13345u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13346u, HazardShape.Circle, 10.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13455u, HazardShape.Cone, 24f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 13343u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 13342u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 8599u, HazardShape.Cone, 9.42f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2545u], originAtTarget: false));
            ActivatePersistentComponent(new Gaze(this, 13784u, invertLookAt: false));
        }
    }

    private sealed class AltarDiresaurModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AltarDiresaurModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Stormblood/TreasureHunt/TheShiftingAltarsOfUznair/AltarDiresaur.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x253Au, 10, isBoss: true);
            b.SimpleAoe(8598u, HazardShape.Cone, 8.42f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(5352u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13743u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13835u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13220u, HazardShape.Cone, 26.6f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(13218u, HazardShape.Cone, 14.6f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 13283u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 13217u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 8599u, HazardShape.Cone, 9.42f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x2545u], originAtTarget: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2007360u, dropActionId: 13219u));
        }
    }
}
