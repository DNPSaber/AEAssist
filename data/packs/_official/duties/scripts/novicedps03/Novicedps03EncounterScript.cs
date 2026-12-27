using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Novicedps03;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 159 for duty 'novicedps03' (Territory 545).
/// </summary>
public sealed class Novicedps03EncounterScript : EcsEncounterModule
{
    public const string Key = "novicedps03";
    public const uint MapTerritoryId = 545u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Novicedps03EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Global/HallOfTheNovice/NoviceDPS03.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x1571u, 10, isBoss: true);
    }
}
