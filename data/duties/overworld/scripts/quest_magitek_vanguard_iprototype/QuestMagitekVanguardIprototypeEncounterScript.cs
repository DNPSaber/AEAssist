using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestMagitekVanguardIprototype;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 67989 for duty 'quest_magitek_vanguard_iprototype' (Territory 0).
/// </summary>
public sealed class QuestMagitekVanguardIprototypeEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_magitek_vanguard_iprototype";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestMagitekVanguardIprototypeEncounterScript()
        : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-487.4f, -230.79f), new Vector2(-487.56f, -188.08f), new Vector2(-478.75f, -181.25f), new Vector2(-439.37f, -183.46f), new Vector2(-457.85f, -211.9f), new Vector2(-461.13f, -228.75f) }])))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/BestServedWithColdSteel.cs
        b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-487.4f, -230.79f), new Vector2(-487.56f, -188.08f), new Vector2(-478.75f, -181.25f), new Vector2(-439.37f, -183.46f), new Vector2(-457.85f, -211.9f), new Vector2(-461.13f, -228.75f) }])));
        b.Oid(0x1A52u, 10, isBoss: true);
        b.SimpleAoe(8493u, HazardShape.Cone, 8.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8121u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8492u, HazardShape.Circle, 6.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8495u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8117u, HazardShape.Rect, 42.1f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
