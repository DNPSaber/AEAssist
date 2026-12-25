using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon772;

/// <summary>
/// Generated from BossModReborn CFC 542 for duty 'deepdungeon_772' (Territory 772).
/// </summary>
public sealed class Deepdungeon772EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_772";
    public const uint MapTerritoryId = 772u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon772EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Stormblood/DeepDungeon/DD30Hiruko.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11294u, HazardShape.Donut, 8f, 1f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11292u, HazardShape.Rect, 55.25f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11291u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11293u, HazardShape.Rect, 55.25f, 50f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }
}
