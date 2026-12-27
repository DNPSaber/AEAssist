using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P5sprotocarbuncle;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 873 for duty 'p5sprotocarbuncle' (Territory 1082).
/// </summary>
public sealed class P5sprotocarbuncleEncounterScript : EcsEncounterModule
{
    public const string Key = "p5sprotocarbuncle";
    public const uint MapTerritoryId = 1082u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P5sprotocarbuncleEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P5SProtoCarbuncle/P5S.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f));
        b.Oid(0x39EAu, 10, isBoss: true);
        b.SimpleAoe(30489u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30491u, HazardShape.Rect, 20f, 50f, 0f, AoeOriginSource.SourceActor, isCharge: true);
    }
}
