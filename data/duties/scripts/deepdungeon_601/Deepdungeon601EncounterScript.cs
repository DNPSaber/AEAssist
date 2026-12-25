using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon601;

/// <summary>
/// Generated from BossModReborn CFC 212 for duty 'deepdungeon_601' (Territory 601).
/// </summary>
public sealed class Deepdungeon601EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_601";
    public const uint MapTerritoryId = 601u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon601EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD140AhPuch.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7143u, HazardShape.Rect, 53.8f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2002601u, dropActionId: 0u));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7142u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 7146u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1906u], priority: 10));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7144u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7145u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }
}
