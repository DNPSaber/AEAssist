using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon;

/// <summary>
/// Generated from BossModReborn CFC 174 for duty 'deepdungeon' (Territory 561).
/// </summary>
public sealed class DeepdungeonEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon";
    public const uint MapTerritoryId = 561u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    private static readonly ArenaCutout[] DoorCutouts =
    [
        ArenaCutout.Rect(new Vector2(-300f, -245f), 20f, 1.25f),
    ];

    public DeepdungeonEncounterScript()
        : base(ArenaBoundsSpec.CustomMultiDiff(new Vector2(-300f, -220f), 24.65f, 0f, DoorCutouts))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD10PalaceDeathgaze.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6417u, HazardShape.Cone, 18f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6419u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6418u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6420u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }
}
