using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestFearGorta;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68116 for duty 'quest_fear_gorta' (Territory 0).
/// </summary>
public sealed class QuestFearGortaEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_fear_gorta";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestFearGortaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-312f, 670f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/RedMage/AVermilionVendetta.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-312f, 670f), 20f));
        b.Oid(0x1AE1u, 10, isBoss: true);
        b.SimpleAoe(9134u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
