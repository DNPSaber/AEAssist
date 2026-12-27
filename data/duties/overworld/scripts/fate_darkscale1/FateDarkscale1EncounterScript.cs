using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.FateDarkscale1;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 868 for duty 'fate_darkscale1' (Territory 0).
/// </summary>
public sealed class FateDarkscale1EncounterScript : EcsEncounterModule
{
    public const string Key = "fate_darkscale1";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public FateDarkscale1EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-202.19f, -504.73f), 25f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/FATE/Darkscale1.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-202.19f, -504.73f), 25f));
        b.Oid(0x13E9u, 10, isBoss: true);
        b.SimpleAoe(5045u, HazardShape.Circle, 22.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5042u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
