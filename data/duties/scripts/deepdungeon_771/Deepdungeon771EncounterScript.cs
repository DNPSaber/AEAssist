using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon771;

/// <summary>
/// Generated from BossModReborn CFC 541 for duty 'deepdungeon_771' (Territory 771).
/// </summary>
public sealed class Deepdungeon771EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_771";
    public const uint MapTerritoryId = 771u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon771EncounterScript()
        : base(ArenaBoundsSpec.CustomDiff(new Vector2(-300f, -300f), 24.4475f, 0f, new Vector2(-300f, -325f), 20f, 1.25f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(-300f, -300f), 24.4475f, 0f, new Vector2(-300f, -325f), 20f, 1.25f));
        b.SimpleAoe(11901u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11899u, HazardShape.Cone, 53f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Source: Stormblood/DeepDungeon/DD20Beccho.cs
        ActivatePersistentComponent(new Gaze(this, 11900u, invertLookAt: false));
    }
}
