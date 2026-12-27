using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestZenosP1;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68721 for duty 'quest_zenos_p1' (Territory 0).
/// </summary>
public sealed class QuestZenosP1EncounterScript : EcsEncounterModule
{
    public const string Key = "quest_zenos_p1";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestZenosP1EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(233f, -93.25f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/ARequiemForHeroes/P1.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(233f, -93.25f), 20f));
        b.Oid(0x268Au, 10, isBoss: true);
    }
}
