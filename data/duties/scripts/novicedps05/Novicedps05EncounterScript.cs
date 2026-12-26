using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Novicedps05;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 161 for duty 'novicedps05' (Territory 547).
/// </summary>
public sealed class Novicedps05EncounterScript : EcsEncounterModule
{
    public const string Key = "novicedps05";
    public const uint MapTerritoryId = 547u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Novicedps05EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Global/HallOfTheNovice/NoviceDPS05.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x157Au, 10, isBoss: true);
    }
}
