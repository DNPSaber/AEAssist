using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestSummoningNode;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68165 for duty 'quest_summoning_node' (Territory 0).
/// </summary>
public sealed class QuestSummoningNodeEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_summoning_node";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestSummoningNodeEncounterScript()
        : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-115.5f, -272.34f), new Vector2(-106.5f, -272.34f), new Vector2(-93f, -280.25f), new Vector2(-88.8f, -287.6f), new Vector2(-88.3f, -287.6f), new Vector2(-88.3f, -302.4f), new Vector2(-88.8f, -302.4f), new Vector2(-92.85f, -310.77f), new Vector2(-106.5f, -318.68f), new Vector2(-115.5f, -318.68f), new Vector2(-129.15f, -310.77f), new Vector2(-133.2f, -302.4f), new Vector2(-133.7f, -302.4f), new Vector2(-133.7f, -288.6f), new Vector2(-133.2f, -288.6f), new Vector2(-129f, -280.25f) }])))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/Summoner/AnArtForTheLiving.cs
        b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-115.5f, -272.34f), new Vector2(-106.5f, -272.34f), new Vector2(-93f, -280.25f), new Vector2(-88.8f, -287.6f), new Vector2(-88.3f, -287.6f), new Vector2(-88.3f, -302.4f), new Vector2(-88.8f, -302.4f), new Vector2(-92.85f, -310.77f), new Vector2(-106.5f, -318.68f), new Vector2(-115.5f, -318.68f), new Vector2(-129.15f, -310.77f), new Vector2(-133.2f, -302.4f), new Vector2(-133.7f, -302.4f), new Vector2(-133.7f, -288.6f), new Vector2(-133.2f, -288.6f), new Vector2(-129f, -280.25f) }])));
        b.Oid(0x1CBAu, 10, isBoss: true);
        b.SimpleAoe(8699u, HazardShape.Cone, 9f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8697u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8709u, HazardShape.Cone, 35f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8708u, HazardShape.Cone, 35f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8707u, HazardShape.Cone, 35f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8683u, HazardShape.Rect, 33.68f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1CB6u, 0x1CD1u, 0x1CD6u, 0x1CD8u], priority: 10));
    }
}
