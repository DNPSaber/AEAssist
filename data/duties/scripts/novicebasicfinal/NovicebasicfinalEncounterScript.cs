using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Novicebasicfinal;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 166 for duty 'novicebasicfinal' (Territory 552).
/// </summary>
public sealed class NovicebasicfinalEncounterScript : EcsEncounterModule
{
    public const string Key = "novicebasicfinal";
    public const uint MapTerritoryId = 552u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public NovicebasicfinalEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(457.383f, 271.721f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Global/HallOfTheNovice/NoviceBasicFinal.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(457.383f, 271.721f), 20f));
        b.Oid(0x1591u, 10, isBoss: true);
    }
}
