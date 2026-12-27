using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestMusosai;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68101 for duty 'quest_musosai' (Territory 0).
/// </summary>
public sealed class QuestMusosaiEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_musosai";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestMusosaiEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(-217.27f, -158.31f), 15f, 15f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/Samurai/TheFaceOfTrueEvil.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-217.27f, -158.31f), 15f, 15f));
        b.Oid(0x1BEEu, 10, isBoss: true);
        b.SimpleAoe(8421u, HazardShape.Cone, 80f, 0.436f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8417u, HazardShape.Rect, 44.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8412u, HazardShape.Circle, 5.5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8415u, HazardShape.Rect, 44.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8422u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1BF1u], priority: 10));
    }
}
