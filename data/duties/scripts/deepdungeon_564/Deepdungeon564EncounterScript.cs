using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon564;

/// <summary>
/// Generated from BossModReborn CFC 177 for duty 'deepdungeon_564' (Territory 564).
/// </summary>
public sealed class Deepdungeon564EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_564";
    public const uint MapTerritoryId = 564u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    private static readonly ArenaCutout[] DoorCutouts =
    [
        ArenaCutout.Rect(new Vector2(-300f, -250.954f), 20f, 1.25f),
    ];

    public Deepdungeon564EncounterScript()
        : base(ArenaBoundsSpec.CustomMultiDiff(new Vector2(-300f, -226f), 24.18f, 0f, DoorCutouts))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD40Ixtab.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6431u, HazardShape.Rect, 53.8f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2002601u, dropActionId: 0u));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6430u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6434u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1764u], priority: 10));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6432u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6433u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }
}
