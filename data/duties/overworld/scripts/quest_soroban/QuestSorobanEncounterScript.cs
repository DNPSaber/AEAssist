using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestSoroban;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68552 for duty 'quest_soroban' (Territory 0).
/// </summary>
public sealed class QuestSorobanEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_soroban";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestSorobanEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(62f, -372f), 19f, 19f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/TheFourLords/TortoiseInTime.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(62f, -372f), 19f, 19f));
        b.Oid(0x2339u, 10, isBoss: true);
        b.SimpleAoe(11515u, HazardShape.Cone, 41f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11521u, HazardShape.Rect, 40.5f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11706u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11511u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 11301u, 6f));
    }
}
