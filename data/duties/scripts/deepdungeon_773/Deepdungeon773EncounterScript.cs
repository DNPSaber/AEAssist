using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon773;

/// <summary>
/// Generated from BossModReborn CFC 544 for duty 'deepdungeon_773' (Territory 773).
/// </summary>
public sealed class Deepdungeon773EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_773";
    public const uint MapTerritoryId = 773u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon773EncounterScript()
        : base(ArenaBoundsSpec.CustomDiff(new Vector2(-300f, -300f), 24.5f, 0f, new Vector2(-299.839f, -325.43f), 20f, 1.25f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(-300f, -300f), 24.5f, 0f, new Vector2(-299.839f, -325.43f), 20f, 1.25f));
        b.SimpleAoe(11920u, HazardShape.Rect, 48.45f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11921u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11919u, HazardShape.Cone, 11.45f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Source: Stormblood/DeepDungeon/DD50Gozu.cs
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 9194u, dropActionId: 0u));
        ActivatePersistentComponent(new Gaze(this, 11922u, invertLookAt: false));
    }
}
