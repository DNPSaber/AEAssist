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
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Global/PVP/HiddenGorge/GoblinMercenary.cs
        // Unbounded reason: Position-dependent PvP arena: north (0,-124.5) sq=16 vs south (0,144.5) r=30 selected by primary.PosRot.Z
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x25FAu, 10, isBoss: true);
        b.SimpleAoe(14562u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
