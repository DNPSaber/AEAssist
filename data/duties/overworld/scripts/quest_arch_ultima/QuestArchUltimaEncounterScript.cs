using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestArchUltima;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69218 for duty 'quest_arch_ultima' (Territory 0).
/// </summary>
public sealed class QuestArchUltimaEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_arch_ultima";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestArchUltimaEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(240f, 230f), 19.5f, 19.5f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/VowsOfVitrueDeedsOfCruelty.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(240f, 230f), 19.5f, 19.5f));
        b.Oid(0x2C85u, 10, isBoss: true);
        b.SimpleAoe(18796u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18791u, HazardShape.Rect, 50f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18794u, HazardShape.Cone, 30f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(4007u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18959u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18889u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18787u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18783u, HazardShape.Rect, 45f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(18784u, HazardShape.Rect, 45f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 18792u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }
}
