using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon782;

/// <summary>
/// Generated from BossModReborn CFC 543 for duty 'deepdungeon_782' (Territory 782).
/// </summary>
public sealed class Deepdungeon782EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_782";
    public const uint MapTerritoryId = 782u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon782EncounterScript()
        : base(ArenaBoundsSpec.CustomDiff(new Vector2(-300f, -300f), 24.4475f, 0f, new Vector2(-300f, -325f), 20f, 1.25f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(-300f, -300f), 24.4475f, 0f, new Vector2(-300f, -325f), 20f, 1.25f));
        b.SimpleAoe(11903u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11905u, HazardShape.Rect, 52.4f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Source: Stormblood/DeepDungeon/DD40Bhima.cs
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 9187u, dropActionId: 0u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 11902u, 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 11904u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
