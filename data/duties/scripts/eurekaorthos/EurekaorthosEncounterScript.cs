using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Eurekaorthos;

/// <summary>
/// Generated from BossModReborn CFC 897 for duty 'eurekaorthos' (Territory 1099).
/// </summary>
public sealed class EurekaorthosEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "eurekaorthos";
    public const uint MapTerritoryId = 1099u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public EurekaorthosEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(-300f, -300f), 19.5f, 19.5f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Endwalker/DeepDungeon/EurekaOrthos/DD10Gancanagh.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31479u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 32700u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31478u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }
}
