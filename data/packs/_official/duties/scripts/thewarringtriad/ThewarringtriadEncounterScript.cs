using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Thewarringtriad;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 173 for duty 'thewarringtriad' (Territory 560).
/// </summary>
public sealed class ThewarringtriadEncounterScript : EcsEncounterModule
{
    public const string Key = "thewarringtriad";
    public const uint MapTerritoryId = 560u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public ThewarringtriadEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(230f, 79f), 20.256f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Quest/TheWarringTriad/ABloodyReunion.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(230f, 79f), 20.256f));
        b.Oid(0x161Eu, 10, isBoss: true);
        b.SimpleAoe(6027u, HazardShape.Cone, 20.55f, 2.094f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6031u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6026u, HazardShape.Rect, 60f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 6032u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }
}
