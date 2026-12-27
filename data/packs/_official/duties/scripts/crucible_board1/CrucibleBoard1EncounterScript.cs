using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.CrucibleBoard1;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1088 for duty 'crucible_board1' (Territory 1339).
/// </summary>
public sealed class CrucibleBoard1EncounterScript : MultiBossEncounterScript
{
    public const string Key = "crucible_board1";
    public const uint MapTerritoryId = 1339u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public CrucibleBoard1EncounterScript()
    {
        RegisterBoss(new BoneBishopModule(), [0x4B87u]);
        RegisterBoss(new ArchDemonPieceModule(), [0x4B88u]);
        RegisterBoss(new PiscodemonPieceModule(), [0x4B8Au]);
        RegisterBoss(new BanemitePieceModule(), [0x4B8Bu]);
        RegisterBoss(new OgrePieceModule(), [0x4B8Du]);
        RegisterBoss(new PasDeSeulModule(), [0x4B90u]);
    }

    private sealed class BoneBishopModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public BoneBishopModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/01FirstBoard/BoneBishop.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4B87u, 10, isBoss: true);
            b.SimpleAoe(46866u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46870u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46868u, HazardShape.Donut, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 46872u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 46871u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new DirectionalParryComponent(this, 680u));
        }
    }

    private sealed class ArchDemonPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public ArchDemonPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(520f, 0f), 20f, 14.8f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/01FirstBoard/ArchDemonPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(520f, 0f), 20f, 14.8f, 0f));
            b.Oid(0x4B88u, 10, isBoss: true);
            b.SimpleAoe(46886u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46884u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46882u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46876u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(this, 46879u, HazardShape.Rect, 35f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4B89u], priority: -1, kind: PriorityTargetKind.Forbidden, reasonCode: "pointless_add"));
        }
    }

    private sealed class PiscodemonPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public PiscodemonPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/01FirstBoard/PiscodemonPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f));
            b.Oid(0x4B8Au, 10, isBoss: true);
            b.SimpleAoe(46897u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46892u, HazardShape.Cross, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46895u, HazardShape.Circle, 28f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49886u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46899u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Dispel, actionId: 0u, statusId: 1225u, severity: 3, hintCode: "dispel");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ExaflareComponent(this, 46889u, 46890u, 5f, 6f, 1.1f, totalExplosions: 6, advanceOnCastFinished: true, shape: HazardShape.Circle, param2: 0f, param3: 0f));
        }
    }

    private sealed class BanemitePieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public BanemitePieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/01FirstBoard/BanemitePiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4B8Bu, 10, isBoss: true);
            b.SimpleAoe(46909u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 46906u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4B8Cu], priority: 10));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 46908u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
        }
    }

    private sealed class OgrePieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public OgrePieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/01FirstBoard/OgrePiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4B8Du, 10, isBoss: true);
            b.SimpleAoe(46922u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46917u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46916u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46912u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49688u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46915u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 46920u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 19343u, dropActionId: 0u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4B8Eu, 0x4DD4u], priority: 10));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2005287u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2015269u, dropActionId: 0u));
        }
    }

    private sealed class PasDeSeulModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public PasDeSeulModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/01FirstBoard/PasDeSeul.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x4B90u, 10, isBoss: true);
            b.SimpleAoe(46930u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46929u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46933u, HazardShape.Cone, 60f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46932u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46924u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(46926u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 46936u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 46935u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 46934u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 46928u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4B92u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4B91u], priority: 10));
        }
    }
}
