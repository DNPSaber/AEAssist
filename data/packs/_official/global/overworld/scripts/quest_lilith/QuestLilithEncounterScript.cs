using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestLilith;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68123 for duty 'quest_lilith' (Territory 0).
/// </summary>
public sealed class QuestLilithEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_lilith";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestLilithEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -416.5f), 25f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/RedMage/WithHeartAndSteel.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-300f, -416.5f), 25f));
        b.Oid(0x1AD9u, 10, isBoss: true);
        b.SimpleAoe(8311u, HazardShape.Rect, 80f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 8314u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8315u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
