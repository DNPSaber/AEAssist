using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon599;

/// <summary>
/// Generated from BossModReborn CFC 210 for duty 'deepdungeon_599' (Territory 599).
/// </summary>
public sealed class Deepdungeon599EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_599";
    public const uint MapTerritoryId = 599u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon599EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -235.3f), 24.3f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD120Kirtimukha.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7137u, HazardShape.Rect, 48.6f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7135u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CleaveComponent(this, 7133u, HazardShape.Cone, 11.6f, 1.0471976f, activeOnlyDuringCast: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1905u], priority: 2));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1819u], priority: 1, reasonCode: "boss"));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7134u, HazardShape.Circle, 9.6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7136u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 919u, StatusId = 0u, Severity = 5, HintCode = "final_sting" },
        ]));
    }
}
