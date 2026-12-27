using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestFaunehm;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68450 for duty 'quest_faunehm' (Territory 0).
/// </summary>
public sealed class QuestFaunehmEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_faunehm";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestFaunehmEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(4f, 248.5f), 25f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/Dragoon/DragonSound.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(4f, 248.5f), 25f));
        b.Oid(0x1CDDu, 10, isBoss: true);
        b.SimpleAoe(8935u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8929u, HazardShape.Cone, 31.84f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8931u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
