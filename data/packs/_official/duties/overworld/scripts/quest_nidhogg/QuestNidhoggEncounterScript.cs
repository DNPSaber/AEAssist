using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestNidhogg;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69311 for duty 'quest_nidhogg' (Territory 0).
/// </summary>
public sealed class QuestNidhoggEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_nidhogg";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestNidhoggEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-242f, 436.5f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/FadedMemories/Nidhogg.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-242f, 436.5f), 20f));
        b.Oid(0x2F21u, 10, isBoss: true);
        b.SimpleAoe(21098u, HazardShape.Rect, 62f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21299u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
