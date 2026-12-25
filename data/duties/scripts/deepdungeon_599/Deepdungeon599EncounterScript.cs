using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon599;

/// <summary>
/// Generated from BossModReborn CFC 210 for duty 'deepdungeon_599' (Territory 599).
/// </summary>
public sealed class Deepdungeon599EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_599";
    public const uint MapTerritoryId = 599u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon599EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -235.3f), 24.3f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-300f, -235.3f), 24.3f));
        b.SimpleAoe(7137u, HazardShape.Rect, 48.6f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7135u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7134u, HazardShape.Circle, 9.6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 7136u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 919u, severity: 5, hintCode: "final_sting");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD120Kirtimukha.cs
        ActivatePersistentComponent(new CleaveComponent(this, 7133u, HazardShape.Cone, 11.6f, 1.0471976f, activeOnlyDuringCast: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1905u], priority: 2));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1819u], priority: 1, reasonCode: "boss"));
    }
}
