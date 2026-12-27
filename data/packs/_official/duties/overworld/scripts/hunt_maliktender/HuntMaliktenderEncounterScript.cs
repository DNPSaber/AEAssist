using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntMaliktender;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_maliktender' (Territory 0).
/// </summary>
public sealed class HuntMaliktenderEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_maliktender";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntMaliktenderEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankA/Maliktender.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x2874u, 10, isBoss: true);
        b.SimpleAoe(18024u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18022u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18019u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
