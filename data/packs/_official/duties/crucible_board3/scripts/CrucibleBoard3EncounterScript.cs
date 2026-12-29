using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.CrucibleBoard3;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1090 for duty 'crucible_board3' (Territory 1341).
/// </summary>
public sealed class CrucibleBoard3EncounterScript : MultiBossEncounterScript
{
    public const string Key = "crucible_board3";
    public const uint MapTerritoryId = 1341u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public CrucibleBoard3EncounterScript()
    {
        RegisterBoss(new CavalierPieceModule(), [0x4C8Eu]);
        RegisterBoss(new YmirPieceModule(), [0x4C93u]);
        RegisterBoss(new CatoblepasPieceModule(), [0x4C9Bu]);
        RegisterBoss(new ZuPieceModule(), [0x4C96u]);
        RegisterBoss(new LakhamuPieceModule(), [0x4C9Eu]);
        RegisterBoss(new SirenPieceModule(), [0x4CA1u]);
        RegisterBoss(new CampeadorPieceModule(), [0x4CA5u]);
        RegisterBoss(new GuttlerTheGutterModule(), [0x4CAAu]);
    }

    private sealed class CavalierPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public CavalierPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/03ThirdBoard/CavalierPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f));
            b.Oid(0x4C8Eu, 10, isBoss: true);
            b.SimpleAoe(48473u, HazardShape.Cone, 60f, 1.134f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Mitigation, actionId: 50693u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }
    }

    private sealed class YmirPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public YmirPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/03ThirdBoard/YmirPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f));
            b.Oid(0x4C93u, 10, isBoss: true);
            b.SimpleAoe(48483u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 48485u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48479u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4C94u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4C93u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4C95u], priority: 10));
            ActivatePersistentComponent(new KnockbackComponent(this, 48481u, 35f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class CatoblepasPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public CatoblepasPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/03ThirdBoard/CatoblepasPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4C9Bu, 10, isBoss: true);
            b.SimpleAoe(48512u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48514u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48504u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: 19613u, dropActionId: 0u, moveHintLength: 2f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: 19612u, dropActionId: 0u, moveHintLength: 2f));
        }
    }

    private sealed class ZuPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public ZuPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/03ThirdBoard/ZuPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4C96u, 10, isBoss: true);
            b.SimpleAoe(48501u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48492u, HazardShape.Cross, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 48489u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TetherComponent(this, 16u, TetherMechanicKind.StretchTether, distanceYalms: 5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 0u, iconId: 197u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new ChasingAoeComponent(this, 48501u, 48502u, 6f, intervalSec: 1f, numHits: 6, iconId: 197u, tetherId: 0u, initialDelaySec: 0f, moveDistanceYalms: 3.5f, shape: HazardShape.Circle, param2: 0f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 48490u, iconId: 465u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cross, 50f, 4f, actionId: 48491u, iconId: 686u, tetherId: 0u, isTankBuster: false, centerAtTarget: true));
        }
    }

    private sealed class LakhamuPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public LakhamuPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/03ThirdBoard/LakhamuPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f));
            b.Oid(0x4C9Eu, 10, isBoss: true);
            b.SimpleAoe(48560u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48561u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 1.309f, actionId: 48558u, iconId: 40u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 48556u, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class SirenPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SirenPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/03ThirdBoard/SirenPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4CA1u, 10, isBoss: true);
            b.SimpleAoe(50662u, HazardShape.Rect, 5f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48575u, HazardShape.Donut, 43f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48573u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48570u, HazardShape.Rect, 50f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 48563u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ForcedMarchComponent(this, 2161u, backwardStatusId: 2162u, leftStatusId: 2163u, rightStatusId: 2164u, marchDistanceYalms: 18f));
        }
    }

    private sealed class CampeadorPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public CampeadorPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/03ThirdBoard/CampeadorPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4CA5u, 10, isBoss: true);
            b.SimpleAoe(48588u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48584u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48586u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48589u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 48581u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 3));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4CA7u], priority: 10));
        }
    }

    private sealed class GuttlerTheGutterModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GuttlerTheGutterModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(510f, -440f), new Vector2(510f, -400f), new Vector2(530f, -400f), new Vector2(530f, -440f) }, new Vector2[] { new Vector2(517.5f, -400f), new Vector2(517.5f, -395f), new Vector2(522.5f, -395f), new Vector2(522.5f, -400f) }, new Vector2[] { new Vector2(517.5f, -445f), new Vector2(517.5f, -440f), new Vector2(522.5f, -440f), new Vector2(522.5f, -445f) }, new Vector2[] { new Vector2(505.5f, -415f), new Vector2(505.5f, -410f), new Vector2(510.5f, -410f), new Vector2(510.5f, -415f) }, new Vector2[] { new Vector2(505.5f, -425f), new Vector2(505.5f, -420f), new Vector2(510.5f, -420f), new Vector2(510.5f, -425f) }, new Vector2[] { new Vector2(529.5f, -420f), new Vector2(529.5f, -415f), new Vector2(534.5f, -415f), new Vector2(534.5f, -420f) }, new Vector2[] { new Vector2(529.5f, -430f), new Vector2(529.5f, -425f), new Vector2(534.5f, -425f), new Vector2(534.5f, -430f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/03ThirdBoard/GuttlerTheGutter.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(510f, -440f), new Vector2(510f, -400f), new Vector2(530f, -400f), new Vector2(530f, -440f) }, new Vector2[] { new Vector2(517.5f, -400f), new Vector2(517.5f, -395f), new Vector2(522.5f, -395f), new Vector2(522.5f, -400f) }, new Vector2[] { new Vector2(517.5f, -445f), new Vector2(517.5f, -440f), new Vector2(522.5f, -440f), new Vector2(522.5f, -445f) }, new Vector2[] { new Vector2(505.5f, -415f), new Vector2(505.5f, -410f), new Vector2(510.5f, -410f), new Vector2(510.5f, -415f) }, new Vector2[] { new Vector2(505.5f, -425f), new Vector2(505.5f, -420f), new Vector2(510.5f, -420f), new Vector2(510.5f, -425f) }, new Vector2[] { new Vector2(529.5f, -420f), new Vector2(529.5f, -415f), new Vector2(534.5f, -415f), new Vector2(534.5f, -420f) }, new Vector2[] { new Vector2(529.5f, -430f), new Vector2(529.5f, -425f), new Vector2(534.5f, -425f), new Vector2(534.5f, -430f) }])));
            b.Oid(0x4CAAu, 10, isBoss: true);
            b.SimpleAoe(48600u, HazardShape.Rect, 50f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48619u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48618u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48603u, HazardShape.Circle, 40f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48597u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48605u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new CleaveComponent(this, 49714u, HazardShape.Cone, 9f, 0.96f, activeOnlyDuringCast: false, originAtTarget: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 0u, iconId: 669u, tetherId: 0u, isTankBuster: false, centerAtTarget: true));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 50f, 3f, actionId: 48620u, iconId: 471u, tetherId: 0u, isTankBuster: true));
        }
    }
}
