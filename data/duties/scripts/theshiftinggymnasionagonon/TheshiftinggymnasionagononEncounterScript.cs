using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Theshiftinggymnasionagonon;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 909 for duty 'theshiftinggymnasionagonon' (Territory 1123).
/// </summary>
public sealed class TheshiftinggymnasionagononEncounterScript : MultiBossEncounterScript
{
    public const string Key = "theshiftinggymnasionagonon";
    public const uint MapTerritoryId = 1123u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public TheshiftinggymnasionagononEncounterScript()
    {
        RegisterBoss(new GymnasiouLeonModule(), [0x3D27u]);
        RegisterBoss(new GymnasiouTigrisModule(), [0x3D29u]);
        RegisterBoss(new GymnasiouPithekosModule(), [0x3D2Bu]);
        RegisterBoss(new GymnasiouSatyrosModule(), [0x3D2Du]);
        RegisterBoss(new GymnasiouTritonModule(), [0x3D30u]);
        RegisterBoss(new GymnasiouMegakanthaModule(), [0x3D33u]);
        RegisterBoss(new GymnasiouStyphnolobionModule(), [0x3D37u]);
        RegisterBoss(new GymnasiouMeganereisModule(), [0x3D39u]);
        RegisterBoss(new GymnasiouSphinxModule(), [0x3D3Bu]);
        RegisterBoss(new GymnasiouAcheloiosModule(), [0x3D3Eu]);
        RegisterBoss(new LampasChrysineModule(), [0x3D40u]);
        RegisterBoss(new GymnasiouMandragorasModule(), [0x3D41u]);
        RegisterBoss(new LyssaChrysineModule(), [0x3D43u]);
        RegisterBoss(new NarkissosModule(), [0x3D48u]);
        RegisterBoss(new HippomenesModule(), [0x3D49u]);
    }

    private sealed class GymnasiouLeonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GymnasiouLeonModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/GymnasiouLeon.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D27u, 10, isBoss: true);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32317u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32203u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32205u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32816u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32201u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32204u, HazardShape.Rect, 46f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32200u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class GymnasiouTigrisModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GymnasiouTigrisModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/GymnasiouTigris.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D29u, 10, isBoss: true);
            b.SimpleAoe(32317u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32210u, HazardShape.Cone, 12f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32209u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32208u, HazardShape.Cone, 45f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32206u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 32207u, invertLookAt: false));
        }
    }

    private sealed class GymnasiouPithekosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GymnasiouPithekosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/GymnasiouPithekos.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D2Bu, 10, isBoss: true);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32317u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32213u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32215u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32217u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32212u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32216u, HazardShape.Donut, 30f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32211u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class GymnasiouSatyrosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GymnasiouSatyrosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/GymnasiouSatyros.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D2Du, 10, isBoss: true);
            b.SimpleAoe(32317u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32225u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32222u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32221u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32218u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 15663u, dropActionId: 0u));
        }
    }

    private sealed class GymnasiouTritonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GymnasiouTritonModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/GymnasiouTriton.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D30u, 10, isBoss: true);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32231u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32230u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32228u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 15666u, dropActionId: 32229u));
        }
    }

    private sealed class GymnasiouMegakanthaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GymnasiouMegakanthaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/GymnasiouMegakantha.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D33u, 10, isBoss: true);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32317u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32243u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32237u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32244u, HazardShape.Rect, 15f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32240u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32238u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class GymnasiouStyphnolobionModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GymnasiouStyphnolobionModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/GymnasiouStyphnolobion.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D37u, 10, isBoss: true);
            b.SimpleAoe(32317u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32253u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32246u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32245u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.262f, actionId: 32251u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class GymnasiouMeganereisModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GymnasiouMeganereisModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/GymnasiouMeganereis.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D39u, 10, isBoss: true);
            b.SimpleAoe(32317u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32256u, HazardShape.Rect, 27f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32264u, HazardShape.Rect, 17f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32262u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32259u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32263u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32255u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 32260u, 8f));
            ActivatePersistentComponent(new KnockbackComponent(this, 32258u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class GymnasiouSphinxModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GymnasiouSphinxModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/GymnasiouSphinx.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D3Bu, 10, isBoss: true);
            b.SimpleAoe(32317u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32269u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32274u, HazardShape.Rect, 45f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32272u, HazardShape.Cross, 50f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32270u, HazardShape.Donut, 60f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32273u, HazardShape.Donut, 12f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32266u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32265u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 32271u, 6f));
        }
    }

    private sealed class GymnasiouAcheloiosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GymnasiouAcheloiosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/GymnasiouAcheloios.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D3Eu, 10, isBoss: true);
            b.SimpleAoe(32317u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32278u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32286u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32279u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32276u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32275u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class LampasChrysineModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public LampasChrysineModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/LampasChrysine.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D40u, 10, isBoss: true);
            b.SimpleAoe(32294u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32292u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32290u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class GymnasiouMandragorasModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GymnasiouMandragorasModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/GymnasiouMandragoras.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D41u, 10, isBoss: true);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32299u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32297u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class LyssaChrysineModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public LyssaChrysineModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/LyssaChrysine.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D43u, 10, isBoss: true);
            b.SimpleAoe(32316u, HazardShape.Rect, 80f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32317u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32309u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32306u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithCastComponent(this, 32314u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class NarkissosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public NarkissosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/Narkissos.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D48u, 10, isBoss: true);
            b.SimpleAoe(32317u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32338u, HazardShape.Cone, 25f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32339u, HazardShape.Cross, 25f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32333u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32336u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32331u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32330u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new MisdirectionComponent(this, 1422u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 32340u, 6f));
            ActivatePersistentComponent(new Gaze(this, 32332u, invertLookAt: false));
            ActivatePersistentComponent(new ForcedMarchComponent(this, 1958u, backwardStatusId: 1959u, leftStatusId: 1960u, rightStatusId: 1961u, marchDistanceYalms: 4f));
        }
    }

    private sealed class HippomenesModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public HippomenesModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/TreasureHunt/TheShiftingGymnasionAgonon/Hippomenes.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3D49u, 10, isBoss: true);
            b.SimpleAoe(32317u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32353u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32351u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32357u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 32356u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 32341u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 32354u, 6f));
        }
    }
}
