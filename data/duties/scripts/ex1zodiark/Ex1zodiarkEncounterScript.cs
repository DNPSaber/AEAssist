using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex1zodiark;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 803 for duty 'ex1zodiark' (Territory 993).
/// </summary>
public sealed class Ex1zodiarkEncounterScript : EcsEncounterModule
{
    public const string Key = "ex1zodiark";
    public const uint MapTerritoryId = 993u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex1zodiarkEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Extreme/Ex1Zodiark/Ex1Zodiark.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x324Du, 10, isBoss: true);
        b.SimpleAoe(26602u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
