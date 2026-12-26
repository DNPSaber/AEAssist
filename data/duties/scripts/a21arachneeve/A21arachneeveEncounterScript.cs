using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A21arachneeve;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 168 for duty 'a21arachneeve' (Territory 556).
/// </summary>
public sealed class A21arachneeveEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a21arachneeve";
    public const uint MapTerritoryId = 556u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A21arachneeveEncounterScript()
    {
        RegisterBoss(new A21ArachneEveModule(), [0x1637u]);
        RegisterBoss(new A22ForgallModule(), [0x1627u]);
        RegisterBoss(new A23HeadstoneModule(), [0x166Fu]);
        RegisterBoss(new A24OzmaModule(), [0x1560u]);
        RegisterBoss(new A25CalofisteriModule(), [0x1661u]);
    }

    private sealed class A21ArachneEveModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A21ArachneEveModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(16f, -55f), 29.1f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Alliance/A21ArachneEve/A21ArachneEve.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(16f, -55f), 29.1f));
            b.Oid(0x1637u, 10, isBoss: true);
            b.SimpleAoe(6204u, HazardShape.Rect, 18.6f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6181u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6180u, HazardShape.Cone, 24.5f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6281u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6195u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 6179u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1676u, 0x1672u, 0x1673u, 0x1674u, 0x167Bu, 0x1675u], priority: 10));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2007173u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2007171u, dropActionId: 0u));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 23u, 6f, durationSec: 5.2f, clearActionId: 6238u));
            ActivatePersistentComponent(new TetherComponent(this, 44u, TetherMechanicKind.Chains, distanceYalms: 20f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 60u, 12f, durationSec: 3.8f, clearActionId: 6207u));
            ActivatePersistentComponent(new Gaze(this, 6202u, invertLookAt: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 6201u, 6f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 6200u, 8f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class A22ForgallModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A22ForgallModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -416.495f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Alliance/A22Forgall/A22Forgall.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-300f, -416.495f), 29.5f));
            b.Oid(0x1627u, 10, isBoss: true);
            b.SimpleAoe(6095u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6093u, HazardShape.Cone, 16.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6086u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6103u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6096u, HazardShape.Cone, 11.5f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(6097u, HazardShape.Cone, 30f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6098u, HazardShape.Cone, 13.8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6083u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6081u, HazardShape.Rect, 52.6f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6090u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6088u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6091u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6085u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 6094u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1629u, 0x162Au, 0x162Bu, 0x1628u, 0x162Du, 0x162Fu, 0x162Eu], priority: 10));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 6099u, 6f));
            ActivatePersistentComponent(new Gaze(this, 6100u, invertLookAt: false));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 25u, 6f, durationSec: 5.3f, clearActionId: 6083u));
        }
    }

    private sealed class A23HeadstoneModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A23HeadstoneModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Alliance/A23Headstone/A23Headstone.cs
            // Unbounded reason: Diagonal tri-circle room centered (-168.522,225) with rotated side lobes; single static rect/circle spans void
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x166Fu, 10, isBoss: true);
            b.SimpleAoe(6231u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6226u, HazardShape.Rect, 100f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6233u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6230u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6229u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1671u, 0x1670u], priority: 10));
        }
    }

    private sealed class A24OzmaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A24OzmaModule()
            : base(ArenaBoundsSpec.Unbounded())
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Alliance/A24Ozma/A24Ozma.cs
            // Unbounded reason: Disconnected/bridged 3-arc ring arena centered (280,-410) with alliance gaps; single static shape spans void
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x1560u, 10, isBoss: true);
            b.Oid(0x164Au, 10, isBoss: true);
            b.StayMoveStatus(1072u, StatusFactPolarity.Pyretic);
            b.SimpleAoe(6453u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6144u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6190u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x164Du, 0x164Eu, 0x1650u, 0x164Au], priority: 10));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 6413u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 6189u, 10f, durationSec: 5.7f));
            ActivatePersistentComponent(new Gaze(this, 6146u, invertLookAt: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 6190u, 3f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class A25CalofisteriModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A25CalofisteriModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -34f), 29.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Heavensward/Alliance/A25Calofisteri/A25Calofisteri.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-300f, -34f), 29.5f));
            b.Oid(0x1661u, 10, isBoss: true);
            b.SimpleAoe(6175u, HazardShape.Cone, 15.5f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(6172u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6163u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6176u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 6177u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1668u, 0x1666u, 0x1665u, 0x1682u, 0x1667u], priority: 10));
            ActivatePersistentComponent(new Gaze(this, 6178u, invertLookAt: false));
        }
    }
}
