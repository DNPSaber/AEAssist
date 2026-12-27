using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.GoldsaucerTheSliceIsRight;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 181 for duty 'goldsaucer_the_slice_is_right' (Territory 0).
/// </summary>
public sealed class GoldsaucerTheSliceIsRightEncounterScript : EcsEncounterModule
{
    public const string Key = "goldsaucer_the_slice_is_right";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public GoldsaucerTheSliceIsRightEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(70.564f, -35.954f), 15.258f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Global/GoldSaucer/TheSliceIsRight/TheSliceIsRight.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(70.564f, -35.954f), 15.258f));
        b.Oid(0x25ABu, 10, isBoss: true);
        b.SimpleAoe(18335u, HazardShape.Rect, 20f, 3.5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(18336u, HazardShape.Rect, 20f, 3.5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
    }
}
