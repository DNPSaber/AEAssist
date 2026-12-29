using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestZenosYaeGalvus2;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69311 for duty 'quest_zenos_yae_galvus_2' (Territory 0).
/// </summary>
public sealed class QuestZenosYaeGalvus2EncounterScript : EcsEncounterModule
{
    public const string Key = "quest_zenos_yae_galvus_2";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestZenosYaeGalvus2EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-321.03f, 617.73f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/FadedMemories/Zenos.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-321.03f, 617.73f), 20f));
        b.Oid(0x2F28u, 10, isBoss: true);
        b.SimpleAoe(21118u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21117u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 21121u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }
}
