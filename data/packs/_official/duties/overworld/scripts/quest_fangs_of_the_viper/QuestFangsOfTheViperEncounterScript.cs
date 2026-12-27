using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestFangsOfTheViper;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70385 for duty 'quest_fangs_of_the_viper' (Territory 0).
/// </summary>
public sealed class QuestFangsOfTheViperEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_fangs_of_the_viper";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestFangsOfTheViperEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(264f, 480f), 19.5f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/Job/Viper/FangsOfTheViper.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(264f, 480f), 19.5f));
        b.Oid(0x429Fu, 10, isBoss: true);
        b.SimpleAoe(37701u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37702u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37700u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37704u, HazardShape.Rect, 6f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39263u, HazardShape.Cone, 7f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37703u, HazardShape.Cone, 6f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
