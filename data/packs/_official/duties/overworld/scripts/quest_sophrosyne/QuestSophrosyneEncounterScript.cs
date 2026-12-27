using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestSophrosyne;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68806 for duty 'quest_sophrosyne' (Territory 0).
/// </summary>
public sealed class QuestSophrosyneEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_sophrosyne";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestSophrosyneEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(632f, 64.15f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/Role/TheLostAndTheFound/Sophrosyne.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(632f, 64.15f), 20f));
        b.Oid(0x29AAu, 10, isBoss: true);
        b.SimpleAoe(16999u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
    }
}
