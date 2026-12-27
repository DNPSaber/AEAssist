using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D21halatalihard;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 21 for duty 'd21halatalihard' (Territory 360).
/// </summary>
public sealed class D21halatalihardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d21halatalihard";
    public const uint MapTerritoryId = 360u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D21halatalihardEncounterScript()
    {
        RegisterBoss(new D211PyracmonModule(), [0xAC5u]);
        RegisterBoss(new D212CatoblepasModule(), [0xAC9u]);
        RegisterBoss(new D213MumuepoTheBeholdenModule(), [0xAA4u]);
    }

    private sealed class D211PyracmonModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D211PyracmonModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-68f, -103f), 21f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D21HalataliHard/D211Pyracmon.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-68f, -103f), 21f));
            b.Oid(0xAC5u, 10, isBoss: true);
            b.SimpleAoe(2141u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2081u, HazardShape.DonutSector, 19f, 8f, 2.356f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2080u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2079u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2077u, HazardShape.Rect, 21f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2076u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class D212CatoblepasModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D212CatoblepasModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(149f, 225f), 24f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D21HalataliHard/D212Catoblepas.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(149f, 225f), 24f));
            b.Oid(0xAC9u, 10, isBoss: true);
            b.SimpleAoe(2104u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2102u, HazardShape.Cone, 44.6f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2105u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 2099u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }
    }

    private sealed class D213MumuepoTheBeholdenModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D213MumuepoTheBeholdenModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-257f, 15f), 25f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D21HalataliHard/D213MumuepoTheBeholden.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-257f, 15f), 25f));
            b.Oid(0xAA4u, 10, isBoss: true);
            b.SimpleAoe(2175u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2132u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2131u, HazardShape.Cone, 63f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2130u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(2128u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 2133u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 2127u, statusId: 0u, severity: 3, hintCode: "mitigation");
        }
    }
}
