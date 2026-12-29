using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestGurumiBorlumi;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68098 for duty 'quest_gurumi_borlumi' (Territory 0).
/// </summary>
public sealed class QuestGurumiBorlumiEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_gurumi_borlumi";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestGurumiBorlumiEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 15.8f), 8f, 7.5f, 0f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/Samurai/BloodOnTheDeck.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 15.8f), 8f, 7.5f, 0f));
        b.Oid(0x1BEDu, 10, isBoss: true);
        b.SimpleAoe(8411u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8408u, HazardShape.Cone, 8.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8405u, HazardShape.Cone, 9f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8407u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
