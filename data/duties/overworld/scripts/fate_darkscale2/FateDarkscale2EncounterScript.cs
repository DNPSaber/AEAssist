using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.FateDarkscale2;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 869 for duty 'fate_darkscale2' (Territory 0).
/// </summary>
public sealed class FateDarkscale2EncounterScript : EcsEncounterModule
{
    public const string Key = "fate_darkscale2";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public FateDarkscale2EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-202.19f, -504.73f), 25f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/FATE/Darkscale2.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-202.19f, -504.73f), 25f));
        b.Oid(0x12F4u, 10, isBoss: true);
        b.SimpleAoe(5138u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4554u, HazardShape.Cone, 9.85f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4522u, HazardShape.Cone, 9.74f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5137u, HazardShape.Cone, 8.2f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4553u, HazardShape.Circle, 9.85f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
