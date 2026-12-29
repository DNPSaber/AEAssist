using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestGuidanceSystem;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69431 for duty 'quest_guidance_system' (Territory 0).
/// </summary>
public sealed class QuestGuidanceSystemEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_guidance_system";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestGuidanceSystemEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 59.5f, 59.5f))
    {
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/TheSorrowOfWerlyt/SleepNowInSapphire/P1GuidanceSystem.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 59.5f, 59.5f));
        b.Oid(0x2DFFu, 10, isBoss: true);
        b.SimpleAoe(21492u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }
}
