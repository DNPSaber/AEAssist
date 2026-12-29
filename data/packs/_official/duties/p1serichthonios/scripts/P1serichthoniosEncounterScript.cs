using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P1serichthonios;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 809 for duty 'p1serichthonios' (Territory 1003).
/// </summary>
public sealed class P1serichthoniosEncounterScript : EcsEncounterModule
{
    public const string Key = "p1serichthonios";
    public const uint MapTerritoryId = 1003u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P1serichthoniosEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P1SErichthonios/P1S.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x3522u, 10, isBoss: true);
    }
}
