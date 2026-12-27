using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Deepdungeon598;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 209 for duty 'deepdungeon_598' (Territory 598).
/// </summary>
public sealed class Deepdungeon598EncounterScript : EcsEncounterModule
{
    public const string Key = "deepdungeon_598";
    public const uint MapTerritoryId = 598u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Deepdungeon598EncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/DeepDungeon/DD110Alicanto.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x1818u, 10, isBoss: true);
        b.SimpleAoe(7129u, HazardShape.Cone, 18f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7131u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(7130u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 7132u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
