using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon598;

/// <summary>
/// Generated from BossModReborn CFC 209 for duty 'deepdungeon_598' (Territory 598).
/// </summary>
public sealed class Deepdungeon598EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_598";
    public const uint MapTerritoryId = 598u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon598EncounterScript()
        : base(ArenaBoundsSpec.CustomDiff(new Vector2(-300f, -236f), 24.5f, 0f, new Vector2(-298.763f, -261.119f), 20f, 1.55f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.CustomDiff(new Vector2(-300f, -236f), 24.5f, 0f, new Vector2(-298.763f, -261.119f), 20f, 1.55f));
        b.SimpleAoe(7129u, HazardShape.Cone, 18f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7131u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7130u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 7132u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD110Alicanto.cs
    }
}
