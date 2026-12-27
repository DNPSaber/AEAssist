using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon565;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 178 for duty 'deepdungeon_565' (Territory 565).
/// </summary>
public sealed class Deepdungeon565EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_565";
    public const uint MapTerritoryId = 565u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon565EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(300f, 374f), 24.18f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/DeepDungeon/DD50EddaBlackbosom.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(300f, 374f), 24.18f));
        b.Oid(0x16C6u, 10, isBoss: true);
        b.SimpleAoe(6405u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6399u, HazardShape.Donut, 51.5f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6398u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6404u, HazardShape.Rect, 57.3f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 6400u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6402u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Gaze(this, 6403u, invertLookAt: false));
    }
}
