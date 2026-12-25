using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon564;

/// <summary>
/// Generated from BossModReborn CFC 177 for duty 'deepdungeon_564' (Territory 564).
/// </summary>
public sealed class Deepdungeon564EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_564";
    public const uint MapTerritoryId = 564u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    private static readonly ArenaCutout[] DoorCutouts =
    [
        ArenaCutout.Rect(new Vector2(-300f, -250.954f), 20f, 1.25f),
    ];

    public Deepdungeon564EncounterScript()
        : base(ArenaBoundsSpec.CustomMultiDiff(new Vector2(-300f, -226f), 24.18f, 0f, DoorCutouts))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.CustomMultiDiff(new Vector2(-300f, -226f), 24.18f, 0f, DoorCutouts));
        b.SimpleAoe(6431u, HazardShape.Rect, 53.8f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6430u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6434u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6432u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6433u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Source: Heavensward/DeepDungeon/DD40Ixtab.cs
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2002601u, dropActionId: 0u));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1764u], priority: 10));
    }
}
