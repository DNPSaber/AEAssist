using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A30trash;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 779 for duty 'a30trash' (Territory 966).
/// </summary>
public sealed class A30trashEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a30trash";
    public const uint MapTerritoryId = 966u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A30trashEncounterScript()
    {
        RegisterBoss(new A31KnaveofHeartsModule(), [0x31B8u]);
        RegisterBoss(new A32HanselGretelModule(), [0x31A4u]);
        RegisterBoss(new A30TrashModule(), [0x3193u]);
        RegisterBoss(new A33RedGirlModule(), [0x32BBu]);
        RegisterBoss(new A34XunZiMengZiModule(), [0x3195u]);
        RegisterBoss(new A35FalseIdolModule(), [0x318Du]);
    }

    private sealed class A31KnaveofHeartsModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A31KnaveofHeartsModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-800f, -724.406f), 30f, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A31KnaveofHearts/A31KnaveofHearts.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-800f, -724.406f), 30f, 30f));
            b.Oid(0x31B8u, 10, isBoss: true);
            b.SimpleAoe(24236u, HazardShape.Rect, 61f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24240u, HazardShape.Rect, 8f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24239u, HazardShape.Circle, 28f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24774u, HazardShape.Rect, 61f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24775u, HazardShape.Rect, 61f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24776u, HazardShape.Rect, 61f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24229u, HazardShape.Rect, 61f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24230u, HazardShape.Rect, 61f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24231u, HazardShape.Rect, 61f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 24245u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 24235u, 5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 24243u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        }
    }

    private sealed class A32HanselGretelModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A32HanselGretelModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-800f, -951.031f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A32HanselGretel/A32HanselGretel.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-800f, -951.031f), 24.5f));
            b.Oid(0x31A4u, 10, isBoss: true);
            b.SimpleAoe(23669u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(21939u, HazardShape.Rect, 53f, 16f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23665u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23666u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23647u, HazardShape.Circle, 23f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23654u, HazardShape.Rect, 50f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23661u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23660u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23663u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23662u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 23672u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 23673u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23671u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23670u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23667u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23668u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class A30TrashModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A30TrashModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(755f, -749.406f), 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A30Trash/A30Trash.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(755f, -749.406f), 24.5f));
            b.Oid(0x3193u, 10, isBoss: true);
            b.SimpleAoe(23546u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23547u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23551u, HazardShape.Rect, 52f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23550u, HazardShape.Cone, 48f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class A33RedGirlModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A33RedGirlModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(845f, -851f), 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A33RedGirl/A33RedGirl.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(845f, -851f), 24.5f, 24.5f));
            b.Oid(0x32BBu, 10, isBoss: true);
            b.SimpleAoe(24592u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24972u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24585u, HazardShape.Rect, 24f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24584u, HazardShape.Rect, 18f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24582u, HazardShape.Rect, 6f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24583u, HazardShape.Rect, 12f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24614u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 25098u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 24594u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 24595u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 24602u, iconId: 218u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 24593u, iconId: 263u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class A34XunZiMengZiModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A34XunZiMengZiModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(800f, 800f), 24.5f, 24.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A34XunZiMengZi/A34XunZiMengZi.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(800f, 800f), 24.5f, 24.5f));
            b.Oid(0x3195u, 10, isBoss: true);
            b.SimpleAoe(23554u, HazardShape.Rect, 50f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23557u, HazardShape.Rect, 50f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24696u, HazardShape.Rect, 50f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(24697u, HazardShape.Rect, 50f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23558u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class A35FalseIdolModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A35FalseIdolModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-700f, -700f), 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Shadowbringers/Alliance/A35FalseIdol/A35FalseIdol.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-700f, -700f), 24.5f, 24.5f));
            b.Oid(0x318Du, 10, isBoss: true);
            b.SimpleAoe(23519u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23510u, HazardShape.Rect, 50f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23511u, HazardShape.Rect, 50f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23533u, HazardShape.Rect, 100f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(23535u, HazardShape.Rect, 44f, 50f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23517u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 23541u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 24021u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 23516u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        }
    }
}
