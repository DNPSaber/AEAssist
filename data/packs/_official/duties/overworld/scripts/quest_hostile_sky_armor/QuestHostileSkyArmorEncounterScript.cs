using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestHostileSkyArmor;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68612 for duty 'quest_hostile_sky_armor' (Territory 0).
/// </summary>
public sealed class QuestHostileSkyArmorEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_hostile_sky_armor";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestHostileSkyArmorEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/EmissaryOfTheDawn.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x234Bu, 10, isBoss: true);
    }
}
