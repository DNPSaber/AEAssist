using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon601;

/// <summary>
/// Generated from BossModReborn CFC 212 for duty 'deepdungeon_601' (Territory 601).
/// </summary>
public sealed class Deepdungeon601EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_601";
    public const uint MapTerritoryId = 601u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon601EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -236.05f), 23.6f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-300f, -236.05f), 23.6f));
        b.SimpleAoe(7143u, HazardShape.Rect, 53.8f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7142u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7146u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 7144u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 7145u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD140AhPuch.cs
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2002601u, dropActionId: 0u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1906u], priority: 10));
    }
}
