using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestAncelRockfist;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69604 for duty 'quest_ancel_rockfist' (Territory 0).
/// </summary>
public sealed class QuestAncelRockfistEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ancel_rockfist";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestAncelRockfistEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, -82.146f), 18.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Quest/Job/Sage/SagesFocus.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -82.146f), 18.5f));
        b.Oid(0x3587u, 10, isBoss: true);
        b.SimpleAoe(26554u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26550u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26539u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26546u, HazardShape.Donut, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26542u, HazardShape.Rect, 50f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26543u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26537u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26548u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 26535u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 26553u, 5f));
    }
}
