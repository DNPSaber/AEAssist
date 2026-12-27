using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 174 for duty 'deepdungeon' (Territory 561).
/// </summary>
public sealed class DeepdungeonEncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon";
    public const uint MapTerritoryId = 561u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DeepdungeonEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -220f), 24.65f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/DeepDungeon/DD10PalaceDeathgaze.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-300f, -220f), 24.65f));
        b.Oid(0x1692u, 10, isBoss: true);
        b.SimpleAoe(6417u, HazardShape.Cone, 18f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6419u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6418u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 6420u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
