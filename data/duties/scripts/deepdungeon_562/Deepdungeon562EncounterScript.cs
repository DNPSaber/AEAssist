using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon562;

/// <summary>
/// Generated from BossModReborn CFC 175 for duty 'deepdungeon_562' (Territory 562).
/// </summary>
public sealed class Deepdungeon562EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_562";
    public const uint MapTerritoryId = 562u;

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        new Vector2(-300f, -236f),
        24.5f,
        0f,
        [ArenaCutout.Rect(new Vector2(-298.763f, -261.119f), 20f, 1.55f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon562EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD20Spurge.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6425u, HazardShape.Rect, 48.6f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6423u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CleaveComponent(this, 6421u, HazardShape.Cone, 11.6f, 1.0471976f, activeOnlyDuringCast: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6422u, HazardShape.Circle, 9.6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1763u], priority: 2));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x169Fu], priority: 1, reasonCode: "boss"));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6424u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }
}
