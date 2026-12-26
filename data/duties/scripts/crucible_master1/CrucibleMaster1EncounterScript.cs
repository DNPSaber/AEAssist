using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.CrucibleMaster1;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1091 for duty 'crucible_master1' (Territory 1342).
/// </summary>
public sealed class CrucibleMaster1EncounterScript : MultiBossEncounterScript
{
    public const string Key = "crucible_master1";
    public const uint MapTerritoryId = 1342u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public CrucibleMaster1EncounterScript()
    {
        RegisterBoss(new StrixPieceModule(), [0x4CB6u]);
        RegisterBoss(new MorbolPieceModule(), [0x4CB9u]);
        RegisterBoss(new CorpseFlowerPieceModule(), [0x4CBDu]);
        RegisterBoss(new IceDragonPieceModule(), [0x4CC0u]);
        RegisterBoss(new GargoylePieceModule(), [0x4CC2u]);
        RegisterBoss(new AdministratorPieceModule(), [0x4CC4u]);
        RegisterBoss(new GolemPieceModule(), [0x4CCBu]);
        RegisterBoss(new TreantPieceModule(), [0x4CCDu]);
        RegisterBoss(new ProgenitrixPieceModule(), [0x4CD2u]);
        RegisterBoss(new BorgnyTheVenomousModule(), [0x4CD8u]);
    }

    private sealed class StrixPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public StrixPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/04FirstMasterBoard/StrixPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4CB6u, 10, isBoss: true);
            b.SimpleAoe(48665u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48656u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48660u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48657u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48658u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48659u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48669u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Dispel, actionId: 48668u, statusId: 5020u, severity: 3, hintCode: "dispel");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4CB8u], priority: 10));
            ActivatePersistentComponent(new KnockbackComponent(this, 48667u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2015456u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2015457u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004354u, dropActionId: 0u));
        }
    }

    private sealed class MorbolPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public MorbolPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/04FirstMasterBoard/MorbolPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4CB9u, 10, isBoss: true);
            b.SimpleAoe(48673u, HazardShape.Cone, 50f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(48675u, HazardShape.Cone, 50f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(48682u, HazardShape.Rect, 13f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48679u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2006848u, dropActionId: 0u));
            ActivatePersistentComponent(new KnockbackComponent(this, 50758u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class CorpseFlowerPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public CorpseFlowerPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/04FirstMasterBoard/CorpseFlowerPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4CBDu, 10, isBoss: true);
            b.SimpleAoe(48685u, HazardShape.Cone, 8f, 0.349f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48683u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 48689u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 7f, 0.349f, actionId: 0u, iconId: 703u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 0u, iconId: 197u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new LineStackComponent(this, 525u, 48691u, lengthYalms: 45f, halfWidthYalms: 6f, durationSec: 6.0f, castActionId: 48690u));
            ActivatePersistentComponent(new ChasingAoeComponent(this, 48693u, 48694u, 6f, intervalSec: 1.0f, numHits: 8, iconId: 197u));
        }
    }

    private sealed class IceDragonPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public IceDragonPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/04FirstMasterBoard/IceDragonPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f));
            b.Oid(0x4CC0u, 10, isBoss: true);
            b.SimpleAoe(48701u, HazardShape.Rect, 46f, 11.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48704u, HazardShape.Rect, 46f, 11.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48712u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48708u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48699u, HazardShape.Rect, 100f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48697u, HazardShape.Rect, 100f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48709u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48706u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 9f, entityDataId: 2004778u, dropActionId: 0u));
            ActivatePersistentComponent(new KnockbackComponent(this, 48702u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class GargoylePieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GargoylePieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/04FirstMasterBoard/GargoylePiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f));
            b.Oid(0x4CC2u, 10, isBoss: true);
            b.SimpleAoe(48720u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48721u, HazardShape.Donut, 30f, 13f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48718u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(48716u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(48729u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48715u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48727u, HazardShape.Rect, 60f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50696u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48723u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48725u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 48730u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2004541u, dropActionId: 0u));
            // Removed dead VoidzoneComponent(1f, entityDataId: 0u, dropActionId: 0u) no-op stub pending real BMR/Lumina ID.
            ActivatePersistentComponent(new TetherComponent(this, 57u, TetherMechanicKind.StretchTether, distanceYalms: 21f, durationSec: 8.1f));
        }
    }

    private sealed class AdministratorPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AdministratorPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/04FirstMasterBoard/AdministratorPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4CC4u, 10, isBoss: true);
            b.SimpleAoe(48747u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48736u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48735u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 48740u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48738u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48743u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new LineStackComponent(this, 524u, 48745u, lengthYalms: 40f, halfWidthYalms: 2.5f, durationSec: 6.0f, castActionId: 48744u));
        }
    }

    private sealed class GolemPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GolemPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(520f, 0f), 20f, 15f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/04FirstMasterBoard/GolemPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(520f, 0f), 20f, 15f, 0f));
            b.Oid(0x4CCBu, 10, isBoss: true);
            b.SimpleAoe(48757u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(48758u, HazardShape.Donut, 11f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(48763u, HazardShape.Donut, 50f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(48765u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(48768u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48755u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48750u, HazardShape.Rect, 5f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48753u, HazardShape.Donut, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48766u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 50649u, 17f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class TreantPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public TreantPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/04FirstMasterBoard/TreantPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4CCDu, 10, isBoss: true);
            b.SimpleAoe(48785u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48783u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48778u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48779u, HazardShape.Cone, 60f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48780u, HazardShape.Cone, 60f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 712u, 3f, durationSec: 5.1f, clearActionId: 48781u));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [48771u, 48772u, 48773u, 48774u, 48775u], [0f, 12f, 18f, 24f, 30f], [12f, 18f, 24f, 30f, 36f], intervalSec: 2f));
        }
    }

    private sealed class ProgenitrixPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public ProgenitrixPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/04FirstMasterBoard/ProgenitrixPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4CD2u, 10, isBoss: true);
            b.SimpleAoe(48827u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48791u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48796u, HazardShape.Cone, 40f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48799u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48790u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48802u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Dispel, actionId: 48793u, statusId: 2528u, severity: 3, hintCode: "dispel");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4CD5u], priority: 10));
            ActivatePersistentComponent(new InvincibleStatusComponent(this, 4410u));
            ActivatePersistentComponent(new KnockbackComponent(this, 48805u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40f, 6f, actionId: 48801u, iconId: 412u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002331u, dropActionId: 0u));
        }
    }

    private sealed class BorgnyTheVenomousModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public BorgnyTheVenomousModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(920f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/04FirstMasterBoard/BorgnyTheVenomous.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(920f, -420f), 20f));
            b.Oid(0x4CD8u, 10, isBoss: true);
            b.SimpleAoe(48808u, HazardShape.DonutSector, 60f, 6f, 1.030f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(48809u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.TargetActor, isCharge: false);
            b.SimpleAoe(48810u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.TargetActor, isCharge: false);
            b.SimpleAoe(48819u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48814u, HazardShape.Rect, 48f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48812u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48828u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 48822u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 48816u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 0u, iconId: 669u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2012932u, dropActionId: 0u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 0u, iconId: 171u, tetherId: 0u, isTankBuster: false));
        }
    }
}
