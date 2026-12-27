using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DW1d11038;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 3 for duty 'd_w1d1_1038' (Territory 1038).
/// </summary>
public sealed class DW1d11038EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_w1d1_1038";
    public const uint MapTerritoryId = 1038u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DW1d11038EncounterScript()
    {
        RegisterBoss(new D033GygesModule(), [0x38C9u]);
        RegisterBoss(new D031KottosModule(), [0x387Cu]);
        RegisterBoss(new D032IchorousIreModule(), [0x3870u]);
    }

    private sealed class D033GygesModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D033GygesModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-100f, 6f), 19.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D03Copperbell/D033Gyges.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-100f, 6f), 19.5f));
            b.Oid(0x38C9u, 10, isBoss: true);
            b.SimpleAoe(28763u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28761u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28760u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28762u, HazardShape.Donut, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 28764u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class D031KottosModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D031KottosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(43f, -89.8f), 14.75f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D03Copperbell/D031Kottos.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(43f, -89.8f), 14.75f));
            b.Oid(0x387Cu, 10, isBoss: true);
            b.SimpleAoe(28546u, HazardShape.Cone, 30f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28544u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 28547u, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 28545u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }

    private sealed class D032IchorousIreModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D032IchorousIreModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(27f, 114f), 19.5f))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: RealmReborn/Dungeon/D03Copperbell/D032IchorousIre.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(27f, 114f), 19.5f));
            b.Oid(0x3870u, 10, isBoss: true);
            b.SimpleAoe(28465u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(28462u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 28461u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }
    }
}
