using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon771;

/// <summary>
/// Generated from BossModReborn CFC 541 for duty 'deepdungeon_771' (Territory 771).
/// </summary>
public sealed class Deepdungeon771EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_771";
    public const uint MapTerritoryId = 771u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon771EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Stormblood/DeepDungeon/DD20Beccho.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11901u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new Gaze(this, 11900u, invertLookAt: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 11899u, HazardShape.Cone, 53f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }
}
