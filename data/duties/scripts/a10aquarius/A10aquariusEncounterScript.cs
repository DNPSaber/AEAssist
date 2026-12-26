using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A10aquarius;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1015 for duty 'a10aquarius' (Territory 1248).
/// </summary>
public sealed class A10aquariusEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a10aquarius";
    public const uint MapTerritoryId = 1248u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A10aquariusEncounterScript()
    {
        RegisterBoss(new A10VanguardPathfinderModule(), [0x4689u]);
        RegisterBoss(new A11PrisheModule(), [0x4673u]);
        RegisterBoss(new A10AquariusModule(), [0x468Fu]);
        RegisterBoss(new A12FafnirModule(), [0x41E5u]);
        RegisterBoss(new A10GroundskeeperModule(), [0x4691u]);
        RegisterBoss(new A10DespotModule(), [0x4692u]);
        RegisterBoss(new A13ArkAngelsModule(), [0x4685u]);
        RegisterBoss(new A14ShadowLordModule(), [0x4657u]);
    }

    private sealed class A10VanguardPathfinderModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10VanguardPathfinderModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(799.875f, 644.82f), 11.105f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A10Trash/A10VanguardPathfinder.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(799.875f, 644.82f), 11.105f));
            b.Oid(0x4689u, 10, isBoss: true);
            b.SimpleAoe(41655u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41652u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class A11PrisheModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A11PrisheModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(800f, 400f), 35f, 35f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A11Prishe/A11Prishe.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(800f, 400f), 35f, 35f));
            b.Oid(0x4673u, 10, isBoss: true);
            b.SimpleAoe(40939u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40940u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40941u, HazardShape.Circle, 27f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40942u, HazardShape.Donut, 60f, 9f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40943u, HazardShape.Donut, 60f, 18f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40944u, HazardShape.Donut, 60f, 27f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40947u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40955u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40958u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40959u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40960u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40949u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40954u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40935u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 40957u, iconId: 0u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 40963u, 6f));
            ActivatePersistentComponent(new KnockbackComponent(this, 40950u, 12f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 40951u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 40952u, 38f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class A10AquariusModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10AquariusModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-454.765f, 756.29f), 52.225f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A10Trash/A10Aquarius.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-454.765f, 756.29f), 52.225f));
            b.Oid(0x468Fu, 10, isBoss: true);
            b.SimpleAoe(41661u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41659u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41662u, HazardShape.Rect, 9f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41663u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41664u, HazardShape.Cone, 6f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41656u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41666u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 40648u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    private sealed class A12FafnirModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A12FafnirModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-500f, 600f), 34.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A12Fafnir/A12Fafnir.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-500f, 600f), 34.5f));
            b.Oid(0x41E5u, 10, isBoss: true);
            b.SimpleAoe(40848u, HazardShape.Rect, 70f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40846u, HazardShape.Rect, 70f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40850u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(39874u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(39873u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40858u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41116u, HazardShape.Circle, 24f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41114u, HazardShape.Cone, 80f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40817u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40818u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40819u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40820u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40821u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40822u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41302u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41303u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41304u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41305u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40854u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 40859u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 40851u, 8f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 40856u, iconId: 342u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x41E9u], priority: 10));
            ActivatePersistentComponent(new LineStackComponent(this, 568u, 40853u, lengthYalms: 70f, halfWidthYalms: 3f, durationSec: 8.2f, castActionId: 568u));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [40824u, 40825u, 40826u, 40827u], [23f, 16f, 9f, 0f], [30f, 23f, 16f, 9f], intervalSec: 2f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [40829u, 40830u, 40831u, 40832u], [0f, 9f, 16f, 23f], [9f, 16f, 23f, 30f], intervalSec: 2f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [40834u, 40835u, 40836u, 40837u], [23f, 16f, 9f, 0f], [30f, 23f, 16f, 9f], intervalSec: 2f));
            ActivatePersistentComponent(new ConcentricAoeComponent(this, [40839u, 40840u, 40841u, 40842u], [0f, 9f, 16f, 23f], [9f, 16f, 23f, 30f], intervalSec: 2f));
        }
    }

    private sealed class A10GroundskeeperModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10GroundskeeperModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-552.9f, -606.705f), 25.7f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A10Trash/A10Groundskeeper.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-552.9f, -606.705f), 25.7f));
            b.Oid(0x4691u, 10, isBoss: true);
            b.SimpleAoe(41670u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 41667u, invertLookAt: false));
        }
    }

    private sealed class A10DespotModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10DespotModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-542.11f, -577.9f), 66.2f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A10Trash/A10Despot.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-542.11f, -577.9f), 66.2f));
            b.Oid(0x4692u, 10, isBoss: true);
            b.SimpleAoe(41393u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(41902u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(41672u, HazardShape.Cone, 6f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41699u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 41698u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 41698u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 40650u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
        }
    }

    private sealed class A13ArkAngelsModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A13ArkAngelsModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(865f, -820f), 34.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A13ArkAngels/A13ArkAngels.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(865f, -820f), 34.5f));
            b.Oid(0x4685u, 10, isBoss: true);
            b.SimpleAoe(41063u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(41064u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(41065u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(41070u, HazardShape.Cone, 30f, 0.262f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(41071u, HazardShape.Cone, 30f, 0.262f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(41073u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(41075u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
            b.SimpleAoe(41074u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41077u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41094u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40628u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(41092u, HazardShape.Cross, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41085u, HazardShape.Donut, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41084u, HazardShape.Cone, 40f, 0.349f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41083u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41081u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41097u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41093u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41109u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41365u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 41098u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 41275u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithIconComponent(this, 305u, 41096u, 6f, durationSec: 5.8f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 41087u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
            ActivatePersistentComponent(new KnockbackComponent(this, 41069u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new TetherComponent(this, 293u, TetherMechanicKind.StretchTether, distanceYalms: 10f));
            ActivatePersistentComponent(new InvincibleStatusComponent(this, 4410u));
            ActivatePersistentComponent(new Gaze(this, 41082u, invertLookAt: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 41079u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        }
    }

    private sealed class A14ShadowLordModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A14ShadowLordModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(150f, 800f), 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A14ShadowLord/A14ShadowLord.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(150f, 800f), 30f));
            b.Oid(0x4657u, 10, isBoss: true);
            b.SimpleAoe(40768u, HazardShape.Cone, 60f, 1.963f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40770u, HazardShape.Cone, 60f, 1.963f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40769u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40771u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40797u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40798u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40799u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40800u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40788u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40801u, HazardShape.Rect, 5f, 30f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40774u, HazardShape.Cone, 12f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40775u, HazardShape.Cone, 12f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40776u, HazardShape.Cone, 12f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40777u, HazardShape.Cone, 12f, 1.571f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40780u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40781u, HazardShape.Donut, 15f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(40782u, HazardShape.Rect, 23f, 11.5f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(42024u, HazardShape.Cone, 60f, 1.833f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(42025u, HazardShape.Cone, 60f, 1.833f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(42027u, HazardShape.Cone, 60f, 1.963f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(42029u, HazardShape.Cone, 60f, 1.963f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(42028u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(42030u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(41513u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(41514u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41144u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41145u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40778u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40779u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40809u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40806u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 41335u, 6f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 100f, 4f, actionId: 40808u, iconId: 471u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new StackWithIconComponent(this, 545u, 41900u, 5f, durationSec: 9.2f));
            ActivatePersistentComponent(new KnockbackComponent(this, 41532u, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 40785u, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new TowerComponent(this, 40792u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
            ActivatePersistentComponent(new TowerComponent(this, 41110u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
            ActivatePersistentComponent(new TowerComponent(this, 41111u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 8));
        }
    }
}
