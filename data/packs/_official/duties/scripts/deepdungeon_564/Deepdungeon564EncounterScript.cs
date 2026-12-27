using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon564;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 177 for duty 'deepdungeon_564' (Territory 564).
/// </summary>
public sealed class Deepdungeon564EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_564";
    public const uint MapTerritoryId = 564u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon564EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -226f), 24.18f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/DeepDungeon/DD40Ixtab.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-300f, -226f), 24.18f));
        b.Oid(0x16B9u, 10, isBoss: true);
        b.SimpleAoe(6431u, HazardShape.Rect, 53.8f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6430u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6434u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6432u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6433u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2002601u, dropActionId: 0u, inverted: true));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1764u], priority: 10));
    }
}
