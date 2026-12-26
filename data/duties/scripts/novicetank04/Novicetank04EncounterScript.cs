using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Novicetank04;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 154 for duty 'novicetank04' (Territory 540).
/// </summary>
public sealed class Novicetank04EncounterScript : EcsEncounterModule
{
    public const string Key = "novicetank04";
    public const uint MapTerritoryId = 540u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Novicetank04EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Global/HallOfTheNovice/NoviceTank04.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x1564u, 10, isBoss: true);
    }
}
