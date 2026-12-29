using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestOvoo;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68051 for duty 'quest_ovoo' (Territory 0).
/// </summary>
public sealed class QuestOvooEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ovoo";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestOvooEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(354f, 296.5f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/Naadam.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(354f, 296.5f), 20f));
        b.Oid(0x1EA4E1u, 10, isBoss: true);
        b.SimpleAoe(8339u, HazardShape.Rect, 45f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8394u, HazardShape.Rect, 40.5f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8389u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8493u, HazardShape.Cone, 8.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8492u, HazardShape.Circle, 6.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9122u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
