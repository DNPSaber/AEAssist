using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.RemovedUnrealUn1ultima;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 825 for duty 'removed_unreal_un1ultima' (Territory 0).
/// </summary>
public sealed class RemovedUnrealUn1ultimaEncounterScript : EcsEncounterModule
{
    public const string Key = "removed_unreal_un1ultima";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public RemovedUnrealUn1ultimaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Unreal/Un1Ultima/Un1Ultima.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x385Bu, 10, isBoss: true);
    }
}
