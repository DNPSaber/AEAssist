using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon;

/// <summary>
/// Generated from BossModReborn CFC 174 for duty 'deepdungeon' (Territory 561).
/// </summary>
public sealed class DeepdungeonEncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon";
    public const uint MapTerritoryId = 561u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    private static readonly ArenaCutout[] DoorCutouts =
    [
        ArenaCutout.Rect(new Vector2(-300f, -245f), 20f, 1.25f),
    ];

    public DeepdungeonEncounterScript()
        : base(ArenaBoundsSpec.CustomMultiDiff(new Vector2(-300f, -220f), 24.65f, 0f, DoorCutouts))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.CustomMultiDiff(new Vector2(-300f, -220f), 24.65f, 0f, DoorCutouts));
        b.SimpleAoe(6417u, HazardShape.Cone, 18f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6419u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6418u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6420u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD10PalaceDeathgaze.cs
    }
}
