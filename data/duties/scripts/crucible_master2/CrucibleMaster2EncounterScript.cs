using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.CrucibleMaster2;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1092 for duty 'crucible_master2' (Territory 1343).
/// </summary>
public sealed class CrucibleMaster2EncounterScript : MultiBossEncounterScript
{
    public const string Key = "crucible_master2";
    public const uint MapTerritoryId = 1343u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public CrucibleMaster2EncounterScript()
    {
        RegisterBoss(new FlaurosPieceModule(), [0x4CDBu]);
        RegisterBoss(new MindflayerPieceModule(), [0x4CDDu]);
        RegisterBoss(new BoogymanPieceModule(), [0x4CE2u]);
        RegisterBoss(new DrakePieceModule(), [0x4CF0u]);
        RegisterBoss(new AtomosPieceModule(), [0x4CE6u]);
        RegisterBoss(new DurgaPieceModule(), [0x4CF6u]);
        RegisterBoss(new MedusaPieceModule(), [0x4CF9u]);
        RegisterBoss(new ChimeraPieceModule(), [0x4CFCu]);
        RegisterBoss(new SphinxPieceModule(), [0x4CFEu]);
        RegisterBoss(new GigantisPieceModule(), [0x4D03u]);
        RegisterBoss(new KingAhrimanPieceModule(), [0x4D18u]);
        RegisterBoss(new LaudaTheSpellcleaverModule(), [0x4D1Eu]);
    }

    private sealed class FlaurosPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public FlaurosPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/05SecondMasterBoard/FlaurosPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4CDBu, 10, isBoss: true);
            b.SimpleAoe(49191u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49193u, HazardShape.Rect, 100f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49195u, HazardShape.Rect, 100f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49194u, HazardShape.Rect, 100f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49186u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 49189u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4CDCu], priority: 10));
        }
    }

    private sealed class MindflayerPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public MindflayerPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/05SecondMasterBoard/MindFlayerPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f));
            b.Oid(0x4CDDu, 10, isBoss: true);
            b.SimpleAoe(49196u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49203u, HazardShape.Rect, 100f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49204u, HazardShape.Rect, 100f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49207u, HazardShape.Cross, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50939u, HazardShape.Cross, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49208u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 19679u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2005400u, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 344u, 6f, durationSec: 5.1f, clearActionId: 49206u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 135u, 8f, durationSec: 5.1f, clearActionId: 49200u));
        }
    }

    private sealed class BoogymanPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public BoogymanPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/05SecondMasterBoard/BoogymanPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4CE2u, 10, isBoss: true);
            b.SimpleAoe(49219u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(49220u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(49222u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49224u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49212u, HazardShape.Cone, 20f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49210u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49228u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49209u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49211u, statusId: 0u, severity: 4, hintCode: "enrage");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49231u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4CE4u, 0x4CE3u, 0x4CE5u], priority: 10));
            ActivatePersistentComponent(new Gaze(this, 49214u, invertLookAt: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 49226u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class DrakePieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DrakePieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(520f, 0f), 20f, 15f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/05SecondMasterBoard/DrakePiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(520f, 0f), 20f, 15f, 0f));
            b.Oid(0x4CF0u, 10, isBoss: true);
            b.SimpleAoe(49252u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49256u, HazardShape.Cone, 50f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49259u, HazardShape.Donut, 50f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Dispel, actionId: 49253u, statusId: 5465u, severity: 3, hintCode: "dispel");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 49254u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4CF2u], priority: 10));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4CF0u], priority: 10));
            ActivatePersistentComponent(new InvincibleStatusComponent(this, 5465u, reasonCode: "spikes_status"));
            ActivatePersistentComponent(new InvincibleStatusComponent(this, 5145u, reasonCode: "spikes_status"));
        }
    }

    private sealed class AtomosPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AtomosPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/05SecondMasterBoard/AtomosPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4CE6u, 10, isBoss: true);
            b.SimpleAoe(49248u, HazardShape.Cone, 28f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49249u, HazardShape.Cone, 30f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49240u, HazardShape.Cone, 60f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49245u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49247u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49233u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49235u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 19694u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 12f, entityDataId: 19695u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2010154u, dropActionId: 0u));
            ActivatePersistentComponent(new KnockbackComponent(this, 49242u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 49238u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 704u, 5f, durationSec: 8.1f, clearActionId: 49246u));
            ActivatePersistentComponent(new StackWithIconComponent(this, 100u, 49243u, 6f, durationSec: 8.1f));
        }
    }

    private sealed class DurgaPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DurgaPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/05SecondMasterBoard/DurgaPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f));
            b.Oid(0x4CF6u, 10, isBoss: true);
            b.SimpleAoe(50688u, HazardShape.Rect, 100f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49266u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49265u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49276u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49272u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 49274u, 40f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 2f, 0f, actionId: 49273u, iconId: 23u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class MedusaPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public MedusaPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/05SecondMasterBoard/MedusaPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f));
            b.Oid(0x4CF9u, 10, isBoss: true);
            b.SimpleAoe(49281u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49282u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49289u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49295u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49291u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49293u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49297u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49296u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49278u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49286u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49284u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49370u, HazardShape.Rect, 40f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 49287u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.393f, actionId: 0u, iconId: 23u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.393f, actionId: 49281u, iconId: 244u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class ChimeraPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public ChimeraPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/05SecondMasterBoard/ChimeraPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4CFCu, 10, isBoss: true);
            b.SimpleAoe(49318u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49327u, HazardShape.Cone, 60f, 2.094f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49329u, HazardShape.Cone, 60f, 2.094f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49331u, HazardShape.Cone, 60f, 2.094f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49320u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49304u, HazardShape.Cone, 60f, 2.094f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49300u, HazardShape.Cone, 60f, 2.094f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49302u, HazardShape.Cone, 60f, 2.094f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49315u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49316u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49332u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TetherComponent(this, 57u, TetherMechanicKind.StretchTether, distanceYalms: 16f, durationSec: 5.8f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 18f, 0f, actionId: 0u, iconId: 669u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class SphinxPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SphinxPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/05SecondMasterBoard/SphinxPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f));
            b.Oid(0x4CFEu, 10, isBoss: true);
            b.SimpleAoe(49337u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49339u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49341u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49335u, HazardShape.Donut, 60f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49342u, statusId: 3909u, severity: 3, hintCode: "misdirection");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49344u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49353u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new MisdirectionComponent(this, 3909u));
        }
    }

    private sealed class GigantisPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GigantisPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/05SecondMasterBoard/GigantisPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4D03u, 10, isBoss: true);
            b.SimpleAoe(49367u, HazardShape.Rect, 40f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49366u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49361u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49363u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49359u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49378u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49379u, HazardShape.Rect, 7f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 49368u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49373u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49375u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TowerComponent(this, 49364u, defaultRadiusYalms: 2f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 7f, 2f, actionId: 0u, iconId: 234u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class KingAhrimanPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public KingAhrimanPieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/05SecondMasterBoard/KingAhrimanPiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4D18u, 10, isBoss: true);
            b.SimpleAoe(49426u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49425u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49429u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49431u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 49434u, invertLookAt: false));
            ActivatePersistentComponent(new InvincibleStatusComponent(this, 4539u));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4D1Cu, 0x4D1Du], priority: 10));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 50f, 4f, actionId: 50940u, iconId: 471u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4D19u], priority: 10));
        }
    }

    private sealed class LaudaTheSpellcleaverModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public LaudaTheSpellcleaverModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(520f, -420f), 10f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/05SecondMasterBoard/LaudaTheSpellcleaver.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(520f, -420f), 10f, 20f));
            b.Oid(0x4D1Eu, 10, isBoss: true);
            b.SimpleAoe(49457u, HazardShape.Cross, 15f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49460u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49483u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(50860u, HazardShape.Cone, 9f, 0.96f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(49443u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49449u, HazardShape.Circle, 40f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49446u, HazardShape.Rect, 50f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49469u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49468u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49451u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(50848u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(49464u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49476u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 49480u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 50541u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 49453u, 20f, isRadial: false, isSplitLeftRight: true, fixedOriginXZ: new Vector2(0f, 0f)));
            ActivatePersistentComponent(new KnockbackComponent(this, 49473u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 0u, iconId: 669u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 50f, 3f, actionId: 49470u, iconId: 471u, tetherId: 0u, isTankBuster: false));
        }
    }
}
