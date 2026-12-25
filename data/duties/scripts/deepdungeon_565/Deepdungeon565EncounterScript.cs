using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon565;

/// <summary>
/// Generated from BossModReborn CFC 178 for duty 'deepdungeon_565' (Territory 565).
/// </summary>
public sealed class Deepdungeon565EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "deepdungeon_565";
    public const uint MapTerritoryId = 565u;

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
        new Vector2(300f, 374f),
        24.18f,
        0f,
        [ArenaCutout.Rect(new Vector2(300f, 349.299f), 20f, 1.25f)]);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Deepdungeon565EncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD50EddaBlackbosom.cs
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6405u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6399u, HazardShape.Donut, 51.5f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6398u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 6404u, HazardShape.Rect, 57.3f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new Gaze(this, 6403u, invertLookAt: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 6400u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6402u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]));
    }
}
