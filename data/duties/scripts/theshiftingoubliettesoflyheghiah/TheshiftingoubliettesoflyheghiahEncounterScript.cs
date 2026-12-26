using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Theshiftingoubliettesoflyheghiah;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 745 for duty 'theshiftingoubliettesoflyheghiah' (Territory 924).
/// </summary>
public sealed class TheshiftingoubliettesoflyheghiahEncounterScript : MultiBossEncounterScript
{
    public const string Key = "theshiftingoubliettesoflyheghiah";
    public const uint MapTerritoryId = 924u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public TheshiftingoubliettesoflyheghiahEncounterScript()
    {
        RegisterBoss(new FuathTroublemakerModule(), [0x302Fu]);
        RegisterBoss(new GreedyPixieModule(), [0x3018u]);
        RegisterBoss(new SecretBasketModule(), [0x302Du]);
        RegisterBoss(new SecretCladoselacheModule(), [0x3027u]);
        RegisterBoss(new SecretDjinnModule(), [0x300Fu]);
        RegisterBoss(new SecretKeeperModule(), [0x3023u]);
        RegisterBoss(new SecretKorriganModule(), [0x3022u]);
        RegisterBoss(new SecretPegasusModule(), [0x3016u]);
        RegisterBoss(new SecretPorxieModule(), [0x3014u]);
        RegisterBoss(new SecretSerpentModule(), [0x3025u]);
        RegisterBoss(new SecretSwallowModule(), [0x302Bu]);
        RegisterBoss(new SecretUndineModule(), [0x3011u]);
        RegisterBoss(new SecretWormModule(), [0x3029u]);
        RegisterBoss(new DaenOseTheAvariciousTyphonModule(), [0x301Au]);
        RegisterBoss(new DaenOseTheAvariciousUltrosModule(), [0x3030u]);
        RegisterBoss(new DaenOseTheAvariciousEchidnaModule(), [0x3032u]);
    }

    private sealed class FuathTroublemakerModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public FuathTroublemakerModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/FuathTroublemaker.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x302Fu, 10, isBoss: true);
            b.SimpleAoe(21740u, HazardShape.Cross, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21736u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 21734u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithCastComponent(this, 21737u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class GreedyPixieModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GreedyPixieModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/GreedyPixie.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3018u, 10, isBoss: true);
            b.SimpleAoe(21768u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21767u, HazardShape.Rect, 13f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21769u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22780u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21685u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22779u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21683u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21684u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21686u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 21682u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class SecretBasketModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SecretBasketModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/SecretBasket.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x302Du, 10, isBoss: true);
            b.SimpleAoe(21768u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21767u, HazardShape.Rect, 13f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21769u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21728u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21732u, HazardShape.Rect, 15f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21722u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 21721u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 21729u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class SecretCladoselacheModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SecretCladoselacheModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/SecretCladoselache.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3027u, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21768u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21767u, HazardShape.Rect, 13f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21769u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21704u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21705u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 21703u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 21708u, 8f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 2.5f, actionId: 21709u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class SecretDjinnModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SecretDjinnModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/SecretDjinn.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x300Fu, 10, isBoss: true);
            b.SimpleAoe(21768u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21767u, HazardShape.Rect, 13f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21769u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21653u, HazardShape.Rect, 15f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21656u, HazardShape.Rect, 55f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21657u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21655u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 21654u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 21654u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }

    private sealed class SecretKeeperModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SecretKeeperModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/SecretKeeper.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3023u, 10, isBoss: true);
            b.SimpleAoe(21768u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21767u, HazardShape.Rect, 13f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21769u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21678u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.SourceActor, isCharge: false);
            b.SimpleAoe(21681u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21677u, HazardShape.Cone, 20f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21680u, HazardShape.Cone, 11f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002887u, dropActionId: 21679u));
            ActivatePersistentComponent(new KnockbackComponent(this, 21677u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
        }
    }

    private sealed class SecretKorriganModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SecretKorriganModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/SecretKorrigan.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3022u, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21675u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 21673u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 21674u, invertLookAt: false));
        }
    }

    private sealed class SecretPegasusModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SecretPegasusModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/SecretPegasus.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3016u, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21768u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21767u, HazardShape.Rect, 13f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21769u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21669u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21668u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21667u, HazardShape.Rect, 47f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class SecretPorxieModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SecretPorxieModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/SecretPorxie.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3014u, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21768u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21767u, HazardShape.Rect, 13f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21769u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22936u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21671u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21670u, HazardShape.Cone, 5f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class SecretSerpentModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SecretSerpentModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/SecretSerpent.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3025u, 10, isBoss: true);
            b.SimpleAoe(21768u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21767u, HazardShape.Rect, 13f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21769u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22771u, HazardShape.Cone, 13.45f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21700u, HazardShape.Cone, 15.29f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21701u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21702u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 21699u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new VoidzoneComponent(this, 7.5f, entityDataId: 2009045u, dropActionId: 0u));
        }
    }

    private sealed class SecretSwallowModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SecretSwallowModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/SecretSwallow.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x302Bu, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21768u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21767u, HazardShape.Rect, 13f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21769u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21718u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21766u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21720u, HazardShape.Donut, 60f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21717u, HazardShape.Rect, 24f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21719u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 21716u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class SecretUndineModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SecretUndineModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/SecretUndine.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3011u, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21768u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21767u, HazardShape.Rect, 13f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21769u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21664u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21658u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21660u, HazardShape.Rect, 12f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21659u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21663u, HazardShape.Cone, 44f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 21662u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class SecretWormModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public SecretWormModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/SecretWorm.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3029u, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21713u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21711u, HazardShape.Rect, 46f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 21710u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class DaenOseTheAvariciousTyphonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DaenOseTheAvariciousTyphonModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/DaenOseTheAvariciousTyphon.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x301Au, 10, isBoss: true);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21695u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21697u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21772u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21771u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21689u, HazardShape.Cone, 12f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 21690u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 21688u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }

    private sealed class DaenOseTheAvariciousUltrosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DaenOseTheAvariciousUltrosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/DaenOseTheAvariciousUltros.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3030u, 10, isBoss: true);
            b.SimpleAoe(21768u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21767u, HazardShape.Rect, 13f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21769u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21750u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21745u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21752u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21755u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21754u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21751u, HazardShape.Cone, 13f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 21743u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 21749u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 21747u, 8f));
        }
    }

    private sealed class DaenOseTheAvariciousEchidnaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public DaenOseTheAvariciousEchidnaModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/TreasureHunt/TheShiftingOubliettesOfLyheGhiah/DaenOseTheAvariciousEchidna.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19f));
            b.Oid(0x3032u, 10, isBoss: true);
            b.SimpleAoe(21768u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21767u, HazardShape.Rect, 13f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21769u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22798u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22797u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22799u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(22800u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21764u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21758u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 21757u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 21761u, invertLookAt: false));
            ActivatePersistentComponent(new StackWithCastComponent(this, 21760u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        }
    }
}
