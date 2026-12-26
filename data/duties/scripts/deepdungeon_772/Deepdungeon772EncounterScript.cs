using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon772;

/// <summary>
/// Generated from BossModReborn CFC 542 for duty 'deepdungeon_772' (Territory 772).
/// </summary>
public sealed class Deepdungeon772EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_772";
    public const uint MapTerritoryId = 772u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon772EncounterScript()
        : base(ArenaBoundsSpec.CustomDiff(new Vector2(-300f, -300f), 24.4475f, 0f, new Vector2(-300f, -325f), 20f, 1.25f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(-300f, -300f), 24.4475f, 0f, new Vector2(-300f, -325f), 20f, 1.25f));
        b.SimpleAoe(11294u, HazardShape.Donut, 8f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11292u, HazardShape.Rect, 55.25f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11291u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11293u, HazardShape.Rect, 55.25f, 50f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Source: Stormblood/DeepDungeon/DD30Hiruko.cs
    }
}
