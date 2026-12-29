using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestSaduHeavensflame;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68683 for duty 'quest_sadu_heavensflame' (Territory 0).
/// </summary>
public sealed class QuestSaduHeavensflameEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_sadu_heavensflame";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestSaduHeavensflameEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-223f, 519f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/TheWillOfTheMoon.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-223f, 519f), 20f));
        b.Oid(0x24A0u, 10, isBoss: true);
        b.SimpleAoe(13222u, HazardShape.Rect, 45f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(13228u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(13227u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(13226u, HazardShape.Donut, 12f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(13225u, HazardShape.Rect, 45f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(13223u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
