using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Hiddengorge;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 599 for duty 'hiddengorge' (Territory 791).
/// </summary>
public sealed class HiddengorgeEncounterScript : EcsEncounterModule
{
    public const string Key = "hiddengorge";
    public const uint MapTerritoryId = 791u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HiddengorgeEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Global/PVP/HiddenGorge/GoblinMercenary.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x25FAu, 10, isBoss: true);
        b.SimpleAoe(14562u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
