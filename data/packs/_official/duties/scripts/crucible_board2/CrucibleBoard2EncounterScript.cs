using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.CrucibleBoard2;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1089 for duty 'crucible_board2' (Territory 1340).
/// </summary>
public sealed class CrucibleBoard2EncounterScript : MultiBossEncounterScript
{
    public const string Key = "crucible_board2";
    public const uint MapTerritoryId = 1340u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public CrucibleBoard2EncounterScript()
    {
        RegisterBoss(new ManticorePieceModule(), [0x4C53u]);
        RegisterBoss(new TaurusPieceModule(), [0x4C54u]);
        RegisterBoss(new WyvernPieceModule(), [0x4C58u]);
        RegisterBoss(new VoidmancerPieceModule(), [0x4C5Cu]);
        RegisterBoss(new YoungerTablitaurPieceModule(), [0x4C60u]);
        RegisterBoss(new AethericChargePieceModule(), [0x4C64u]);
        RegisterBoss(new LoosefroxInkyjotsModule(), [0x4C65u]);
    }

    private sealed class ManticorePieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public ManticorePieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/02SecondBoard/MantiCorePiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4C53u, 10, isBoss: true);
            b.SimpleAoe(48137u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48125u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48123u, HazardShape.Cone, 30f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 48138u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class TaurusPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public TaurusPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(520f, 0f), 19.5f, 15f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/02SecondBoard/TaurusPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(520f, 0f), 19.5f, 15f, 0f));
            b.Oid(0x4C54u, 10, isBoss: true);
            b.SimpleAoe(48150u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48155u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48157u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48143u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 48372u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4C57u], priority: 10));
            ActivatePersistentComponent(new Gaze(this, 48153u, invertLookAt: false));
        }
    }

    private sealed class WyvernPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public WyvernPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(520f, 0f), 20f, 14.8f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/02SecondBoard/WyvernPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(520f, 0f), 20f, 14.8f, 0f));
            b.Oid(0x4C58u, 10, isBoss: true);
            b.SimpleAoe(48175u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48167u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48178u, HazardShape.Cone, 25f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48172u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48166u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 48168u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2008685u, dropActionId: 0u));
        }
    }

    private sealed class VoidmancerPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public VoidmancerPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/02SecondBoard/VoidmancerPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f, 0f));
            b.Oid(0x4C5Cu, 10, isBoss: true);
            b.SimpleAoe(48186u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48182u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48183u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ForcedMarchComponent(this, 0u, backwardStatusId: 2162u, leftStatusId: 2163u, rightStatusId: 2164u, marchDistanceYalms: 18f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 19550u, dropActionId: 0u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 10f, 0f, actionId: 48181u, iconId: 707u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class YoungerTablitaurPieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public YoungerTablitaurPieceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/02SecondBoard/YoungerTablitaurPiece.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(120f, 0f), 20f, 20f));
            b.Oid(0x4C60u, 10, isBoss: true);
            b.SimpleAoe(48198u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48201u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48194u, HazardShape.Circle, 23f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48196u, HazardShape.Circle, 23f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48190u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48192u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48214u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 48203u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 65f, 4f, actionId: 48204u, iconId: 412u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new KnockbackComponent(this, 48199u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 48202u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class AethericChargePieceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public AethericChargePieceModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/02SecondBoard/AethericChargePiece.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(120f, -420f), 20f));
            b.Oid(0x4C64u, 10, isBoss: true);
            b.SimpleAoe(48223u, HazardShape.Cone, 12f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48217u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48219u, HazardShape.Donut, 30f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48218u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 48247u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48222u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4C61u, 0x4C62u, 0x4C63u], priority: 10));
        }
    }

    private sealed class LoosefroxInkyjotsModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public LoosefroxInkyjotsModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(520f, -420f), 22f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Global/CrucibleOfTheUnbroken/02SecondBoard/LoosefroxInkyjots.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(520f, -420f), 22f));
            b.Oid(0x4C65u, 10, isBoss: true);
            b.SimpleAoe(48236u, HazardShape.Cross, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48233u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48231u, HazardShape.Donut, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48519u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48229u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(48227u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 48239u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 48517u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Dispel, actionId: 0u, statusId: 5423u, severity: 3, hintCode: "dispel");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x4C67u, 0x4C69u], priority: 10));
        }
    }
}
