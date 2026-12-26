using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Cenotejajagural;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 993 for duty 'cenotejajagural' (Territory 1209).
/// </summary>
public sealed class CenotejajaguralEncounterScript : MultiBossEncounterScript
{
    public const string Key = "cenotejajagural";
    public const uint MapTerritoryId = 1209u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public CenotejajaguralEncounterScript()
    {
        RegisterBoss(new Room1Module(), [0x1EBAA4u]);
        RegisterBoss(new Room2Module(), [0x1EBAA5u]);
        RegisterBoss(new Room3Module(), [0x1EBAA6u]);
        RegisterBoss(new Room4Module(), [0x1EBAA7u]);
        RegisterBoss(new BullApollyonModule(), [0x4305u]);
        RegisterBoss(new GoldenMolterModule(), [0x4306u]);
    }

    private sealed class Room1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Room1Module()
            : base(ArenaBoundsSpec.CustomDiff(new Vector2(0f, 377f), 19.4258f, 0f, new Vector2(0f, 397f), 20f, 1.4f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/TreasureHunt/CenoteJaJaGural/Room1.cs
            b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(0f, 377f), 19.4258f, 0f, new Vector2(0f, 397f), 20f, 1.4f));
            b.Oid(0x1EBAA4u, 10, isBoss: true);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38278u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38279u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38289u, HazardShape.Rect, 10f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38288u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38285u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38277u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38287u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38284u, HazardShape.Cone, 6f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38283u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38290u, HazardShape.Rect, 14f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38292u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38291u, HazardShape.Cone, 10f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 1.5f, actionId: 38281u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        }
    }

    private sealed class Room2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Room2Module()
            : base(ArenaBoundsSpec.CustomDiff(new Vector2(0f, 192f), 19.4258f, 0f, new Vector2(0f, 212f), 20f, 1.7f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/TreasureHunt/CenoteJaJaGural/Room2.cs
            b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(0f, 192f), 19.4258f, 0f, new Vector2(0f, 212f), 20f, 1.7f));
            b.Oid(0x1EBAA5u, 10, isBoss: true);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38278u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38279u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38301u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38294u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38277u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38297u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38302u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38295u, HazardShape.Cone, 10f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38291u, HazardShape.Cone, 10f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38299u, HazardShape.Cone, 8f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38300u, HazardShape.Rect, 10f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38290u, HazardShape.Rect, 14f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38293u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38296u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38298u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Room3Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Room3Module()
            : base(ArenaBoundsSpec.CustomDiff(new Vector2(160f, 19f), 19.4258f, 0f, new Vector2(160f, 39f), 20f, 1.7f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/TreasureHunt/CenoteJaJaGural/Room3.cs
            b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(160f, 19f), 19.4258f, 0f, new Vector2(160f, 39f), 20f, 1.7f));
            b.Oid(0x1EBAA6u, 10, isBoss: true);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38278u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38279u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38312u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38309u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38306u, HazardShape.Cone, 8f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38313u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38311u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38277u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38310u, HazardShape.Cone, 13f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38304u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38303u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38307u, HazardShape.Cone, 18f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38308u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class Room4Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public Room4Module()
            : base(ArenaBoundsSpec.CustomDiff(new Vector2(-197f, -145f), 19.4258f, 0f, new Vector2(-197f, -125f), 20f, 1.7f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/TreasureHunt/CenoteJaJaGural/Room4.cs
            b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(-197f, -145f), 19.4258f, 0f, new Vector2(-197f, -125f), 20f, 1.7f));
            b.Oid(0x1EBAA7u, 10, isBoss: true);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38278u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38279u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38315u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38289u, HazardShape.Rect, 10f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38288u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38319u, HazardShape.Cone, 8f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38318u, HazardShape.Cone, 8f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38317u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38287u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38286u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38316u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38314u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38277u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    private sealed class BullApollyonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public BullApollyonModule()
            : base(ArenaBoundsSpec.CustomDiff(new Vector2(0f, -372f), 19.4061f, 0f, new Vector2(0f, -352f), 20f, 1.65f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/TreasureHunt/CenoteJaJaGural/BullApollyon.cs
            b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(0f, -372f), 19.4061f, 0f, new Vector2(0f, -352f), 20f, 1.65f));
            b.Oid(0x4305u, 10, isBoss: true);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38277u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38278u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38279u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38260u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38258u, HazardShape.Rect, 44f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38253u, HazardShape.Cross, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38254u, HazardShape.Cross, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38255u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38251u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38249u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38250u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 38262u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 38261u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class GoldenMolterModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public GoldenMolterModule()
            : base(ArenaBoundsSpec.CustomDiff(new Vector2(0f, -372f), 19.4061f, 0f, new Vector2(0f, -352f), 20f, 1.65f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/TreasureHunt/CenoteJaJaGural/GoldenMolter.cs
            b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(0f, -372f), 19.4061f, 0f, new Vector2(0f, -352f), 20f, 1.65f));
            b.Oid(0x4306u, 10, isBoss: true);
            b.SimpleAoe(38277u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38278u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38279u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32302u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32301u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32304u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32303u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(32305u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38335u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38336u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38337u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38271u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38273u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(38267u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 38275u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 38274u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 38580u, 6f));
        }
    }
}
