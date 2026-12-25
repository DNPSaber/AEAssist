using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon770;

/// <summary>
/// Generated from BossModReborn CFC 540 for duty 'deepdungeon_770' (Territory 770).
/// </summary>
public sealed class Deepdungeon770EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_770";
    public const uint MapTerritoryId = 770u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon770EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Stormblood/DeepDungeon/DD10Mojabune.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11876u, HazardShape.Cone, 27.4f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 11877u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11878u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }
}
