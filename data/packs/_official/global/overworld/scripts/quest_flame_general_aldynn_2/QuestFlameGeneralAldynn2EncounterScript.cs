using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestFlameGeneralAldynn2;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69311 for duty 'quest_flame_general_aldynn_2' (Territory 0).
/// </summary>
public sealed class QuestFlameGeneralAldynn2EncounterScript : EcsEncounterModule
{
    public const string Key = "quest_flame_general_aldynn_2";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestFlameGeneralAldynn2EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-143f, 357f), 20f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/FadedMemories/FlameGeneralAldynn.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-143f, 357f), 20f));
        b.Oid(0x2F1Eu, 10, isBoss: true);
        b.SimpleAoe(21096u, HazardShape.Rect, 5f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21094u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
