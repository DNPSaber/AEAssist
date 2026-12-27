using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A30trash1;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 962 for duty 'a30trash1' (Territory 1178).
/// </summary>
public sealed class A30trash1EncounterScript : MultiBossEncounterScript
{
    public const string Key = "a30trash1";
    public const uint MapTerritoryId = 1178u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A30trash1EncounterScript()
    {
        RegisterBoss(new A30Trash1Module(), [0x4010u]);
        RegisterBoss(new A31ThaliakModule(), [0x404Cu]);
        RegisterBoss(new A32LlymlaenModule(), [0x4024u]);
        RegisterBoss(new A33OschonModule(), [0x406Du]);
        RegisterBoss(new A30Trash2Pack1Module(), [0x4013u]);
        RegisterBoss(new A30Trash2Pack2Module(), [0x40E1u]);
        RegisterBoss(new A34EulogiaModule(), [0x4086u]);
    }

    private sealed class A30Trash1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A30Trash1Module()
            : base(ArenaBoundsSpec.Circle(new Vector2(-800f, -800f), 20f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A30Trash/A30Trash1.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-800f, -800f), 20f));
            b.Oid(0x4010u, 10, isBoss: true);
            b.SimpleAoe(35438u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35442u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35440u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35439u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35852u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 35852u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 35439u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class A31ThaliakModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A31ThaliakModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-945f, 945f), 24f, 24f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A31Thaliak/A31Thaliak.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-945f, 945f), 24f, 24f));
            b.Oid(0x404Cu, 10, isBoss: true);
            b.SimpleAoe(35026u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35027u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35884u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35885u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithCastComponent(this, 35033u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 35029u, 6f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 70f, 3f, actionId: 35031u, iconId: 471u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class A32LlymlaenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A32LlymlaenModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, -900f), 19f, 29f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A32Llymlaen/A32Llymlaen.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -900f), 19f, 29f, 0f));
            b.Oid(0x4024u, 10, isBoss: true);
            b.SimpleAoe(34829u, HazardShape.Donut, 70f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34828u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34897u, HazardShape.Cone, 100f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34898u, HazardShape.Cone, 100f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34833u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34835u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34846u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34858u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 1.5f, entityDataId: 16425u, dropActionId: 0u, moveHintLength: 3f));
            ActivatePersistentComponent(new KnockbackComponent(this, 34836u, 68f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 34841u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 34847u, 6f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 34868u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class A33OschonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A33OschonModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 750f), 25f, 25f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A33Oschon/A33Oschon.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 750f), 25f, 25f));
            b.Oid(0x406Du, 10, isBoss: true);
            b.SimpleAoe(35215u, HazardShape.Cone, 65f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35908u, HazardShape.Cone, 65f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(36110u, HazardShape.Cone, 65f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35233u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35220u, HazardShape.Cone, 65f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35243u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35249u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35909u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35234u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 35229u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 10f, 0f, actionId: 35230u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class A30Trash2Pack1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A30Trash2Pack1Module()
            : base(ArenaBoundsSpec.Unbounded())
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A30Trash/A30Trash2.cs
            b.BaseArena(ArenaBoundsSpec.Unbounded());
            b.Oid(0x4013u, 10, isBoss: true);
            b.SimpleAoe(35446u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35445u, HazardShape.Cross, 60f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35444u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 35445u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 35444u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class A30Trash2Pack2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A30Trash2Pack2Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(800f, 909.75f), 19.5f, 19.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A30Trash/A30Trash2.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(800f, 909.75f), 19.5f, 19.5f));
            b.Oid(0x40E1u, 10, isBoss: true);
            b.SimpleAoe(35445u, HazardShape.Cross, 60f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35444u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class A34EulogiaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A34EulogiaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(945f, -945f), 35f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Alliance/A34Eulogia/A34Eulogia.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(945f, -945f), 35f));
            b.Oid(0x4086u, 10, isBoss: true);
            b.SimpleAoe(35433u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35412u, HazardShape.Cone, 90f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35410u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35401u, HazardShape.Rect, 90f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35402u, HazardShape.Rect, 90f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(35388u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 35411u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 36093u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 35329u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        }
    }
}
