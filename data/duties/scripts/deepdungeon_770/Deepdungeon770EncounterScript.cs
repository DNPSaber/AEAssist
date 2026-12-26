using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon770;

/// <summary>
/// Generated from BossModReborn CFC 540 for duty 'deepdungeon_770' (Territory 770).
/// </summary>
public sealed class Deepdungeon770EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_770";
    public const uint MapTerritoryId = 770u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon770EncounterScript()
        : base(ArenaBoundsSpec.CustomDiff(new Vector2(-300f, -300f), 24.4475f, 0f, new Vector2(-300f, -325f), 20f, 1.25f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(-300f, -300f), 24.4475f, 0f, new Vector2(-300f, -325f), 20f, 1.25f));
        b.SimpleAoe(11876u, HazardShape.Cone, 27.4f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(11878u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Source: Stormblood/DeepDungeon/DD10Mojabune.cs
        ActivatePersistentComponent(new KnockbackComponent(this, 11877u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
