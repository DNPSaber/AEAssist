using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntYehehetoauapyo;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'hunt_yehehetoauapyo' (Territory 0).
/// </summary>
public sealed class HuntYehehetoauapyoEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_yehehetoauapyo";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntYehehetoauapyoEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Hunt/RankA/Yehehetoauapyo.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x43DBu, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39878u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
